import AppKit
import WebKit

@MainActor enum WebTests {
    /// Run the production WKWebView, message bridge and preview store. No hardware.
    static func run(path:String) {
        let app=NSApplication.shared
        app.setActivationPolicy(.accessory)
        let store=MonitorStore(preview:true)
        store.start()
        let integration=MacIntegration(store:store)
        let web=WebConsole(store:store,integration:integration)
        let window=NSWindow(contentRect:NSRect(x:0,y:0,width:1100,height:820),styleMask:[.borderless],backing:.buffered,defer:false)
        window.isReleasedWhenClosed=false
        window.contentViewController=web
        window.setContentSize(NSSize(width:1100,height:820))
        window.setFrameOrigin(NSPoint(x:-20000,y:-20000))
        window.orderBack(nil)
        let directory=URL(fileURLWithPath:path,isDirectory:true)
        try! FileManager.default.createDirectory(at:directory,withIntermediateDirectories:true)
        Task { @MainActor in
            do {
                @MainActor func wait(_ ms:Int=130) async throws {try await Task.sleep(for:.milliseconds(ms))}
                @MainActor func js(_ code:String) async throws -> Any? {try await web.browser.evaluateJavaScript(code)}
                @MainActor func verify(_ expression:String,_ label:String?=nil) async throws {
                    guard try await js("Boolean("+expression+")") as? Bool==true else {throw DisplayError.message("Failed "+expression)}
                    print("PASS",label ?? expression)
                }
                for _ in 0..<100 {
                    if web.ready, (try? await js("!!window.monitorShadeState")) as? Bool==true {break}
                    try await wait(100)
                }
                try await verify("window.monitorShadeState && !window.monitorShadeError")
                try await verify("document.querySelectorAll('.monitor-card').length===2")
                @MainActor func snapshot(_ name:String) async throws {
                    let image=try await web.browser.takeSnapshot(configuration:nil)
                    let data=NSBitmapImageRep(data:image.tiffRepresentation!)!.representation(using:.png,properties:[:])!
                    try data.write(to:directory.appendingPathComponent(name+".png"))
                }
                @MainActor func layout(_ name:String,_ w:Int,_ h:Int,_ displays:[Monitor]) async throws {
                    store.monitors=displays
                    window.setContentSize(NSSize(width:w,height:h))
                    window.setFrameOrigin(NSPoint(x:-20000,y:-20000))
                    web.refresh()
                    try await wait(350)
                    let count=displays.count
                    let kinds=displays.map { $0.builtIn ? "macbook" : $0.width<$0.height ? "portrait":"monitor" }
                    try await snapshot(name)
                    try await verify("document.querySelectorAll('.device-art svg').length===\(count)")
                    let ids=kinds.joined(separator:",")
                    try await verify("Array.from(document.querySelectorAll('.device-art')).map(i=>i.dataset.kind).join(',')==='\(ids)'")
                    try await verify("""
                        (() => {
                          const main=document.querySelector('main'), page=document.getElementById('Brightness');
                          if(main.scrollHeight>main.clientHeight+1 || page.scrollWidth>page.clientWidth+1) return false;
                          return Array.from(document.querySelectorAll('.monitor-card,.master-card')).every(card=>{
                            const box=card.getBoundingClientRect(), art=card.querySelector('.device-art svg');
                            const buttons=card.querySelectorAll('input:not([type=hidden]),button');
                            return (!art || (art.clientHeight>68 && art.clientWidth>85)) &&
                              box.bottom<=innerHeight && card.scrollHeight<=card.clientHeight+1 &&
                              Array.from(buttons).every(control=>{
                                const r=control.getBoundingClientRect();
                                return r.top>=box.top && r.bottom<=box.bottom && r.left>=box.left && r.right<=box.right;
                              });
                          });
                        })()
                        ""","\(name): controls fit at \(w) × \(h)")
                }
                let original=store.monitors
                var notebook=original[1]
                notebook.name="Built-in Retina Display"
                notebook.builtIn=true
                notebook.width=1512;notebook.height=982
                notebook.uuid="44444444-4444-4444-8444-444444444444"
                notebook.displayID=1003
                var secondary=notebook; secondary.isMain=false
                store.brightness[notebook.uuid]=BrightnessState(percent:44,maximum:100,supported:true,busy:false,message:"")
                store.preferences.appearance="morning"
                try await layout("MacBook",1086,680,[notebook])
                _=try await js("window.beforeDim=document.querySelector('.device-shade'); window.oldLevel=getComputedStyle(beforeDim).opacity; true")
                store.brightness[notebook.uuid]?.percent=85
                web.refresh()
                try await wait(250)
                try await verify("beforeDim===document.querySelector('.device-shade') && Number(getComputedStyle(beforeDim).opacity)<Number(oldLevel)")
                store.brightness[notebook.uuid]?.percent=44
                try await layout("MacBook-large",1512,945,[notebook])
                try await layout("Monitor",1000,820,[original[1]])
                try await layout("Portrait",920,680,[original[0]])
                try await layout("Dual-compact",920,680,original)
                try await layout("Triple-compact",920,680,original+[secondary])
                try await layout("Triple-large",1600,1040,original+[secondary])
                try await layout("Dual",1100,820,original)
                for mode in ["morning","evening"] {
                    store.preferences.appearance=mode
                    web.refresh()
                    try await wait(1350)
                    for page in ["Brightness","Protection","Layout","Shortcuts","General","Help"] {
                        web.navigate(page)
                        try await wait(450)
                        try await verify("document.querySelector('.page.active').id==='\(page)' && !window.monitorShadeError")
                        try await snapshot(mode+"-"+page)
                    }
                }
                try await verify("document.getElementById('author').textContent==='iismn · iismn.ws@gmail.com'")
                web.navigate("General");try await wait(450)
                try await verify("document.querySelector('[for=M4Compatibility]').closest('.setting-row').textContent.trim()==='호환성최대화' && !document.querySelector('[data-message=CompatibilityStatus]')")
                for flag in [true,false] {
                    _=try await js("document.getElementById('M4Compatibility').click()")
                    try await wait()
                    precondition(store.compatibilityEnabled==flag)
                    try await verify("document.getElementById('M4Compatibility').checked===\(flag)")
                }
                _=try await js("document.querySelector('#Language').value='1';document.querySelector('#Language').dispatchEvent(new Event('change'));true")
                try await wait()
                try await verify("document.documentElement.lang==='en' && document.querySelector('[for=M4Compatibility]').textContent==='Maximize compatibility'")
                _=try await js("document.querySelector('#openSearch').click();document.querySelector('#settingsSearch').value='호환성최대화';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'));true")
                try await verify("document.querySelectorAll('.search-result').length===1")
                _=try await js("document.querySelector('.search-result').click();document.querySelector('#IdleDimEnabled').click();true")
                try await wait()
                precondition(store.screenProtectionSettings.idleEnabled)
                _=try await js("document.querySelector('#masterRange').value='65';document.querySelector('#masterRange').dispatchEvent(new Event('input'));true")
                try await wait(400)
                try await verify("window.monitorShadeState.monitors.every(m=>m.percent===65)")
                try await verify("window.monitorShadeState.layoutShortcuts.length===6 && !window.monitorShadeError")
                print("PASS WebKit dashboard, settings, search, idle dimming, language and compatibility")
                exit(0)
            } catch {
                print("Web test failed",error.localizedDescription)
                if let detail=try? await web.browser.evaluateJavaScript("[document.readyState,location.pathname,window.monitorShadeError||'',typeof window.macUpdate,typeof window.monitorShadeState]"){print(detail)}
                exit(1)
            }
        }
        app.run()
    }
}
