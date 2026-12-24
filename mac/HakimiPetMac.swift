import Cocoa
import QuartzCore

// ============================================================================
// HakimiPet for macOS (Native Swift + AppKit, Zero Dependencies)
// Default build (HakimiPet.app): Online edition with local Codex live status & quota sync.
// Offline build (-D OFFLINE_MODE -> HakimiPetOffline.app): Pure mouse-play edition.
// Supports both classic side-by-side formation and Free-Split independent dragging.
// Reuses the sprites/ artwork from the repository root (../sprites/).
// ============================================================================

struct MacPetSettings: Codable {
    var x: Double?
    var y: Double?
    var splitMode: Bool = false
    var petX: [Double?] = [nil, nil, nil]
    var petY: [Double?] = [nil, nil, nil]
    var scale: Double = 1.0
    var alwaysOnTop: Bool = true
    var showBubble: Bool = true
    var displayMode: String = "trio" // trio | duo | solo
    var activePet: Int = 0
    var xmasHats: Bool = false
    var autoSnow: Bool = false
    var autoNap: Bool = true
    var codexSync: Bool = true
    var petCounts: [Int] = [0, 0, 0]

    private enum CodingKeys: String, CodingKey {
        case x, y, splitMode, petX, petY, scale, alwaysOnTop, showBubble
        case displayMode, activePet, xmasHats, autoSnow, autoNap, codexSync, petCounts
    }

    init() {}

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        x = try c.decodeIfPresent(Double.self, forKey: .x)
        y = try c.decodeIfPresent(Double.self, forKey: .y)
        splitMode = try c.decodeIfPresent(Bool.self, forKey: .splitMode) ?? false
        petX = try c.decodeIfPresent([Double?].self, forKey: .petX) ?? [nil, nil, nil]
        petY = try c.decodeIfPresent([Double?].self, forKey: .petY) ?? [nil, nil, nil]
        scale = try c.decodeIfPresent(Double.self, forKey: .scale) ?? 1.0
        alwaysOnTop = try c.decodeIfPresent(Bool.self, forKey: .alwaysOnTop) ?? true
        showBubble = try c.decodeIfPresent(Bool.self, forKey: .showBubble) ?? true
        displayMode = try c.decodeIfPresent(String.self, forKey: .displayMode) ?? "trio"
        activePet = try c.decodeIfPresent(Int.self, forKey: .activePet) ?? 0
        xmasHats = try c.decodeIfPresent(Bool.self, forKey: .xmasHats) ?? false
        autoSnow = try c.decodeIfPresent(Bool.self, forKey: .autoSnow) ?? false
        autoNap = try c.decodeIfPresent(Bool.self, forKey: .autoNap) ?? true
        codexSync = try c.decodeIfPresent(Bool.self, forKey: .codexSync) ?? true
        petCounts = try c.decodeIfPresent([Int].self, forKey: .petCounts) ?? [0, 0, 0]
    }
}

// ============================================================================
// Local Codex Status & Rate-Limit Monitor (macOS Apple Silicon / Intel Native)
// Reads ~/.codex/sessions/rollout-*.jsonl and supplements rate limits via
// `codex app-server` (`account/rateLimits/read`), matching Windows CodexFeed.cs.
// Silently stays idle when Codex is not installed.
// ============================================================================

struct CodexSnapshot {
    var model: String = ""
    var plan: String = ""
    var five: Int = -1
    var week: Int = -1
    var fiveReset: Date? = nil
    var weekReset: Date? = nil
    var stamp: Date = .distantPast
    var eventTime: Date = .distantPast
    var running: Bool = false
    var contextTokens: Int64 = 0
    var contextLimit: Int64 = 0

    var fiveRemaining: Int {
        if let r = fiveReset, r <= Date() { return -1 }
        return five
    }
    var weekRemaining: Int {
        if let r = weekReset, r <= Date() { return -1 }
        return week
    }
    var isBusy: Bool {
        running && Date().timeIntervalSince(eventTime) < 180.0
    }
    var hasData: Bool {
        stamp > .distantPast || eventTime > .distantPast
    }
    var isExhausted: Bool {
        fiveRemaining == 0 || weekRemaining == 0
    }
    var isLowIdle: Bool {
        !isExhausted && fiveRemaining >= 0 && fiveRemaining <= 10
    }
}

final class CodexMonitor {
    private let queue = DispatchQueue(label: "local.hakimipet.codex", qos: .utility)
    private let rpcQueue = DispatchQueue(label: "local.hakimipet.codex.rpc", qos: .utility)
    private let isoFrac: ISO8601DateFormatter
    private let isoPlain: ISO8601DateFormatter

    private var fileCache: [String: CodexSnapshot] = [:]
    private var fileVersions: [String: String] = [:]
    private var recentLogs: [URL] = []
    private var lastScan: Date = .distantPast
    private var readingSessions = false

    private let rpcLock = NSLock()
    private var rpcInFlight = false
    private var lastRpcAt: Date = .distantPast
    private var latestRpc: CodexSnapshot? = nil

    private let codexHome: String

    init() {
        isoFrac = ISO8601DateFormatter()
        isoFrac.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        isoPlain = ISO8601DateFormatter()
        isoPlain.formatOptions = [.withInternetDateTime]

        if let envHome = ProcessInfo.processInfo.environment["CODEX_HOME"], !envHome.isEmpty {
            codexHome = (envHome as NSString).expandingTildeInPath
        } else {
            codexHome = FileManager.default.homeDirectoryForCurrentUser
                .appendingPathComponent(".codex").path
        }
    }

    func poll(force: Bool, onUpdate: @escaping (CodexSnapshot) -> Void) {
        triggerRpcIfNeeded(force: force, onUpdate: onUpdate)
        queue.async { [weak self] in
            guard let self = self else { return }
            if self.readingSessions && !force { return }
            self.readingSessions = true
            defer { self.readingSessions = false }
            var snap = self.scanSessions(force: force)
            self.mergeRpc(into: &snap)
            DispatchQueue.main.async {
                onUpdate(snap)
            }
        }
    }

    private func mergeRpc(into snap: inout CodexSnapshot) {
        rpcLock.lock()
        let rpc = latestRpc
        rpcLock.unlock()
        guard let r = rpc else { return }
        if r.stamp > snap.stamp {
            snap.five = r.five
            snap.fiveReset = r.fiveReset
            snap.week = r.week
            snap.weekReset = r.weekReset
            if !r.plan.isEmpty { snap.plan = r.plan }
            snap.stamp = r.stamp
        }
    }

    private func parseISO(_ s: String?) -> Date? {
        guard let s = s, !s.isEmpty else { return nil }
        return isoFrac.date(from: s) ?? isoPlain.date(from: s)
    }

    private func numDouble(_ any: Any?) -> Double? {
        if let n = any as? NSNumber {
            if CFGetTypeID(n) == CFBooleanGetTypeID() { return nil }
            return n.doubleValue
        }
        if let s = any as? String { return Double(s) }
        return nil
    }

    private func numInt64(_ any: Any?) -> Int64 {
        if let d = numDouble(any), d.isFinite { return Int64(d) }
        return 0
    }

    private func readWindow(_ data: inout CodexSnapshot, _ w: [String: Any]?) {
        guard let w = w else { return }
        guard let used = numDouble(w["used_percent"] ?? w["usedPercent"]),
              used.isFinite, used >= 0, used <= 100 else { return }
        let span = numInt64(w["window_minutes"] ?? w["windowDurationMins"])
        let left = max(0, min(100, Int(ceil(100.0 - used))))
        let secs = numInt64(w["resets_at"] ?? w["resetsAt"])
        let reset: Date? = (secs > 0 && secs < 253402300799) ? Date(timeIntervalSince1970: TimeInterval(secs)) : nil
        if span == 300 {
            data.five = left
            data.fiveReset = reset
        } else if span == 10080 {
            data.week = left
            data.weekReset = reset
        }
    }

    private func readTailLines(path: String, maxBytes: Int) -> [String] {
        guard let fh = FileHandle(forReadingAtPath: path) else { return [] }
        defer { try? fh.close() }
        let attrs = try? FileManager.default.attributesOfItem(atPath: path)
        let fileSize = (attrs?[.size] as? UInt64) ?? 0
        guard fileSize > 0 else { return [] }
        let offset = fileSize > UInt64(maxBytes) ? (fileSize - UInt64(maxBytes)) : 0
        let rawData: Data?
        if #available(macOS 10.15.4, *) {
            try? fh.seek(toOffset: offset)
            rawData = try? fh.readToEnd()
        } else {
            fh.seek(toFileOffset: offset)
            rawData = fh.readDataToEndOfFile()
        }
        guard let data = rawData, var text = String(data: data, encoding: .utf8) ?? String(data: data, encoding: .isoLatin1) else {
            return []
        }
        if offset > 0, let firstNL = text.firstIndex(of: "\n") {
            text = String(text[text.index(after: firstNL)...])
        }
        return text.components(separatedBy: .newlines)
    }

    private func parseMeter(lines: [String]) -> CodexSnapshot {
        var result = CodexSnapshot()
        var endSeen = false

        for line in lines.reversed() {
            if line.count < 24 || line.count > 131072 { continue }
            let isTurn = line.contains("\"turn_context\"")
            let isEvt = !isTurn && line.contains("\"event_msg\"") && (
                line.contains("\"token_count\"") || line.contains("\"task_started\"")
                || line.contains("\"task_complete\"") || line.contains("\"turn_aborted\"")
            )
            if !isTurn && !isEvt { continue }
            if isTurn && !result.model.isEmpty { continue }

            guard let d = line.data(using: .utf8),
                  let obj = (try? JSONSerialization.jsonObject(with: d)) as? [String: Any],
                  let recType = obj["type"] as? String,
                  let payload = obj["payload"] as? [String: Any] else { continue }

            if recType == "turn_context" {
                if let lbl = payload["model"] as? String, !lbl.isEmpty, lbl.count <= 48 {
                    result.model = lbl.uppercased()
                        .replacingOccurrences(of: "-ASTRA", with: " ASTRA")
                        .replacingOccurrences(of: "-CODEX", with: " CODEX")
                }
                if result.stamp > .distantPast && endSeen { break }
                continue
            }

            guard recType == "event_msg", let kind = payload["type"] as? String else { continue }
            guard kind == "token_count" || kind == "task_started" || kind == "task_complete" || kind == "turn_aborted" else { continue }
            if kind == "token_count" && result.stamp > .distantPast { continue }
            if kind != "token_count" && endSeen { continue }
            guard let ts = parseISO(obj["timestamp"] as? String) else { continue }

            if !endSeen {
                result.running = (kind == "task_started" || kind == "token_count")
                result.eventTime = ts
                endSeen = true
            }
            if kind != "token_count" { continue }

            if let rate = payload["rate_limits"] as? [String: Any] {
                let limId = (rate["limit_id"] as? String) ?? ""
                if limId.isEmpty || limId == "codex" {
                    readWindow(&result, rate["primary"] as? [String: Any])
                    readWindow(&result, rate["secondary"] as? [String: Any])
                    if result.five >= 0 || result.week >= 0 {
                        result.stamp = ts
                        if let pl = rate["plan_type"] as? String { result.plan = pl }
                    }
                }
            }
            if let info = payload["info"] as? [String: Any] {
                result.contextLimit = numInt64(info["model_context_window"])
                if let last = info["last_token_usage"] as? [String: Any] {
                    result.contextTokens = numInt64(last["total_tokens"])
                }
            }
        }
        return result
    }

    private func scanSessions(force: Bool) -> CodexSnapshot {
        let sessionsURL = URL(fileURLWithPath: codexHome).appendingPathComponent("sessions", isDirectory: true)
        let fm = FileManager.default
        guard fm.fileExists(atPath: sessionsURL.path) else { return CodexSnapshot() }

        let now = Date()
        if force || now.timeIntervalSince(lastScan) >= 3.0 {
            lastScan = now
            var found: [(URL, Date)] = []
            if let en = fm.enumerator(
                at: sessionsURL,
                includingPropertiesForKeys: [.contentModificationDateKey, .isRegularFileKey],
                options: [.skipsHiddenFiles]
            ) {
                for case let url as URL in en {
                    let name = url.lastPathComponent
                    guard name.hasPrefix("rollout-") && name.hasSuffix(".jsonl") else { continue }
                    let vals = try? url.resourceValues(forKeys: [.contentModificationDateKey])
                    let mtime = vals?.contentModificationDate ?? .distantPast
                    found.append((url, mtime))
                }
            }
            found.sort { $0.1 > $1.1 }
            recentLogs = found.prefix(12).map { $0.0 }
            let keep = Set(recentLogs.map { $0.path })
            fileCache = fileCache.filter { keep.contains($0.key) }
            fileVersions = fileVersions.filter { keep.contains($0.key) }
        }

        var best = CodexSnapshot()
        for url in recentLogs {
            let path = url.path
            guard let attrs = try? fm.attributesOfItem(atPath: path),
                  let mtime = attrs[.modificationDate] as? Date,
                  let sz = attrs[.size] as? UInt64 else { continue }
            let ver = "\(mtime.timeIntervalSince1970)_\(sz)"
            var cached = fileCache[path]

            if cached == nil && best.stamp > .distantPast && mtime < best.stamp.addingTimeInterval(-2.0) {
                continue
            }
            if force || cached == nil || fileVersions[path] != ver {
                var parsed = parseMeter(lines: readTailLines(path: path, maxBytes: 256 * 1024))
                if parsed.stamp == .distantPast && sz > 256 * 1024 && (cached == nil || force) {
                    parsed = parseMeter(lines: readTailLines(path: path, maxBytes: 4 * 1024 * 1024))
                }
                if let prev = cached {
                    if parsed.model.isEmpty { parsed.model = prev.model }
                    if parsed.stamp == .distantPast && parsed.eventTime > prev.eventTime {
                        var merged = prev
                        merged.running = parsed.running
                        merged.eventTime = parsed.eventTime
                        if !parsed.model.isEmpty { merged.model = parsed.model }
                        parsed = merged
                    } else if parsed.stamp == .distantPast {
                        parsed = prev
                    }
                }
                cached = parsed
                fileCache[path] = parsed
                fileVersions[path] = ver
            }
            if let data = cached {
                let dataFresh = max(data.stamp, data.eventTime)
                let bestFresh = max(best.stamp, best.eventTime)
                if data.stamp > best.stamp || (best.stamp == .distantPast && dataFresh > bestFresh) {
                    best = data
                }
            }
        }
        return best
    }

    private func findCodexBinary() -> String? {
        let fm = FileManager.default
        let home = fm.homeDirectoryForCurrentUser.path
        var candidates: [String] = [
            "/opt/homebrew/bin/codex",
            "/usr/local/bin/codex",
            "\(home)/.local/bin/codex",
            "\(home)/.npm-global/bin/codex",
            "/Applications/Codex.app/Contents/Resources/codex",
            "/Applications/Codex.app/Contents/MacOS/codex",
            "\(home)/Applications/Codex.app/Contents/Resources/codex"
        ]
        if let pathEnv = ProcessInfo.processInfo.environment["PATH"] {
            for dir in pathEnv.split(separator: ":") {
                candidates.append(String(dir) + "/codex")
            }
        }
        // Check nvm node versions if installed
        let nvmDir = "\(home)/.nvm/versions/node"
        if let vers = try? fm.contentsOfDirectory(atPath: nvmDir) {
            for v in vers.sorted(by: >) {
                candidates.append("\(nvmDir)/\(v)/bin/codex")
            }
        }
        for p in candidates {
            if fm.isExecutableFile(atPath: p) { return p }
        }
        return nil
    }

    private func triggerRpcIfNeeded(force: Bool, onUpdate: @escaping (CodexSnapshot) -> Void) {
        rpcLock.lock()
        let now = Date()
        if rpcInFlight || (!force && now.timeIntervalSince(lastRpcAt) < 45.0) {
            rpcLock.unlock()
            return
        }
        rpcInFlight = true
        lastRpcAt = now
        rpcLock.unlock()

        rpcQueue.async { [weak self] in
            guard let self = self else { return }
            let rpc = self.queryRateLimitsRpc()
            self.rpcLock.lock()
            self.rpcInFlight = false
            if let r = rpc { self.latestRpc = r }
            self.rpcLock.unlock()
            if rpc != nil {
                self.queue.async { [weak self] in
                    guard let self = self else { return }
                    var snap = self.scanSessions(force: false)
                    self.mergeRpc(into: &snap)
                    DispatchQueue.main.async { onUpdate(snap) }
                }
            }
        }
    }

    private func queryRateLimitsRpc() -> CodexSnapshot? {
        guard let exe = findCodexBinary() else { return nil }
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: exe)
        proc.arguments = ["app-server"]

        var env = ProcessInfo.processInfo.environment
        env["CODEX_HOME"] = codexHome
        let exeDir = (exe as NSString).deletingLastPathComponent
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let extraPath = [exeDir, "/opt/homebrew/bin", "/usr/local/bin", "\(home)/.local/bin", env["PATH"] ?? "/usr/bin:/bin"]
            .filter { !$0.isEmpty }
            .joined(separator: ":")
        env["PATH"] = extraPath
        proc.environment = env

        let inPipe = Pipe()
        let outPipe = Pipe()
        proc.standardInput = inPipe
        proc.standardOutput = outPipe
        proc.standardError = FileHandle.nullDevice

        do {
            try proc.run()
        } catch {
            try? inPipe.fileHandleForWriting.close()
            try? outPipe.fileHandleForReading.close()
            return nil
        }

        defer {
            if proc.isRunning { proc.terminate() }
            proc.waitUntilExit()
            try? inPipe.fileHandleForWriting.close()
            try? outPipe.fileHandleForReading.close()
        }

        let payload = """
        {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"clientInfo":{"name":"HakimiPetMac","version":"1.0"}}}
        {"jsonrpc":"2.0","method":"initialized","params":{}}
        {"jsonrpc":"2.0","id":2,"method":"account/rateLimits/read","params":{}}

        """
        if let bytes = payload.data(using: .utf8) {
            if #available(macOS 10.15.4, *) {
                try? inPipe.fileHandleForWriting.write(contentsOf: bytes)
            } else {
                inPipe.fileHandleForWriting.write(bytes)
            }
        }

        final class LineBox {
            let lock = NSLock()
            var line: String? = nil
        }
        let box = LineBox()
        let sem = DispatchSemaphore(value: 0)
        let readerHandle = outPipe.fileHandleForReading

        DispatchQueue.global(qos: .utility).async {
            var buf = Data()
            while true {
                let chunk = readerHandle.availableData
                if chunk.isEmpty { break }
                buf.append(chunk)
                while let nlIdx = buf.firstIndex(of: 0x0A) {
                    let lineData = buf.subdata(in: buf.startIndex..<nlIdx)
                    buf.removeSubrange(buf.startIndex...nlIdx)
                    if let s = String(data: lineData, encoding: .utf8),
                       s.contains("\"id\":2") && s.contains("\"rateLimits\"") {
                        box.lock.lock()
                        box.line = s
                        box.lock.unlock()
                        sem.signal()
                        return
                    }
                }
            }
            sem.signal()
        }

        _ = sem.wait(timeout: .now() + 10.0)
        if proc.isRunning { proc.terminate() }

        box.lock.lock()
        let resultLine = box.line
        box.lock.unlock()
        guard let line = resultLine,
              let data = line.data(using: .utf8),
              let root = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let res = root["result"] as? [String: Any] else { return nil }

        var rl = res["rateLimits"] as? [String: Any]
        if let byId = res["rateLimitsByLimitId"] as? [String: Any],
           let codexRl = byId["codex"] as? [String: Any] {
            rl = codexRl
        }
        guard let rateDict = rl else { return nil }

        var parsed = CodexSnapshot()
        readWindow(&parsed, rateDict["primary"] as? [String: Any])
        readWindow(&parsed, rateDict["secondary"] as? [String: Any])
        if parsed.five < 0 && parsed.week < 0 { return nil }
        parsed.plan = (rateDict["planType"] as? String) ?? (rateDict["plan_type"] as? String) ?? ""
        parsed.stamp = Date()
        return parsed
    }
}

