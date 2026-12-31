// 《谜向》第六席 · 真实系统级输入（CGEvent）主线试玩驱动
// 用法：swiftc -O -o /tmp/mixiang-real-input tools/real_input_story.swift -framework AppKit -framework CoreGraphics -framework ApplicationServices
//       /tmp/mixiang-real-input <SixthSeat.app> <probe.json> <screenshots_dir> <evidence.json>
// 说明：通过 -mixiang-state-probe 只读探针读取真实控件逻辑矩形与快照状态，用 CGEvent(.cghidEventTap) 发真实鼠标/键盘事件，
//       不调用 Unity 内部 API；所有判定与状态变化仍由真实引擎发生。窗口必须可前台激活（需要辅助功能/输入监控权限）。

import Foundation
import AppKit
import CoreGraphics
import ApplicationServices

let args = CommandLine.arguments
guard args.count >= 5 else {
    fputs("usage: mixiang-real-input <app> <probe.json> <shots_dir> <evidence.json>\n", stderr)
    exit(2)
}
let appPath = args[1]
let probePath = args[2]
let shotsDir = args[3]
let evidencePath = args[4]
let exePath = appPath + "/Contents/MacOS/Mixiang Sixth Seat"
try? FileManager.default.createDirectory(atPath: shotsDir, withIntermediateDirectories: true)
try? FileManager.default.removeItem(atPath: probePath)
try? FileManager.default.removeItem(atPath: evidencePath)

var steps: [[String: Any]] = []
var failed = 0

func log(_ s: String) {
    print(s)
    fflush(stdout)
}

func record(_ name: String, _ ok: Bool, _ detail: String) {
    steps.append(["name": name, "ok": ok, "detail": detail])
    if !ok { failed += 1 }
    log((ok ? "PASS  " : "FAIL  ") + name + "  [" + detail + "]")
}

func nowString() -> String {
    let f = ISO8601DateFormatter()
    return f.string(from: Date())
}

func readProbe() -> [String: Any]? {
    guard let data = try? Data(contentsOf: URL(fileURLWithPath: probePath)), !data.isEmpty else { return nil }
    var bytes = [UInt8](data)
    if bytes.count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF { bytes.removeFirst(3) }
    guard let obj = try? JSONSerialization.jsonObject(with: Data(bytes)) else { return nil }
    return obj as? [String: Any]
}

@discardableResult
func waitProbe(_ timeout: Double, _ label: String, _ pred: ([String: Any]) -> Bool) -> [String: Any]? {
    let deadline = Date().addingTimeInterval(timeout)
    while Date() < deadline {
        if let p = readProbe(), pred(p) { return p }
        usleep(50_000)
    }
    if let p = readProbe() { log("waitProbe timeout: \(label) last=snap=\(p["snapshotId"] ?? "?") stage=\(p["stageId"] ?? "?") comp=\(p["completion"] ?? "?") lastError=\(p["lastError"] ?? "") lastUi=\(p["lastUiAction"] ?? "")") }
    else { log("waitProbe timeout: \(label) (no probe)") }
    return nil
}

// ---------- launch ----------
let launchArgs = ["-screen-fullscreen", "0", "-screen-width", "1500", "-screen-height", "900", "-mixiang-state-probe", probePath, "-logFile", NSTemporaryDirectory() + "/mixiang-real-input-player.log"]
let proc = Process()
proc.executableURL = URL(fileURLWithPath: exePath)
proc.arguments = launchArgs
proc.currentDirectoryURL = URL(fileURLWithPath: appPath)
do { try proc.run() } catch {
    log("launch failed: \(error)")
    exit(2)
}
let pid = proc.processIdentifier
log("launched pid=\(pid)")

guard let p0 = waitProbe(15.0, "s0 probe", { $0["snapshotId"] as? String == "snap.0000" }) else {
    record("launch-and-s0-probe", false, "no probe")
    exit(1)
}

// ---------- window ----------
struct WinInfo { let id: CGWindowID; let x: Double; let y: Double; let w: Double; let h: Double }

