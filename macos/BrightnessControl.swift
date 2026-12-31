import AppKit
import CoreGraphics

extension Monitor {
    var stableKey: String {
        let identity = alphaSerial.isEmpty ? uuid : alphaSerial
        return "\(vendor)-\(model)-\(identity)"
    }
}

enum BrightnessRules {
    static func clamped(_ n:Int) -> Int { min(100,max(0,n)) }
    static func step(_ levels:[Int],by delta:Int,linked:Bool) -> [Int] {
        guard let base = delta >= 0 ? levels.max() : levels.min() else { return [] }
        return levels.map { clamped((linked ? base : $0) + delta) }
    }
}

/// A single queue owns manual targets, startup writes and temporary dimming.
/// Never learn a new normal level from an idle dim or a transient DDC read.
@MainActor final class BrightnessControl {
    unowned let store: MonitorStore
    let defaults: UserDefaults
    private var normal: [String:Int]
    private var unlinked: Set<String>
    private var recovery: [String:Int] = [:]
    private var dimmed = Set<String>()
    private var handled = Set<String>()
    private var desired = [String:Int]()
    private var pending = [String:Int]()
    private var worker: Task<Void,Never>?
    private var mediaTask: Task<Void,Never>?
    private var mediaObservers = [Any]()
    private var lastSystem: Int?
    private var retryAfter = [String:TimeInterval]()
    private var expired = Set<UInt32>()
    private let hud = BrightnessHUD()
    private var recoveryURL: URL { store.directory.appendingPathComponent("IdleRecovery.json") }
    init(_ store:MonitorStore) {
        self.store=store; defaults=store.preferences.defaults
        normal=defaults.dictionary(forKey:"normalBrightness") as? [String:Int] ?? [:]
        unlinked=Set(defaults.stringArray(forKey:"unlinkedDisplays") ?? [])
        if !store.previewMode, let data=try? Data(contentsOf:recoveryURL),
           let levels=try? JSONDecoder().decode([String:Int].self,from:data) { recovery=levels }
    }
    func selected(_ m:Monitor) -> Bool { !unlinked.contains(m.stableKey) }
    func select(_ m:Monitor, _ on:Bool) {
        if on { unlinked.remove(m.stableKey) } else { unlinked.insert(m.stableKey) }
        defaults.set(Array(unlinked),forKey:"unlinkedDisplays")
        store.updateGroupLevel()
        if on && store.linkedBrightness { align() }
    }
    func align() {
        if let peak=store.brightnessTargets.map(level).max() { adjust(id:"master",value:peak) }
    }
    func level(_ m:Monitor) -> Int {
        desired[m.stableKey] ?? recovery[m.stableKey] ?? Int((store.brightness[m.uuid]?.percent ?? 0).rounded())
    }
    private func persistRecovery() -> Bool {
        if store.previewMode {return true}
        do {
            let data=try JSONEncoder().encode(recovery)
            try data.write(to:recoveryURL,options:.atomic)
            return true
        } catch {store.reportError("유휴 밝기를 저장하지 못했습니다.");return false}
    }
    func adjust(id:String,value:Int,relative:Bool=false,hotkey:Bool=false,skipBuiltIn:Bool=false) {
        var targets=store.brightnessTargets
        if id != "master" {
            guard let m=store.monitors.first(where:{$0.uuid==id}), store.brightness[id]?.supported==true else {return}
            if !store.linkedBrightness || !selected(m) { targets=[m] }
        }
        if skipBuiltIn { targets.removeAll(where:{$0.builtIn}) }
        let linked=id=="master" && !hotkey || store.linkedBrightness
        let next=relative ? BrightnessRules.step(targets.map(level),by:value,linked:linked) : targets.map{_ in BrightnessRules.clamped(value)}
        for (m,n) in zip(targets,next) {
            pending[m.stableKey]=n;desired[m.stableKey]=n
            store.oled.userAdjusted(m.displayID)
            expired.remove(m.displayID)
        }
        if hotkey, let n=next.first, !store.previewMode {hud.show(n)}
        if !next.isEmpty {
            store.objectWillChange.send()
            schedule()
        }
    }
    func key(_ direction:Int) {
        let target = defaults.bool(forKey:"pointerBrightness") ? store.monitors.first(where:{$0.displayID==pointerDisplayID()})?.uuid : "master"
        if let target {adjust(id:target,value:direction*store.preferences.brightnessStep,relative:true,hotkey:true)}
    }
    func idle(_ ids:Set<UInt32>) {
        let changed=ids != expired
        expired=ids
        if changed || (!recovery.isEmpty && !retryAfter.isEmpty) {schedule()}
    }
    func connected() {
        let keys=Set(store.monitors.map(\.stableKey))
        handled.formIntersection(keys);dimmed.formIntersection(keys)
        desired=desired.filter{keys.contains($0.key)}
        pending=pending.filter{keys.contains($0.key)}
        if !store.previewMode { schedule() }
    }
    func normalLevel(_ m:Monitor) -> Int? {recovery[m.stableKey]}
    private func schedule() {
        guard worker==nil else {return}
        worker=Task { [weak self] in
            try? await Task.sleep(for:.milliseconds(75))
            guard let self else {return}
            defer {worker=nil}
            while !Task.isCancelled {
                if store.busy || store.brightnessBusy || store.brightnessReading {
                    try? await Task.sleep(for:.milliseconds(150));continue
                }
                guard await processOne() else {break}
            }
            store.updateGroupLevel()
        }
    }
    private func processOne() async -> Bool {
        let now=ProcessInfo.processInfo.systemUptime
        let available=store.monitors.filter { store.brightness[$0.uuid]?.supported==true }
        for m in available.sorted(by:{pending[$0.stableKey] != nil && pending[$1.stableKey]==nil}) {
            let k=m.stableKey
            let manual=pending.removeValue(forKey:k)
            if manual==nil && now < (retryAfter[k] ?? 0) {continue}
            let actual=Int((store.brightness[m.uuid]?.percent ?? 0).rounded())
            let idleNow=expired.contains(m.displayID) && store.screenProtectionSettings.idlePercent>0
            let target:Int
            var temporary=false
            if let manual { target=manual }
            else if let prior=recovery[k], !idleNow || !dimmed.contains(k) {target=prior}
            else if !handled.contains(k) {
                handled.insert(k)
                guard let saved=normal[k] else {continue}
                target=saved
            } else if idleNow && !dimmed.contains(k) && actual>store.screenProtectionSettings.idlePercent {
                let reading=await store.readHardwareBrightness(m.displayID)
                guard let raw=reading["current"] as? Int,let maximum=reading["maximum"] as? Int,maximum>0,
                      expired.contains(m.displayID),pending[k]==nil else {continue}
                let measured=Int((Double(raw)*100/Double(maximum)).rounded())
                guard measured>store.screenProtectionSettings.idlePercent else {continue}
                recovery[k]=measured
                guard persistRecovery() else { recovery.removeValue(forKey:k);retryAfter[k]=now+30;continue }
                temporary=true;target=store.screenProtectionSettings.idlePercent
            } else {continue}
            let profileID=manual==nil ? nil : store.screenProtectionProfile?.id
            let ok:Bool
            if actual==target && recovery[k]==nil && manual==nil {ok=true}
            else {
                store.brightnessBusy=true
                ok=await store.sendBrightness(m,percent:target,saveTo:profileID)
                store.brightnessBusy=false
            }
            if ok {
                retryAfter.removeValue(forKey:k)
                if temporary {dimmed.insert(k)}
                else {
                    if recovery.removeValue(forKey:k) != nil {_=persistRecovery()}
                    dimmed.remove(k);handled.insert(k)
                    if manual != nil {
                        normal[k]=target
                        defaults.set(normal,forKey:"normalBrightness")
                    }
                }
                if m.builtIn {lastSystem=target}
            } else {retryAfter[k]=now+10}
            if pending[k]==nil {desired.removeValue(forKey:k)}
            store.writeDiagnostics()
            return true
        }
        return false
    }
    func startMedia() {
        guard !store.previewMode else {return}
        let process: (NSEvent)->Void = { [weak self] event in
            guard let self, self.defaults.bool(forKey:"mediaBrightness"), event.subtype.rawValue==8,
                  (event.data1 >> 8) & 0xff == 10, !self.store.monitors.contains(where:{$0.builtIn}) else {return}
            let key=(event.data1 >> 16) & 0xffff
            if key==2 || key==3 {self.key(key==2 ? 1 : -1)}
        }
        if let token=NSEvent.addGlobalMonitorForEvents(matching:.systemDefined,handler:process){mediaObservers.append(token)}
        if let token=NSEvent.addLocalMonitorForEvents(matching:.systemDefined,handler:{process($0);return $0}){mediaObservers.append(token)}
        mediaTask=Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for:.milliseconds(450))
                guard let self else {return}
                guard defaults.bool(forKey:"mediaBrightness"), !store.busy, worker==nil, !store.brightnessReading,
                      let m=store.monitors.first(where:{$0.builtIn}),CGDisplayIsAsleep(m.displayID)==0 else {continue}
                let reading=await store.readHardwareBrightness(m.displayID)
                guard let value=reading["current"] as? Int, worker==nil else {continue}
                let percent=Int((Double(value)/100).rounded())
                defer {lastSystem=percent}
                guard let before=lastSystem, percent != before else {continue}
                store.brightness[m.uuid]?.percent=Double(percent)
                normal[m.stableKey]=percent;defaults.set(normal,forKey:"normalBrightness")
                adjust(id:"master",value:percent,skipBuiltIn:true)
            }
        }
    }
    func stop() {
        mediaObservers.forEach{NSEvent.removeMonitor($0)}
        mediaTask?.cancel();worker?.cancel()
        for m in store.monitors {
            if let prior=recovery[m.stableKey],let max=store.brightness[m.uuid]?.maximum,
               let match=m.matching(connectedMonitors()),match.displayID==m.displayID {
                _=DMWriteBrightness(m.displayID,Int32(brightnessRawValue(percent:prior,maximum:max)))
            }
        }
    }
}

