// Included by WebView.cpp after native headers, inside namespace WebKit.
// Isolated prototype: only physical CF_HDROP files, only Copy. No arbitrary
// virtual files, desktop hooks, global input, or page-wide navigation.
#if ENABLE(DRAG_SUPPORT)
static bool scarfariDropFixtureEnabled() {
    wchar_t value[2]{};
    return GetEnvironmentVariableW(L"SCARFARI_QA_NATIVE_DROP",value,2)==1 && value[0]==L'1';
}
class ScarfariWinDropTarget final : public IDropTarget {
public:
    ScarfariWinDropTarget(HWND window, WebPageProxy& page)
        : m_window(window), m_page(page) { }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** result) override {
        if (!result) return E_POINTER;
        *result=nullptr;
        if (iid==IID_IUnknown || iid==IID_IDropTarget) {
            *result=static_cast<IDropTarget*>(this); AddRef(); return S_OK;
        }
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++m_refs; }
    ULONG STDMETHODCALLTYPE Release() override {
        ULONG n=--m_refs;
        if (!n) delete this;
        return n;
    }
    HRESULT STDMETHODCALLTYPE DragEnter(IDataObject* object, DWORD, POINTL point, DWORD* effect) override {
        if (!effect) return E_POINTER;
        DWORD allowed=*effect;
        *effect=DROPEFFECT_NONE;
        endDrag();
        if (!(allowed&DROPEFFECT_COPY) || !usable() || !inside(point)) return S_OK;
        m_count=readFiles(object,nullptr);
        if (!m_count) return S_OK;
        m_url=m_page->activeURLCopy();
        m_frame=m_page->mainFrame()->frameID();
        m_state=std::make_shared<DragState>();
        update(point,true);
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE DragOver(DWORD, POINTL point, DWORD* effect) override {
        if (!effect) return E_POINTER;
        DWORD allowed=*effect;
        *effect=DROPEFFECT_NONE;
        if (!samePage() || !(allowed&DROPEFFECT_COPY)) { endDrag(); return S_OK; }
        if (!inside(point)) { endDrag(); return S_OK; }
        if (point.x!=m_point.x || point.y!=m_point.y || (m_state->ready && !accepted())) update(point,false);
        if (accepted()) *effect=DROPEFFECT_COPY;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE DragLeave() override { endDrag(); return S_OK; }
    HRESULT STDMETHODCALLTYPE Drop(IDataObject* object, DWORD, POINTL point, DWORD* effect) override {
        if (!effect) return E_POINTER;
        DWORD allowed=*effect;
        *effect=DROPEFFECT_NONE;
        // No file paths leave the UI process before a physical drop on the
        // exact accepted point in the same active WebKit page.
        if (!(allowed&DROPEFFECT_COPY) || !samePage() || !inside(point) ||
            point.x!=m_point.x || point.y!=m_point.y || !accepted()) { endDrag(); return S_OK; }
        Vector<String> files;
        if (readFiles(object,&files)!=m_count || files.size()!=m_count || !samePage()) { endDrag(); return S_OK; }
        auto data=makeData(point,files);
        data.setFileNames(files); // WebPageProxy grants the selected file URLs on Drop.
        m_state.reset();
        m_frame.reset();
        m_count=0;
        m_page->performDragOperation(data,{},{},{});
        *effect=DROPEFFECT_COPY;
        return S_OK;
    }
    void endDrag() {
        if (m_state && usable()) {
            auto data=makeData(m_point,metadata());
            m_page->dragExited(data);
        }
        m_state.reset(); m_count=0; m_frame.reset();
    }
private:
    struct DragState { unsigned serial{0}; bool ready{false}; };
    static unsigned readFiles(IDataObject* object,Vector<String>* files) {
        if (!object) return 0;
        FORMATETC format{CF_HDROP,nullptr,DVASPECT_CONTENT,-1,TYMED_HGLOBAL};
        STGMEDIUM medium{};
        if (FAILED(object->GetData(&format,&medium))) return 0;
        unsigned count=0;
        if (medium.tymed==TYMED_HGLOBAL && medium.hGlobal) {
            // HDROP is the HGLOBAL handle; ReleaseStgMedium is the sole owner.
            // DragFinish must NOT be called for a COM-owned medium.
            auto drop=reinterpret_cast<HDROP>(medium.hGlobal);
            count=DragQueryFileW(drop,0xFFFFFFFF,nullptr,0);
            if (count>128) count=0;
            if (files) {
                for (unsigned i=0;i<count;++i) {
                    UINT length=DragQueryFileW(drop,i,nullptr,0);
                    if (length<4 || length>32767) { count=0;break; }
                    Vector<wchar_t> buffer(length+1);
                    if (DragQueryFileW(drop,i,buffer.mutableSpan().data(),length+1)!=length) { count=0;break; }
                    // Start with ordinary absolute drive paths only. Device,
                    // UNC and alternate-data-stream paths are not supported.
                    auto* path=buffer.mutableSpan().data();
                    if (!((path[0]>=L'A' && path[0]<=L'Z') || (path[0]>=L'a' && path[0]<=L'z')) ||
                        path[1]!=L':' || path[2]!=L'\\' || wcschr(path+2,L':')) { count=0;break; }
                    files->append(String(path));
                }
            }
        }
        ReleaseStgMedium(&medium);
        if (!count && files) files->clear();
        return count;
    }
    bool usable() const {
        return m_page && !m_page->isClosed() && m_page->hasRunningProcess() &&
            m_page->mainFrame() && !m_page->pageLoadState().isLoading() &&
            IsWindow(m_window) && (IsWindowVisible(m_window) || m_fixture);
    }
    bool samePage() const {
        return m_state && usable() && m_frame && m_page->mainFrame()->frameID()==*m_frame &&
            m_page->activeURLCopy()==m_url;
    }
    bool inside(POINTL point) const {
        POINT local{point.x,point.y};
        RECT bounds{};
        return ScreenToClient(m_window,&local) && GetClientRect(m_window,&bounds) && PtInRect(&bounds,local);
    }
    bool accepted() const {
        if (!m_state || !m_state->ready || m_page->currentDragOperation()!=WebCore::DragOperation::Copy) return false;
        auto handling=m_page->currentDragHandlingMethod();
        return handling==WebCore::DragHandlingMethod::UploadFile || handling==WebCore::DragHandlingMethod::NonDefault;
    }
    Vector<String> metadata() const {
        Vector<String> result;
        for (unsigned i=0;i<m_count;++i) result.append(emptyString());
        return result;
    }
    WebCore::DragData makeData(POINTL point,const Vector<String>& files) const {
        POINT local{point.x,point.y};
        ScreenToClient(m_window,&local);
        auto scale=m_page->intrinsicDeviceScaleFactor();
        WebCore::IntPoint client{static_cast<int>(local.x/scale),static_cast<int>(local.y/scale)};
        WebCore::IntPoint global{static_cast<int>(point.x/scale),static_cast<int>(point.y/scale)};
        WebCore::DragDataMap map;
        map.set(CF_HDROP,files);
        return {map,client,global,{WebCore::DragOperation::Copy},{},std::nullopt};
    }
    void update(POINTL point,bool entering) {
        m_point=point;
        auto data=makeData(point,metadata());
        auto serial=++m_state->serial;
        m_state->ready=false;
        if (entering) m_page->dragEntered(data);
        else m_page->dragUpdated(data);
        std::weak_ptr<DragState> state=m_state;
        m_page->doAfterProcessingAllPendingDragUpdates([state,serial]{
            if (auto ready=state.lock(); ready && ready->serial==serial) ready->ready=true;
        });
    }
    std::atomic<ULONG> m_refs{1};
    HWND m_window;
    RefPtr<WebPageProxy> m_page;
    POINTL m_point{};
    URL m_url;
    std::optional<WebCore::FrameIdentifier> m_frame;
    unsigned m_count{0};
    std::shared_ptr<DragState> m_state;
    bool m_fixture{scarfariDropFixtureEnabled()};
};

static const wchar_t* scarfariDropProperty=L"ScarfariNativeDropTarget";
static HashMap<HWND,ScarfariWinDropTarget*>& scarfariDropTargets() {
    static NeverDestroyed<HashMap<HWND,ScarfariWinDropTarget*>> targets;
    return targets.get();
}
static void registerScarfariDropTarget(HWND window,WebPageProxy& page) {
    if (FAILED(OleInitialize(nullptr))) return;
    auto* target=new ScarfariWinDropTarget(window,page);
    HRESULT result=RegisterDragDrop(window,target);
    if (FAILED(result)) {
        target->Release(); OleUninitialize(); return;
    }
    scarfariDropTargets().set(window,target);
    // This pointer is exposed only for the cursor-free controlled fixture.
    if (scarfariDropFixtureEnabled()) SetPropW(window,scarfariDropProperty,target);
}
static void cancelScarfariDropTarget(HWND window) {
    if (auto* target=scarfariDropTargets().get(window)) target->endDrag();
}
static void revokeScarfariDropTarget(HWND window) {
    if (auto* target=scarfariDropTargets().take(window)) {
        if (scarfariDropFixtureEnabled()) RemovePropW(window,scarfariDropProperty);
        target->endDrag();
        RevokeDragDrop(window);
        target->Release();
        OleUninitialize();
    }
}
#endif