func findWindow() -> WinInfo? {
    let opts: CGWindowListOption = [.optionOnScreenOnly, .excludeDesktopElements]
    guard let list = CGWindowListCopyWindowInfo(opts, kCGNullWindowID) as? [[String: Any]] else { return nil }
    for w in list {
        let owner = w[kCGWindowOwnerName as String] as? String ?? ""
        let layer = w[kCGWindowLayer as String] as? Int ?? -1
        guard owner == "Mixiang Sixth Seat" && layer == 0 else { continue }
        guard let b = w[kCGWindowBounds as String] as? [String: Any],
              let x = b["X"] as? Double, let y = b["Y"] as? Double, let ww = b["Width"] as? Double, let hh = b["Height"] as? Double else { continue }
        let id = w[kCGWindowNumber as String] as? CGWindowID ?? 0
        return WinInfo(id: id, x: x, y: y, w: ww, h: hh)
    }
    return nil
}

func raiseApp() {
    if let app = NSRunningApplication(processIdentifier: pid) {
        app.activate(options: [.activateIgnoringOtherApps])
    }
    let axApp = AXUIElementCreateApplication(pid)
    var value: CFTypeRef?
    let r = AXUIElementCopyAttributeValue(axApp, kAXWindowsAttribute as CFString, &value)
    if r == .success, let windows = value as? [AXUIElement], let first = windows.first {
        AXUIElementPerformAction(first, kAXRaiseAction as CFString)
    }
    usleep(120_000)
}

var win = findWindow()
if win == nil {
    for _ in 0..<40 { usleep(200_000); win = findWindow(); if win != nil { break } }
}
guard let window = win else {
    record("window-found", false, "CGWindowList no Mixiang Sixth Seat window")
    proc.terminate()
    exit(1)
}
raiseApp()
log("window id=\(window.id) bounds=(\(window.x),\(window.y),\(window.w)x\(window.h))")
record("window-found-and-raised", window.w > 200 && window.h > 200, "bounds=(\(window.x),\(window.y),\(window.w)x\(window.h)) id=\(window.id) axTrusted=\(AXIsProcessTrusted())")

func screenPoint(logicalX: Double, logicalY: Double, in p: [String: Any]) -> CGPoint {
    let lw = p["logicalW"] as? Double ?? 1500.0
    let lh = p["logicalH"] as? Double ?? 900.0
    let sw = p["screenW"] as? Double ?? 1500.0
    let sh = p["screenH"] as? Double ?? 900.0
    let contentW = window.w
    let contentH = window.w * sh / sw
    let originX = window.x
    let originY = window.y + (window.h - contentH)
    return CGPoint(x: originX + logicalX / lw * contentW, y: originY + logicalY / lh * contentH)
}

func postMouse(_ type: CGEventType, _ pt: CGPoint) {
    if let e = CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: pt, mouseButton: .left) {
        e.post(tap: .cghidEventTap)
    }
}

func clickPoint(_ pt: CGPoint) {
    postMouse(.mouseMoved, pt)
    usleep(45_000)
    postMouse(.leftMouseDown, pt)
    usleep(45_000)
    postMouse(.leftMouseUp, pt)
    usleep(60_000)
}

func postKey(_ code: CGKeyCode, _ down: Bool) {
    if let e = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down) {
        e.post(tap: .cghidEventTap)
    }
}

func pressKey(_ code: CGKeyCode) {
    postKey(code, true)
    usleep(60_000)
    postKey(code, false)
    usleep(80_000)
}

func controlRect(_ p: [String: Any], _ key: String) -> [Double]? {
    if let c = (p["controls"] as? [String: Any])?[key] as? [Double], c.count == 4 { return c }
    if let c = (p["controls"] as? [String: Any])?[key] as? [NSNumber], c.count == 4 { return c.map { $0.doubleValue } }
    return nil
}