final class SpriteStore {
    private let spritesDir: URL
    private var cache: [String: NSImage] = [:]
    private let prefixes = ["hakimi_", "astra_", "qwen_"]

    init() {
        if let res = Bundle.main.resourceURL?.appendingPathComponent("sprites"),
           FileManager.default.fileExists(atPath: res.path) {
            spritesDir = res
        } else {
            let exeDir = URL(fileURLWithPath: CommandLine.arguments[0]).deletingLastPathComponent()
            spritesDir = exeDir.deletingLastPathComponent().appendingPathComponent("sprites")
        }
    }

    func image(forPet idx: Int, pose: String, blink: Bool, frame2: Bool) -> NSImage? {
        guard idx >= 0 && idx < prefixes.count else { return nil }
        let pre = prefixes[idx]
        // Hakimi anti-gravity working pose uses her dedicated floating tablet sprite
        if idx == 0 && pose == "working", let ag = load("hakimi_antigravity.png") {
            return ag
        }
        // Qwen has no aba sprite; gracefully fall back to sleeping empty pose instead of smiling happy
        let effectivePose = (idx == 2 && pose == "aba") ? "empty" : pose
        if effectivePose == "happy" && blink, let b = load("\(pre)happy_blink.png") {
            return b
        }
        if frame2, let f2 = load("\(pre)\(effectivePose)_f2.png") {
            return f2
        }
        if let exact = load("\(pre)\(effectivePose).png") {
            return exact
        }
        // Mirror opposite-direction glance sprite automatically when only one side exists
        if effectivePose == "look_left", let opp = load("\(pre)look_right.png") {
            return mirrored(opp, key: "\(pre)look_left_mirror")
        }
        if effectivePose == "look_right", let opp = load("\(pre)look_left.png") {
            return mirrored(opp, key: "\(pre)look_right_mirror")
        }
        return load("\(pre)happy.png")
    }

    private func mirrored(_ src: NSImage, key: String) -> NSImage {
        if let hit = cache[key] { return hit }
        let sz = src.size
        guard sz.width > 0 && sz.height > 0 else { return src }
        let flipped = NSImage(size: sz, flipped: false) { rect in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            ctx.translateBy(x: rect.width, y: 0)
            ctx.scaleBy(x: -1, y: 1)
            src.draw(in: rect, from: .zero, operation: .sourceOver, fraction: 1.0)
            return true
        }
        cache[key] = flipped
        return flipped
    }

    private func load(_ filename: String) -> NSImage? {
        if let hit = cache[filename] { return hit }
        let url = spritesDir.appendingPathComponent(filename)
        guard FileManager.default.fileExists(atPath: url.path),
              let img = NSImage(contentsOf: url) else { return nil }
        cache[filename] = img
        return img
    }
}

struct SnowFlake {
    var x: CGFloat
    var y: CGFloat
    var r: CGFloat
    var speed: CGFloat
    var drift: CGFloat
    var phase: CGFloat
}

struct SparkParticle {
    var x: CGFloat
    var y: CGFloat
    var vx: CGFloat
    var vy: CGFloat
    var life: Double
    var maxLife: Double
    var size: CGFloat
    var color: NSColor
}

final class PetStageView: NSView {
    weak var controller: PetAppController?
    let panelIndex: Int // 0 = merged/Hakimi panel, 1 = Astra split pod, 2 = Qwen split pod
    var assignedPet: Int? = nil // nil = merged panel; 0/1/2 = single split companion

    let slotWidth: CGFloat = 176
    let slotHeight: CGFloat = 186
    var viewScale: CGFloat = 1.0

    var petImages: [NSImage?] = [nil, nil, nil]
    var petVisible: [Bool] = [true, true, true]
    var petOffsets: [CGPoint] = [.zero, .zero, .zero]
    var petAngles: [CGFloat] = [0, 0, 0]
    var petSquish: [CGFloat] = [0, 0, 0]
    var petInverted: [Bool] = [false, false, false]

    var bubbleText: String = ""
    var bubbleSpeaker: Int = 0
    var bubbleAlpha: CGFloat = 0
    private var lastBubbleRect: CGRect = .zero

    var xmasHats: Bool = false
    var snowFlakes: [SnowFlake] = []
    var sparks: [SparkParticle] = []

    var duoKind: Int = 0
    var duoAge: Double = 0
    var duoDuration: Double = 0
    var duoNapActive: Bool = false
    var duoNapAge: Double = 0
    var duoFumble: Bool = false

    var soloPet: Int = -1
    var soloKind: Int = 0
    var soloAge: Double = 0
    var soloDuration: Double = 0

    var pomoBannerText: String = ""
    var codexPillText: String = ""
    var codexPillTone: Int = 0 // 0=mint idle, 1=emerald busy, 2=amber low, 3=coral empty
    var codexWorkingPulse: CGFloat = 0
    private var lastCodexPillRect: CGRect = .zero

    init(frame frameRect: NSRect, panelIndex: Int) {
        self.panelIndex = panelIndex
        super.init(frame: frameRect)
    }

    required init?(coder: NSCoder) {
        self.panelIndex = 0
        super.init(coder: coder)
    }

    override var isFlipped: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    var logicalSize: CGSize {
        let s = max(0.5, viewScale)
        return CGSize(width: bounds.width / s, height: bounds.height / s)
    }

    func displayedIndices() -> [Int] {
        if let fixed = assignedPet {
            return (fixed >= 0 && fixed < 3 && petVisible[fixed]) ? [fixed] : []
        }
        var out: [Int] = []
        for i in 0..<3 where petVisible[i] { out.append(i) }
        return out
    }

    func slotCenter(forPet idx: Int) -> CGPoint? {
        let vis = displayedIndices()
        guard let pos = vis.firstIndex(of: idx) else { return nil }
        let lSize = logicalSize
        let totalW = CGFloat(vis.count) * slotWidth
        let startX = (lSize.width - totalW) * 0.5
        let cx = startX + (CGFloat(pos) + 0.5) * slotWidth
        let cy = slotHeight * 0.5 + 24
        return CGPoint(x: cx, y: cy)
    }

    func isCodexPillHit(at logicalPoint: CGPoint) -> Bool {
        !codexPillText.isEmpty && lastCodexPillRect.contains(logicalPoint)
    }

    func petIndex(at logicalPoint: CGPoint) -> Int? {
        for idx in displayedIndices() {
            if let c = slotCenter(forPet: idx) {
                let off = petOffsets[idx]
                let rect = CGRect(x: c.x + off.x - slotWidth * 0.44,
                                  y: c.y - off.y - slotHeight * 0.46,
                                  width: slotWidth * 0.88,
                                  height: slotHeight * 0.92)
                if rect.contains(logicalPoint) { return idx }
            }
        }
        return nil
    }

    // Transparent empty areas return nil so clicks pass straight through to apps behind!
    override func hitTest(_ point: NSPoint) -> NSView? {
        let localInBounds = convert(point, from: superview)
        let s = max(0.5, viewScale)
        let logical = CGPoint(x: localInBounds.x / s, y: localInBounds.y / s)
        if petIndex(at: logical) != nil { return self }
        if (bubbleAlpha > 0.05 || !pomoBannerText.isEmpty) && lastBubbleRect.contains(logical) {
            return self
        }
        if !codexPillText.isEmpty && lastCodexPillRect.contains(logical) {
            return self
        }
        return nil
    }

    private func clamp01(_ v: Double) -> Double { max(0.0, min(1.0, v)) }
    private func smooth01(_ v: Double) -> Double { let u = clamp01(v); return u * u * (3.0 - 2.0 * u) }
    private func bell(_ u: Double) -> Double { (u <= 0 || u >= 1) ? 0 : sin(u * .pi) }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.clear.setFill()
        dirtyRect.fill()

        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        ctx.interpolationQuality = .high
        ctx.saveGState()
        let s = max(0.5, viewScale)
        ctx.scaleBy(x: s, y: s)

        // 1. Back-layer solo VFX (behind pets: cyber hoverboard, back arc of 3D yarn ring & rear yarn balls!)
        drawSoloEffects(ctx: ctx, isBackLayer: true)

        // 2. Visible companions
        for idx in displayedIndices() {
            guard let center = slotCenter(forPet: idx), let img = petImages[idx] else { continue }
            let off = petOffsets[idx]
            let ang = petAngles[idx] * .pi / 180.0
            let sq = petSquish[idx]

            // Subtle pulsing mint-gold starlight aura behind Astra when Codex is actively running!
            if idx == 1 && codexWorkingPulse > 0.01 {
                ctx.saveGState()
                let auraR: CGFloat = 58 + 7 * codexWorkingPulse
                let cx = center.x + off.x, cy = center.y - off.y
                ctx.setStrokeColor(NSColor(calibratedRed: 0.45, green: 0.96, blue: 0.88, alpha: 0.36 + 0.28 * codexWorkingPulse).cgColor)
                ctx.setLineWidth(2.0)
                ctx.strokeEllipse(in: CGRect(x: cx - auraR, y: cy - auraR * 0.36 - 42, width: auraR * 2, height: auraR * 0.72))
                drawStar(ctx: ctx, x: cx - auraR * 0.82, y: cy + 36, r: 5.5 + 2.0 * codexWorkingPulse,
                         deg: 24 * codexWorkingPulse, color: NSColor(calibratedRed: 0.56, green: 0.98, blue: 0.88, alpha: 0.85))
                drawStar(ctx: ctx, x: cx + auraR * 0.82, y: cy + 28, r: 4.5 + 1.8 * codexWorkingPulse,
                         deg: -30 * codexWorkingPulse, color: NSColor(calibratedRed: 1.0, green: 0.88, blue: 0.52, alpha: 0.85))
                ctx.restoreGState()
            }

            ctx.saveGState()
            ctx.translateBy(x: center.x + off.x, y: center.y - off.y)
            ctx.rotate(by: -ang)
            ctx.scaleBy(x: 1.0 + sq, y: 1.0 - sq)

            let drawSize = fittedSize(img.size, maxW: slotWidth * 0.90, maxH: slotHeight * 0.90)
            let drawRect = CGRect(x: -drawSize.width * 0.5, y: -drawSize.height * 0.5,
                                  width: drawSize.width, height: drawSize.height)
            ctx.setShadow(offset: CGSize(width: 0, height: -4), blur: 10,
                          color: NSColor(calibratedWhite: 0, alpha: 0.28).cgColor)
            img.draw(in: drawRect, from: .zero, operation: .sourceOver, fraction: 1.0)
            ctx.setShadow(offset: .zero, blur: 0, color: nil)

            if xmasHats && !petInverted[idx] {
                drawSantaHat(ctx: ctx, topY: drawSize.height * 0.39)
            }
            ctx.restoreGState()
        }

        // 3. Front-layer Duo & Solo VFX
        if assignedPet == nil {
            drawDuoEffects(ctx: ctx)
        }
        drawSoloEffects(ctx: ctx, isBackLayer: false)

        // 4. Spark particles
        for sp in sparks {
            let alpha = max(0, min(1, sp.life / sp.maxLife))
            ctx.saveGState()
            ctx.setAlpha(CGFloat(alpha))
            drawStar(ctx: ctx, x: sp.x, y: sp.y, r: sp.size, deg: CGFloat(sp.life * 180), color: sp.color)
            ctx.restoreGState()
        }

        // 5. Snowflakes
        if !snowFlakes.isEmpty {
            ctx.saveGState()
            NSColor(calibratedWhite: 1.0, alpha: 0.85).setFill()
            for f in snowFlakes {
                ctx.fillEllipse(in: CGRect(x: f.x - f.r, y: f.y - f.r, width: f.r * 2, height: f.r * 2))
            }
            ctx.restoreGState()
        }

        // 6. Sleek Codex live status pill tucked under Astra (only shown when Codex data is detected)
        lastCodexPillRect = .zero
        if !codexPillText.isEmpty, let astraCenter = slotCenter(forPet: 1) {
            drawCodexPill(ctx: ctx, anchorX: astraCenter.x, text: codexPillText, tone: codexPillTone)
        }

        // 7. Speech bubble or Pomodoro alert (routed to the speaking pet's own panel!)
        lastBubbleRect = .zero
        if !pomoBannerText.isEmpty && (assignedPet == nil || assignedPet == 0) {
            drawBubble(ctx: ctx, text: pomoBannerText, speaker: 1, alpha: 1.0, isAlert: true)
        } else if bubbleAlpha > 0.02 && !bubbleText.isEmpty {
            let shouldShowHere = (assignedPet == nil) || (assignedPet == bubbleSpeaker)
            if shouldShowHere {
                drawBubble(ctx: ctx, text: bubbleText, speaker: bubbleSpeaker, alpha: bubbleAlpha, isAlert: false)
            }
        }

