import AppKit
import Carbon
import Combine
import WebKit
import IOKit

/// The Windows settings bundle uses virtual keys on the wire. Persist and
/// register physical Carbon key codes on this platform.
enum ConsoleKeys {
    static let functions:[UInt32]=[122,120,99,118,96,97,98,100,101,109,103,111]
    static let modifiers=[1,3,6,8,2,5,9,10,12,7,11,13,14,15]
    static let modifierNames=["Option","Control + Option","Control + Shift","Command","Control","Option + Shift","Option + Command","Control + Command","Shift + Command","⌃ ⌥ ⇧","⌃ ⌥ ⌘","⌥ ⇧ ⌘","⌃ ⇧ ⌘","⌃ ⌥ ⇧ ⌘"]
    static let keys:[Int:UInt32] = {
        var k:[Int:UInt32]=[8:51,33:116,34:121,35:119,36:115,37:123,38:126,39:124,40:125,45:114,46:117]
        for (i,key) in functions.enumerated(){k[112+i]=key}
        for (name,code) in MacShortcut.keyChoices where name.count==1 {
            if let ascii=name.first?.asciiValue, (48...57).contains(ascii) || (65...90).contains(ascii) {k[Int(ascii)]=code}
        }
        return k
    }()
    static let layout:[String:ShortcutAction]=["Left":.left,"Right":.right,"Up":.up,"Down":.down,"Center":.center,"Scale":.resize]
    static func carbon(_ mask:Int)->UInt32 {
        var value:UInt32=0
        for (bit,code) in [(1,optionKey),(2,controlKey),(4,shiftKey),(8,cmdKey)] where mask & bit != 0 {value |= UInt32(code)}
        return value
    }
    static func mask(_ carbonValue:UInt32)->Int {modifiers.first{carbon($0)==carbonValue} ?? 3}
    static func layoutData(_ values:[MacShortcut])->[[String:Any]] {
        values.compactMap { b in
            guard let name=layout.first(where:{$0.value==b.action})?.key,let code=keys.first(where:{$0.value==b.key})?.key else{return nil}
            return ["action":name,"key":code,"modifiers":mask(b.modifiers)]
        }
    }
}

private final class DragArea:NSView {
    override func mouseDown(with event:NSEvent) {
        if event.clickCount==2 {window?.zoom(nil)} else {window?.performDrag(with:event)}
    }
}