@discardableResult
func clickControl(_ key: String, waitFor: ((_ before: [String: Any], _ after: [String: Any]) -> Bool)? = nil, timeout: Double = 3.0) -> Bool {
    guard let before = waitProbe(1.5, "control \(key) present", { controlRect($0, key) != nil }) else { return false }
    guard let rect = controlRect(before, key) else { return false }
    let pt = screenPoint(logicalX: rect[0] + rect[2] / 2.0, logicalY: rect[1] + rect[3] / 2.0, in: before)
    clickPoint(pt)
    usleep(90_000)
    if let wf = waitFor {
        return waitProbe(timeout, "effect after click \(key)", { wf(before, $0) }) != nil
    }
    return true
}

var lastBellAt = Date.distantPast
func clickBellOnce() -> Bool {
    guard let before = readProbe(), let bell = before["bell"] as? [String: Any],
          let bx = bell["x"] as? Double, let by = bell["y"] as? Double else { return false }
    let pt = screenPoint(logicalX: bx, logicalY: by, in: before)
    clickPoint(pt)
    return true
}

@discardableResult
func clickBell() -> Bool {
    // 真实玻璃钟有 0.45s 双击合并门；真实玩家在两次敲钟之间必然超过这个间隔，自动驱动也等待窗口后再点，
    // 若仍被合并（bellRejected 增加）则等待冷却后重试一次真实点击。
    let since = Date().timeIntervalSince(lastBellAt)
    if since < 0.62 { usleep(UInt32((0.62 - since) * 1_000_000)) }
    let beforeRejected = (readProbe()?["bellRejected"] as? Int) ?? 0
    if !clickBellOnce() { return false }
    usleep(110_000)
    let afterRejected = (readProbe()?["bellRejected"] as? Int) ?? 0
    if afterRejected > beforeRejected {
        usleep(600_000)
        if !clickBellOnce() { return false }
        usleep(110_000)
    }
    lastBellAt = Date()
    return true
}

func shot(_ name: String) {
    let path = shotsDir + "/" + name
    try? FileManager.default.removeItem(atPath: path)
    let cp = Process()
    cp.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
    cp.arguments = ["-x", "-o", "-l", String(window.id), path]
    try? cp.run()
    cp.waitUntilExit()
    usleep(150_000)
    let size = (try? FileManager.default.attributesOfItem(atPath: path)[.size] as? Int) ?? 0
    record("screenshot:" + name, (size ?? 0) > 2000, "\(size ?? 0) bytes")
}

func snapshotIs(_ p: [String: Any], _ snap: String, _ completion: Int? = nil, _ stage: String? = nil) -> Bool {
    if (p["snapshotId"] as? String) != snap { return false }
    if let c = completion, (p["completion"] as? Int) != c { return false }
    if let s = stage, (p["stageId"] as? String) != s { return false }
    return true
}

// ---------- 词条下标（与 RuleCatalog 一致） ----------
let fieldKeys = ["Subject", "Trigger", "Cond1", "Cond2", "Exception", "Action"]
let fieldProbe = ["subject", "trigger", "cond1", "cond2", "exception", "action"]

func setSlotField(_ slot: Int, _ field: String, _ target: Int) -> Bool {
    let probeKey = fieldProbe[fieldKeys.firstIndex(of: field)!]
    let ctrl = "slot\(slot).\(field).right"
    var guardCount = 0
    while guardCount < 40 {
        guard let p = readProbe(), let slots = p["slots"] as? [[String: Any]], slots.count >= slot, let s = slots[slot - 1] as? [String: Any], (s["present"] as? Bool) == true else { return false }
        let cur = s[probeKey] as? Int ?? -1
        if cur == target { return true }
        guard let rect = controlRect(p, ctrl) else { log("missing control \(ctrl)"); return false }
        let pt = screenPoint(logicalX: rect[0] + rect[2] / 2.0, logicalY: rect[1] + rect[3] / 2.0, in: p)
        let beforeAction = p["lastUiAction"] as? String ?? ""
        clickPoint(pt)
        let changed = waitProbe(1.5, "cycle \(ctrl) \(cur)->\(target)", { q in
            guard let qs = q["slots"] as? [[String: Any]], qs.count >= slot, let qslot = qs[slot - 1] as? [String: Any] else { return false }
            return (qslot[probeKey] as? Int ?? -1) != cur || (q["lastUiAction"] as? String ?? "") != beforeAction
        })
        if changed == nil { return false }
        guardCount += 1
    }
    return false
}

