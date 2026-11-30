// Builds assets/hero.png: swift assets/make_hero.swift <repo folder>
import AppKit
let dir = CommandLine.arguments[1]
let cfg = NSDictionary(contentsOfFile: "\(dir)/assets/hero.plist") as! [String: Any]
let W = 2560.0, H = 1280.0
let img = NSImage(size: NSSize(width: W, height: H))
img.lockFocus()
NSGradient(starting: NSColor(calibratedRed: 0.10, green: 0.12, blue: 0.18, alpha: 1),
           ending: NSColor(calibratedRed: 0.16, green: 0.25, blue: 0.40, alpha: 1))!.draw(in: NSRect(x: 0, y: 0, width: W, height: H), angle: 35)
let shot = NSImage(contentsOfFile: "\(dir)/assets/main-window.png")!
let maxW = 1000.0, maxH = 860.0
let k = min(maxW / shot.size.width, maxH / shot.size.height)
let r = NSRect(x: 2260 - shot.size.width * k, y: (H - shot.size.height * k) / 2, width: shot.size.width * k, height: shot.size.height * k)
NSGraphicsContext.saveGraphicsState()
let s = NSShadow(); s.shadowBlurRadius = 60; s.shadowOffset = NSSize(width: 0, height: -20)
s.shadowColor = NSColor.black.withAlphaComponent(0.55); s.set()
let p = NSBezierPath(roundedRect: r, xRadius: 22, yRadius: 22)
NSColor.black.setFill(); p.fill()
NSGraphicsContext.restoreGraphicsState()
NSGraphicsContext.saveGraphicsState()
p.addClip(); shot.draw(in: r, from: .zero, operation: .sourceOver, fraction: 1)
NSGraphicsContext.restoreGraphicsState()
let icon = NSImage(contentsOfFile: "\(dir)/\(cfg["icon"] as! String)")!
icon.draw(in: NSRect(x: 150, y: 760, width: 300, height: 300))
let t: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 110, weight: .bold), .foregroundColor: NSColor.white]
(cfg["title"] as! String).draw(at: NSPoint(x: 150, y: 560), withAttributes: t)
let st: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 52, weight: .medium), .foregroundColor: NSColor(white: 0.85, alpha: 1)]
for (i, line) in (cfg["subtitle"] as! [String]).enumerated() {
    line.draw(at: NSPoint(x: 150, y: 470 - Double(i) * 70), withAttributes: st)
}
img.unlockFocus()
let rep = NSBitmapImageRep(data: img.tiffRepresentation!)!
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: "\(dir)/assets/hero.png"))