@MainActor final class WebConsole: NSViewController, WKScriptMessageHandler, WKNavigationDelegate {
    let store:MonitorStore
    let integration:MacIntegration
    var prefs:MacPreferences {store.preferences}
    var defaults:UserDefaults {prefs.defaults}
    var openProfiles:(()->Void)?
    private var subs=Set<AnyCancellable>()
    private var queued=false
    private var initialPage:String?
    private var lastError:String?
    private var messages=[String:String]()
    private var draft:[MacShortcut]
    private var fields=[String:Any]()
    private var choose=[String:String]()
    private var live=false
    private var content=NSVisualEffectView()
    private var folder:URL {Bundle.main.resourceURL!.appendingPathComponent("web")}
    private(set) var browser:WKWebView!
    private(set) var ready=false
    private var timer:Timer?
    private var catalog=[String:String]()
    private var licenses=""
    private var options=[String:[String]]()
    private var english:Bool { defaults.string(forKey:"language")=="EN" }
    init(store:MonitorStore,integration:MacIntegration) {
        self.store=store;self.integration=integration;draft=store.preferences.shortcuts
        super.init(nibName:nil,bundle:nil)
    }
    required init?(coder:NSCoder){fatalError()}
    override func loadView() {
        let config=WKWebViewConfiguration()
        config.websiteDataStore = .nonPersistent()
        config.userContentController.add(self,name:"monitor")
        browser=WKWebView(frame:.zero,configuration:config)
        browser.navigationDelegate=self
        browser.setValue(false,forKey:"drawsBackground")
        browser.allowsBackForwardNavigationGestures=false
        content.blendingMode = .behindWindow
        content.material = .underWindowBackground
        content.state = .active
        content.frame=NSRect(x:0,y:0,width:1050,height:815)
        view=content
        browser.frame=content.bounds;browser.autoresizingMask=[.width,.height]
        content.addSubview(browser)
        let drag=DragArea(frame:NSRect(x:0,y:content.bounds.height-40,width:content.bounds.width-139,height:40))
        drag.autoresizingMask=[.width,.minYMargin]
        content.addSubview(drag)
        if let data=try? Data(contentsOf:folder.appendingPathComponent("en.json")) {catalog=(try? JSONDecoder().decode([String:String].self,from:data)) ?? [:]}
        for f in ["Pretendard-LICENSE.txt","Manrope-OFL.txt","../ThirdPartyLicenses.txt"] {
            licenses += (try? String(contentsOf:folder.appendingPathComponent(f),encoding:.utf8)) ?? ""
        }
        store.objectWillChange.sink{ [weak self] _ in self?.refresh() }.store(in:&subs)
        prefs.objectWillChange.sink{ [weak self] _ in self?.refresh() }.store(in:&subs)
        timer=Timer.scheduledTimer(withTimeInterval:30,repeats:true){[weak self] _ in
            MainActor.assumeIsolated {self?.refresh()}
        }
        load()
    }
    private func load(){
        ready=false;live=false
        browser.loadFileURL(folder.appendingPathComponent("index.html"),allowingReadAccessTo:folder)
    }
    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {load()}
    func webView(_ webView:WKWebView,decidePolicyFor action:WKNavigationAction,decisionHandler:@escaping (WKNavigationActionPolicy)->Void) {
        decisionHandler(action.request.url?.standardizedFileURL == folder.appendingPathComponent("index.html").standardizedFileURL ? .allow:.cancel)
    }
    func navigate(_ page:String) {
        guard ready else {initialPage=page;return}
        browser.callAsyncJavaScript("await window.monitorShadeNavigate(page)",arguments:["page":page],in:nil,in:.page,completionHandler:nil)
    }
    func refresh(){
        guard ready,!queued else{return}
        queued=true
        DispatchQueue.main.asyncAfter(deadline:.now()+0.035){[weak self] in
            guard let self else{return}
            queued=false
            sendState()
        }
    }
    func sendState(){
        guard ready else{return}
        let snapshot=state()
        browser.callAsyncJavaScript("window.macUpdate(snapshot)",arguments:["snapshot":snapshot],in:nil,in:.page){[weak self] result in
            guard let self else{return}
            if case .failure(let error)=result {NSLog("MonitorShade settings %@",error.localizedDescription);return}
            live=true
            if let page=initialPage {initialPage=nil;navigate(page)}
        }
    }
    private func combo(_ id:String,_ choices:[String],_ index:Int)->[String:Any]{
        options[id]=choices
        return ["options":choices,"value":fields[id] as? Int ?? index]
    }
    private func enabled(_ action:ShortcutAction)->Bool {draft.first{$0.action==action}?.enabled ?? false}
    private func index(_ action:ShortcutAction)->Int {
        guard let key=draft.first(where:{$0.action==action})?.key else{return 0}
        return ConsoleKeys.functions.firstIndex(of:key) ?? 0
    }
    private func manual(_ action:ShortcutAction,_ fallback:Int)->[String:Any] {
        let monitors=store.externalMonitors
        let labels=monitors.map{ "\($0.label(in:store.monitors)) · \($0.name)" }
        let key=choose[action.rawValue] ?? defaults.string(forKey:action.rawValue)
        let idx=monitors.firstIndex{$0.stableKey==key} ?? (key==nil && monitors.indices.contains(fallback) ? fallback : -1)
        return combo(action == .shadeFirst ? "ManualFirst":"ManualSecond",labels,idx)
    }
    private func number(_ m:Monitor)->Int {
        m.isMain ? 1 : 2+(store.monitors.filter{!$0.isMain}.firstIndex{$0.uuid==m.uuid} ?? 0)
    }
    // Portable Macs have an internal power source. Do not collect model or battery identifiers.
    private static let portable:Bool = {
        let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("AppleSmartBattery"))
        guard service != 0 else {return false}
        IOObjectRelease(service)
        return true
    }()
    private func monitorRow(_ m:Monitor)->[String:Any] {
        let b=store.brightness[m.uuid] ?? BrightnessState()
        let unit=m.builtIn ? "macOS" : "DDC/CI"
        let capability=b.supported ? "\(unit) · \(m.resolution) · \(m.hz) · \(m.rotation)°\n\(m.builtIn ? "Brightness" : "VCP 0x10") 0–\(b.maximum)" : b.message
        var row:[String:Any]=["id":m.uuid,"name":m.name,"width":m.width,"height":m.height,"primary":m.isMain,
            "device":"#\(number(m))","builtin":m.builtIn,"laptop":m.builtIn && (store.previewMode || Self.portable),
            "supported":b.supported,"selected":store.levels.selected(m),
            "percent":store.levels.level(m),"status":b.supported ? "" : b.message,"capabilities":capability]
        if let info=capabilities[m.uuid]{row.merge(info){_,new in new}}
        return row
    }
    private var capabilities:[String:[String:Any]]=[:]
    private func state()->[String:Any] {
        let st=store.screenProtectionSettings,minute=defaults.bool(forKey:"minutes") && st.seconds%60==0
        let mode=["auto","morning","day","evening","night"].firstIndex(of:prefs.appearance) ?? 0
        let today=Date(), parts=Calendar.current.dateComponents([.hour,.minute],from:today)
        let actual=Double(parts.hour ?? 0)+Double(parts.minute ?? 0)/60
        let h=[actual,9.0,14.0,20.0,0.0][mode]
        let functions=(1...12).map{"F\($0)"}
        let mod=ConsoleKeys.mask(draft.first{$0.action == .dim}?.modifiers ?? UInt32(optionKey))
        var values:[String:Any]=[
            "M4Compatibility":store.compatibilityEnabled,"StartHidden":prefs.startHidden,"BrightnessSync":store.linkedBrightness,
            "WatchEnabled":st.enabled,"IgnoreWallpaper":st.ignoreWallpaper,"IdleDimEnabled":st.idleEnabled,
            "IdleDimPercent":st.idlePercent,"IdleDimSeconds":st.idleSeconds,"Amount":minute ? st.seconds/60 : st.seconds,
            "Seconds":!minute,"Minutes":minute,"ManualEnabled":enabled(.shadeFirst) || enabled(.shadeSecond),
            "CenterPercent":prefs.centerPercent,"LayoutEnabled":draft.contains{$0.action.isWindowAction && $0.enabled},
            "WindowsBrightnessEnabled":defaults.bool(forKey:"mediaBrightness"),"BrightnessHotkeys":enabled(.dim) || enabled(.brighten),
            "BrightnessStep":prefs.brightnessStep,"AutoStart":store.loginEnabled,"UseBackdrop":prefs.blur]
        values["Language"]=combo("Language",["KO","EN"],english ? 1:0)
        values["AppearanceMode"]=combo("AppearanceMode",["자동","아침","낮","저녁","밤"],mode)
        values["KoreanFont"]=combo("KoreanFont",["Pretendard","Apple SD Gothic Neo"],defaults.bool(forKey:"systemFont") ? 1:0)
        values["Detection"]=combo("Detection",["화면 내용 변화","마우스·키보드 입력"],st.mode=="content" ? 0:1)
        values["ManualFirst"]=manual(.shadeFirst,0);values["ManualSecond"]=manual(.shadeSecond,1)
        values["BrightnessModifier"]=combo("BrightnessModifier",ConsoleKeys.modifierNames,ConsoleKeys.modifiers.firstIndex(of:mod) ?? 0)
        values["BrightnessDown"]=combo("BrightnessDown",functions,index(.dim));values["BrightnessUp"]=combo("BrightnessUp",functions,index(.brighten))
        values["BrightnessTarget"]=combo("BrightnessTarget",["선택한 모니터 함께","마우스가 있는 모니터"],defaults.bool(forKey:"pointerBrightness") ? 1:0)
        for (k,v) in fields where options[k]==nil {values[k]=v}
        let displays:[[String:Any]]=store.externalMonitors.map{m in
            ["id":m.uuid,"number":number(m),"x":m.x,"y":m.y,"width":m.width,"height":m.height,"primary":m.isMain,
             "selected":st.selectedUUIDs?.contains(m.uuid) ?? true]
        }
        let blur=prefs.blur && !NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency
        content.state=blur ? .active:.inactive
        messages["AppearanceStatus"]=store.loginMessage
        messages["Status"]=st.enabled ? (displays.isEmpty ? "모니터 연결 대기 중" : st.selectedUUIDs?.isEmpty==true ? "모니터를 선택하세요." : st.mode == "content" && !store.oled.captureMessage.isEmpty ? "화면 기록 권한을 확인하세요." : "자동 감시 중"):"자동 감시 꺼짐"
        messages["CaptureStatus"]=store.previewMode ? "" : CGPreflightScreenCaptureAccess() ? "화면 기록이 허용되어 있습니다." : "화면 기록 권한이 필요합니다."
        let selected=store.brightnessTargets
        let percent=selected.isEmpty ? 0 : Int((selected.map{Double(store.levels.level($0))}.reduce(0,+)/Double(selected.count)).rounded())
        var snapshot:[String:Any]=["version":Bundle.main.object(forInfoDictionaryKey:"CFBundleShortVersionString") as? String ?? "","language":english ? "EN":"KO","fields":values,"messages":messages,
            "time":String(format:"%02d:%02d",parts.hour ?? 0,parts.minute ?? 0),"hour":h,"masterWarmth":ConsoleTheme.warmth(at:h),
            "glass":blur,"preview":store.previewMode,"maximized":view.window?.isZoomed ?? false,
            "highContrast":NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast,
            "font":defaults.bool(forKey:"systemFont") ? "MalgunGothic":"Pretendard",
            "appliedCenterPercent":prefs.centerPercent,"layoutShortcuts":ConsoleKeys.layoutData(draft),
            "appliedShortcuts":ConsoleKeys.layoutData(prefs.shortcuts),"displays":displays,"monitors":store.monitors.map(monitorRow),
            "master":["percent":percent,"enabled":!selected.isEmpty],"enabled":["MasterPlus":!selected.isEmpty,"MasterMinus":!selected.isEmpty,
                "ApplyManual":!displays.isEmpty || !enabled(.shadeFirst),"Refresh":!store.busy,"RefreshBrightness":!store.busy]]
        if !live {snapshot["translations"]=catalog}
        if !live {snapshot["licenses"]=licenses}
        if let error=store.errorMessage,error != lastError {snapshot["error"]=error}
        lastError=store.errorMessage
        return snapshot
    }
    func userContentController(_ userContentController: WKUserContentController, didReceive message:WKScriptMessage) {
        guard message.frameInfo.isMainFrame, message.webView===browser,
              message.frameInfo.request.url?.standardizedFileURL==folder.appendingPathComponent("index.html").standardizedFileURL,
              let m=message.body as? [String:Any],let action=m["action"] as? String else{return}
        defer{refresh()}
        let name=m["name"] as? String ?? "",id=m["id"] as? String ?? ""
        let value=m["value"],n=value as? Int ?? -1
        switch action {
        case "ready": ready=true
        case "page": if value as? String=="Brightness" && !store.brightnessReading {store.reload()}
        case "caption":
            switch value as? String {
            case "minimize":view.window?.miniaturize(nil)
            case "maximize":view.window?.zoom(nil)
            case "close":view.window?.close()
            default:break
            }
        case "button":button(name)
        case "field":if let value {field(name,value)}
        case "brightness","step":
            if (-100...100).contains(n) && (action=="step" || n>=0) {store.levels.adjust(id:id,value:n,relative:action=="step")}
        case "linked":
            if let m=store.monitors.first(where:{$0.uuid==id}),let flag=value as? Bool {store.levels.select(m,flag)}
        case "display":
            guard store.externalMonitors.contains(where:{$0.uuid==id}),let on=value as? Bool else{return}
            var st=store.screenProtectionSettings
            var selected=Set(st.selectedUUIDs ?? store.externalMonitors.map(\.uuid))
            if on {selected.insert(id)}else{selected.remove(id)}
            st.selectedUUIDs=selected.sorted();store.setScreenProtection(st)
        case "layoutShortcut":
            guard let a=ConsoleKeys.layout[name],let i=draft.firstIndex(where:{$0.action==a}),
                  let mask=m["modifiers"] as? Int,ConsoleKeys.modifiers.contains(mask),
                  let k=m["key"] as? Int,let key=ConsoleKeys.keys[k] else{return}
            draft[i].key=key;draft[i].modifiers=ConsoleKeys.carbon(mask)
            messages["LayoutStatus"]="저장을 누르면 단축키를 저장합니다."
        case "resetLayoutShortcuts":
            for i in draft.indices where draft[i].action.isWindowAction {
                if let b=MacShortcut.defaults.first(where:{$0.action==draft[i].action}) {draft[i].key=b.key;draft[i].modifiers=b.modifiers}
            }
            messages["LayoutStatus"]="저장을 누르면 단축키를 저장합니다."
        default:break
        }
    }
    private func field(_ name:String,_ value:Any) {
        let n=Int(String(describing:value)) ?? -1
        let on=value as? Bool ?? false
        if let choices=options[name], !choices.indices.contains(n) {return}
        var st=store.screenProtectionSettings
        switch name {
        case "M4Compatibility":store.setCompatibility(on)
        case "StartHidden":prefs.startHidden=on
        case "AutoStart":store.setLogin(on)
        case "UseBackdrop":prefs.blur=on
        case "AppearanceMode":prefs.appearance=["auto","morning","day","evening","night"][n]
        case "KoreanFont":defaults.set(n==1,forKey:"systemFont")
        case "Language":defaults.set(n==1 ? "EN":"KO",forKey:"language")
        case "WatchEnabled":st.enabled=on
        case "Detection":st.mode=n==0 ? "content":"input"
        case "IgnoreWallpaper":st.ignoreWallpaper=on
        case "IdleDimEnabled":st.idleEnabled=on
        case "IdleDimSeconds","IdleDimPercent":
            let valid=name=="IdleDimSeconds" ? (1...86400).contains(n):(0...100).contains(n)
            messages["IdleDimStatus"]=valid ? "" : (name=="IdleDimSeconds" ? "대기 시간은 1~86400초로 입력하세요.":"밝기는 0~100 사이의 정수로 입력하세요.")
            guard valid else{return}
            if name=="IdleDimSeconds" {st.idleSeconds=n}else{st.idlePercent=n}
        case "Seconds","Minutes","Amount":
            let old=defaults.bool(forKey:"minutes") && st.seconds%60==0
            let minutes=name=="Amount" ? old : name=="Minutes"
            let amount=name=="Amount" ? n : st.seconds/(old ? 60:1)
            guard (1...(minutes ? 1440:86400)).contains(amount) else {messages["Validation"]=minutes ? "1–1440 min":"1–86400 s";return}
            defaults.set(minutes,forKey:"minutes");st.seconds=amount*(minutes ? 60:1);messages["Validation"]=""
        case "BrightnessSync":
            store.linkedBrightness=on
            if on {store.levels.align()}
        case "ManualFirst","ManualSecond":
            guard store.externalMonitors.indices.contains(n) else{return}
            choose[name=="ManualFirst" ? "shadeFirst":"shadeSecond"]=store.externalMonitors[n].stableKey
        case "BrightnessDown","BrightnessUp","BrightnessModifier":
            for i in draft.indices where [.dim,.brighten].contains(draft[i].action) {
                if name=="BrightnessModifier" {draft[i].modifiers=ConsoleKeys.carbon(ConsoleKeys.modifiers[n])}
                else if (name=="BrightnessDown") == (draft[i].action == .dim) {draft[i].key=ConsoleKeys.functions[n]}
            }
        case "ManualEnabled","LayoutEnabled","BrightnessHotkeys":
            for i in draft.indices {
                let a=draft[i].action
                if (name=="ManualEnabled" && [.shadeFirst,.shadeSecond].contains(a)) ||
                    (name=="LayoutEnabled" && a.isWindowAction) ||
                    (name=="BrightnessHotkeys" && [.dim,.brighten].contains(a)) {draft[i].enabled=on}
            }
        case "WindowsBrightnessEnabled":fields[name]=on
        case "BrightnessTarget","BrightnessStep","CenterPercent":fields[name]=n
        default:break
        }
        if st != store.screenProtectionSettings {store.setScreenProtection(st)}
    }
    private func button(_ name:String) {
        switch name {
        case "Refresh","RefreshBrightness":store.reload()
        case "MasterMinus","MasterPlus":store.levels.adjust(id:"master",value:(name=="MasterPlus" ? 1:-1)*prefs.brightnessStep,relative:true)
        case "ApplyCenter":
            let width=fields["CenterPercent"] as? Int ?? prefs.centerPercent
            guard (10...100).contains(width) else {messages["CenterValidation"]="중앙 창 너비는 10~100%입니다.";return}
            prefs.centerPercent=width;fields["CenterPercent"]=nil
            messages["CenterValidation"]="";messages["CenterStatus"]="저장했습니다."
        case "ApplyLayout","ApplyManual","ApplyBrightness":
            let status=name=="ApplyLayout" ? "LayoutStatus" : name=="ApplyBrightness" ? "ShortcutsStatus":"ManualStatus"
            let step=fields["BrightnessStep"] as? Int ?? prefs.brightnessStep
            if name=="ApplyBrightness" && !(1...20).contains(step) {messages[status]="1–20%";return}
            let next=prefs.shortcuts.map{saved -> MacShortcut in
                let use:Bool
                switch name {
                case "ApplyLayout":use=saved.action.isWindowAction
                case "ApplyBrightness":use=[.dim,.brighten].contains(saved.action)
                default:use=[.shadeFirst,.shadeSecond].contains(saved.action)
                }
                return use ? draft.first{$0.action==saved.action} ?? saved : saved
            }
            integration.save(next)
            if !prefs.shortcutError.isEmpty {messages[status]=prefs.shortcutError;return}
            if name=="ApplyBrightness" {
                prefs.brightnessStep=step
                if let m=fields["WindowsBrightnessEnabled"] as? Bool {defaults.set(m,forKey:"mediaBrightness")}
                if let t=fields["BrightnessTarget"] as? Int {defaults.set(t==1,forKey:"pointerBrightness")}
                for key in ["WindowsBrightnessEnabled","BrightnessTarget","BrightnessStep"] {fields[key]=nil}
            } else if name=="ApplyManual" {
                for (i,action) in [ShortcutAction.shadeFirst,.shadeSecond].enumerated(){
                    let k=action.rawValue
                    if let chosen=choose[k] {defaults.set(chosen,forKey:k)}
                    else if defaults.string(forKey:k)==nil && store.externalMonitors.indices.contains(i) {defaults.set(store.externalMonitors[i].stableKey,forKey:k)}
                }
            }
            messages[status]="저장했습니다."
        case "Profiles":openProfiles?()
        case "Accessibility":if !store.previewMode {integration.requestAccessibility()}
        case "Capture":
            if !store.previewMode {
                if !CGPreflightScreenCaptureAccess() {
                    _=CGRequestScreenCaptureAccess()
                    NSWorkspace.shared.open(URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!)
                }
                store.oled.retryCapture()
            }
        case "Diagnose":
            store.writeDiagnostics()
            let s=store.oled
            messages["HelpStatus"]="\(s.protectedDisplayIDs.count) / \(store.externalMonitors.count) · \(s.settings.mode) · \(s.seconds)s · \(s.captureMessage.isEmpty ? "OK" : s.captureMessage)"
        case "TestLayout":
            let ok=AXIsProcessTrusted() && (try? MacShortcut.validate(prefs.shortcuts)) != nil
            messages["HelpStatus"]=ok ? "Accessibility · OK" : (english ? "Check Accessibility permission and shortcuts.":"손쉬운 사용 권한과 단축키 설정을 확인하세요.")
        case "BrightnessCapabilities":
            guard !store.previewMode else{messages["DdcStatus"]="DDC/CI · VCP 0x10";return}
            messages["DdcStatus"]="DDC/CI…"
            Task {
                for m in store.externalMonitors {
                    let info = await store.capabilityInfo(m.displayID)
                    capabilities[m.uuid]=info
                }
                messages["DdcStatus"]="DDC/CI · \(store.monitors.filter{store.brightness[$0.uuid]?.supported==true}.count)/\(store.monitors.count)"
                refresh()
            }
        case "Exit":if !store.previewMode {NSApp.terminate(nil)}
        default:break
        }
    }
}