func configureSlot(_ slot: Int, subject: Int, trigger: Int, cond1: Int, cond2: Int, exception: Int, action: Int, reset: Bool = true) -> Bool {
    guard let p = readProbe(), let slots = p["slots"] as? [[String: Any]], slots.count >= slot else { return false }
    let present = (slots[slot - 1]["present"] as? Bool) ?? false
    if reset {
        if present {
            if !clickControl("slot\(slot).clear", waitFor: { _, q in
                guard let qs = q["slots"] as? [[String: Any]], qs.count >= slot else { return false }
                return ((qs[slot - 1]["present"] as? Bool) ?? true) == false
            }) { return false }
        }
        if !clickControl("slot\(slot).add", waitFor: { _, q in
            guard let qs = q["slots"] as? [[String: Any]], qs.count >= slot else { return false }
            return ((qs[slot - 1]["present"] as? Bool) ?? false) == true
        }) { return false }
    } else if !present {
        if !clickControl("slot\(slot).add", waitFor: { _, q in
            guard let qs = q["slots"] as? [[String: Any]], qs.count >= slot else { return false }
            return ((qs[slot - 1]["present"] as? Bool) ?? false) == true
        }) { return false }
    }
    let targets = [subject, trigger, cond1, cond2, exception, action]
    for i in 0..<fieldKeys.count {
        if !setSlotField(slot, fieldKeys[i], targets[i]) {
            log("setSlotField failed slot=\(slot) field=\(fieldKeys[i]) target=\(targets[i])")
            return false
        }
    }
    return true
}

func clearSlot(_ slot: Int) -> Bool {
    guard let p = readProbe(), let slots = p["slots"] as? [[String: Any]], slots.count >= slot else { return false }
    if ((slots[slot - 1]["present"] as? Bool) ?? false) == false { return true }
    return clickControl("slot\(slot).clear", waitFor: { _, q in
        guard let qs = q["slots"] as? [[String: Any]], qs.count >= slot else { return false }
        return ((qs[slot - 1]["present"] as? Bool) ?? true) == false
    })
}

func slotLabel(_ slot: Int) -> String {
    guard let p = readProbe(), let slots = p["slots"] as? [[String: Any]], slots.count >= slot, let s = slots[slot - 1] as? [String: Any] else { return "" }
    return s["label"] as? String ?? ""
}

// ---------- 1. S0 ----------
record("real-s0-initial", p0["stageId"] as? String == "prologue" && (p0["completion"] as? Int) == 0 && (p0["discoveredCount"] as? Int) == 0 && (p0["rulesExpanded"] as? Bool) == false && (p0["leftPanelExpanded"] as? Bool) == false,
       "snap=\(p0["snapshotId"] ?? "") stage=\(p0["stageId"] ?? "") comp=\(p0["completion"] ?? "")")
shot("real-story-01-s0.png")

// ---------- 2. 真实点击 3D 玻璃钟 → 5/6 ----------
guard clickBell() else { record("real-click-bell", false, "no bell"); proc.terminate(); exit(1) }
let pAfterBell1 = waitProbe(4.0, "snap.0001", { snapshotIs($0, "snap.0001", 5, "retain") })
record("real-click-3d-bell-first-ring-5of6-retain", pAfterBell1 != nil, "snap=\(pAfterBell1?["snapshotId"] ?? "?") comp=\(pAfterBell1?["completion"] ?? "?") stage=\(pAfterBell1?["stageId"] ?? "?")")
usleep(1_350_000)
shot("real-story-02-retain-5of6.png")