        ctx.restoreGState()
    }

    private func fittedSize(_ src: NSSize, maxW: CGFloat, maxH: CGFloat) -> CGSize {
        guard src.width > 0 && src.height > 0 else { return CGSize(width: maxW, height: maxH) }
        let ratio = min(maxW / src.width, maxH / src.height)
        return CGSize(width: src.width * ratio, height: src.height * ratio)
    }

    private func drawSantaHat(ctx: CGContext, topY: CGFloat) {
        ctx.saveGState()
        ctx.translateBy(x: 0, y: topY)
        let hat = CGMutablePath()
        hat.move(to: CGPoint(x: -22, y: 0))
        hat.addQuadCurve(to: CGPoint(x: 20, y: 26), control: CGPoint(x: -4, y: 34))
        hat.addLine(to: CGPoint(x: 22, y: 0))
        hat.closeSubpath()
        ctx.setFillColor(NSColor(calibratedRed: 0.88, green: 0.16, blue: 0.22, alpha: 0.96).cgColor)
        ctx.addPath(hat)
        ctx.fillPath()

        ctx.setFillColor(NSColor(calibratedWhite: 0.98, alpha: 0.98).cgColor)
        ctx.fill(CGRect(x: -25, y: -5, width: 50, height: 10))
        ctx.fillEllipse(in: CGRect(x: 16, y: 20, width: 12, height: 12))
        ctx.restoreGState()
    }

    private func drawStar(ctx: CGContext, x: CGFloat, y: CGFloat, r: CGFloat, deg: CGFloat, color: NSColor) {
        guard r >= 0.8 else { return }
        ctx.saveGState()
        ctx.translateBy(x: x, y: y)
        ctx.rotate(by: deg * .pi / 180.0)
        let p = CGMutablePath()
        p.move(to: CGPoint(x: 0, y: r))
        p.addQuadCurve(to: CGPoint(x: r, y: 0), control: CGPoint(x: r * 0.16, y: r * 0.16))
        p.addQuadCurve(to: CGPoint(x: 0, y: -r), control: CGPoint(x: r * 0.16, y: -r * 0.16))
        p.addQuadCurve(to: CGPoint(x: -r, y: 0), control: CGPoint(x: -r * 0.16, y: -r * 0.16))
        p.addQuadCurve(to: CGPoint(x: 0, y: r), control: CGPoint(x: -r * 0.16, y: r * 0.16))
        p.closeSubpath()
        ctx.setFillColor(color.cgColor)
        ctx.addPath(p)
        ctx.fillPath()
        ctx.restoreGState()
    }

    // Full Cyber-Cat Anti-Gravity Hoverboard (AppKit Y-up coordinates, welded thruster flame!)
    private func drawCyberBoard(ctx: CGContext, x: CGFloat, y: CGFloat, scale: CGFloat, rollY: CGFloat, deg: CGFloat, flameScale: CGFloat) {
        let outline = NSColor(calibratedRed: 0.15, green: 0.10, blue: 0.29, alpha: 1.0).cgColor
        let deckCol = NSColor(calibratedRed: 0.42, green: 0.68, blue: 0.99, alpha: 0.98).cgColor
        let coreCol = NSColor(calibratedRed: 0.13, green: 0.11, blue: 0.30, alpha: 0.98).cgColor
        let cyanCol = NSColor(calibratedRed: 0.50, green: 1.0, blue: 0.96, alpha: 0.95).cgColor
        let roseCol = NSColor(calibratedRed: 0.96, green: 0.45, blue: 0.71, alpha: 0.96).cgColor
        let amberCol = NSColor(calibratedRed: 0.98, green: 0.75, blue: 0.14, alpha: 0.96).cgColor

        ctx.saveGState()
        ctx.translateBy(x: x, y: y)
        ctx.rotate(by: -deg * .pi / 180.0)
        ctx.scaleBy(x: scale, y: scale * rollY)

        // Welded thruster flame anchored directly at nozzle (-42, -2)
        ctx.saveGState()
        ctx.translateBy(x: -42, y: -2)
        ctx.scaleBy(x: flameScale, y: 1.0)
        let flame = CGMutablePath()
        flame.move(to: CGPoint(x: 0, y: 2.0))
        flame.addCurve(to: CGPoint(x: -40, y: 0), control1: CGPoint(x: -14, y: 7), control2: CGPoint(x: -28, y: 4))
        flame.addCurve(to: CGPoint(x: 0, y: -2.4), control1: CGPoint(x: -26, y: -4), control2: CGPoint(x: -14, y: -6))
        flame.closeSubpath()
        ctx.setFillColor(amberCol)
        ctx.addPath(flame)
        ctx.fillPath()
        let innerFlame = CGMutablePath()
        innerFlame.move(to: CGPoint(x: 0, y: 1.0))
        innerFlame.addCurve(to: CGPoint(x: -23, y: 0), control1: CGPoint(x: -9, y: 3.0), control2: CGPoint(x: -17, y: 1.8))
        innerFlame.addCurve(to: CGPoint(x: 0, y: -1.2), control1: CGPoint(x: -16, y: -1.8), control2: CGPoint(x: -8, y: -2.2))
        innerFlame.closeSubpath()
        ctx.setFillColor(NSColor.white.cgColor)
        ctx.addPath(innerFlame)
        ctx.fillPath()
        ctx.restoreGState()

        // Thruster pod + aerodynamic deck hull
        ctx.setFillColor(coreCol)
        ctx.setStrokeColor(outline)
        ctx.setLineWidth(2.0)
        ctx.fill(CGRect(x: -45, y: -6, width: 13, height: 9))
        ctx.stroke(CGRect(x: -45, y: -6, width: 13, height: 9))

        let deck = CGMutablePath()
        deck.move(to: CGPoint(x: -40, y: -1))
        deck.addCurve(to: CGPoint(x: 20, y: 8), control1: CGPoint(x: -36, y: 7), control2: CGPoint(x: -10, y: 10))
        deck.addCurve(to: CGPoint(x: 56, y: -2), control1: CGPoint(x: 38, y: 7), control2: CGPoint(x: 50, y: 2))
        deck.addCurve(to: CGPoint(x: -6, y: -10), control1: CGPoint(x: 48, y: -8), control2: CGPoint(x: 28, y: -11))
        deck.addCurve(to: CGPoint(x: -40, y: -1), control1: CGPoint(x: -27, y: -9), control2: CGPoint(x: -38, y: -7))
        deck.closeSubpath()
        ctx.setFillColor(deckCol)
        ctx.addPath(deck)
        ctx.drawPath(using: .fillStroke)

        // Recessed dark tech deck core
        let coreRect = CGRect(x: -28, y: -5, width: 68, height: 10)
        let corePath = CGPath(roundedRect: coreRect, cornerWidth: 5, cornerHeight: 5, transform: nil)
        ctx.setFillColor(coreCol)
        ctx.addPath(corePath)
        ctx.fillPath()

        // Signature heterochromia cat-ear front winglet fins (+X nose)
        let ear1 = CGMutablePath()
        ear1.move(to: CGPoint(x: 39, y: 4)); ear1.addLine(to: CGPoint(x: 49, y: 13)); ear1.addLine(to: CGPoint(x: 50, y: 1)); ear1.closeSubpath()
        ctx.setFillColor(roseCol); ctx.setLineWidth(1.4); ctx.addPath(ear1); ctx.drawPath(using: .fillStroke)

        let ear2 = CGMutablePath()
        ear2.move(to: CGPoint(x: 31, y: 5)); ear2.addLine(to: CGPoint(x: 38, y: 13)); ear2.addLine(to: CGPoint(x: 41, y: 3)); ear2.closeSubpath()
        ctx.setFillColor(amberCol); ctx.addPath(ear2); ctx.drawPath(using: .fillStroke)

        // Glowing underside repulsors
        ctx.setFillColor(cyanCol)
        ctx.fillEllipse(in: CGRect(x: -28, y: -11.5, width: 22, height: 5.5))
        ctx.setFillColor(roseCol)
        ctx.fillEllipse(in: CGRect(x: 8, y: -11.0, width: 22, height: 5.5))
        ctx.setFillColor(NSColor.white.cgColor)
        ctx.fillEllipse(in: CGRect(x: -22, y: -10.0, width: 10, height: 2.5))
        ctx.fillEllipse(in: CGRect(x: 14, y: -9.5, width: 10, height: 2.5))

        ctx.restoreGState()
    }

    // Hand-wound illustrated wool yarn ball with 3 overlapping directional strand bands
    private func drawYarnBall(ctx: CGContext, x: CGFloat, y: CGFloat, scale: CGFloat, sqX: CGFloat, sqY: CGFloat, deg: CGFloat,
                              base: NSColor, groove: NSColor, sheen: NSColor) {
        let r: CGFloat = 13.5
        ctx.saveGState()
        ctx.translateBy(x: x, y: y)
        ctx.rotate(by: -deg * .pi / 180.0)
        ctx.scaleBy(x: scale * sqX, y: scale * sqY)

        let circle = CGPath(ellipseIn: CGRect(x: -r, y: -r, width: r * 2, height: r * 2), transform: nil)
        ctx.setFillColor(base.cgColor)
        ctx.addPath(circle)
        ctx.fillPath()

        ctx.saveGState()
        ctx.addPath(circle)
        ctx.clip()

        ctx.setLineCap(.round)
        // Band 1
        ctx.setStrokeColor(groove.cgColor)
        ctx.setLineWidth(1.3)
        for dy in [-3.0, 2.0] as [CGFloat] {
            ctx.move(to: CGPoint(x: -14, y: -8 + dy))
            ctx.addQuadCurve(to: CGPoint(x: 14, y: 10 + dy), control: CGPoint(x: 0, y: -1 + dy))
            ctx.strokePath()
        }
        // Band 2
        for dy in [-2.0, 3.0] as [CGFloat] {
            ctx.move(to: CGPoint(x: -13, y: 8 + dy))
            ctx.addQuadCurve(to: CGPoint(x: 13, y: -9 + dy), control: CGPoint(x: -1, y: 3 + dy))
            ctx.strokePath()
        }
        // Highlight sheen
        ctx.setStrokeColor(sheen.cgColor)
        ctx.setLineWidth(1.0)
        ctx.move(to: CGPoint(x: -11, y: 6))
        ctx.addQuadCurve(to: CGPoint(x: 10, y: -9), control: CGPoint(x: -1, y: 2))
        ctx.strokePath()
        ctx.setFillColor(NSColor(calibratedWhite: 1.0, alpha: 0.55).cgColor)
        ctx.fillEllipse(in: CGRect(x: -7.5, y: 3.5, width: 6.0, height: 3.6))
        ctx.restoreGState()

        ctx.setStrokeColor(NSColor(calibratedRed: 0.15, green: 0.10, blue: 0.29, alpha: 1.0).cgColor)
        ctx.setLineWidth(2.0)
        ctx.addPath(circle)
        ctx.strokePath()
        ctx.restoreGState()
    }

    private func drawDuoEffects(ctx: CGContext) {
        guard let p0 = slotCenter(forPet: 0), let p1 = slotCenter(forPet: 1) else { return }
        let midX = (p0.x + p1.x) * 0.5
        let midY = (p0.y + p1.y) * 0.5

        if duoNapActive {
            let phase = duoNapAge
            ctx.saveGState()
            for k in 0..<3 {
                let ph = (phase * 0.45 + Double(k) * 0.33).truncatingRemainder(dividingBy: 1.0)
                let zx = midX + CGFloat(k - 1) * 18 + CGFloat(sin(ph * 5)) * 4
                let zy = midY + 46 + CGFloat(ph * 36)
                let attrs: [NSAttributedString.Key: Any] = [
                    .font: NSFont.boldSystemFont(ofSize: 12 + CGFloat(k) * 2),
                    .foregroundColor: NSColor(calibratedRed: 0.82, green: 0.90, blue: 1.0, alpha: CGFloat(1.0 - ph))
                ]
                NSString(string: "z").draw(at: CGPoint(x: zx, y: zy), withAttributes: attrs)
            }
            ctx.restoreGState()
            return
        }

        guard duoKind != 0 else { return }
        let age = duoAge
        let dur = duoDuration

        if duoKind == 1 && age >= 1.25 && age <= 2.35 {
            let t = (age - 1.25) / 1.10
            let alpha = CGFloat(max(0, 1.0 - t))
            ctx.saveGState()
            ctx.setAlpha(alpha)
            for k in 0..<6 {
                let a = Double(k) * .pi / 3.0 + age * 2.0
                let d = CGFloat(10 + 34 * t)
                let col: NSColor = (k % 2 == 0) ? NSColor(calibratedRed: 0.78, green: 0.58, blue: 1.0, alpha: 1)
                                                : NSColor(calibratedRed: 1.0, green: 0.88, blue: 0.48, alpha: 1)
                drawStar(ctx: ctx, x: p1.x - 10 + cos(CGFloat(a)) * d, y: p1.y + 42 + sin(CGFloat(a)) * d,
                         r: 6.5 * alpha, deg: CGFloat(age * 160), color: col)
            }
            ctx.restoreGState()
        } else if duoKind == 2 {
            let env = CGFloat(min(1, age / 0.6) * min(1, (dur - age) / 0.6))
            let cx = midX + CGFloat(sin(age * 2.5)) * 32
            let cy = midY + 58 + CGFloat(sin(age * 5.0)) * 10
            ctx.saveGState()
            ctx.setAlpha(env)
            ctx.setStrokeColor(NSColor(calibratedRed: 0.45, green: 0.96, blue: 0.92, alpha: 0.75).cgColor)
            ctx.setLineWidth(2.0)
            ctx.strokeEllipse(in: CGRect(x: cx - 22, y: cy - 22, width: 44, height: 14))
            drawStar(ctx: ctx, x: cx, y: cy + 4, r: 13, deg: CGFloat(age * 35),
                     color: NSColor(calibratedRed: 0.58, green: 1.0, blue: 0.86, alpha: 0.95))
            ctx.restoreGState()
        } else if duoKind == 3 {
            let go = age >= 0.45 && age <= 2.05
            let back = age >= 2.25 && age <= 3.85
            if go || back {
                let u = go ? (age - 0.45) / 1.60 : (age - 2.25) / 1.60
                let sx = go ? p0.x : p1.x
                let ex = go ? p1.x : p0.x
                let fx = sx + (ex - sx) * CGFloat(u)
                let fy = midY + 14 + CGFloat(sin(u * .pi)) * 74
                // Draw cute little spinning starlight dried fish!
                ctx.saveGState()
                ctx.translateBy(x: fx, y: fy)
                ctx.rotate(by: CGFloat(age * (go ? -5.0 : 5.0)))
                let fishCol = back ? NSColor(calibratedRed: 0.65, green: 1.0, blue: 0.88, alpha: 1)
                                   : NSColor(calibratedRed: 1.0, green: 0.80, blue: 0.36, alpha: 1)
                let body = CGMutablePath()
                body.addEllipse(in: CGRect(x: -10, y: -5.5, width: 18, height: 11))
                body.move(to: CGPoint(x: -8, y: 0))
                body.addLine(to: CGPoint(x: -16, y: 6))
                body.addLine(to: CGPoint(x: -16, y: -6))
                body.closeSubpath()
                ctx.setFillColor(fishCol.cgColor)
                ctx.setStrokeColor(NSColor(calibratedRed: 0.25, green: 0.16, blue: 0.35, alpha: 1).cgColor)
                ctx.setLineWidth(1.5)
                ctx.addPath(body)
                ctx.drawPath(using: .fillStroke)
                ctx.restoreGState()
            } else if duoFumble && age > 3.85 {
                for k in 0..<3 {
                    let a = age * 6.0 + Double(k) * 2.094
                    drawStar(ctx: ctx, x: p0.x + CGFloat(cos(a)) * 24, y: p0.y + 60 + CGFloat(sin(a)) * 7,
                             r: 5.5, deg: CGFloat(age * 180),
                             color: NSColor(calibratedRed: 1.0, green: 0.90, blue: 0.45, alpha: 1))
                }
            }
        } else if duoKind == 5 && age >= 0.70 && age <= 2.30 {
            let t = (age - 0.70) / 1.60
            let alpha = CGFloat(max(0, 1.0 - t))
            ctx.saveGState()
            ctx.setAlpha(alpha)
            ctx.setStrokeColor(NSColor(calibratedRed: 0.56, green: 0.98, blue: 0.88, alpha: alpha).cgColor)
            ctx.setLineWidth(2.4)
            let rr = CGFloat(10 + 46 * t)
            ctx.strokeEllipse(in: CGRect(x: midX - rr, y: midY + 12 - rr, width: rr * 2, height: rr * 2))
            for k in 0..<8 {
                let a = Double(k) * .pi / 4.0 + age * 1.4
                let d = CGFloat(12 + 42 * t)
                let col: NSColor = (k % 3 == 0) ? NSColor(calibratedRed: 0.58, green: 1.0, blue: 0.86, alpha: 1)
                    : (k % 3 == 1 ? NSColor(calibratedRed: 0.78, green: 0.58, blue: 1.0, alpha: 1)
                                  : NSColor(calibratedRed: 1.0, green: 0.88, blue: 0.48, alpha: 1))
                drawStar(ctx: ctx, x: midX + cos(CGFloat(a)) * d, y: midY + 12 + sin(CGFloat(a)) * d,
                         r: 7.0 * alpha, deg: CGFloat(age * 150), color: col)
            }
            ctx.restoreGState()
        }
    }

    private func drawSoloEffects(ctx: CGContext, isBackLayer: Bool) {
        guard soloKind != 0, soloPet >= 0, let p = slotCenter(forPet: soloPet) else { return }
        let age = soloAge
        let dur = soloDuration

        let cyanCol = NSColor(calibratedRed: 0.49, green: 0.83, blue: 0.99, alpha: 1)
        let roseCol = NSColor(calibratedRed: 0.96, green: 0.45, blue: 0.71, alpha: 1)
        let amberCol = NSColor(calibratedRed: 0.98, green: 0.75, blue: 0.14, alpha: 1)
        let violetCol = NSColor(calibratedRed: 0.55, green: 0.49, blue: 1.0, alpha: 1)

        if soloKind == 1 {
            // DELUXE HOVERBOARD 360 KICKFLIP (boot-locked in AppKit Y-up!)
            let summon = smooth01(age / 0.28)
            let fadeOut = smooth01((dur - age) / 0.45)
            let env = CGFloat(summon * fadeOut)
            guard env > 0.01 else { return }

            let flipT = clamp01((age - 0.48) / 1.16)
            let flipEase = flipT * flipT * (3.0 - 2.0 * flipT)
            let off = petOffsets[soloPet]
            let angDeg = petAngles[soloPet]
            let angRad = -angDeg * .pi / 180.0
            let bodyX = p.x + off.x
            let bodyY = p.y - off.y

            // Rotate Hakimi's local boot vector (0, -76) around her center so board orbits glued to boots!
            let kickGap = (flipT > 0 && flipT < 1) ? CGFloat(sin(flipT * .pi) * 10.0) : 0
            let localDown: CGFloat = -(76.0 + kickGap)
            let bx = bodyX - sin(angRad) * localDown
            let by = bodyY + cos(angRad) * localDown
            let groundY = p.y - 78
            let rollY = CGFloat((flipT > 0 && flipT < 1) ? (0.58 + 0.42 * abs(cos(flipT * .pi * 2.0))) : 1.0)
            let boardScale = CGFloat(1.06 * (0.48 + 0.52 * summon) * (0.88 + 0.12 * fadeOut))
            let flameScale = CGFloat((0.78 + 0.22 * sin(age * 34.0)) * (1.0 + 0.75 * bell((age - 0.42) / 1.34)))

            ctx.saveGState()
            ctx.setAlpha(env)
            if isBackLayer {
                // Ground shockwaves
                let takeT = (age - 0.40) / 0.68
                if takeT > 0 && takeT < 1 {
                    ctx.setStrokeColor(cyanCol.withAlphaComponent(CGFloat(1.0 - takeT)).cgColor)
                    ctx.setLineWidth(2.2)
                    let rx = CGFloat(20 + 62 * takeT), ry = CGFloat(6 + 16 * takeT)
                    ctx.strokeEllipse(in: CGRect(x: p.x - rx, y: groundY - ry, width: rx * 2, height: ry * 2))
                }
                let landT = (age - 1.74) / 0.72
                if landT > 0 && landT < 1 {
                    ctx.setStrokeColor(amberCol.withAlphaComponent(CGFloat(1.0 - landT)).cgColor)
                    ctx.setLineWidth(2.2)
                    let rx = CGFloat(22 + 66 * landT), ry = CGFloat(6 + 17 * landT)
                    ctx.strokeEllipse(in: CGRect(x: bodyX - rx, y: groundY - ry, width: rx * 2, height: ry * 2))
                }
                // Sweeping 360° triple-color neon plasma arc outside her silhouette
                if age >= 0.44 && age <= 2.05 {
                    let trailFade = age < 1.68 ? 1.0 : 1.0 - smooth01((age - 1.68) / 0.37)
                    let rx: CGFloat = 82, ry: CGFloat = 78
                    let headRad = atan2(by - bodyY, bx - bodyX)
                    let arcSpan = CGFloat(min(.pi * 1.45, flipEase * 2.0 * .pi))
                    if arcSpan > 0.08 && trailFade > 0.02 {
                        let segs = 16
                        ctx.setLineCap(.round)
                        for s in 0..<segs {
                            let f0 = CGFloat(s) / CGFloat(segs)
                            let f1 = CGFloat(s + 1) / CGFloat(segs)
                            let a0 = headRad + f0 * arcSpan
                            let a1 = headRad + f1 * arcSpan
                            let op = CGFloat((1.0 - Double(f0)) * 0.85 * trailFade)
                            ctx.setStrokeColor(cyanCol.withAlphaComponent(op).cgColor)
                            ctx.setLineWidth(3.4)
                            ctx.move(to: CGPoint(x: bodyX + cos(a0) * rx, y: bodyY + sin(a0) * ry))
                            ctx.addLine(to: CGPoint(x: bodyX + cos(a1) * rx, y: bodyY + sin(a1) * ry))
                            ctx.strokePath()
                            ctx.setStrokeColor(roseCol.withAlphaComponent(op * 0.85).cgColor)
                            ctx.setLineWidth(2.4)
                            ctx.move(to: CGPoint(x: bodyX + cos(a0) * (rx + 6), y: bodyY + sin(a0) * (ry + 5)))
                            ctx.addLine(to: CGPoint(x: bodyX + cos(a1) * (rx + 6), y: bodyY + sin(a1) * (ry + 5)))
                            ctx.strokePath()
                        }
                    }
                }
                drawCyberBoard(ctx: ctx, x: bx, y: by, scale: boardScale, rollY: rollY, deg: angDeg, flameScale: flameScale)
            } else {
                // Touchdown celebratory radial heterochromia starburst!
                let landT = (age - 1.74) / 0.82
                if landT > 0 && landT < 1 {
                    let fade = CGFloat(1.0 - landT)
                    for k in 0..<8 {
                        let a = Double(k) * (.pi / 7.0)
                        let dist = CGFloat(34 + 48 * landT)
                        let col = (k % 3 == 0) ? roseCol : (k % 3 == 1 ? amberCol : cyanCol)
                        drawStar(ctx: ctx, x: bodyX + cos(CGFloat(a)) * dist, y: groundY + sin(CGFloat(a)) * dist * 0.7,
                                 r: 5.8 * fade, deg: CGFloat(age * 160), color: col.withAlphaComponent(fade))
                    }
                }
            }
            ctx.restoreGState()
            return
        }

        if soloKind == 2 {
            // DELUXE 3D ZERO-G YARN BALL JUGGLE + AHOGE BOOP!
            let summon = smooth01(age / 0.45)
            let fadeOut = smooth01((dur - age) / 0.55)
            let env = CGFloat(summon * fadeOut)
            guard env > 0.01 else { return }

            let orbitBlend = smooth01((age - 2.15) / 0.42) * (1.0 - smooth01((age - 3.32) / 0.28))
            let finaleBlend = smooth01((age - 3.32) / 0.25)
            let ringY = p.y - 6
            let ringTiltRad = CGFloat((11.0 - 3.5 * sin(age * 2.2)) * .pi / 180.0)
            let ringCos = cos(ringTiltRad), ringSin = sin(ringTiltRad)

            ctx.saveGState()
            ctx.setAlpha(env)

            // Split 3D tilted anti-gravity ring (top/back half in back layer, bottom/front half in front layer)
            let ringAlpha = CGFloat((0.66 + 0.30 * orbitBlend) * (1.0 - 0.60 * finaleBlend))
            if ringAlpha > 0.02 {
                ctx.saveGState()
                ctx.translateBy(x: p.x, y: ringY)
                ctx.rotate(by: ringTiltRad)
                ctx.setStrokeColor(cyanCol.withAlphaComponent(ringAlpha).cgColor)
                ctx.setLineWidth(2.0)
                let startA: CGFloat = isBackLayer ? 0 : .pi
                let endA: CGFloat = isBackLayer ? .pi : .pi * 2
                let rx: CGFloat = CGFloat(86 * (0.4 + 0.6 * summon))
                let ry: CGFloat = CGFloat(24 * (0.4 + 0.6 * summon))
                ctx.saveGState()
                ctx.scaleBy(x: 1.0, y: ry / max(1, rx))
                ctx.addArc(center: .zero, radius: rx, startAngle: startA, endAngle: endA, clockwise: false)
                ctx.strokePath()
                ctx.restoreGState()
                ctx.restoreGState()
            }

            let bases = [roseCol, amberCol, violetCol]
            let grooves = [
                NSColor(calibratedRed: 0.62, green: 0.09, blue: 0.30, alpha: 0.72),
                NSColor(calibratedRed: 0.70, green: 0.33, blue: 0.04, alpha: 0.72),
                NSColor(calibratedRed: 0.30, green: 0.11, blue: 0.58, alpha: 0.72)
            ]
            let sheens = [
                NSColor(calibratedRed: 1.0, green: 0.90, blue: 0.96, alpha: 0.85),
                NSColor(calibratedRed: 1.0, green: 0.97, blue: 0.82, alpha: 0.85),
                NSColor(calibratedRed: 0.93, green: 0.91, blue: 1.0, alpha: 0.85)
            ]

            for k in 0..<3 {
                let jugPhase = age * 3.15 + Double(k) * (Double.pi * 2.0 / 3.0)
                let jx = p.x + CGFloat(cos(jugPhase)) * 76
                let jy = p.y + 34 + CGFloat(sin(jugPhase)) * 62

                let orbPhase = age * 4.0 + Double(k) * (Double.pi * 2.0 / 3.0)
                let olx = CGFloat(cos(orbPhase)) * 88
                let oly = -CGFloat(sin(orbPhase)) * 25
                let ox = p.x + olx * ringCos - oly * ringSin
                let oy = ringY + olx * ringSin + oly * ringCos
                let oDepth = sin(orbPhase) // > 0 front, < 0 behind Hakimi!

                var bx = jx + (ox - jx) * CGFloat(orbitBlend)
                var by = jy + (oy - jy) * CGFloat(orbitBlend)
                var depth = 0.55 + (oDepth - 0.55) * orbitBlend
                var ballAlpha: CGFloat = 1.0
                var sqX: CGFloat = 1.0, sqY: CGFloat = 1.0

                if finaleBlend > 0.001 {
                    if k == 1 {
                        let toHead = CGFloat(smooth01((age - 3.32) / 0.24))
                        let boopAge = age - 3.58
                        let headY = p.y + 82
                        let tx = p.x + (boopAge > 0 ? CGFloat(min(1.0, boopAge / 0.85) * 40.0) : 0)
                        var ty = headY
                        if boopAge > 0 && boopAge < 0.72 {
                            ty = headY + CGFloat(sin((boopAge / 0.72) * .pi) * 34.0)
                        } else if boopAge >= 0.72 {
                            ty = headY + CGFloat(sin(clamp01((boopAge - 0.72) / 0.65) * .pi) * 12.0)
                        }
                        let impact = CGFloat(bell((age - 3.56) / 0.16))
                        sqX = 1.0 + 0.28 * impact
                        sqY = 1.0 - 0.26 * impact
                        bx = bx + (tx - bx) * toHead
                        by = by + (ty - by) * toHead
                        depth = 1.0
                    } else {
                        let disp = CGFloat(smooth01((age - 3.35) / 0.58))
                        let side: CGFloat = (k == 0 ? -1.0 : 1.0)
                        let fx = p.x + side * (78 + disp * 24)
                        let fy = p.y + 34 + disp * 16
                        let blendF = CGFloat(smooth01((age - 3.32) / 0.28))
                        bx = bx + (fx - bx) * blendF
                        by = by + (fy - by) * blendF
                        ballAlpha = 1.0 - disp
                    }
                }

                let belongsToBack = depth < -0.05
                if belongsToBack != isBackLayer || ballAlpha <= 0.02 { continue }

                let dScale = CGFloat((0.80 + 0.26 * clamp01((depth + 1.0) * 0.5)) * (0.45 + 0.55 * summon))
                let spinDeg = CGFloat((age * (k == 1 ? -235.0 : 210.0) + Double(k) * 95.0).truncatingRemainder(dividingBy: 360.0))

                ctx.saveGState()
                ctx.setAlpha(env * ballAlpha * (belongsToBack ? 0.84 : 1.0))
                // Curling loose yarn tail
                let tailDir: CGFloat = (k == 0 ? -1.0 : 1.0)
                ctx.setLineCap(.round)
                var prev = CGPoint(x: bx, y: by)
                for seg in 1...5 {
                    let u = CGFloat(seg) / 5.0
                    let tx = bx + tailDir * u * 24 * dScale
                    let ty = by - (3 * u + CGFloat(sin(age * 11 - Double(u) * 4.5 + Double(k) * 2)) * 5 * u) * dScale
                    let cur = CGPoint(x: tx, y: ty)
                    ctx.setStrokeColor(NSColor(calibratedRed: 0.15, green: 0.10, blue: 0.29, alpha: 0.85 * (1 - u * 0.65)).cgColor)
                    ctx.setLineWidth(3.4); ctx.move(to: prev); ctx.addLine(to: cur); ctx.strokePath()
                    ctx.setStrokeColor(bases[k].withAlphaComponent(0.95 * (1 - u * 0.65)).cgColor)
                    ctx.setLineWidth(2.0); ctx.move(to: prev); ctx.addLine(to: cur); ctx.strokePath()
                    prev = cur
                }
                drawYarnBall(ctx: ctx, x: bx, y: by, scale: dScale, sqX: sqX, sqY: sqY, deg: spinDeg,
                             base: bases[k], groove: grooves[k], sheen: sheens[k])
                ctx.restoreGState()
            }

            // Comic ahoge boop starburst on front layer
            if !isBackLayer {
                let boopBurst = (age - 3.54) / 0.68
                if boopBurst > 0 && boopBurst < 1 {
                    let fade = CGFloat(1.0 - boopBurst)
                    let cx = p.x, cy = p.y + 82
                    for s in 0..<8 {
                        let a = 0.08 + Double(s) * (.pi * 0.84 / 7.0)
                        let dist = CGFloat(16 + 38 * boopBurst)
                        let col = (s % 3 == 0) ? amberCol : (s % 3 == 1 ? roseCol : cyanCol)
                        drawStar(ctx: ctx, x: cx + cos(CGFloat(a)) * dist, y: cy + sin(CGFloat(a)) * dist,
                                 r: 5.5 * fade, deg: CGFloat(age * 160), color: col.withAlphaComponent(fade))
                    }
                }
            }
            ctx.restoreGState()
            return
        }

        // Remaining solo actions (3..6) render cleanly on front layer
        guard !isBackLayer else { return }
        let env = CGFloat(min(1, age / 0.4) * min(1, (dur - age) / 0.45))
        guard env > 0.01 else { return }

        ctx.saveGState()
        ctx.setAlpha(env)
        if soloKind == 3 {
            // Astra: Pocket nebula summon
            let nx = p.x - 26
            let ny = p.y + 18 + CGFloat(sin(age * 2.6)) * 4
            ctx.setStrokeColor(NSColor(calibratedRed: 0.78, green: 0.58, blue: 1.0, alpha: 0.9).cgColor)
            ctx.setLineWidth(1.8)
            ctx.strokeEllipse(in: CGRect(x: nx - 22, y: ny - 9, width: 44, height: 18))
            drawStar(ctx: ctx, x: nx, y: ny, r: 7.5, deg: CGFloat(age * 60),
                     color: NSColor(calibratedRed: 1.0, green: 0.88, blue: 0.52, alpha: 1))
            for k in 0..<3 {
                let a = age * 2.2 + Double(k) * 2.094
                drawStar(ctx: ctx, x: nx + CGFloat(cos(a)) * 18, y: ny + CGFloat(sin(a)) * 8,
                         r: 4.0, deg: CGFloat(age * 90),
                         color: NSColor(calibratedRed: 0.58, green: 1.0, blue: 0.86, alpha: 1))
            }
        } else if soloKind == 4 {
            // Astra: Dragon-horn static sneeze (FIXED AppKit Y-up angle: sprays UP-LEFT!)
            if age >= 0.15 && age < 1.35 {
                let build = CGFloat(bell((age - 0.15) / 1.15))
                let hx = p.x, hy = p.y + 48
                let j = CGFloat(sin(age * 46.0) * 4.0)
                ctx.setLineWidth(1.8)
                ctx.setStrokeColor(violetCol.withAlphaComponent(build).cgColor)
                ctx.move(to: CGPoint(x: hx - 18, y: hy - 2))
                ctx.addLine(to: CGPoint(x: hx - 10, y: hy + 6 + j))
                ctx.addLine(to: CGPoint(x: hx - 3, y: hy + 1))
                ctx.strokePath()
                ctx.setStrokeColor(amberCol.withAlphaComponent(build).cgColor)
                ctx.move(to: CGPoint(x: hx + 18, y: hy - 2))
                ctx.addLine(to: CGPoint(x: hx + 10, y: hy + 7 - j))
                ctx.addLine(to: CGPoint(x: hx + 4, y: hy + 2))
                ctx.strokePath()
            }
            if age >= 1.28 {
                let t = min(1, (age - 1.28) / 1.15)
                let fade = CGFloat(1.0 - t)
                for k in 0..<7 {
                    let a = 2.65 - Double(k) * 0.42 // AppKit Y-up: arches UPWARD cleanly!
                    let d = CGFloat(12 + 44 * t)
                    let col: NSColor = (k % 3 == 0) ? NSColor(calibratedRed: 0.58, green: 1.0, blue: 0.86, alpha: fade)
                        : (k % 3 == 1 ? violetCol.withAlphaComponent(fade) : amberCol.withAlphaComponent(fade))
                    drawStar(ctx: ctx, x: p.x - 8 + CGFloat(cos(a)) * d,
                             y: p.y + 24 + CGFloat(sin(a)) * d - CGFloat(12 * t * t),
                             r: 5.4 * fade, deg: CGFloat(age * 160), color: col)
                }
            }
        } else if soloKind == 5 {
            // Qwen: Hand-shaken boba tea cup with dark pearls & straw!
            let sh = CGFloat(sin(age * 22.0) * bell((age - 0.35) / 2.40))
            let cx = p.x - 24 + 5.5 * sh
            let cy = p.y + 8 + 4.0 * abs(sh)
            ctx.saveGState()
            ctx.translateBy(x: cx, y: cy)
            ctx.rotate(by: -14.0 * sh * .pi / 180.0)
            // Pink straw
            ctx.setStrokeColor(roseCol.cgColor); ctx.setLineWidth(2.4)
            ctx.move(to: CGPoint(x: 0, y: 8)); ctx.addLine(to: CGPoint(x: 3, y: 20)); ctx.strokePath()
            // Milk tea cup body
            let cup = CGMutablePath()
            cup.move(to: CGPoint(x: -9, y: 11)); cup.addLine(to: CGPoint(x: 9, y: 11))
            cup.addLine(to: CGPoint(x: 6.5, y: -11)); cup.addLine(to: CGPoint(x: -6.5, y: -11)); cup.closeSubpath()
            ctx.setFillColor(NSColor(calibratedRed: 0.90, green: 0.71, blue: 0.49, alpha: 0.96).cgColor)
            ctx.setStrokeColor(NSColor(calibratedRed: 0.48, green: 0.29, blue: 0.16, alpha: 1.0).cgColor)
            ctx.setLineWidth(1.5)
            ctx.addPath(cup); ctx.drawPath(using: .fillStroke)
            // Boba pearls at cup bottom
            ctx.setFillColor(NSColor(calibratedRed: 0.24, green: 0.14, blue: 0.09, alpha: 0.95).cgColor)
            ctx.fillEllipse(in: CGRect(x: -5.5, y: -9.5, width: 4, height: 4))
            ctx.fillEllipse(in: CGRect(x: -1.5, y: -10.0, width: 4, height: 4))
            ctx.fillEllipse(in: CGRect(x: 2.2, y: -9.0, width: 3.8, height: 3.8))
            ctx.restoreGState()
        } else if soloKind == 6 {
            // Qwen: Unfolding golden silk fan flourish!
            let fx = p.x - 22
            let fy = p.y - 4
            let waveRad = CGFloat((-18.0 + 26.0 * sin(age * 4.2)) * .pi / 180.0)
            ctx.saveGState()
            ctx.translateBy(x: fx, y: fy)
            ctx.rotate(by: -waveRad)
            let fan = CGMutablePath()
            fan.move(to: .zero)
            fan.addArc(center: .zero, radius: 26, startAngle: .pi * 0.22, endAngle: .pi * 0.78, clockwise: false)
            fan.closeSubpath()
            ctx.setFillColor(NSColor(calibratedRed: 1.0, green: 0.94, blue: 0.76, alpha: 0.92).cgColor)
            ctx.setStrokeColor(NSColor(calibratedRed: 0.79, green: 0.57, blue: 0.22, alpha: 0.95).cgColor)
            ctx.setLineWidth(1.4)
            ctx.addPath(fan); ctx.drawPath(using: .fillStroke)
            ctx.restoreGState()
            for k in 0..<4 {
                let ph = (age * 0.95 + Double(k) * 0.25).truncatingRemainder(dividingBy: 1.0)
                let sx = fx - 12 - CGFloat(ph * 26)
                let sy = fy + 16 + CGFloat(ph * 18) + CGFloat(sin(ph * 6 + Double(k)) * 4)
                drawStar(ctx: ctx, x: sx, y: sy, r: CGFloat(4.5 * (1 - ph * 0.7)), deg: CGFloat(age * 90), color: amberCol)
            }
        }
        ctx.restoreGState()
    }

    private func drawCodexPill(ctx: CGContext, anchorX: CGFloat, text: String, tone: Int) {
        let lSize = logicalSize
        let font = NSFont.monospacedDigitSystemFont(ofSize: 10.5, weight: .semibold)
        let attrs: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: NSColor(calibratedWhite: 0.96, alpha: 1.0)
        ]
        let ns = NSString(string: text)
        let sz = ns.size(withAttributes: attrs)
        let pw = min(lSize.width - 12, max(92, ceil(sz.width) + 28))
        let ph: CGFloat = 21
        let px = max(6, min(lSize.width - pw - 6, anchorX - pw * 0.5))
        let py: CGFloat = 5
        let rect = CGRect(x: px, y: py, width: pw, height: ph)
        lastCodexPillRect = rect

        let bg: NSColor
        let border: NSColor
        let dot: NSColor
        switch tone {
        case 1:
            bg = NSColor(calibratedRed: 0.06, green: 0.19, blue: 0.20, alpha: 0.92)
            border = NSColor(calibratedRed: 0.36, green: 0.96, blue: 0.80, alpha: 0.90)
            dot = NSColor(calibratedRed: 0.36, green: 0.98, blue: 0.78, alpha: 1.0)
        case 2:
            bg = NSColor(calibratedRed: 0.22, green: 0.14, blue: 0.08, alpha: 0.92)
            border = NSColor(calibratedRed: 1.0, green: 0.78, blue: 0.36, alpha: 0.90)
            dot = NSColor(calibratedRed: 1.0, green: 0.80, blue: 0.36, alpha: 1.0)
        case 3:
            bg = NSColor(calibratedRed: 0.24, green: 0.09, blue: 0.14, alpha: 0.92)
            border = NSColor(calibratedRed: 1.0, green: 0.50, blue: 0.52, alpha: 0.90)
            dot = NSColor(calibratedRed: 1.0, green: 0.48, blue: 0.50, alpha: 1.0)
        default:
            bg = NSColor(calibratedRed: 0.08, green: 0.14, blue: 0.20, alpha: 0.90)
            border = NSColor(calibratedRed: 0.48, green: 0.86, blue: 0.84, alpha: 0.78)
            dot = NSColor(calibratedRed: 0.52, green: 0.94, blue: 0.88, alpha: 1.0)
        }

        ctx.saveGState()
        let path = NSBezierPath(roundedRect: rect, xRadius: ph * 0.5, yRadius: ph * 0.5)
        bg.setFill()
        path.fill()
        border.setStroke()
        path.lineWidth = 1.15
        path.stroke()

        ctx.setFillColor(dot.cgColor)
        ctx.fillEllipse(in: CGRect(x: px + 8, y: py + (ph - 6) * 0.5, width: 6, height: 6))

        let textX = px + 18
        let textY = py + (ph - ceil(sz.height)) * 0.5 - 0.5
        ns.draw(in: CGRect(x: textX, y: textY, width: pw - 24, height: ceil(sz.height) + 2), withAttributes: attrs)
        ctx.restoreGState()
    }

    private func drawBubble(ctx: CGContext, text: String, speaker: Int, alpha: CGFloat, isAlert: Bool) {
        let lSize = logicalSize
        let font = NSFont.systemFont(ofSize: 12.5, weight: .medium)
        let pStyle = NSMutableParagraphStyle()
        pStyle.alignment = .center
        let attrs: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: NSColor(calibratedWhite: 0.97, alpha: 1.0),
            .paragraphStyle: pStyle
        ]
        let ns = NSString(string: text)
        let maxW = min(lSize.width - 16, 300)
        let textRect = ns.boundingRect(with: CGSize(width: maxW - 22, height: 92),
                                       options: [.usesLineFragmentOrigin, .usesFontLeading], attributes: attrs)
        let bw = min(maxW, max(96, ceil(textRect.width) + 24))
        let bh = max(32, ceil(textRect.height) + 14)

        let anchorX = slotCenter(forPet: speaker)?.x ?? (lSize.width * 0.5)
        let bx = max(8, min(lSize.width - bw - 8, anchorX - bw * 0.5))
        let by = lSize.height - bh - 8
        let rect = CGRect(x: bx, y: by, width: bw, height: bh)
        lastBubbleRect = rect

        ctx.saveGState()
        ctx.setAlpha(alpha)
        let bg: NSColor
        let border: NSColor
        if isAlert {
            bg = NSColor(calibratedRed: 0.22, green: 0.14, blue: 0.30, alpha: 0.95)
            border = NSColor(calibratedRed: 1.0, green: 0.80, blue: 0.45, alpha: 0.95)
        } else if speaker == 1 {
            bg = NSColor(calibratedRed: 0.08, green: 0.17, blue: 0.21, alpha: 0.94)
            border = NSColor(calibratedRed: 0.44, green: 0.85, blue: 0.80, alpha: 0.85)
        } else if speaker == 2 {
            bg = NSColor(calibratedRed: 0.08, green: 0.14, blue: 0.23, alpha: 0.94)
            border = NSColor(calibratedRed: 0.48, green: 0.77, blue: 1.0, alpha: 0.85)
        } else {
            bg = NSColor(calibratedRed: 0.12, green: 0.10, blue: 0.20, alpha: 0.94)
            border = NSColor(calibratedRed: 0.71, green: 0.60, blue: 1.0, alpha: 0.85)
        }

        let path = NSBezierPath(roundedRect: rect, xRadius: 12, yRadius: 12)
        bg.setFill()
        path.fill()
        border.setStroke()
        path.lineWidth = 1.3
        path.stroke()

        let textH = ceil(textRect.height)
        let ty = by + max(4, (bh - textH) * 0.5 - 1)
        ns.draw(in: CGRect(x: bx + 11, y: ty, width: bw - 22, height: textH + 2), withAttributes: attrs)
        ctx.restoreGState()
    }

    private func logicalPoint(from event: NSEvent) -> CGPoint {
        let raw = convert(event.locationInWindow, from: nil)
        let s = max(0.5, viewScale)
        return CGPoint(x: raw.x / s, y: raw.y / s)
    }

    override func mouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control) {
            rightMouseDown(with: event)
            return
        }
        controller?.handleMouseDown(panelIndex: panelIndex, event: event, viewPoint: logicalPoint(from: event))
    }
    override func mouseDragged(with event: NSEvent) {
        controller?.handleMouseDragged(panelIndex: panelIndex, event: event)
    }
    override func mouseUp(with event: NSEvent) {
        controller?.handleMouseUp(panelIndex: panelIndex, event: event, viewPoint: logicalPoint(from: event))
    }
    override func rightMouseDown(with event: NSEvent) {
        if let menu = controller?.buildContextMenu() {
            NSMenu.popUpContextMenu(menu, with: event, for: self)
        }
    }
}

