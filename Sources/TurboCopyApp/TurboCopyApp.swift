import SwiftUI
import AppKit

final class AppDelegate: NSObject, NSApplicationDelegate {
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        Task { @MainActor in
            if let miniaturized = sender.windows.first(where: { $0.isMiniaturized }) {
                miniaturized.deminiaturize(nil)
            } else if !flag, let mainWindow = sender.windows.first(where: { $0.canBecomeMain }) {
                mainWindow.makeKeyAndOrderFront(nil)
            }
            sender.activate(ignoringOtherApps: true)
        }
        return true
    }
}

@main
struct TurboCopyApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var appDelegate

    init() {
        NSApplication.shared.setActivationPolicy(.regular)
        DispatchQueue.main.async {
            NSApplication.shared.activate(ignoringOtherApps: true)
        }
    }

    var body: some Scene {
        WindowGroup("TurboCopy") {
            ContentView()
                .frame(minWidth: 840, minHeight: 620)
        }
        .windowResizability(.contentMinSize)
    }
}