// ---------- 3. 真实点击操作坞 诊断 → 保留异常 ----------
record("real-click-dock-diagnostics", clickControl("toggle.diagnostics", waitFor: { _, q in (q["leftPanelExpanded"] as? Bool) == true && (q["leftTab"] as? String) == "diagnostics" }), "leftTab=\(readProbe()?["leftTab"] ?? "?")")
record("real-click-retain-evidence", clickControl("retain", waitFor: { _, q in (q["evidence"] as? String) == "cup.06" && (q["stageId"] as? String) == "nearest" }), "evidence=\(readProbe()?["evidence"] ?? "?") stage=\(readProbe()?["stageId"] ?? "?")")

// ---------- 4. 真实点击 规则编辑 → 槽 2 最近的宾客 → 预演 ----------
record("real-click-dock-rules-expanded", clickControl("toggle.rules", waitFor: { _, q in (q["rulesExpanded"] as? Bool) == true }), "rulesExpanded=\(readProbe()?["rulesExpanded"] ?? "?")")
let okNearest = configureSlot(2, subject: 3, trigger: 0, cond1: 0, cond2: 0, exception: 0, action: 9)
record("real-clicks-build-nearest-slot2", okNearest, "label=\(slotLabel(2))")
record("real-click-dock-preview", clickControl("toggle.preview", waitFor: { _, q in (q["leftTab"] as? String) == "preview" && (q["leftPanelExpanded"] as? Bool) == true }), "leftTab=\(readProbe()?["leftTab"] ?? "?")")
record("real-click-preview-ring-no-side-effect", clickControl("preview.ring", waitFor: { _, q in
    guard let pv = q["preview"] as? [String: Any] else { return false }
    return (pv["ok"] as? Bool) == true && (pv["baseCompletion"] as? Int) == 5 && (pv["previewCompletion"] as? Int) == 5 && (q["snapshotId"] as? String) == "snap.0001" && (q["stageId"] as? String) == "nearest"
}), "preview=\(readProbe()?["preview"] ?? "nil") snap=\(readProbe()?["snapshotId"] ?? "?")")
usleep(350_000)
shot("real-story-03-preview-nearest.png")

// ---------- 5. 敲钟实验一 → seatMaster；配三槽；核对规则面板四槽布局 ----------
guard clickBell() else { record("real-click-bell-nearest", false, "no bell"); proc.terminate(); exit(1) }
let pNearest = waitProbe(4.0, "snap.0002", { snapshotIs($0, "snap.0002", 5, "seatMaster") })
record("real-click-bell-nearest-5of6-seatMaster", pNearest != nil, "snap=\(pNearest?["snapshotId"] ?? "?") stage=\(pNearest?["stageId"] ?? "?")")
let okSm2 = configureSlot(2, subject: 3, trigger: 0, cond1: 5, cond2: 0, exception: 0, action: 10)
let okSm3 = configureSlot(3, subject: 3, trigger: 0, cond1: 0, cond2: 0, exception: 0, action: 11)
let okSm4 = configureSlot(4, subject: 3, trigger: 0, cond1: 12, cond2: 0, exception: 0, action: 12)
let pRules = waitProbe(2.0, "four rules", { q in (q["slots"] as? [[String: Any]])?.allSatisfy { ($0["present"] as? Bool) == true } ?? false })
record("real-clicks-build-seat-master-three-slots", okSm2 && okSm3 && okSm4 && pRules != nil, "labels=\(slotLabel(2)) | \(slotLabel(3)) | \(slotLabel(4))")
if let pr = pRules {
    let overflow = pr["rightOverflow"] as? Bool ?? true
    let controls = pr["controls"] as? [String: Any] ?? [:]
    let slotKeys = controls.keys.filter { $0.hasPrefix("slot") }
    let panel = controlRect(pr, "slot1.Action.right") != nil && controlRect(pr, "slot4.Action.right") != nil && controlRect(pr, "slot4.Exception.right") != nil
    record("real-input-rules-panel-four-slots-fits", !overflow && slotKeys.count >= 52 && panel, "controls=\(slotKeys.count) overflow=\(overflow)")
}
shot("real-story-04-four-slots-seat-master.png")
guard clickBell() else { proc.terminate(); exit(1) }
let pSm = waitProbe(4.0, "snap.0003", { snapshotIs($0, "snap.0003", 5, "reflection") })
record("real-click-bell-seat-master-5of6-reflection", pSm != nil, "snap=\(pSm?["snapshotId"] ?? "?") stage=\(pSm?["stageId"] ?? "?")")

