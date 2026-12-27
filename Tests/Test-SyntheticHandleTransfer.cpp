// Disposable test only: transfer one benign event between this parent and an
// identical child, compare ordinary and capability-free AppContainer tokens.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <sddl.h>
#include <cstdio>
#include <string>
#include <vector>
#include <cstdlib>
#include <cstdint>

struct Handle {
    HANDLE value=nullptr;
    explicit Handle(HANDLE h=nullptr):value(h){}
    ~Handle(){ if(value && value!=INVALID_HANDLE_VALUE) CloseHandle(value); }
    Handle(const Handle&)=delete;
    explicit operator bool() const {return value && value!=INVALID_HANDLE_VALUE;}
};
static bool transfer(HANDLE file,void* data,DWORD size,bool write) {
    DWORD actual=0;
    BOOL ok=write?WriteFile(file,data,size,&actual,nullptr):ReadFile(file,data,size,&actual,nullptr);
    return ok && actual==size;
}
struct Fixture { uintptr_t eventValue; DWORD parentPid; };
static int child(HANDLE pipe) {
    Handle input(pipe);
    Fixture msg{};
    if(!transfer(input.value,&msg,sizeof msg,false)) return 20;
    Handle pushed(reinterpret_cast<HANDLE>(msg.eventValue));
    if(!pushed) return 21;
    // Exercise only OpenProcess on the fixture parent. No arbitrary handle
    // enumeration or duplicate of any parent handles is attempted.
    Handle pull(OpenProcess(PROCESS_DUP_HANDLE,FALSE,msg.parentPid));
    DWORD err=pull?ERROR_SUCCESS:GetLastError();
    if(!SetEvent(pushed.value))return 22;
    // Ordinary control must have access; AppContainer must be denied.
    return pull?0:err==ERROR_ACCESS_DENIED?5:23;
}
static bool run(const std::wstring& exe,PSID sid,bool sandbox) {
    SECURITY_ATTRIBUTES attrs{sizeof attrs,nullptr,TRUE};
    HANDLE rd=nullptr,wr=nullptr;
    if(!CreatePipe(&rd,&wr,&attrs,0)) return false;
    Handle input(rd),output(wr);
    if(!SetHandleInformation(output.value,HANDLE_FLAG_INHERIT,0))return false;
    Handle event(CreateEventW(nullptr,TRUE,FALSE,nullptr));
    if(!event)return false;
    SIZE_T bytes=0;
    DWORD n=sandbox?2:1;
    InitializeProcThreadAttributeList(nullptr,n,0,&bytes);
    if(!bytes)return false;
    std::vector<unsigned char> storage(bytes);
    auto list=reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
    if(!InitializeProcThreadAttributeList(list,n,0,&bytes))return false;
    struct Dispose { LPPROC_THREAD_ATTRIBUTE_LIST p; ~Dispose(){DeleteProcThreadAttributeList(p);} } dispose{list};
    HANDLE allow[]={input.value};
    if(!UpdateProcThreadAttribute(list,0,PROC_THREAD_ATTRIBUTE_HANDLE_LIST,allow,sizeof allow,nullptr,nullptr))return false;
    SECURITY_CAPABILITIES cap{};
    cap.AppContainerSid=sid;
    if(sandbox && !UpdateProcThreadAttribute(list,0,PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES,&cap,sizeof cap,nullptr,nullptr))return false;
    STARTUPINFOEXW si{};si.StartupInfo.cb=sizeof si;si.lpAttributeList=list;
    PROCESS_INFORMATION pi{};
    const auto cwd=exe.substr(0,exe.find_last_of(L"\\/"));
    std::wstring cmd=L"\""+exe+L"\" --child "+std::to_wstring(reinterpret_cast<uintptr_t>(input.value));
    if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,TRUE,CREATE_SUSPENDED|EXTENDED_STARTUPINFO_PRESENT,nullptr,cwd.c_str(),&si.StartupInfo,&pi)){
        std::printf("launch failure %lu\n",GetLastError());return false;
    }
    Handle process(pi.hProcess),thread(pi.hThread);
    // Ensure there is no normal-token fallback and check actual child token.
    HANDLE raw=nullptr;DWORD isContainer=0,returned=0;
    bool tokenOK=OpenProcessToken(process.value,TOKEN_QUERY,&raw);
    Handle token(raw);
    tokenOK=tokenOK && GetTokenInformation(token.value,TokenIsAppContainer,&isContainer,sizeof isContainer,&returned) && (!!isContainer==sandbox);
    if(sandbox && tokenOK){
        DWORD required=0;
        GetTokenInformation(token.value,TokenAppContainerSid,nullptr,0,&required);
        std::vector<unsigned char> buffer(required);
        tokenOK=required && GetTokenInformation(token.value,TokenAppContainerSid,buffer.data(),required,&returned)
            && EqualSid(reinterpret_cast<TOKEN_APPCONTAINER_INFORMATION*>(buffer.data())->TokenAppContainer,sid);
        required=0;
        GetTokenInformation(token.value,TokenCapabilities,nullptr,0,&required);
        buffer.resize(required);
        tokenOK=tokenOK && required && GetTokenInformation(token.value,TokenCapabilities,buffer.data(),required,&returned)
            && reinterpret_cast<TOKEN_GROUPS*>(buffer.data())->GroupCount==0;
    }
    HANDLE remote=nullptr;
    bool pushed=tokenOK && DuplicateHandle(GetCurrentProcess(),event.value,process.value,&remote,EVENT_MODIFY_STATE,FALSE,0);
    Fixture msg{reinterpret_cast<uintptr_t>(remote),GetCurrentProcessId()};
    bool sent=pushed && transfer(output.value,&msg,sizeof msg,true);
    if(!sent || ResumeThread(thread.value)==static_cast<DWORD>(-1)){
        TerminateProcess(process.value,24);WaitForSingleObject(process.value,10000);return false;
    }
    if(WaitForSingleObject(process.value,10000)!=WAIT_OBJECT_0){
        TerminateProcess(process.value,25);WaitForSingleObject(process.value,10000);return false;
    }
    DWORD result=99;GetExitCodeProcess(process.value,&result);
    bool eventSet=WaitForSingleObject(event.value,0)==WAIT_OBJECT_0;
    std::printf("mode=%s token=%s parent-open-result=%lu pushed-event-set=%s\n",sandbox?"appcontainer":"ordinary",tokenOK?"valid":"invalid",result,eventSet?"true":"false");
    return tokenOK && eventSet && result==(sandbox?5u:0u);
}
int wmain(int argc,wchar_t** argv){
    if(argc==3 && std::wstring(argv[1])==L"--child")return child(reinterpret_cast<HANDLE>(_wcstoui64(argv[2],nullptr,10)));
    if(argc!=2)return 2;
    PSID sid=nullptr;
    if(!ConvertStringSidToSidW(argv[1],&sid))return 3;
    wchar_t path[32768]{};
    DWORD n=GetModuleFileNameW(nullptr,path,32768);
    bool ok=n && n<32768 && run(path,sid,false) && run(path,sid,true);
    LocalFree(sid);
    std::puts(ok?"PASS: scoped parent push works; AppContainer denies parent process open.":"FAIL: synthetic handle transfer policy mismatch.");
    return ok?0:1;
}
