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
                func wait(_ ms:Int=130) async throws {try await Task.sleep(for:.milliseconds(ms))}
                func js(_ code:String) async throws -> Any? {try await web.browser.evaluateJavaScript(code)}
                func verify(_ expression:String) async throws {
                    guard try await js("Boolean("+expression+")") as? Bool==true else {throw DisplayError.message("Failed "+expression)}
                    print("PASS",expression)
                }
                for _ in 0..<100 {
                    if web.ready, (try? await js("!!window.monitorShadeState")) as? Bool==true {break}
                    try await wait(100)
                }
                try await verify("window.monitorShadeState && !window.monitorShadeError")
                try await verify("document.querySelectorAll('.monitor-card').length===2")
                for mode in ["morning","evening"] {
                    store.preferences.appearance=mode
                    web.refresh()
                    try await wait(1350)
                    for page in ["Brightness","Protection","Layout","Shortcuts","General","Help"] {
                        web.navigate(page)
                        try await wait(450)
                        try await verify("document.querySelector('.page.active').id==='\(page)' && !window.monitorShadeError")
                        let image=try await web.browser.takeSnapshot(configuration:nil)
                        let data=NSBitmapImageRep(data:image.tiffRepresentation!)!.representation(using:.png,properties:[:])!
                        try data.write(to:directory.appendingPathComponent(mode+"-"+page+".png"))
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