// ---------- 6. 实验三 倒影 ----------
let okRef = configureSlot(2, subject: 9, trigger: 0, cond1: 14, cond2: 15, exception: 0, action: 14)
let okRefClear = clearSlot(3) && clearSlot(4)
record("real-clicks-build-reflection-slot2", okRef && okRefClear, "label=\(slotLabel(2))")
guard clickBell() else { proc.terminate(); exit(1) }
let pRef = waitProbe(4.0, "snap.0004", { snapshotIs($0, "snap.0004", 5, "proof") })
record("real-click-bell-reflection-5of6-proof-stage", pRef != nil, "snap=\(pRef?["snapshotId"] ?? "?") stage=\(pRef?["stageId"] ?? "?")")

// ---------- 7. 证认 ----------
let okProof = configureSlot(2, subject: 3, trigger: 0, cond1: 9, cond2: 0, exception: 0, action: 13)
record("real-clicks-build-proof-slot2", okProof, "label=\(slotLabel(2))")
guard clickBell() else { proc.terminate(); exit(1) }
let pProof = waitProbe(4.0, "snap.0005", { snapshotIs($0, "snap.0005", 5, "registration") })
record("real-click-bell-proof-5of6-registration-stage", pProof != nil, "snap=\(pProof?["snapshotId"] ?? "?") stage=\(pProof?["stageId"] ?? "?")")

// ---------- 8. 登记（清实验槽，仅留基线） ----------
record("real-click-clear-slot2", clearSlot(2), "cleared=\(readProbe()?["slots"] ?? "")".prefix(60).description)
guard clickBell() else { proc.terminate(); exit(1) }
let pReg = waitProbe(4.0, "snap.0006", { snapshotIs($0, "snap.0006", 5, "danger") })
record("real-click-bell-registration-5of6-danger-stage", pReg != nil, "snap=\(pReg?["snapshotId"] ?? "?") stage=\(pReg?["stageId"] ?? "?")")

// ---------- 9. 危险邀请：操作者入席 → 5/6，再响 → 危险 6/6 ----------
let okDanger = configureSlot(2, subject: 7, trigger: 0, cond1: 6, cond2: 0, exception: 0, action: 20)
record("real-clicks-build-danger-slot2", okDanger, "label=\(slotLabel(2))")
guard clickBell() else { proc.terminate(); exit(1) }
let pDanger5 = waitProbe(4.0, "snap.0007", { snapshotIs($0, "snap.0007", 5, "dangerSeated") })
record("real-click-bell-danger-5of6-seated", pDanger5 != nil, "snap=\(pDanger5?["snapshotId"] ?? "?") stage=\(pDanger5?["stageId"] ?? "?")")
usleep(600_000)
guard clickBell() else { proc.terminate(); exit(1) }
let pDanger6 = waitProbe(4.0, "snap.0008", { snapshotIs($0, "snap.0008", 6, "dangerSeated") })
let dangerFlags = pDanger6.map { ($0["dangerousCompletion"] as? Bool) == true && ($0["storyEnding"] as? Bool) == false && ($0["safeEscapeAchieved"] as? Bool) == false && ($0["discoveredCount"] as? Int) == 0 } ?? false
record("real-click-bell-danger-6of6-distinct-from-safe-ending", pDanger6 != nil && dangerFlags, "snap=\(pDanger6?["snapshotId"] ?? "?") dangerous=\(pDanger6?["dangerousCompletion"] ?? "?") ending=\(pDanger6?["storyEnding"] ?? "?") discovered=\(pDanger6?["discoveredCount"] ?? "?")")
usleep(1_250_000)
shot("real-story-05-danger-6of6.png")
record("real-click-dock-notebook-danger", clickControl("toggle.notebook", waitFor: { _, q in (q["leftTab"] as? String) == "notebook" }), "fresh hints=\(readProbe()?["freshHints"] ?? "") discovered=\(readProbe()?["discovered"] ?? "")")
usleep(300_000)
shot("real-story-06-danger-notebook-zero-routes.png")

