import AppKit
import DeclutrCore
import SwiftUI

@main enum Main {
    @MainActor static func main() {
        // A folder can be given on the command line, and another place for the choices, which the tests use.
        Disk.neverDownload(); let a = CommandLine.arguments; if a.count == 3, a[1] == Papers.trying { Papers.tryOne(a[2]) }
        let app = NSApplication.shared, me = Delegate(); app.delegate = me; app.setActivationPolicy(.regular); withExtendedLifetime(me) { app.run() }
    }
}

@MainActor final class Delegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    var model: AppModel!, window: NSWindow!, keys: Any?, mouse: Any?
    func applicationDidFinishLaunching(_ n: Notification) {
        Look.loadLetters(); let args = Array(CommandLine.arguments.dropFirst()).filter { $0.hasPrefix("/") && Disk.isFolder($0) }
        let home = ProcessInfo.processInfo.environment["DECLUTR_DATA"] ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent(About.name).path
        model = AppModel(dir: home, folders: args); model.quit = { NSApp.reply(toApplicationShouldTerminate: true) }
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1180, height: 860), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = About.name + " " + About.version; window.backgroundColor = Look.windowBack; window.titlebarAppearsTransparent = true; window.isReleasedWhenClosed = false; window.contentMinSize = NSSize(width: 900, height: 640); window.delegate = self; window.tabbingMode = .disallowed
        #if TOUR
        let host = Tour.Host(rootView: RootView(app: model))
        #else
        let host = NSHostingView(rootView: RootView(app: model))
        #endif
        host.sizingOptions = []; window.contentView = host
        if let s = window.screen ?? NSScreen.main { let v = s.visibleFrame; window.setContentSize(NSSize(width: min(1180, v.width - 40), height: min(860, v.height - 60))) }
        window.center(); if ProcessInfo.processInfo.environment["DECLUTR_DATA"] == nil { window.setFrameAutosaveName("main") }
        window.makeKeyAndOrderFront(nil); menu()
        keys = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in MainActor.assumeIsolated { self?.key(e) == true } ? nil : e }
        mouse = NSEvent.addLocalMonitorForEvents(matching: .otherMouseUp) { [weak self] e in MainActor.assumeIsolated { if e.buttonNumber == 3, let m = self?.model, m.ask == nil, m.busyText == nil { _ = m.press("Escape", held: false, shift: false, control: false, command: false, option: false) } }; return e }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didMountNotification, object: nil, queue: .main) { [weak self] _ in MainActor.assumeIsolated { self?.model.diskCame() } }
        #if TOUR
        Tour.start(self)
        #else
        NSApp.activate()
        #endif
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ a: NSApplication) -> Bool { true }
    func applicationShouldTerminate(_ a: NSApplication) -> NSApplication.TerminateReply { model.canLeave() ? .terminateNow : .terminateLater }
    func windowShouldClose(_ w: NSWindow) -> Bool { if model.canLeave() { return true }; NSApp.terminate(nil); return false }
    func applicationWillTerminate(_ n: Notification) { model.settings.save(); model.store.close() }

    static let names: [UInt16: String] = [123: "Left", 124: "Right", 125: "Down", 126: "Up", 36: "Return", 76: "Return", 49: "Space", 51: "Delete", 117: "Forward Delete", 53: "Escape", 48: "Tab", 115: "Home", 119: "End", 116: "Page Up", 121: "Page Down", 122: "F1", 120: "F2", 99: "F3", 118: "F4", 96: "F5", 97: "F6", 98: "F7", 100: "F8", 101: "F9", 109: "F10", 103: "F11", 111: "F12"]
    func key(_ e: NSEvent) -> Bool {
        guard e.window === window, window.attachedSheet == nil else { return false }
        let f = e.modifierFlags, k = Self.names[e.keyCode] ?? (e.characters(byApplyingModifiers: []) ?? "").uppercased(); if k.isEmpty { return false }
        return model.press(k, held: e.isARepeat, shift: f.contains(.shift), control: f.contains(.control), command: f.contains(.command), option: f.contains(.option))
    }

    func menu() {
        let bar = NSMenu()
        func add(_ title: String, _ items: [NSMenuItem]) { let m = NSMenu(title: title); items.forEach(m.addItem); let i = NSMenuItem(); i.submenu = m; bar.addItem(i); if title == "Window" { NSApp.windowsMenu = m } }
        func item(_ t: String, _ s: Selector, _ k: String = "", mine: Bool = false) -> NSMenuItem { let i = NSMenuItem(title: t, action: s, keyEquivalent: k); if mine { i.target = self }; return i }
        let others = item("Hide Others", #selector(NSApplication.hideOtherApplications(_:)), "h"); others.keyEquivalentModifierMask = [.command, .option]
        add(About.name, [item("About " + About.name, #selector(NSApplication.orderFrontStandardAboutPanel(_:))), .separator(), item("Settings…", #selector(settings), ",", mine: true), .separator(), item("Hide " + About.name, #selector(NSApplication.hide(_:)), "h"), others, .separator(), item("Quit " + About.name, #selector(NSApplication.terminate(_:)), "q")])
        add("File", [item("Open Folders…", #selector(openFolders), "o", mine: true), item("Add a Folder…", #selector(addFolder), "O", mine: true), .separator(), item("Close", #selector(NSWindow.performClose(_:)), "w")])
        add("Edit", [item("Undo Swipe", #selector(undoSwipe), "z", mine: true)])
        add("Window", [item("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m"), item("Zoom", #selector(NSWindow.performZoom(_:)))])
        NSApp.mainMenu = bar
    }
    var free: Bool { model.large == nil && model.trimming == nil && model.ask == nil && model.busyText == nil }
    @objc func settings() { if free { if case .settings = model.page.what { return }; model.go(.settings) } }
    @objc func openFolders() { if free { model.chooseFolder() } }
    @objc func addFolder() { if free { model.addFolder() } }
    @objc func undoSwipe() { if free { model.deck?.undo() } }
}
