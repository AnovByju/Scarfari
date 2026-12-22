// Scarfari's own Win WebKit injected bundle. No networking or storage.
#include <WebKit/WKBundle.h>
#include <WebKit/WKType.h>
#include <WebKit/WKBundleFrame.h>
#include <WebKit/WKBundlePage.h>
#include <WebKit/WKURL.h>
#include <WebKit/WKURLRequest.h>
#include <WebKit/WKString.h>
#include <string>
#include <string_view>
#include <unordered_set>
#include <algorithm>
#include <limits>

namespace {
constexpr std::string_view RulesPrefix="SCARFARI_ADGUARD_V1\n";
constexpr std::string_view TestPrefix="SCARFARI_ADGUARD_TEST_V1\n";
constexpr size_t MaxRules=10000, MaxBytes=2'000'000, MaxTracked=4096;
std::unordered_set<std::string> hosts;
std::unordered_set<uint64_t> resources;
bool fixture=false;

template<class T> struct Owned {
    T value{};
    explicit Owned(T v):value(v){}
    ~Owned(){if(value)WKRelease(value);}
    Owned(const Owned&)=delete; Owned& operator=(const Owned&)=delete;
};

std::string ReadString(WKStringRef handle,size_t limit)
{
    if(!handle)return {};
    size_t size=WKStringGetMaximumUTF8CStringSize(handle);
    if(!size || size>limit*3+1)return {};
    std::string text(size,'\0');
    size_t actual=WKStringGetUTF8CString(handle,text.data(),size);
    if(actual<=1 || actual>size || actual-1>limit)return {};
    text.resize(actual-1);
    return text;
}

bool AsciiLetter(char c){return c>='a'&&c<='z';}
bool Digit(char c){return c>='0'&&c<='9';}
bool ValidDomain(std::string_view host)
{
    if(host.size()>253 || host.size()<4 || host.find('.')==std::string_view::npos)return false;
    bool alpha=false;
    for(char c:host){if(AsciiLetter(c))alpha=true;else if(!Digit(c)&&c!='.'&&c!='-')return false;}
    if(!alpha)return false;
    size_t start=0;
    while(start<host.size()){
        auto end=host.find('.',start);
        if(end==std::string_view::npos)end=host.size();
        if(end==start || end-start>63 || host[start]=='-' || host[end-1]=='-')return false;
        start=end+1;
    }
    return host.back()!='.';
}

std::string Host(WKURLRef url)
{
    if(!url)return {};
    Owned scheme(WKURLCopyScheme(url));
    if(!scheme.value || (!WKStringIsEqualToUTF8CString(scheme.value,"http") &&
        !WKStringIsEqualToUTF8CString(scheme.value,"https")))return {};
    Owned host(WKURLCopyHostName(url));
    auto text=ReadString(host.value,254);
    if(!text.empty() && text.back()=='.')text.pop_back();
    for(auto& c:text)if(c>='A'&&c<='Z')c=static_cast<char>(c+('a'-'A'));
    return text;
}

// Treat equal last-two-label domains conservatively as first-party. Unknown,
// private, and shared public suffixes therefore fail open instead of overblocking.
std::string_view Site(std::string_view name)
{
    auto dot=name.rfind('.');
    if(dot==std::string_view::npos || dot==0)return name;
    auto previous=name.rfind('.',dot-1);
    return previous==std::string_view::npos?name:name.substr(previous+1);
}

bool BlockedHost(std::string_view host)
{
    size_t start=0;
    do{
        if(hosts.contains(std::string(host.substr(start))))return true;
        auto next=host.find('.',start);
        if(next==std::string_view::npos)return false;
        start=next+1;
    }while(start<host.size());
    return false;
}

bool ShouldBlock(WKBundleFrameRef frame,WKURLRequestRef request)
{
    if(!frame || !request || !WKBundleFrameIsMainFrame(frame))return false;
    Owned url(WKURLRequestCopyURL(request));
    auto target=Host(url.value);
    if(target.empty() || !BlockedHost(target))return false;
    Owned firstParty(WKURLRequestCopyFirstPartyForCookies(request));
    Owned committed(WKBundleFrameCopyURL(frame));
    auto page=Host(committed.value);
    if(page.empty())return false;
    auto party=Host(firstParty.value);
    if(!party.empty() && Site(page)!=Site(party))return false;
    if(party.empty())party=page;
    if(fixture)return target=="localhost" && party=="127.0.0.1" && page=="127.0.0.1";
    if(!ValidDomain(target) || !ValidDomain(page) || !ValidDomain(party))return false;
    return Site(target)!=Site(party);
}

void Initiated(WKBundlePageRef, WKBundleFrameRef frame, uint64_t id, WKURLRequestRef, bool provisional,const void*)
{
    if(!provisional && frame && WKBundleFrameIsMainFrame(frame) && resources.size()<MaxTracked)
        try{resources.insert(id);}catch(...){}
}

WKURLRequestRef WillSend(WKBundlePageRef,WKBundleFrameRef frame,uint64_t id,WKURLRequestRef request,WKURLResponseRef,const void*)
{
    try{
        if(resources.contains(id) && ShouldBlock(frame,request)){resources.erase(id);return nullptr;}
    }catch(...){}
    return request?static_cast<WKURLRequestRef>(WKRetain(request)):nullptr;
}

void Finished(WKBundlePageRef, WKBundleFrameRef,uint64_t id,const void*){resources.erase(id);}
void Failed(WKBundlePageRef, WKBundleFrameRef,uint64_t id,WKErrorRef,const void*){resources.erase(id);}

void Created(WKBundleRef,WKBundlePageRef page,const void*)
{
    WKBundlePageResourceLoadClientV0 client{};
    client.didInitiateLoadForResource=Initiated;
    client.willSendRequestForFrame=WillSend;
    client.didFinishLoadForResource=Finished;
    client.didFailLoadForResource=Failed;
    WKBundlePageSetResourceLoadClient(page,&client.base);
}

void Ready(WKBundleRef bundle)
{
    Owned message(WKStringCreateWithUTF8CString("Scarfari.AdGuard.ready.v1"));
    if(message.value)WKBundlePostMessage(bundle,message.value,nullptr);
}

bool Parse(WKTypeRef value)
{
    if(!value || WKGetTypeID(value)!=WKStringGetTypeID())return false;
    auto text=ReadString(static_cast<WKStringRef>(value),MaxBytes);
    if(text==std::string(TestPrefix)+"localhost"){fixture=true;hosts.insert("localhost");return true;}
    if(!text.starts_with(RulesPrefix))return false;
    std::string_view list(text);
    list.remove_prefix(RulesPrefix.size());
    while(!list.empty() && hosts.size()<MaxRules){
        auto end=list.find('\n');
        auto line=list.substr(0,end);
        if(ValidDomain(line))hosts.emplace(line);
        if(end==std::string_view::npos)break;
        list.remove_prefix(end+1);
    }
    return hosts.size()>=200;
}
}

extern "C" __declspec(dllexport) void WKBundleInitialize(WKBundleRef bundle,WKTypeRef data)
{
    try{
        if(!Parse(data))return;
        WKBundleClientV0 client{};
        client.didCreatePage=Created;
        WKBundleSetClient(bundle,&client.base);
        Ready(bundle);
    }catch(...){}
}