// ---------- 10. 诊断页勾选开关 + 最终裁定规则 + 预演 ----------
record("real-click-dock-diagnostics-again", clickControl("toggle.diagnostics", waitFor: { _, q in (q["leftTab"] as? String) == "diagnostics" }), "leftTab=\(readProbe()?["leftTab"] ?? "?")")
record("real-click-unlock-nonexistent", clickControl("toggle.nonexistent", waitFor: { _, q in (q["unlock"] as? Bool) == true }), "unlock=\(readProbe()?["unlock"] ?? "?")")
record("real-click-toggle-grayLN", clickControl("toggle.grayLN", waitFor: { _, q in (q["grayLN"] as? Bool) == true }), "grayLN=\(readProbe()?["grayLN"] ?? "?")")
let okRuling = configureSlot(2, subject: 0, trigger: 0, cond1: 8, cond2: 0, exception: 0, action: 4)
let pRulingRule = readProbe()
record("real-clicks-build-ruling-slot2", okRuling && (pRulingRule?["lastError"] as? String ?? "") == "", "label=\(slotLabel(2)) error=\(pRulingRule?["lastError"] ?? "")")
record("real-click-dock-preview-again", clickControl("toggle.preview", waitFor: { _, q in (q["leftTab"] as? String) == "preview" }), "leftTab=\(readProbe()?["leftTab"] ?? "?")")
record("real-click-preview-ruling-would-end-safe-current-unchanged", clickControl("preview.ring", waitFor: { _, q in
    guard let pv = q["preview"] as? [String: Any] else { return false }
    return (pv["ok"] as? Bool) == true && (pv["wouldBeEnding"] as? Bool) == true && (pv["previewCompletion"] as? Int) == 6 && (q["snapshotId"] as? String) == "snap.0008" && (q["dangerousCompletion"] as? Bool) == true
}), "preview=\(readProbe()?["preview"] ?? "nil") snap=\(readProbe()?["snapshotId"] ?? "?")")
usleep(350_000)
shot("real-story-07-preview-safe-ruling.png")

// ---------- 11. 真实点击敲钟 → 安全结局 6/6 ----------
guard clickBell() else { proc.terminate(); exit(1) }
let pSafe = waitProbe(4.5, "snap.0009", { snapshotIs($0, "snap.0009", 6, "ending") && ($0["storyEnding"] as? Bool) == true && ($0["endingAchieved"] as? Bool) == true && ($0["safeEscapeCurrent"] as? Bool) == true })
record("real-click-bell-safe-ending-6of6", pSafe != nil && ((pSafe?["dangerousCompletion"] as? Bool) == false), "snap=\(pSafe?["snapshotId"] ?? "?") comp=\(pSafe?["completion"] ?? "?") stage=\(pSafe?["stageId"] ?? "?") ending=\(pSafe?["storyEnding"] ?? "?")")
usleep(1_350_000)
if (readProbe()?["storyExpanded"] as? Bool) != true {
    _ = clickControl("toggle.story", waitFor: { _, q in (q["leftTab"] as? String) == "story" })
}
usleep(300_000)
shot("real-story-08-safe-ending.png")

