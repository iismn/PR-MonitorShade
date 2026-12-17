import Foundation
import AppKit

/// User-specific login agent. It outlives the menu app so closing the
/// brightness controls never disables display recovery.
enum CompatibilityAgent {
    static let label = "haus.grey.MonitorShade.compatibility"
    static let domain = "gui/\(getuid())"
    static let path = FileManager.default.homeDirectoryForCurrentUser
        .appendingPathComponent("Library/LaunchAgents/\(label).plist")
    static var executable: URL { Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/MonitorCompatibility") }
    static var enabled: Bool { FileManager.default.fileExists(atPath:path.path) }
    @discardableResult static func launch(_ args:[String]) throws -> Bool {
        let command = Process()
        command.executableURL = URL(fileURLWithPath:"/bin/launchctl")
        command.arguments = args
        command.standardOutput = FileHandle.nullDevice
        command.standardError = FileHandle.nullDevice
        try command.run()
        command.waitUntilExit()
        return command.terminationStatus == 0
    }
    static func set(_ on:Bool) throws {
        let fm = FileManager.default
        let service = domain + "/" + label
        let existing = try? Data(contentsOf:path)
        let loaded = try launch(["print",service])
        if !on {
            if loaded, try !launch(["bootout",service]) {
                throw DisplayError.message("자동 복구를 중지할 수 없습니다.")
            }
            if existing != nil { try fm.removeItem(at:path) }
            return
        }
        guard fm.isExecutableFile(atPath:executable.path) else { throw DisplayError.message("호환성 도구를 찾을 수 없습니다.") }
        let agent:[String:Any] = [
            "Label":label,"ProgramArguments":[executable.path],"RunAtLoad":true,
            "ProcessType":"Background","KeepAlive":["SuccessfulExit":false],"ThrottleInterval":30,
            "LimitLoadToSessionType":"Aqua","AssociatedBundleIdentifiers":["haus.grey.DockMonitor"]
        ]
        let data = try PropertyListSerialization.data(fromPropertyList:agent,format:.xml,options:0)
        try fm.createDirectory(at:path.deletingLastPathComponent(),withIntermediateDirectories:true)
        if existing != data || !loaded {
            if loaded, try !launch(["bootout",service]) { throw DisplayError.message("기존 호환성 도구를 중지할 수 없습니다.") }
            do {
                try data.write(to:path,options:.atomic)
                guard try launch(["bootstrap",domain,path.path]) else {
                    throw DisplayError.message("자동 복구를 등록하지 못했습니다. 시스템 설정에서 로그인 항목을 확인하세요.")
                }
            } catch {
                if let existing {
                    try? existing.write(to:path,options:.atomic)
                    if loaded { _ = try? launch(["bootstrap",domain,path.path]) }
                } else { try? fm.removeItem(at:path) }
                throw error
            }
        }
    }
}

extension MonitorStore {
    func setCompatibility(_ on:Bool) {
        if previewMode { compatibilityEnabled = on; return }
        do {
            try CompatibilityAgent.set(on)
            compatibilityEnabled = CompatibilityAgent.enabled
        } catch {
            compatibilityEnabled = CompatibilityAgent.enabled
            reportError(error.localizedDescription)
        }
    }
}