func pointerDisplayID() -> UInt32? {
    NSScreen.screens.first(where:{$0.frame.contains(NSEvent.mouseLocation)})
        .flatMap{($0.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value}
}

@MainActor private final class BrightnessHUD {
    private var panel:NSPanel?
    private var hide:Task<Void,Never>?
    func show(_ percent:Int) {
        guard let screen=NSScreen.screens.first(where:{$0.frame.contains(NSEvent.mouseLocation)}) ?? NSScreen.main else {return}
        let p=panel ?? NSPanel(contentRect:NSRect(x:0,y:0,width:178,height:54),styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        panel=p;p.isReleasedWhenClosed=false;p.ignoresMouseEvents=true;p.backgroundColor = .clear;p.isOpaque=false;p.level = .statusBar
        let bg=NSVisualEffectView(frame:NSRect(x:0,y:0,width:178,height:54))
        bg.material = .hudWindow;bg.state = .active;bg.wantsLayer=true;bg.layer?.cornerRadius=18;bg.layer?.masksToBounds=true
        let label=NSTextField(labelWithString:"☀︎   \(percent)%")
        label.font = .monospacedDigitSystemFont(ofSize:19,weight:.medium);label.sizeToFit()
        label.setFrameOrigin(NSPoint(x:(178-label.frame.width)/2,y:(54-label.frame.height)/2))
        bg.addSubview(label);p.contentView=bg
        p.setFrameOrigin(NSPoint(x:screen.visibleFrame.midX-89,y:screen.visibleFrame.minY+66))
        p.orderFrontRegardless()
        hide?.cancel()
        hide=Task {do {try await Task.sleep(for:.seconds(1));p.orderOut(nil)} catch {}}
    }
}