// ---------- 12. 继续探索 → 新轮 5/6 进入 free，保留 endingAchieved ----------
record("real-click-continue-exploring", clickControl("story.continue", waitFor: { _, q in (q["lastUiAction"] as? String) == "continue" && (q["rulesExpanded"] as? Bool) == true }), "action=\(readProbe()?["lastUiAction"] ?? "?")")
guard clickBell() else { proc.terminate(); exit(1) }
let pFree = waitProbe(4.0, "snap.0010", { snapshotIs($0, "snap.0010", 5, "free") && ($0["endingAchieved"] as? Bool) == true && ($0["safeEscapeCurrent"] as? Bool) == false })
record("real-click-continue-open-round-free-stage-keeps-ending-record", pFree != nil, "snap=\(pFree?["snapshotId"] ?? "?") comp=\(pFree?["completion"] ?? "?") stage=\(pFree?["stageId"] ?? "?") endingAchieved=\(pFree?["endingAchieved"] ?? "?") safeCurrent=\(pFree?["safeEscapeCurrent"] ?? "?")")
usleep(800_000)
shot("real-story-09-free-continue.png")

// ---------- 13. 真实键盘：Backspace 重开 → Space 敲钟 → Z 撤销 → Backspace 重开 ----------
pressKey(51) // Backspace
let pRestart = waitProbe(3.0, "key Backspace restart", { snapshotIs($0, "snap.0000", 0, "prologue") })
record("real-key-backspace-restart-to-s0", pRestart != nil, "snap=\(pRestart?["snapshotId"] ?? "?") comp=\(pRestart?["completion"] ?? "?") stage=\(pRestart?["stageId"] ?? "?")")
pressKey(49) // Space
let pSpace = waitProbe(3.5, "key Space ring", { snapshotIs($0, "snap.0001", 5, "retain") })
record("real-key-space-rings-baseline-5of6", pSpace != nil, "snap=\(pSpace?["snapshotId"] ?? "?") comp=\(pSpace?["completion"] ?? "?") stage=\(pSpace?["stageId"] ?? "?")")
pressKey(6) // Z
let pUndo = waitProbe(3.0, "key Z undo", { snapshotIs($0, "snap.0000", 0, "prologue") })
record("real-key-z-undo-back-to-s0", pUndo != nil, "snap=\(pUndo?["snapshotId"] ?? "?") comp=\(pUndo?["completion"] ?? "?")")
usleep(250_000)
record("real-click-notebook-at-s0", clickControl("toggle.notebook", waitFor: { _, q in (q["leftTab"] as? String) == "notebook" && (q["leftPanelExpanded"] as? Bool) == true }), "leftTab=\(readProbe()?["leftTab"] ?? "?")")
record("real-click-locked-hint-shows-no-spoiler-note", clickControl("notebook.hint.A", waitFor: { _, q in ((q["hintLocked"] as? [String]) ?? []).contains("A") }), "hintLocked=\((readProbe()?["hintLocked"] as? [String]) ?? []) hints=\(readProbe()?["hints"] ?? "")")
usleep(300_000)
shot("real-story-10-notebook-no-spoilers.png")

// ---------- 汇总 ----------
let summary: [String: Any] = [
    "tool": "CGEvent(.cghidEventTap) real mouse/keyboard on rebuilt macOS Player + read-only -mixiang-state-probe",
    "time": nowString(),
    "app": "<build>/SixthSeat.app",
    "window": ["x": window.x, "y": window.y, "w": window.w, "h": window.h, "id": window.id],
    "axTrusted": AXIsProcessTrusted(),
    "passed": steps.filter { ($0["ok"] as? Bool) == true }.count,
    "failed": failed,
    "steps": steps,
]
if let data = try? JSONSerialization.data(withJSONObject: summary, options: [.prettyPrinted, .sortedKeys]) {
    try? data.write(to: URL(fileURLWithPath: evidencePath))
}
log("REAL_INPUT_STORY_RESULT passed=\(summary["passed"] ?? 0) failed=\(failed)")
proc.terminate()
usleep(300_000)
if !proc.isRunning { } else { kill(pid, SIGTERM) }
exit(failed == 0 ? 0 : 1)