final class PetAppController: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var panels: [NSPanel] = []
    private var stages: [PetStageView] = []
    private var statusItem: NSStatusItem!
    private var statusMenu: NSMenu!
    private var timer: Timer?
    private let sprites = SpriteStore()
    private let codexMonitor = CodexMonitor()
    private var codex = CodexSnapshot()
    private var lastCodexPollAt: Double = -100
    private var wasCodexBusy = false
    private var settings = MacPetSettings()
    private let settingsURL: URL

    private let startTime = CACurrentMediaTime()
    private var lastTickTime = CACurrentMediaTime()

    private var mode: String = "live" // live | working | low | empty | show
    private var showStartAt: Double = -100
    private var rhythmMode: Bool = false
    private var snowEndAt: Double = -100
    private var nextSnowAt: Double = 60

    private var tempPose: [String] = ["", "", ""]
    private var tempPoseUntil: [Double] = [0, 0, 0]
    private var lookTarget: [Int] = [-1, -1, -1]
    private var touchAt: [Double] = [-100, -100, -100]
    private var lastTouchPet: Int = -1
    private var samePetStreak: Int = 0
    private var bubbleUntil: Double = 0
    private var dizzyAt: Double = -100

    private var isDragging = false
    private var dragPanelIndex: Int = 0
    private var dragStartScreen: NSPoint = .zero
    private var dragStartOrigin: NSPoint = .zero
    private var dragStartAt: Double = 0
    private var lastDragX: CGFloat = 0
    private var dragDir: Int = 0
    private var shakeCount: Int = 0
    private var lastShakeAt: Double = -100
    private var scruffSaid = false
    private var downPetIdx: Int? = nil
    private var landAt: Double = -100
    private var cachedIdleSec: Double = 0
    private var lastIdleCheckAt: Double = -100

    private var duoKind: Int = 0
    private var duoStart: Double = -100
    private var duoDuration: Double = 0
    private var duoBeatFired = false
    private var duoFumble = false
    private var duoCycle = 0
    private var nextDuoAt: Double = 140
    private var duoNapActive = false
    private var duoNapManual = false
    private var duoNapStart: Double = -100

    private var soloPet: Int = -1
    private var soloKind: Int = 0
    private var soloStart: Double = -100
    private var soloDuration: Double = 0
    private var soloBeatFired = false
    private var soloCycle = 0
    private var nextSoloAt: Double = 75

    private var pomoEnd: Date? = nil
    private var pomoLabel: String = ""
    private var pomoAlertUntil: Date? = nil

    private var petVisible: [Bool] = [true, true, true]

    private let quips: [[String: [String]]] = [
        [ // Hakimi
            "fond": ["呼噜噜……这条鱼分你半条喵。", "再挠挠左耳，就一下喵。", "摸头可以，鱼干不松爪！"],
            "hiss": ["哈——！！手放开啦，本基米才是第一顺位喵！", "喂喂喂！当着我的面一直摸别人像话吗？！"],
            "happy": ["今天也是元气满满的反重力基米喵！", "摸摸蓝紫猫耳可以，不许偷吃盆里的小鱼干！"]
        ],
        [ // Astra
            "fond": ["摸到龙角啦，星星也跟着亮了一下。", "靠近点，分你一小片星光✧"],
            "shy": ["呜哇——角、角很敏感的啦！", "别一直戳龙角呀，星星都要掉下来了……"],
            "happy": ["星星收好啦，今天一起做点什么？", "哈基米管小鱼干，我管星星。"]
        ],
        [ // Qwen
            "fond": ["嗯哼，本小姐今天心情不错，赏你半杯烤珍珠奶茶～", "乖，再摸一下就请你喝全糖奶茶！"],
            "huff": ["哼！一直戳本小姐，奶茶都要洒啦！", "别闹啦，再戳不请你喝烤珍珠奶茶了哦～"],
            "happy": ["手打烤珍珠奶茶现煮好啦，休息一下吧～", "优雅的下午茶时间到啦✨"]
        ]
    ]

    private var isSplitActive: Bool {
        settings.splitMode && settings.displayMode != "solo"
    }

    #if OFFLINE_MODE
    private var codexSyncEnabled: Bool { false }
    #else
    private var codexSyncEnabled: Bool { settings.codexSync }
    #endif

    override init() {
        let appSup = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        #if OFFLINE_MODE
        let dir = appSup.appendingPathComponent("HakimiPetOffline", isDirectory: true)
        #else
        let dir = appSup.appendingPathComponent("HakimiPet", isDirectory: true)
        #endif
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        settingsURL = dir.appendingPathComponent("settings.json")
        #if !OFFLINE_MODE
        let legacyURL = appSup.appendingPathComponent("HakimiPetOffline/settings.json")
        if !FileManager.default.fileExists(atPath: settingsURL.path),
           FileManager.default.fileExists(atPath: legacyURL.path) {
            try? FileManager.default.copyItem(at: legacyURL, to: settingsURL)
        }
        #endif
        super.init()
        loadSettings()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Single-instance guard so double-clicking .app never spawns overlapping duplicates
        if let bid = Bundle.main.bundleIdentifier {
            let running = NSRunningApplication.runningApplications(withBundleIdentifier: bid)
            if running.count > 1 {
                NSApp.terminate(nil)
                return
            }
        }

        setupPanels()
        setupStatusBar()
        applyDisplayMode(preserveAnchor: false)
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleScreenParametersChanged),
            name: NSApplication.didChangeScreenParametersNotification,
            object: nil
        )
        #if OFFLINE_MODE
        say("✨ 哈基米 · Astra · 千问（macOS 离线纯玩版）报道！右键可切换自由拆分与互动哦～", speaker: 0, seconds: 5.5)
        #else
        say("✨ 哈基米 · Astra · 千问（macOS 在线版）报道！支持自由拆分与本地 Codex 状态联动哦～", speaker: 0, seconds: 5.5)
        if codexSyncEnabled {
            triggerCodexPoll(force: true)
        }
        #endif

        timer = Timer.scheduledTimer(withTimeInterval: 1.0 / 60.0, repeats: true) { [weak self] _ in
            self?.tick()
        }
        if let tm = timer {
            RunLoop.main.add(tm, forMode: .common)
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        timer?.invalidate()
        timer = nil
        NotificationCenter.default.removeObserver(self)
        saveSettings()
    }

    @objc private func handleScreenParametersChanged() {
        if isSplitActive {
            let podSz = splitPodSize()
            for i in 0..<3 where petVisible[i] {
                let clamped = clampOrigin(panels[i].frame.origin, size: podSz)
                panels[i].setFrameOrigin(clamped)
                settings.petX[i] = Double(clamped.x)
                settings.petY[i] = Double(clamped.y)
            }
        } else if !panels.isEmpty {
            let sz = panels[0].frame.size
            let clamped = clampOrigin(panels[0].frame.origin, size: sz)
            panels[0].setFrameOrigin(clamped)
            settings.x = Double(clamped.x)
            settings.y = Double(clamped.y)
        }
        saveSettings()
    }

    private func loadSettings() {
        guard let data = try? Data(contentsOf: settingsURL),
              var s = try? JSONDecoder().decode(MacPetSettings.self, from: data) else { return }
        if s.scale < 0.6 || s.scale > 1.6 { s.scale = 1.0 }
        if s.displayMode != "trio" && s.displayMode != "duo" && s.displayMode != "solo" { s.displayMode = "trio" }
        if s.activePet < 0 || s.activePet > 2 { s.activePet = 0 }
        while s.petCounts.count < 3 { s.petCounts.append(0) }
        while s.petX.count < 3 { s.petX.append(nil) }
        while s.petY.count < 3 { s.petY.append(nil) }
        settings = s
    }

    private func saveSettings() {
        if let data = try? JSONEncoder().encode(settings) {
            try? data.write(to: settingsURL)
        }
    }

    private func mergedWindowSize() -> NSSize {
        let count: CGFloat = settings.displayMode == "solo" ? 1 : (settings.displayMode == "duo" ? 2 : 3)
        let w = (count * 176 + 104) * CGFloat(settings.scale)
        let h = (186 + 128) * CGFloat(settings.scale)
        return NSSize(width: w, height: h)
    }

    private func splitPodSize() -> NSSize {
        let w = (176 + 112) * CGFloat(settings.scale)
        let h = (186 + 128) * CGFloat(settings.scale)
        return NSSize(width: w, height: h)
    }

    private func clampOrigin(_ origin: NSPoint, size: NSSize) -> NSPoint {
        let center = NSPoint(x: origin.x + size.width * 0.5, y: origin.y + size.height * 0.5)
        let screens = NSScreen.screens
        if let host = screens.first(where: { $0.frame.contains(center) }) {
            let vf = host.visibleFrame
            return NSPoint(
                x: max(vf.minX, min(origin.x, vf.maxX - size.width)),
                y: max(vf.minY, min(origin.y, vf.maxY - size.height))
            )
        }
        let fallback = (NSScreen.main ?? screens.first)?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        return NSPoint(x: fallback.maxX - size.width - 24, y: fallback.minY + 20)
    }

    private func makePanel(index: Int, size: NSSize) -> (NSPanel, PetStageView) {
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        let origin = NSPoint(x: screen.maxX - size.width - 24, y: screen.minY + 20)
        let p = NSPanel(
            contentRect: NSRect(origin: origin, size: size),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        p.hidesOnDeactivate = false
        p.becomesKeyOnlyIfNeeded = true
        p.isReleasedWhenClosed = false
        p.isOpaque = false
        p.backgroundColor = .clear
        p.hasShadow = false
        p.level = settings.alwaysOnTop ? .floating : .normal
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        p.ignoresMouseEvents = false

        let st = PetStageView(frame: NSRect(origin: .zero, size: size), panelIndex: index)
        st.controller = self
        st.viewScale = CGFloat(settings.scale)
        st.xmasHats = settings.xmasHats
        st.autoresizingMask = [.width, .height]
        p.contentView = st
        return (p, st)
    }

    private func setupPanels() {
        let sz0 = isSplitActive ? splitPodSize() : mergedWindowSize()
        let (p0, s0) = makePanel(index: 0, size: sz0)
        let (p1, s1) = makePanel(index: 1, size: splitPodSize())
        let (p2, s2) = makePanel(index: 2, size: splitPodSize())
        panels = [p0, p1, p2]
        stages = [s0, s1, s2]
        p1.orderOut(nil)
        p2.orderOut(nil)
    }

    private func setupStatusBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.title = "🐾"
        #if OFFLINE_MODE
        statusItem.button?.toolTip = "哈基米 · Astra · 千问（离线纯玩版）"
        #else
        statusItem.button?.toolTip = "哈基米 · Astra · 千问（Codex 实况版）"
        #endif
        statusMenu = NSMenu()
        statusMenu.delegate = self
        statusItem.menu = statusMenu
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        populateMenu(menu)
    }

    private func applyDisplayMode(preserveAnchor: Bool = true) {
        switch settings.displayMode {
        case "solo":
            petVisible = [settings.activePet == 0, settings.activePet == 1, settings.activePet == 2]
        case "duo":
            petVisible = [true, true, false]
        default:
            petVisible = [true, true, true]
        }

        let sc = CGFloat(settings.scale)
        for st in stages {
            st.petVisible = petVisible
            st.viewScale = sc
            st.xmasHats = settings.xmasHats
        }
        for p in panels {
            p.level = settings.alwaysOnTop ? .floating : .normal
        }

        if isSplitActive {
            let podSz = splitPodSize()
            let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
            let defaultBaseY = screen.minY + 20
            let stepX = podSz.width * 0.85

            let vis = (0..<3).filter { petVisible[$0] }
            for i in 0..<3 {
                stages[i].assignedPet = i
                if petVisible[i] {
                    let rawOrigin: NSPoint
                    if let px = settings.petX[i], let py = settings.petY[i] {
                        rawOrigin = NSPoint(x: px, y: py)
                    } else {
                        let pos = vis.firstIndex(of: i) ?? 0
                        let offsetFromRight = CGFloat(vis.count - 1 - pos)
                        rawOrigin = NSPoint(x: screen.maxX - podSz.width - 20 - offsetFromRight * stepX, y: defaultBaseY)
                    }
                    let clamped = clampOrigin(rawOrigin, size: podSz)
                    panels[i].setFrame(NSRect(origin: clamped, size: podSz), display: true)
                    panels[i].orderFrontRegardless()
                    settings.petX[i] = Double(clamped.x)
                    settings.petY[i] = Double(clamped.y)
                } else {
                    panels[i].orderOut(nil)
                }
            }
        } else {
            stages[0].assignedPet = nil
            panels[1].orderOut(nil)
            panels[2].orderOut(nil)

            let oldFrame = panels[0].frame
            let newSz = mergedWindowSize()
            let rawOrigin: NSPoint
            if preserveAnchor {
                // Keep right edge anchored when toggling Trio <-> Duo <-> Solo
                rawOrigin = NSPoint(x: oldFrame.maxX - newSz.width, y: oldFrame.minY)
            } else if let sx = settings.x, let sy = settings.y {
                rawOrigin = NSPoint(x: sx, y: sy)
            } else {
                let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
                rawOrigin = NSPoint(x: screen.maxX - newSz.width - 24, y: screen.minY + 20)
            }
            let clamped = clampOrigin(rawOrigin, size: newSz)
            panels[0].setFrame(NSRect(origin: clamped, size: newSz), display: true)
            panels[0].orderFrontRegardless()
            settings.x = Double(clamped.x)
            settings.y = Double(clamped.y)
        }
        saveSettings()
    }

    private func toggleSplitMode(_ enable: Bool) {
        if settings.splitMode == enable { return }
        if enable && settings.displayMode == "solo" {
            settings.splitMode = true
            saveSettings()
            say("🐾 单人独处已经可以直接拖动啦，切到「双人」或「三人同屏」就会立刻拆分哦～", speaker: settings.activePet, seconds: 4.2)
            return
        }
        if enable {
            if duoNapActive { endDuoNap(startled: false) }
            duoKind = 0
            // Capture each companion's current screen spot before detaching so they unlock right in place!
            let p0Frame = panels[0].frame
            let podSz = splitPodSize()
            let s = CGFloat(settings.scale)
            for i in 0..<3 where petVisible[i] {
                if settings.petX[i] == nil || settings.petY[i] == nil,
                   let c = stages[0].slotCenter(forPet: i) {
                    settings.petX[i] = Double(p0Frame.origin.x + c.x * s - podSz.width * 0.5)
                    settings.petY[i] = Double(p0Frame.origin.y)
                }
            }
        }
        settings.splitMode = enable
        applyDisplayMode(preserveAnchor: false)
        say(enable
            ? "🧩 已进入自由拆分模式！现在可以把哈基米、Astra、千问分别拖到屏幕任意角落啦喵✦"
            : "🧲 大家重新合体同框啦，又能一起演双人互动和午休咯～", speaker: 0, seconds: 4.5)
    }

    private func resetPositions() {
        let sc = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        if isSplitActive {
            let podSz = splitPodSize()
            let stepX = podSz.width * 0.85
            let vis = (0..<3).filter { petVisible[$0] }
            for (pos, petIdx) in vis.enumerated() {
                let offsetFromRight = CGFloat(vis.count - 1 - pos)
                let pt = clampOrigin(NSPoint(x: sc.maxX - podSz.width - 20 - offsetFromRight * stepX, y: sc.minY + 20), size: podSz)
                panels[petIdx].setFrameOrigin(pt)
                settings.petX[petIdx] = Double(pt.x)
                settings.petY[petIdx] = Double(pt.y)
            }
        } else {
            let sz = panels[0].frame.size
            let pt = NSPoint(x: sc.maxX - sz.width - 24, y: sc.minY + 20)
            panels[0].setFrameOrigin(pt)
            settings.x = Double(pt.x)
            settings.y = Double(pt.y)
        }
        saveSettings()
    }

    private func nowSec() -> Double { CACurrentMediaTime() - startTime }

    private func bell(_ u: Double) -> Double {
        if u <= 0 || u >= 1 { return 0 }
        return sin(u * .pi)
    }

    private func say(_ text: String, speaker: Int, seconds: Double = 4.2) {
        guard settings.showBubble else { return }
        let spk = (speaker >= 0 && speaker < 3 && petVisible[speaker])
            ? speaker
            : (petVisible.firstIndex(of: true) ?? 0)
        for st in stages {
            st.bubbleText = text
            st.bubbleSpeaker = spk
        }
        bubbleUntil = nowSec() + seconds
    }

    private func spawnSparks(onStage stageIdx: Int, at pt: CGPoint, color: NSColor, count: Int) {
        guard stageIdx >= 0 && stageIdx < stages.count else { return }
        for _ in 0..<count {
            let a = Double.random(in: 0..<(Double.pi * 2))
            let spd = Double.random(in: 24...75)
            stages[stageIdx].sparks.append(SparkParticle(
                x: pt.x, y: pt.y,
                vx: CGFloat(cos(a) * spd), vy: CGFloat(sin(a) * spd + 25),
                life: 0.75, maxLife: 0.75,
                size: CGFloat.random(in: 4...7), color: color
            ))
        }
    }

    // MARK: - Mouse Interaction

    func handleMouseDown(panelIndex: Int, event: NSEvent, viewPoint: CGPoint) {
        let t = nowSec()
        isDragging = false
        scruffSaid = false
        dragPanelIndex = panelIndex
        dragStartScreen = NSEvent.mouseLocation
        dragStartOrigin = panels[panelIndex].frame.origin
        dragStartAt = t
        lastDragX = dragStartScreen.x
        dragDir = 0
        shakeCount = 0
        downPetIdx = stages[panelIndex].petIndex(at: viewPoint)
    }

    func handleMouseDragged(panelIndex: Int, event: NSEvent) {
        let cur = NSEvent.mouseLocation
        let dx = cur.x - dragStartScreen.x
        let dy = cur.y - dragStartScreen.y
        if !isDragging && hypot(dx, dy) > 5 {
            isDragging = true
            if duoNapActive { endDuoNap(startled: true) }
        }
        if isDragging {
            panels[dragPanelIndex].setFrameOrigin(NSPoint(x: dragStartOrigin.x + dx, y: dragStartOrigin.y + dy))
            let tNow = nowSec()
            if tNow - lastShakeAt > 0.75 {
                shakeCount = 0
                dragDir = 0
            }
            let stepX = cur.x - lastDragX
            if abs(stepX) > 14 {
                let d = stepX > 0 ? 1 : -1
                if dragDir != 0 && d != dragDir { shakeCount += 1 }
                dragDir = d
                lastDragX = cur.x
                lastShakeAt = tNow
                if shakeCount >= 5 {
                    dizzyAt = tNow
                    shakeCount = 0
                    let spk = isSplitActive ? dragPanelIndex : 0
                    let line = spk == 1 ? "💫 呜哇别晃啦，星星都要转晕啦✧"
                        : (spk == 2 ? "💫 慢点晃呀，奶茶珍珠都要甩飞出去啦～"
                                    : "💫 呜哇别晃了喵，头要转晕啦！")
                    say(line, speaker: spk, seconds: 3.6)
                }
            }
        }
    }

    func handleMouseUp(panelIndex: Int, event: NSEvent, viewPoint: CGPoint) {
        let t = nowSec()
        if isDragging {
            isDragging = false
            landAt = t
            let orig = panels[dragPanelIndex].frame.origin
            if isSplitActive {
                settings.petX[dragPanelIndex] = Double(orig.x)
                settings.petY[dragPanelIndex] = Double(orig.y)
            } else {
                settings.x = Double(orig.x)
                settings.y = Double(orig.y)
            }
            saveSettings()
            return
        }
        if duoNapActive { endDuoNap(startled: true); return }
        if stages[panelIndex].isCodexPillHit(at: viewPoint) {
            announceCodexStatus(refresh: true)
            return
        }
        if let idx = downPetIdx ?? stages[panelIndex].petIndex(at: viewPoint) {
            petCompanion(idx, stageIdx: panelIndex, at: t)
        }
    }

    private func petCompanion(_ idx: Int, stageIdx: Int, at t: Double) {
        settings.activePet = idx
        settings.petCounts[idx] += 1
        saveSettings()
        touchAt[idx] = t

        if lastTouchPet == idx { samePetStreak += 1 } else { lastTouchPet = idx; samePetStreak = 1 }

        let pose: String
        let lineKey: String
        if idx == 1 && samePetStreak >= 4 {
            pose = "shy"; lineKey = "shy"; samePetStreak = 0
        } else if idx == 2 && samePetStreak >= 4 {
            pose = "huff"; lineKey = "huff"; samePetStreak = 0
        } else {
            pose = "fond"; lineKey = "fond"
        }
        tempPose[idx] = pose
        tempPoseUntil[idx] = t + 2.4
        lookTarget[idx] = -1

        if idx != 0 && samePetStreak == 3 && petVisible[0] {
            tempPose[0] = "hiss"
            tempPoseUntil[0] = t + 2.6
            lookTarget[0] = -1
            let hissLines = quips[0]["hiss"] ?? ["哈——！！"]
            say(hissLines.randomElement() ?? "哈——！！", speaker: 0, seconds: 3.8)
        } else {
            let pool = quips[idx][lineKey] ?? quips[idx]["happy"] ?? ["✨"]
            say(pool.randomElement() ?? "✨", speaker: idx, seconds: 3.6)
        }

        if let c = stages[stageIdx].slotCenter(forPet: idx) {
            let col: NSColor = idx == 0 ? NSColor(calibratedRed: 0.78, green: 0.62, blue: 1, alpha: 1)
                : (idx == 1 ? NSColor(calibratedRed: 0.56, green: 0.98, blue: 0.88, alpha: 1)
                            : NSColor(calibratedRed: 1, green: 0.86, blue: 0.52, alpha: 1))
            spawnSparks(onStage: stageIdx, at: CGPoint(x: c.x, y: c.y + 38), color: col, count: 6)
        }

        // Neighbours glance toward the petted companion using live relative screen X!
        for j in 0..<3 where j != idx && petVisible[j] {
            if t < tempPoseUntil[j] && (tempPose[j] == "hiss" || tempPose[j] == "shy" || tempPose[j] == "huff") { continue }
            let dir = relativeDirection(from: j, to: idx)
            tempPose[j] = dir < 0 ? "look_left" : "look_right"
            tempPoseUntil[j] = t + 2.25
            lookTarget[j] = idx
        }
    }

    private func petScreenCenterX(_ idx: Int) -> CGFloat {
        if isSplitActive {
            return panels[idx].frame.midX
        }
        let s = CGFloat(settings.scale)
        let cx = stages[0].slotCenter(forPet: idx)?.x ?? (stages[0].logicalSize.width * 0.5)
        return panels[0].frame.origin.x + cx * s
    }

    private func relativeDirection(from observer: Int, to target: Int) -> Int {
        let dx = petScreenCenterX(target) - petScreenCenterX(observer)
        if abs(dx) > 12 { return dx > 0 ? 1 : -1 }
        return target >= observer ? 1 : -1
    }

    // MARK: - Duo & Solo Triggers

    func triggerDuo(_ kind: Int, manual: Bool) {
        let t = nowSec()
        if isSplitActive {
            if manual {
                say("💞 当前是自由拆分模式，取消勾选「自由拆分」合体后就能一起演双人互动哦～", speaker: 0, seconds: 4.0)
            }
            return
        }
        guard petVisible[0] && petVisible[1] else {
            if manual { say("💞 需要哈基米和 Astra 同时在桌面才能演双人互动哦～", speaker: 0, seconds: 3.6) }
            return
        }
        var k = kind
        if k == 0 {
            let pool = [1, 2, 3, 5]
            k = pool[duoCycle % pool.count]
            duoCycle += 1
        }
        if k == 4 {
            startDuoNap(manual: manual)
            return
        }
        if duoNapActive { endDuoNap(startled: false) }
        soloKind = 0; soloPet = -1
        lookTarget = [-1, -1, -1]
        duoKind = k
        duoStart = t
        duoBeatFired = false
        duoFumble = (k == 3) && (Int.random(in: 0..<4) == 0)
        duoDuration = k == 1 ? 4.6 : k == 2 ? 5.2 : k == 3 ? 5.6 : 3.4
        nextDuoAt = t + Double.random(in: 150...230)

        switch k {
        case 1:
            tempPose[0] = "look_right"; tempPoseUntil[0] = t + 1.35
            say("⚡ 哈基米悄悄凑过去，伸爪戳了一下 Astra 的龙角喵！", speaker: 0, seconds: 4.5)
        case 2:
            tempPose[0] = "look_right"; tempPoseUntil[0] = t + 4.8
            tempPose[1] = "look_left"; tempPoseUntil[1] = t + 4.8
            say("🛸 哈基米用反重力把 Astra 的星晶偷偷浮到半空晃悠✦", speaker: 0, seconds: 5.0)
        case 3:
            tempPose[0] = "look_right"; tempPoseUntil[0] = t + 3.8
            tempPose[1] = "look_left"; tempPoseUntil[1] = t + 3.8
            say("🐟 哈基米把小鱼干抛给 Astra 镀一层星光！", speaker: 0, seconds: 4.8)
        default:
            tempPose[0] = "cheer"; tempPoseUntil[0] = t + 2.4
            tempPose[1] = "cheer"; tempPoseUntil[1] = t + 2.4
            say("🙌 耶！哈基米和 Astra 跨格击掌碰出双色星花✦", speaker: 0, seconds: 3.8)
        }
    }

    private func startDuoNap(manual: Bool) {
        let t = nowSec()
        duoKind = 0; soloKind = 0; soloPet = -1
        duoNapActive = true
        duoNapManual = manual
        duoNapStart = t
        tempPose[1] = "empty"
        tempPoseUntil[1] = t + (manual ? 14.0 : 99999)
        say("💤 哈基米浮在半空当反重力吊床，和 Astra 一起靠肩午休中… zZ", speaker: 0, seconds: 5.0)
    }

    private func endDuoNap(startled: Bool) {
        guard duoNapActive else { return }
        duoNapActive = false
        duoNapManual = false
        tempPose[1] = ""
        tempPoseUntil[1] = 0
        if startled {
            say("✨ 呀！主人回来啦，我们可没有在偷懒喵✦", speaker: 0, seconds: 3.6)
        }
    }

    func triggerSolo(_ kind: Int, manual: Bool) {
        let t = nowSec()
        if duoKind != 0 || duoNapActive { return }
        var k = kind
        if k == 0 {
            let order = [1, 3, 2, 4, 5, 6]
            for step in 0..<order.count {
                let cand = order[(soloCycle + step) % order.count]
                let owner = (cand <= 2) ? 0 : (cand <= 4 ? 1 : 2)
                if petVisible[owner] {
                    k = cand
                    soloCycle = (soloCycle + step + 1) % order.count
                    break
                }
            }
        }
        guard k != 0 else { return }
        let owner = (k <= 2) ? 0 : (k <= 4 ? 1 : 2)
        guard petVisible[owner] else {
            if manual { say("✨ 这位小伙伴现在不在桌面上哦～", speaker: 0, seconds: 3.2) }
            return
        }
        soloPet = owner
        soloKind = k
        soloStart = t
        soloBeatFired = false
        soloDuration = k == 1 ? 3.8 : k == 2 ? 5.2 : k == 3 ? 4.8 : k == 4 ? 3.8 : 4.0
        nextSoloAt = t + Double.random(in: 100...170)

        switch k {
        case 1: say("🛸 哈基米召出霓虹反重力星板，准备 360° 尖翻喵！", speaker: 0, seconds: 3.8)
        case 2: say("🧶 哈基米展开反重力星环力场，三色毛线球起飞杂耍喵✦", speaker: 0, seconds: 4.6)
        case 3: say("🌌 Astra 掌心浮现了一团迷你星云，星辉轻轻旋转✧", speaker: 1, seconds: 4.6)
        case 4: say("⚡ Astra 的龙角滋啦冒出一点小静电… 阿、阿嚏！", speaker: 1, seconds: 4.0)
        case 5: say("🧋 千问大小姐摇了摇手打烤珍珠奶茶，香气四溢～", speaker: 2, seconds: 4.0)
        default: say("✨ 千问大小姐轻摇金粉折扇，优雅值拉满～", speaker: 2, seconds: 4.0)
        }
    }

    // MARK: - 60fps Tick

    private func tick() {
        let now = CACurrentMediaTime()
        let dt = min(0.05, max(0.001, now - lastTickTime))
        lastTickTime = now
        let t = now - startTime

        if isDragging && !scruffSaid && t - dragStartAt >= 1.0 {
            scruffSaid = true
            let spk = isSplitActive ? dragPanelIndex : 0
            let line = spk == 1 ? "呜哇要被拎去哪片星空呀✧"
                : (spk == 2 ? "诶诶慢点搬呀，奶茶要晃洒啦～"
                            : "呜哇别拎后颈皮喵，要搬去哪儿呀！")
            say(line, speaker: spk, seconds: 3.8)
        }

        // 18-second showcase progression: fond -> working -> cheer -> low -> empty
        var effectiveMode = mode
        if mode == "show" {
            let showAge = t - showStartAt
            if showAge >= 18.0 {
                mode = "live"
                effectiveMode = "live"
            } else if showAge < 3.0 {
                effectiveMode = "fond"
            } else if showAge < 8.0 {
                effectiveMode = "working"
            } else if showAge < 12.0 {
                effectiveMode = "cheer"
            } else if showAge < 15.0 {
                effectiveMode = "low"
            } else {
                effectiveMode = "empty"
            }
        }

        let utc = Date()
        if let end = pomoEnd, utc >= end {
            pomoEnd = nil
            for st in stages { st.pomoBannerText = "✦  \(pomoLabel)结束啦，起来喝口水吧  ✦" }
            pomoAlertUntil = utc.addingTimeInterval(10)
            for i in 0..<3 { tempPose[i] = "cheer"; tempPoseUntil[i] = t + 2.8 }
        }
        if let alertEnd = pomoAlertUntil, utc >= alertEnd {
            pomoAlertUntil = nil
            for st in stages { st.pomoBannerText = "" }
        }

        // Poll local Codex sessions + rate limits on background queue (zero UI blocking)
        if codexSyncEnabled && t - lastCodexPollAt >= 2.0 {
            lastCodexPollAt = t
            triggerCodexPoll(force: false)
        }

        // System-wide idle time across mouse, clicks, keyboard & scroll (polled every 0.5s).
        // Note: CGEventType(rawValue: UInt32.max) returns nil in Swift's strict CGEventType enum.
        if t - lastIdleCheckAt >= 0.5 {
            lastIdleCheckAt = t
            cachedIdleSec = systemIdleSeconds()
        }
        let idleSec = cachedIdleSec
        let codexBusyLive = codexSyncEnabled && mode == "live" && codex.isBusy
        if duoNapActive {
            let expired = duoNapManual && (t - duoNapStart >= 14.0)
            let moved = !duoNapManual && idleSec < 1.5
            if expired || moved || isSplitActive || codexBusyLive { endDuoNap(startled: moved) }
        } else if !isSplitActive && !codexBusyLive && settings.autoNap && mode == "live" && duoKind == 0 && idleSec >= 300 && petVisible[0] && petVisible[1] {
            startDuoNap(manual: false)
        }

        if duoKind != 0 {
            let age = t - duoStart
            if age >= duoDuration || isSplitActive {
                duoKind = 0
            } else {
                if duoKind == 1 && !duoBeatFired && age >= 1.30 {
                    duoBeatFired = true
                    tempPose[1] = "shy"; tempPoseUntil[1] = t + 2.6
                    say("😳 Astra：呀！不许偷戳我的龙角啦！", speaker: 1, seconds: 3.6)
                } else if duoKind == 3 && !duoBeatFired && age >= 3.85 {
                    duoBeatFired = true
                    if duoFumble {
                        say("💫 呜哇没接住！星光小鱼干精准砸中了哈基米的脑门喵！", speaker: 0, seconds: 3.8)
                    } else {
                        tempPose[0] = "cheer"; tempPoseUntil[0] = t + 1.6
                        say("✨ 接住啦！镀了薄荷星辉的小鱼干超级香喵！", speaker: 0, seconds: 3.6)
                    }
                }
            }
        } else if !isSplitActive && !duoNapActive && !codexBusyLive && mode == "live" && t >= nextDuoAt && petVisible[0] && petVisible[1] {
            triggerDuo(0, manual: false)
        }

        if soloKind != 0 {
            let age = t - soloStart
            if age >= soloDuration {
                soloKind = 0; soloPet = -1
            } else if soloKind == 1 && !soloBeatFired && age >= 1.76 {
                soloBeatFired = true
                tempPose[0] = "cheer"; tempPoseUntil[0] = t + 1.75
                say("🛹 完美落板！反重力 360° 尖翻满分稳住喵✨", speaker: 0, seconds: 3.2)
            } else if soloKind == 2 && !soloBeatFired && age >= 3.55 {
                soloBeatFired = true
                tempPose[0] = "cheer"; tempPoseUntil[0] = t + 1.45
                say("🧶 哎呀金毛线球弹到呆毛上啦！照样稳稳接住喵✨", speaker: 0, seconds: 3.4)
            } else if soloKind == 4 && !soloBeatFired && age >= 1.55 {
                soloBeatFired = true
                tempPose[1] = "shy"; tempPoseUntil[1] = t + 1.9
                say("😳 Astra：唔… 只是龙角静电打了个小喷嚏，不许笑！", speaker: 1, seconds: 3.4)
            }
        } else if mode == "live" && duoKind == 0 && !duoNapActive && t >= nextSoloAt {
            triggerSolo(0, manual: false)
        }

        if settings.autoSnow && t >= nextSnowAt && t > snowEndAt {
            snowEndAt = t + 28.0
            nextSnowAt = t + 180.0
        }

        let activeStages = isSplitActive ? stages : [stages[0]]
        for st in activeStages {
            let lSize = st.logicalSize
            if t < snowEndAt {
                if st.snowFlakes.count < 24 && Double.random(in: 0...1) < 0.32 {
                    st.snowFlakes.append(SnowFlake(
                        x: CGFloat.random(in: 0...max(60, lSize.width)),
                        y: lSize.height + 6,
                        r: CGFloat.random(in: 1.6...3.6),
                        speed: CGFloat.random(in: 24...54),
                        drift: CGFloat.random(in: 8...22),
                        phase: CGFloat.random(in: 0...6.28)
                    ))
                }
            }
            st.snowFlakes = st.snowFlakes.compactMap { f in
                var nf = f
                nf.y -= nf.speed * CGFloat(dt)
                nf.x += sin(CGFloat(t) * 1.8 + nf.phase) * nf.drift * CGFloat(dt)
                return nf.y > -8 ? nf : nil
            }
            st.sparks = st.sparks.compactMap { s in
                var ns = s
                ns.life -= dt
                ns.x += ns.vx * CGFloat(dt)
                ns.y += ns.vy * CGFloat(dt)
                ns.vy -= 90 * CGFloat(dt)
                return ns.life > 0 ? ns : nil
            }
        }

        let frame2 = Int(t * 3.6) % 2 == 1
        var imgs: [NSImage?] = [nil, nil, nil]
        var offs: [CGPoint] = [.zero, .zero, .zero]
        var angs: [CGFloat] = [0, 0, 0]
        var sqs: [CGFloat] = [0, 0, 0]
        var invs: [Bool] = [false, false, false]

        for i in 0..<3 {
            var pose: String
            if t < tempPoseUntil[i] && !tempPose[i].isEmpty {
                if (tempPose[i] == "look_left" || tempPose[i] == "look_right") && lookTarget[i] >= 0 && petVisible[lookTarget[i]] {
                    let liveDir = relativeDirection(from: i, to: lookTarget[i])
                    tempPose[i] = liveDir < 0 ? "look_left" : "look_right"
                }
                pose = tempPose[i]
            } else {
                lookTarget[i] = -1
                if effectiveMode == "fond" {
                    pose = "fond"
                } else if effectiveMode == "cheer" {
                    pose = "cheer"
                } else if effectiveMode == "working" {
                    pose = "working"
                } else if effectiveMode == "low" {
                    pose = "empty"
                } else if effectiveMode == "empty" {
                    pose = "aba"
                } else if i == 1 && codexSyncEnabled && codex.hasData {
                    if codex.isExhausted {
                        pose = "aba"
                    } else if codex.isBusy {
                        pose = "working"
                    } else if codex.isLowIdle {
                        pose = "empty"
                    } else {
                        pose = "happy"
                    }
                } else {
                    pose = "happy"
                }
            }
            let blinkCycle = (t + Double(i) * 1.7).truncatingRemainder(dividingBy: 4.7)
            let isBlink = (pose == "happy") && (blinkCycle < 0.16)
            imgs[i] = sprites.image(forPet: i, pose: pose, blink: isBlink, frame2: frame2)

            var x: Double = 0
            var y: Double = sin(t * 2.1 + Double(i) * 1.4) * 4.5
            var ang: Double = sin(t * 1.3 + Double(i) * 0.9) * 2.0
            var sq: Double = sin(t * 2.1 + Double(i) * 1.4) * 0.015

            if pose == "look_left" || pose == "look_right" {
                let ld = pose == "look_left" ? -1.0 : 1.0
                x += 6.0 * ld
                ang += 5.5 * ld
                y -= 2.0
            }

            if i == 0 && pose == "working" && !(soloKind != 0 && soloPet == 0) {
                ang += 180.0
                y -= 10.0
                invs[0] = true
            }

            let ta = t - touchAt[i]
            if ta >= 0 && ta < 0.55 {
                let b = bell(ta / 0.55)
                y -= 10 * b
                sq += 0.08 * b
            }

            let draggingThis = isDragging && (!isSplitActive || dragPanelIndex == i)
            if draggingThis && t - dragStartAt >= 0.45 {
                ang += 8.0 * sin(t * 7.2 + Double(i))
                sq -= 0.04
            }
            let la = t - landAt
            if la >= 0 && la < 0.55 && (!isSplitActive || dragPanelIndex == i) {
                let b = bell(la / 0.55)
                sq += 0.10 * b
                y += 5 * b
            }

            let da = t - dizzyAt
            if da >= 0 && da < 2.4 && (!isSplitActive || dragPanelIndex == i) {
                let fade = max(0, 1.0 - da / 2.4)
                let wob = sin(da * 15 + Double(i)) * fade
                x += 7 * wob; ang += 11 * wob
            }

            if rhythmMode {
                let beatHz = 118.0 / 60.0
                let ph = (t * beatHz).truncatingRemainder(dividingBy: 1.0)
                let bop = bell(ph / 0.55)
                y -= 6.5 * bop
                ang += 6.0 * sin(t * beatHz * .pi + Double(i))
                sq += 0.04 * bop
            }

            if !isSplitActive && duoNapActive && i <= 1 {
                let fade = min(1, (t - duoNapStart) / 0.65)
                if i == 0 {
                    x += 26 * fade; y += (-40 + 4 * sin(t * 1.6)) * fade; ang += -80 * fade
                } else {
                    x -= 6 * fade; y += (4 + 2 * sin(t * 1.6)) * fade
                }
            } else if !isSplitActive && duoKind != 0 && i <= 1 {
                let age = t - duoStart
                if duoKind == 1 {
                    if i == 0 {
                        let sn = bell(age / 1.45), rec = bell((age - 1.35) / 1.40)
                        x += 24 * sn - 12 * rec; y += -8 * sn - 14 * rec; ang += 14 * sn - 16 * rec
                    } else {
                        let j = bell((age - 1.28) / 0.52)
                        y -= 10 * j; ang -= 7 * j; sq += 0.06 * j
                    }
                } else if duoKind == 2 {
                    let env = min(1, age / 0.6) * min(1, (duoDuration - age) / 0.6)
                    if i == 0 { x += 10 * env; ang += 6 * env }
                    else { x -= 8 * env; y -= 7 * bell(((age - 1.0).truncatingRemainder(dividingBy: 1.3)) / 0.65) * env }
                } else if duoKind == 5 {
                    let b = bell((age - 0.35) / 0.95)
                    x += (i == 0 ? 22 : -22) * b; y -= 12 * b; ang += (i == 0 ? 12 : -12) * b
                }
            }

            if soloKind != 0 && i == soloPet {
                let age = t - soloStart
                if soloKind == 1 {
                    let crouch = bell(age / 0.44)
                    let jumpU = max(0, min(1, (age - 0.42) / 1.34))
                    let jump = (jumpU > 0 && jumpU < 1) ? pow(sin(.pi * jumpU), 0.86) : 0
                    let ft = max(0, min(1, (age - 0.48) / 1.16))
                    let land = bell((age - 1.76) / 0.52)
                    y += 7 * crouch - 40 * jump + 8 * land
                    ang += 360 * (ft * ft * (3 - 2 * ft))
                    sq += 0.09 * crouch - 0.05 * jump + 0.10 * land
                } else if soloKind == 2 {
                    let bop = sin(age * 5.2)
                    let boop = bell((age - 3.56) / 0.42)
                    x += 5.5 * bop; y += -(4 + 3.5 * abs(bop)) + 8 * boop
                    ang += 7 * bop - 6 * boop; sq += 0.11 * boop
                } else if soloKind == 3 {
                    y -= 5 + 3 * sin(age * 2.4); ang -= 4
                } else if soloKind == 4 {
                    let inh = bell((age - 0.1) / 1.15), sn = bell((age - 1.28) / 0.48)
                    y += -6 * inh + 5 * sn; ang += -11 * inh + 16 * sn; sq += 0.09 * sn
                } else if soloKind == 5 {
                    let sh = sin(age * 22) * bell((age - 0.35) / 2.4)
                    x += 3 * sh; ang += 8 * sh
                } else if soloKind == 6 {
                    ang += 6 * sin(age * 3.1)
                }
            }

            offs[i] = CGPoint(x: x, y: y)
            angs[i] = CGFloat(ang)
            sqs[i] = CGFloat(sq)
        }

        let rem = bubbleUntil - t
        let bAlpha: CGFloat = rem <= 0 ? 0 : CGFloat(min(1.0, rem / 0.35))

        let pillInfo = currentCodexPill()
        let pulse: CGFloat = codexBusyLive ? CGFloat(0.5 + 0.5 * sin(t * 4.2)) : 0

        for st in activeStages {
            st.petImages = imgs
            st.petOffsets = offs
            st.petAngles = angs
            st.petSquish = sqs
            st.petInverted = invs
            st.duoKind = duoKind
            st.duoAge = t - duoStart
            st.duoDuration = duoDuration
            st.duoNapActive = duoNapActive
            st.duoNapAge = t - duoNapStart
            st.duoFumble = duoFumble
            st.soloPet = soloPet
            st.soloKind = soloKind
            st.soloAge = t - soloStart
            st.soloDuration = soloDuration
            st.codexPillText = pillInfo.0
            st.codexPillTone = pillInfo.1
            st.codexWorkingPulse = pulse
            st.bubbleAlpha = bAlpha
            st.needsDisplay = true
        }
    }

    private func triggerCodexPoll(force: Bool) {
        guard codexSyncEnabled else { return }
        codexMonitor.poll(force: force) { [weak self] snap in
            guard let self = self else { return }
            let prevBusy = self.wasCodexBusy
            self.codex = snap
            let nowBusy = self.codexSyncEnabled && snap.isBusy
            self.wasCodexBusy = nowBusy
            if prevBusy && !nowBusy && self.mode == "live" && self.petVisible[1] {
                let t = self.nowSec()
                self.tempPose[1] = "cheer"
                self.tempPoseUntil[1] = t + 2.5
                self.lookTarget[1] = -1
                let stageIdx = self.isSplitActive ? 1 : 0
                if let c = self.stages[stageIdx].slotCenter(forPet: 1) {
                    self.spawnSparks(onStage: stageIdx, at: CGPoint(x: c.x, y: c.y + 36),
                                     color: NSColor(calibratedRed: 0.56, green: 0.98, blue: 0.88, alpha: 1), count: 8)
                }
                self.say("✨ Codex 任务完成啦，星光收工✧", speaker: 1, seconds: 4.0)
            }
        }
    }

    private func currentCodexPill() -> (String, Int) {
        guard codexSyncEnabled && codex.hasData else { return ("", 0) }
        let f = codex.fiveRemaining
        let w = codex.weekRemaining
        if codex.isExhausted {
            return ("星光耗尽 · 0%", 3)
        }
        if codex.isBusy {
            if f >= 0 { return ("干活中 · 5h \(f)%", 1) }
            if w >= 0 { return ("干活中 · 周 \(w)%", 1) }
            return ("Codex 干活中", 1)
        }
        let tone = (f >= 0 && f <= 25) || (w >= 0 && w <= 25) ? 2 : 0
        if f >= 0 && w >= 0 { return ("5h \(f)% · 周 \(w)%", tone) }
        if f >= 0 { return ("5h \(f)%", tone) }
        if w >= 0 { return ("周 \(w)%", tone) }
        return ("Codex 待机", 0)
    }

    private func formatResetDelta(_ date: Date?) -> String {
        guard let d = date else { return "" }
        let sec = Int(d.timeIntervalSinceNow)
        if sec <= 0 { return "即将重置" }
        let days = sec / 86400
        let hrs = (sec % 86400) / 3600
        let mins = (sec % 3600) / 60
        if days > 0 { return "\(days)天\(hrs)小时后" }
        if hrs > 0 { return "\(hrs)小时\(mins)分后" }
        return "\(max(1, mins))分钟后"
    }

    private func announceCodexStatus(refresh: Bool) {
        if refresh && codexSyncEnabled {
            triggerCodexPoll(force: true)
        }
        guard codexSyncEnabled else {
            say("🌙 当前为离线纯玩模式，不读取本地 Codex 状态哦✧", speaker: 1, seconds: 3.8)
            return
        }
        guard codex.hasData else {
            say("🌙 暂未检测到 ~/.codex/sessions 会话或 codex CLI，继续纯玩模式✧", speaker: 1, seconds: 4.5)
            return
        }
        var parts: [String] = []
        parts.append(codex.isBusy ? "⚡ Codex 运行中" : "🌙 Codex 待机")
        if !codex.model.isEmpty { parts.append(codex.model) }
        if codex.fiveRemaining >= 0 {
            let r = formatResetDelta(codex.fiveReset)
            parts.append("5h \(codex.fiveRemaining)%" + (r.isEmpty ? "" : "(\(r))"))
        }
        if codex.weekRemaining >= 0 {
            parts.append("周 \(codex.weekRemaining)%")
        }
        say(parts.joined(separator: " · "), speaker: 1, seconds: 5.0)
    }

    private func systemIdleSeconds() -> Double {
        if let anyEvt = CGEventType(rawValue: UInt32.max) {
            return CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: anyEvt)
        }
        let types: [CGEventType] = [.mouseMoved, .leftMouseDown, .rightMouseDown, .keyDown, .scrollWheel]
        var best = Double.greatestFiniteMagnitude
        for ev in types {
            let sec = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: ev)
            if sec < best { best = sec }
        }
        return best == Double.greatestFiniteMagnitude ? 0 : best
    }

    // MARK: - Menus

    func buildContextMenu() -> NSMenu {
        let m = NSMenu()
        populateMenu(m)
        return m
    }

    private func populateMenu(_ m: NSMenu) {
        m.addItem(makeItem("👥 同屏模式：三人同屏", checked: settings.displayMode == "trio") { [weak self] in
            self?.settings.displayMode = "trio"; self?.applyDisplayMode()
        })
        m.addItem(makeItem("💞 同屏模式：双人（哈基米 + Astra）", checked: settings.displayMode == "duo") { [weak self] in
            self?.settings.displayMode = "duo"; self?.applyDisplayMode()
        })
        let soloModeRoot = NSMenuItem(title: "🐾 同屏模式：单人独处", action: nil, keyEquivalent: "")
        soloModeRoot.state = settings.displayMode == "solo" ? .on : .off
        let soloModeSub = NSMenu()
        for (petIdx, name) in [(0, "🐱 只留哈基米"), (1, "🐉 只留 Astra"), (2, "🧋 只留千问大小姐")] {
            soloModeSub.addItem(makeItem(name, checked: settings.displayMode == "solo" && settings.activePet == petIdx) { [weak self] in
                guard let s = self else { return }
                s.settings.displayMode = "solo"
                s.settings.activePet = petIdx
                s.applyDisplayMode()
            })
        }
        soloModeRoot.submenu = soloModeSub
        m.addItem(soloModeRoot)
        m.addItem(makeItem("🧩 自由拆分 · 独立拖动各角色", checked: settings.splitMode) { [weak self] in
            guard let s = self else { return }
            s.toggleSplitMode(!s.settings.splitMode)
        })
        if isSplitActive {
            m.addItem(makeItem("📐 重置拆分排布") { [weak self] in self?.resetPositions() })
        }
        m.addItem(.separator())

        #if !OFFLINE_MODE
        let codexRoot = NSMenuItem(title: "🌙 Codex 实况状态", action: nil, keyEquivalent: "")
        let codexSub = NSMenu()
        let statusLine: String
        if !settings.codexSync {
            statusLine = "⚪ 已关闭同步（离线纯玩）"
        } else if !codex.hasData {
            statusLine = "⚪ 未检测到本地 Codex 会话"
        } else {
            let stateTag = codex.isExhausted ? "🔴 星光耗尽" : (codex.isBusy ? "⚡ 运行中" : "🟢 待机中")
            let mTag = codex.model.isEmpty ? "" : " · \(codex.model)"
            statusLine = "\(stateTag)\(mTag)"
        }
        let infoItem = NSMenuItem(title: statusLine, action: nil, keyEquivalent: "")
        infoItem.isEnabled = false
        codexSub.addItem(infoItem)
        if settings.codexSync && codex.hasData {
            var quotaParts: [String] = []
            if codex.fiveRemaining >= 0 {
                let r = formatResetDelta(codex.fiveReset)
                quotaParts.append("5h 剩余 \(codex.fiveRemaining)%" + (r.isEmpty ? "" : " · \(r)重置"))
            }
            if codex.weekRemaining >= 0 {
                let r = formatResetDelta(codex.weekReset)
                quotaParts.append("周剩余 \(codex.weekRemaining)%" + (r.isEmpty ? "" : " · \(r)重置"))
            }
            if !quotaParts.isEmpty {
                let qItem = NSMenuItem(title: "✦ " + quotaParts.joined(separator: " / "), action: nil, keyEquivalent: "")
                qItem.isEnabled = false
                codexSub.addItem(qItem)
            }
        }
        codexSub.addItem(.separator())
        codexSub.addItem(makeItem("🔗 同步本地 Codex 状态（Astra 自动联动）", checked: settings.codexSync) { [weak self] in
            guard let s = self else { return }
            s.settings.codexSync.toggle()
            s.saveSettings()
            if s.settings.codexSync {
                s.triggerCodexPoll(force: true)
                s.say("🌙 已开启 Codex 实况联动，正在读取本地会话与额度✧", speaker: 1, seconds: 4.0)
            } else {
                s.wasCodexBusy = false
                s.say("🌙 已关闭 Codex 联动，切换为纯玩模式✧", speaker: 1, seconds: 3.6)
            }
        })
        codexSub.addItem(makeItem("🔄 立即刷新 Codex 状态") { [weak self] in
            self?.announceCodexStatus(refresh: true)
        })
        codexRoot.submenu = codexSub
        m.addItem(codexRoot)
        m.addItem(.separator())
        #endif

        let duoRoot = NSMenuItem(title: "💞 哈基米 × Astra 双人互动", action: nil, keyEquivalent: "")
        let duoSub = NSMenu()
        duoSub.addItem(makeItem("🎲 随机双人互动") { [weak self] in self?.triggerDuo(0, manual: true) })
        duoSub.addItem(.separator())
        duoSub.addItem(makeItem("⚡ 偷戳龙角被抓包") { [weak self] in self?.triggerDuo(1, manual: true) })
        duoSub.addItem(makeItem("🛸 反重力偷浮星晶") { [weak self] in self?.triggerDuo(2, manual: true) })
        duoSub.addItem(makeItem("🐟 跨格抛接星光小鱼干") { [weak self] in self?.triggerDuo(3, manual: true) })
        duoSub.addItem(makeItem("💤 双人靠肩午休（预览 14 秒）") { [weak self] in self?.triggerDuo(4, manual: true) })
        duoSub.addItem(makeItem("🙌 跨格击掌碰星花") { [weak self] in self?.triggerDuo(5, manual: true) })
        duoSub.addItem(.separator())
        duoSub.addItem(makeItem("🌙 挂机 5 分钟自动双人午休", checked: settings.autoNap) { [weak self] in
            guard let s = self else { return }
            s.settings.autoNap.toggle(); s.saveSettings()
        })
        duoRoot.submenu = duoSub
        m.addItem(duoRoot)

        let soloRoot = NSMenuItem(title: "✨ 单人小动作", action: nil, keyEquivalent: "")
        let soloSub = NSMenu()
        soloSub.addItem(makeItem("🎲 随机单人小动作") { [weak self] in self?.triggerSolo(0, manual: true) })
        soloSub.addItem(.separator())
        soloSub.addItem(makeItem("🛸 哈基米：反重力滑板空翻") { [weak self] in self?.triggerSolo(1, manual: true) })
        soloSub.addItem(makeItem("🧶 哈基米：反重力毛线球杂耍") { [weak self] in self?.triggerSolo(2, manual: true) })
        soloSub.addItem(makeItem("🌌 Astra：掌心迷你星云召唤") { [weak self] in self?.triggerSolo(3, manual: true) })
        soloSub.addItem(makeItem("⚡ Astra：龙角小静电打喷嚏") { [weak self] in self?.triggerSolo(4, manual: true) })
        soloSub.addItem(makeItem("🧋 千问：摇摇手打烤珍珠奶茶") { [weak self] in self?.triggerSolo(5, manual: true) })
        soloSub.addItem(makeItem("✨ 千问：金粉折扇优雅一扇") { [weak self] in self?.triggerSolo(6, manual: true) })
        soloRoot.submenu = soloSub
        m.addItem(soloRoot)

        let poseRoot = NSMenuItem(title: "🎭 姿态 / 表情切换", action: nil, keyEquivalent: "")
        let poseSub = NSMenu()
        poseSub.addItem(makeItem("日常待机", checked: mode == "live") { [weak self] in self?.mode = "live" })
        poseSub.addItem(makeItem("三人动作连播 · 18 秒", checked: mode == "show") { [weak self] in
            guard let s = self else { return }
            s.mode = "show"; s.showStartAt = s.nowSec()
        })
        poseSub.addItem(makeItem("一起干活 · 基米反重力倒挂", checked: mode == "working") { [weak self] in self?.mode = "working" })
        poseSub.addItem(makeItem("委屈猫和抱枕龙", checked: mode == "low") { [weak self] in self?.mode = "low" })
        poseSub.addItem(makeItem("阿巴阿巴发呆", checked: mode == "empty") { [weak self] in self?.mode = "empty" })
        poseRoot.submenu = poseSub
        m.addItem(poseRoot)

        m.addItem(makeItem("🎵 一起打拍子（蹦迪模式）", checked: rhythmMode) { [weak self] in
            self?.rhythmMode.toggle()
        })
        m.addItem(makeItem("🎅 戴上圣诞帽", checked: settings.xmasHats) { [weak self] in
            guard let s = self else { return }
            s.settings.xmasHats.toggle()
            for st in s.stages { st.xmasHats = s.settings.xmasHats }
            s.saveSettings()
        })
        m.addItem(makeItem("🌨 立刻下一场雪 (30 秒)") { [weak self] in
            guard let s = self else { return }
            s.snowEndAt = s.nowSec() + 30.0
        })

        let pomoRoot = NSMenuItem(title: "🍅 专注番茄钟 / 护眼提醒", action: nil, keyEquivalent: "")
        let pomoSub = NSMenu()
        pomoSub.addItem(makeItem("🍅 25 分钟专注番茄钟") { [weak self] in self?.startPomo(25 * 60, "25 分钟专注") })
        pomoSub.addItem(makeItem("👀 45 分钟护眼休息提醒") { [weak self] in self?.startPomo(45 * 60, "45 分钟护眼") })
        pomoSub.addItem(makeItem("⚡ 10 秒快速体验提醒") { [weak self] in self?.startPomo(10, "10 秒体验") })
        pomoRoot.submenu = pomoSub
        m.addItem(pomoRoot)

        let scaleRoot = NSMenuItem(title: "🔍 桌宠缩放比例", action: nil, keyEquivalent: "")
        let scaleSub = NSMenu()
        for (lbl, scVal) in [("小巧 (80%)", 0.8), ("标准 (100%)", 1.0), ("大只 (120%)", 1.2)] {
            scaleSub.addItem(makeItem(lbl, checked: abs(settings.scale - scVal) < 0.05) { [weak self] in
                guard let s = self else { return }
                s.settings.scale = scVal
                s.applyDisplayMode()
            })
        }
        scaleRoot.submenu = scaleSub
        m.addItem(scaleRoot)

        m.addItem(.separator())
        m.addItem(makeItem("💬 显示气泡", checked: settings.showBubble) { [weak self] in
            self?.settings.showBubble.toggle(); self?.saveSettings()
        })
        m.addItem(makeItem("🔝 始终置顶", checked: settings.alwaysOnTop) { [weak self] in
            guard let s = self else { return }
            s.settings.alwaysOnTop.toggle()
            for p in s.panels { p.level = s.settings.alwaysOnTop ? .floating : .normal }
            s.saveSettings()
        })
        m.addItem(makeItem("↘ 归位到屏幕右下角") { [weak self] in self?.resetPositions() })
        m.addItem(.separator())
        m.addItem(makeItem("❌ 退出桌宠") { NSApp.terminate(nil) })
    }

    private func startPomo(_ seconds: TimeInterval, _ label: String) {
        pomoLabel = label
        pomoEnd = Date().addingTimeInterval(seconds)
        say("🍅 \(label)计时开始啦，到点我们会叫你休息哦～", speaker: 1, seconds: 4.0)
    }

    private func makeItem(_ title: String, checked: Bool = false, action: @escaping () -> Void) -> NSMenuItem {
        let item = ClosureMenuItem(title: title, handler: action)
        item.state = checked ? .on : .off
        return item
    }
}

final class ClosureMenuItem: NSMenuItem {
    private let handler: () -> Void
    init(title: String, handler: @escaping () -> Void) {
        self.handler = handler
        super.init(title: title, action: #selector(fire), keyEquivalent: "")
        self.target = self
    }
    required init(coder: NSCoder) { fatalError() }
    @objc private func fire() { handler() }
}

signal(SIGPIPE, SIG_IGN)
let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let controller = PetAppController()
app.delegate = controller
app.run()
