import CryptoKit
import Foundation
import Darwin

public struct CopyConfiguration: Sendable, Equatable {
    public var sourcePath: String
    public var destinationPath: String
    public var workers: Int
    public var bufferMB: Int
    public var retries: Int
    public var resume: Bool
    public var includeJunk: Bool
    public var excludeSparsebundle: Bool
    public var dryRun: Bool
    public var verify: Bool

    public init(
        sourcePath: String,
        destinationPath: String,
        workers: Int = 16,
        bufferMB: Int = 8,
        retries: Int = 3,
        resume: Bool = true,
        includeJunk: Bool = false,
        excludeSparsebundle: Bool = false,
        dryRun: Bool = false,
        verify: Bool = true
    ) {
        self.sourcePath = sourcePath
        self.destinationPath = destinationPath
        self.workers = max(1, min(workers, 32))
        self.bufferMB = max(1, min(bufferMB, 32))
        self.retries = max(0, min(retries, 10))
        self.resume = resume
        self.includeJunk = includeJunk
        self.excludeSparsebundle = excludeSparsebundle
        self.dryRun = dryRun
        self.verify = verify
    }
}

public struct CopyErrorItem: Identifiable, Sendable {
    public let id = UUID()
    public let path: String
    public let message: String
}

public struct CopyProgressSnapshot: Sendable {
    public let filesCopied: Int
    public let filesSkipped: Int
    public let filesFailed: Int
    public let bytesCopied: Int64
    public let bytesSkipped: Int64
    public let discoveredFiles: Int
    public let elapsedSeconds: TimeInterval
    public let currentBytesPerSecond: Double
    public let averageBytesPerSecond: Double
    public let activeFiles: [String]
    public let recentErrors: [CopyErrorItem]
    public let isFinished: Bool
    public let wasCancelled: Bool
}

public enum CopyEngineError: LocalizedError {
    case sourceNotFound(String)
    case destinationInsideSource

    public var errorDescription: String? {
        switch self {
        case .sourceNotFound(let path):
            return "Cartella sorgente non trovata: \(path)"
        case .destinationInsideSource:
            return "La destinazione non può trovarsi dentro la cartella sorgente."
        }
    }
}

struct POSIXIO {
    var read: (Int32, UnsafeMutableRawPointer, Int) -> Int
    var write: (Int32, UnsafeRawPointer, Int) -> Int
    var close: (Int32) -> Int32

    static let system = POSIXIO(
        read: { Darwin.read($0, $1, $2) },
        write: { Darwin.write($0, $1, $2) },
        close: { Darwin.close($0) }
    )
}

private final class BufferPool: @unchecked Sendable {
    private let lock = NSLock()
    private var spare: [UnsafeMutablePointer<UInt8>] = []
    private let capacity: Int
    private let limit: Int

    init(capacity: Int, limit: Int) {
        self.capacity = capacity
        self.limit = max(1, limit)
    }

    func borrow() -> UnsafeMutablePointer<UInt8> {
        lock.lock()
        if let buffer = spare.popLast() {
            lock.unlock()
            return buffer
        }
        lock.unlock()
        return UnsafeMutablePointer<UInt8>.allocate(capacity: capacity)
    }

    func recycle(_ buffer: UnsafeMutablePointer<UInt8>) {
        lock.lock()
        if spare.count < limit {
            spare.append(buffer)
            lock.unlock()
            return
        }
        lock.unlock()
        buffer.deallocate()
    }

    func drain() {
        lock.lock()
        let leftover = spare
        spare.removeAll()
        lock.unlock()
        for buffer in leftover {
            buffer.deallocate()
        }
    }
}

private struct CopyTaskItem {
    let src: String
    let dst: String
    let relPath: String
    let size: Int64
    let mtimeSec: Int
    let mtimeUsec: Int32
}

private final class EngineState: @unchecked Sendable {
    private let lock = NSLock()
    var filesCopied = 0
    var filesSkipped = 0
    var filesFailed = 0
    var bytesCopied: Int64 = 0
    var bytesSkipped: Int64 = 0
    var bytesInFlightDelta: Int64 = 0
    var discoveredFiles = 0
    var activeFiles: Set<String> = []
    var errors: [CopyErrorItem] = []
    var cancelled = false
    var finished = false

    func setCancelled() {
        lock.lock()
        cancelled = true
        lock.unlock()
    }

    func isCancelled() -> Bool {
        lock.lock()
        let c = cancelled
        lock.unlock()
        return c
    }

    func addDiscovered() {
        lock.lock()
        discoveredFiles += 1
        lock.unlock()
    }

    func beginFile(_ rel: String) {
        lock.lock()
        activeFiles.insert(rel)
        lock.unlock()
    }

    func endFile(_ rel: String) {
        lock.lock()
        activeFiles.remove(rel)
        lock.unlock()
    }

    func addLiveBytes(_ delta: Int64) {
        lock.lock()
        bytesInFlightDelta += delta
        lock.unlock()
    }

    func recordCopied(size: Int64) {
        lock.lock()
        filesCopied += 1
        bytesCopied += size
        bytesInFlightDelta = max(0, bytesInFlightDelta - size)
        lock.unlock()
    }

    func recordSkipped(size: Int64) {
        lock.lock()
        filesSkipped += 1
        bytesSkipped += size
        lock.unlock()
    }

    func recordError(path: String, message: String) {
        lock.lock()
        filesFailed += 1
        if errors.count < 200 {
            errors.append(CopyErrorItem(path: path, message: message))
        }
        lock.unlock()
    }

    func markFinished() {
        lock.lock()
        finished = true
        lock.unlock()
    }

    func totalTransferredBytes() -> Int64 {
        lock.lock()
        let v = bytesCopied + bytesInFlightDelta
        lock.unlock()
        return v
    }

    func snapshot(elapsed: TimeInterval, instBps: Double) -> CopyProgressSnapshot {
        lock.lock()
        let liveTotal = bytesCopied + bytesInFlightDelta
        let avgBps = elapsed > 0.01 ? Double(liveTotal) / elapsed : 0
        let snap = CopyProgressSnapshot(
            filesCopied: filesCopied,
            filesSkipped: filesSkipped,
            filesFailed: filesFailed,
            bytesCopied: liveTotal,
            bytesSkipped: bytesSkipped,
            discoveredFiles: discoveredFiles,
            elapsedSeconds: elapsed,
            currentBytesPerSecond: max(0, instBps),
            averageBytesPerSecond: max(0, avgBps),
            activeFiles: Array(activeFiles.prefix(8)).sorted(),
            recentErrors: errors,
            isFinished: finished,
            wasCancelled: cancelled
        )
        lock.unlock()
        return snap
    }
}

public final class CopyEngine: @unchecked Sendable {
    private static let tmpSuffix = ".turbocopy.tmp"
    private static let mtimeToleranceSec = 2
    private static let junkNames: Set<String> = [
        ".DS_Store",
        ".Spotlight-V100",
        ".Trashes",
        ".TemporaryItems",
        ".fseventsd",
        ".AppleDouble",
        ".AppleDB",
        ".VolumeIcon.icns"
    ]
    private static let transientErrnos: Set<Int32> = [
        EIO, EAGAIN, ETIMEDOUT, ECONNRESET, EHOSTUNREACH, ENETUNREACH, EPIPE
    ]

    private let posixIO: POSIXIO
    private let stateLock = NSLock()
    private let hookLock = NSLock()
    private var activeState: EngineState?
    private var _beforeVerify: (@Sendable (String) -> Void)?

    var beforeVerify: (@Sendable (String) -> Void)? {
        get { hookLock.withLock { _beforeVerify } }
        set { hookLock.withLock { _beforeVerify = newValue } }
    }

    public convenience init() {
        self.init(posixIO: .system)
    }

    init(posixIO: POSIXIO) {
        self.posixIO = posixIO
    }

    public func cancel() {
        let state = stateLock.withLock { activeState }
        state?.setCancelled()
    }

    public func run(
        config: CopyConfiguration,
        onProgress: (@Sendable (CopyProgressSnapshot) -> Void)? = nil
    ) throws -> CopyProgressSnapshot {
        let srcURL = URL(fileURLWithPath: config.sourcePath).standardizedFileURL
        let dstURL = URL(fileURLWithPath: config.destinationPath).standardizedFileURL
        let srcRoot = srcURL.path
        let dstRoot = dstURL.path

        var isDir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: srcRoot, isDirectory: &isDir), isDir.boolValue else {
            throw CopyEngineError.sourceNotFound(srcRoot)
        }

        let resolvedSrc = Self.canonicalPath(srcRoot)
        let resolvedDst = Self.canonicalPath(dstRoot)
        if Self.pathIsSameOrInside(destination: resolvedDst, source: resolvedSrc) {
            throw CopyEngineError.destinationInsideSource
        }

        let state = EngineState()
        stateLock.withLock {
            self.activeState = state
        }
        defer {
            stateLock.withLock {
                if self.activeState === state {
                    self.activeState = nil
                }
            }
        }
        let startTime = Date()
        let bufSize = config.bufferMB * 1024 * 1024
        let buffers = BufferPool(capacity: bufSize, limit: config.workers)
        defer { buffers.drain() }

        let semaphore = DispatchSemaphore(value: config.workers * 4)
        let workerQueue = OperationQueue()
        workerQueue.maxConcurrentOperationCount = config.workers
        workerQueue.qualityOfService = .userInitiated

        var progressTimer: DispatchSourceTimer?
        if let onProgress {
            let timer = DispatchSource.makeTimerSource(queue: DispatchQueue.global(qos: .utility))
            var lastBytes: Int64 = 0
            var lastTick = Date()
            timer.schedule(deadline: .now() + 0.25, repeating: 0.5)
            timer.setEventHandler {
                let now = Date()
                let dt = max(now.timeIntervalSince(lastTick), 0.05)
                let curBytes = state.totalTransferredBytes()
                let instBps = Double(curBytes - lastBytes) / dt
                lastBytes = curBytes
                lastTick = now
                onProgress(state.snapshot(elapsed: now.timeIntervalSince(startTime), instBps: instBps))
            }
            timer.resume()
            progressTimer = timer
        }

        walkDirectory(
            srcDir: srcRoot,
            dstDir: dstRoot,
            relPrefix: "",
            config: config,
            state: state,
            semaphore: semaphore,
            workerQueue: workerQueue,
            bufSize: bufSize,
            buffers: buffers
        )

        workerQueue.waitUntilAllOperationsAreFinished()
        progressTimer?.cancel()
        state.markFinished()

        let totalElapsed = Date().timeIntervalSince(startTime)
        let finalSnap = state.snapshot(elapsed: totalElapsed, instBps: 0)
        onProgress?(finalSnap)
        return finalSnap
    }

    private static func canonicalPath(_ path: String) -> String {
        var url = URL(fileURLWithPath: path).standardizedFileURL
        var missingComponents: [String] = []
        while !FileManager.default.fileExists(atPath: url.path) {
            let parent = url.deletingLastPathComponent()
            if parent.path == url.path { break }
            missingComponents.append(url.lastPathComponent)
            url = parent
        }
        var resolved = url.resolvingSymlinksInPath().standardizedFileURL
        for component in missingComponents.reversed() {
            resolved.appendPathComponent(component)
        }
        return resolved.standardizedFileURL.path
    }

    /// Component comparison after symlink resolution. Each component is NFC, so a sibling
    /// such as `src-dest` is not treated as inside `src`, and NFC/NFD spellings of the same
    /// name are the same component.
    private static func pathIsSameOrInside(destination: String, source: String) -> Bool {
        let dst = pathComponents(destination)
        let src = pathComponents(source)
        guard dst.count >= src.count else { return false }
        let caseSensitive = volumeIsCaseSensitive(source)
        for index in 0..<src.count {
            if !componentsEqual(dst[index], src[index], caseSensitive: caseSensitive) {
                return false
            }
        }
        return true
    }

    private static func pathComponents(_ path: String) -> [String] {
        path.split(separator: "/", omittingEmptySubsequences: true).map {
            String($0).precomposedStringWithCanonicalMapping
        }
    }

    private static func componentsEqual(_ lhs: String, _ rhs: String, caseSensitive: Bool) -> Bool {
        if caseSensitive {
            return lhs == rhs
        }
        return lhs.caseInsensitiveCompare(rhs) == .orderedSame
    }

    private static func volumeIsCaseSensitive(_ path: String) -> Bool {
        var url = URL(fileURLWithPath: path)
        while !FileManager.default.fileExists(atPath: url.path) {
            let parent = url.deletingLastPathComponent()
            if parent.path == url.path { break }
            url = parent
        }
        let values = try? url.resourceValues(forKeys: [.volumeSupportsCaseSensitiveNamesKey])
        return values?.volumeSupportsCaseSensitiveNames == true
    }

    static func tempFilePath(for destinationPath: String, threadID: UInt32) -> String {
        "\(destinationPath)\(tmpSuffix).\(threadID)"
    }

    static func isTempFileName(_ name: String) -> Bool {
        if name.hasSuffix(tmpSuffix) {
            return true
        }
        guard let range = name.range(of: "\(tmpSuffix).", options: .backwards) else {
            return false
        }
        let tidSuffix = name[range.upperBound...]
        return !tidSuffix.isEmpty && tidSuffix.allSatisfy { $0.isASCII && $0.isNumber }
    }

    private func isJunk(_ name: String, includeJunk: Bool) -> Bool {
        if Self.isTempFileName(name) { return true }
        if includeJunk { return false }
        return Self.junkNames.contains(name) || name.hasPrefix("._")
    }

    private func walkDirectory(
        srcDir: String,
        dstDir: String,
        relPrefix: String,
        config: CopyConfiguration,
        state: EngineState,
        semaphore: DispatchSemaphore,
        workerQueue: OperationQueue,
        bufSize: Int,
        buffers: BufferPool
    ) {
        if state.isCancelled() { return }

        guard let dir = opendir(srcDir) else {
            state.recordError(path: srcDir, message: String(cString: strerror(errno)))
            return
        }
        defer { closedir(dir) }

        if !config.dryRun {
            do {
                try FileManager.default.createDirectory(atPath: dstDir, withIntermediateDirectories: true)
            } catch {
                state.recordError(path: dstDir, message: error.localizedDescription)
                return
            }
        }

        var subdirs: [(String, String, String)] = []

        while let entryPtr = readdir(dir) {
            if state.isCancelled() { break }

            let name = withUnsafePointer(to: &entryPtr.pointee.d_name) {
                $0.withMemoryRebound(to: CChar.self, capacity: Int(MAXNAMLEN)) {
                    String(cString: $0)
                }
            }

            if name == "." || name == ".." { continue }
            if isJunk(name, includeJunk: config.includeJunk) { continue }

            let srcPath = srcDir + "/" + name
            let dstPath = dstDir + "/" + name
            let relPath = relPrefix.isEmpty ? name : relPrefix + "/" + name

            var st = stat()
            if lstat(srcPath, &st) != 0 {
                state.recordError(path: srcPath, message: String(cString: strerror(errno)))
                continue
            }

            let mode = st.st_mode & S_IFMT
            if mode == S_IFLNK {
                continue
            } else if mode == S_IFDIR {
                if config.excludeSparsebundle && name.hasSuffix(".sparsebundle") {
                    continue
                }
                subdirs.append((srcPath, dstPath, relPath))
            } else if mode == S_IFREG {
                let mtimeSec = st.st_mtimespec.tv_sec
                let mtimeUsec = Int32(st.st_mtimespec.tv_nsec / 1000)
                let taskItem = CopyTaskItem(
                    src: srcPath,
                    dst: dstPath,
                    relPath: relPath,
                    size: st.st_size,
                    mtimeSec: mtimeSec,
                    mtimeUsec: mtimeUsec
                )
                state.addDiscovered()
                semaphore.wait()
                workerQueue.addOperation {
                    defer { semaphore.signal() }
                    self.execute(item: taskItem, config: config, state: state, bufSize: bufSize, buffers: buffers)
                }
            }
        }

        for (subSrc, subDst, subRel) in subdirs {
            if state.isCancelled() { break }
            walkDirectory(
                srcDir: subSrc,
                dstDir: subDst,
                relPrefix: subRel,
                config: config,
                state: state,
                semaphore: semaphore,
                workerQueue: workerQueue,
                bufSize: bufSize,
                buffers: buffers
            )
        }
    }

    private func shouldSkip(item: CopyTaskItem) -> Bool {
        var st = stat()
        if stat(item.dst, &st) != 0 {
            return false
        }
        if st.st_size != item.size {
            return false
        }
        return abs(st.st_mtimespec.tv_sec - item.mtimeSec) <= Self.mtimeToleranceSec
    }

    private func execute(
        item: CopyTaskItem,
        config: CopyConfiguration,
        state: EngineState,
        bufSize: Int,
        buffers: BufferPool
    ) {
        if state.isCancelled() { return }

        if config.resume && shouldSkip(item: item) {
            state.recordSkipped(size: item.size)
            return
        }

        if config.dryRun {
            state.recordCopied(size: item.size)
            return
        }

        state.beginFile(item.relPath)
        defer { state.endFile(item.relPath) }

        var lastMessage = "Errore sconosciuto"
        for attempt in 0...config.retries {
            if state.isCancelled() { return }
            let result = copyFilePOSIX(
                item: item,
                bufSize: bufSize,
                state: state,
                verify: config.verify,
                buffers: buffers
            )
            switch result {
            case .success:
                state.recordCopied(size: item.size)
                return
            case .cancelled:
                return
            case .failure(_, let msg, let transient):
                lastMessage = msg
                if transient && attempt < config.retries {
                    let delay = min(pow(2.0, Double(attempt)), 8.0)
                    Thread.sleep(forTimeInterval: delay)
                    continue
                }
                state.recordError(path: item.src, message: lastMessage)
                return
            }
        }
        state.recordError(path: item.src, message: lastMessage)
    }

    private enum CopyResult {
        case success
        case cancelled
        case failure(Int32, String, Bool)
    }

    private func copyFilePOSIX(
        item: CopyTaskItem,
        bufSize: Int,
        state: EngineState,
        verify: Bool,
        buffers: BufferPool
    ) -> CopyResult {
        let tid = pthread_mach_thread_np(pthread_self())
        let tmpDst = Self.tempFilePath(for: item.dst, threadID: tid)

        let fdIn = open(item.src, O_RDONLY)
        if fdIn < 0 {
            let err = errno
            return .failure(err, String(cString: strerror(err)), Self.transientErrnos.contains(err))
        }
        defer { close(fdIn) }

        let fdOut = open(tmpDst, O_WRONLY | O_CREAT | O_TRUNC, 0o644)
        if fdOut < 0 {
            let err = errno
            return .failure(err, String(cString: strerror(err)), Self.transientErrnos.contains(err))
        }

        let buffer = buffers.borrow()
        defer { buffers.recycle(buffer) }
        var sourceHasher = SHA256()

        var copiedThisAttempt: Int64 = 0
        var failed = false
        var failErrno: Int32 = 0
        var failMsg = ""

        while true {
            if state.isCancelled() {
                _ = posixIO.close(fdOut)
                unlink(tmpDst)
                if copiedThisAttempt > 0 { state.addLiveBytes(-copiedThisAttempt) }
                return .cancelled
            }

            let nRead = posixIO.read(fdIn, UnsafeMutableRawPointer(buffer), bufSize)
            if nRead < 0 {
                if errno == EINTR { continue }
                failErrno = errno
                failMsg = String(cString: strerror(failErrno))
                failed = true
                break
            }
            if nRead == 0 {
                break
            }

            var offset = 0
            while offset < nRead {
                let nWritten = posixIO.write(fdOut, UnsafeRawPointer(buffer.advanced(by: offset)), nRead - offset)
                if nWritten < 0 {
                    if errno == EINTR {
                        if state.isCancelled() {
                            _ = posixIO.close(fdOut)
                            unlink(tmpDst)
                            if copiedThisAttempt > 0 { state.addLiveBytes(-copiedThisAttempt) }
                            return .cancelled
                        }
                        continue
                    }
                    failErrno = errno != 0 ? errno : EIO
                    failMsg = String(cString: strerror(failErrno))
                    failed = true
                    break
                }
                if nWritten == 0 {
                    failErrno = EIO
                    failMsg = String(cString: strerror(EIO))
                    failed = true
                    break
                }
                offset += nWritten
            }
            if failed { break }

            copiedThisAttempt += Int64(nRead)
            state.addLiveBytes(Int64(nRead))
            if verify {
                sourceHasher.update(bufferPointer: UnsafeRawBufferPointer(start: UnsafeRawPointer(buffer), count: nRead))
            }
        }

        let closeResult = posixIO.close(fdOut)
        if !failed && closeResult != 0 {
            failErrno = errno != 0 ? errno : EIO
            failMsg = String(cString: strerror(failErrno))
            failed = true
        }

        if failed {
            unlink(tmpDst)
            if copiedThisAttempt > 0 { state.addLiveBytes(-copiedThisAttempt) }
            return .failure(failErrno, failMsg, Self.transientErrnos.contains(failErrno))
        }

        if verify, let rejected = rejectUnlessVerified(
            tmpDst: tmpDst,
            expected: sourceHasher.finalize(),
            buffer: buffer,
            bufSize: bufSize,
            state: state,
            copied: copiedThisAttempt
        ) {
            return rejected
        }

        var times = [
            timeval(tv_sec: item.mtimeSec, tv_usec: item.mtimeUsec),
            timeval(tv_sec: item.mtimeSec, tv_usec: item.mtimeUsec)
        ]
        utimes(tmpDst, &times)

        if rename(tmpDst, item.dst) != 0 {
            let err = errno
            unlink(tmpDst)
            if copiedThisAttempt > 0 { state.addLiveBytes(-copiedThisAttempt) }
            return .failure(err, String(cString: strerror(err)), Self.transientErrnos.contains(err))
        }

        return .success
    }

    /// Nil when the bytes written to `tmpDst` match `expected`. A returned result already removed the temp file.
    private func rejectUnlessVerified(
        tmpDst: String,
        expected: SHA256.Digest,
        buffer: UnsafeMutablePointer<UInt8>,
        bufSize: Int,
        state: EngineState,
        copied: Int64
    ) -> CopyResult? {
        if state.isCancelled() {
            unlink(tmpDst)
            if copied > 0 { state.addLiveBytes(-copied) }
            return .cancelled
        }

        let hook = hookLock.withLock { _beforeVerify }
        hook?(tmpDst)

        var st = stat()
        if stat(tmpDst, &st) != 0 || st.st_size != copied {
            unlink(tmpDst)
            if copied > 0 { state.addLiveBytes(-copied) }
            return .failure(EIO, "Verifica del contenuto non riuscita", true)
        }

        let fd = open(tmpDst, O_RDONLY)
        if fd < 0 {
            let err = errno != 0 ? errno : EIO
            unlink(tmpDst)
            if copied > 0 { state.addLiveBytes(-copied) }
            return .failure(err, String(cString: strerror(err)), Self.transientErrnos.contains(err))
        }
        defer { close(fd) }

        var hasher = SHA256()
        var seen: Int64 = 0
        while true {
            if state.isCancelled() {
                unlink(tmpDst)
                if copied > 0 { state.addLiveBytes(-copied) }
                return .cancelled
            }
            let n = posixIO.read(fd, UnsafeMutableRawPointer(buffer), bufSize)
            if n < 0 {
                if errno == EINTR { continue }
                let err = errno != 0 ? errno : EIO
                unlink(tmpDst)
                if copied > 0 { state.addLiveBytes(-copied) }
                return .failure(err, String(cString: strerror(err)), Self.transientErrnos.contains(err))
            }
            if n == 0 { break }
            hasher.update(bufferPointer: UnsafeRawBufferPointer(start: UnsafeRawPointer(buffer), count: n))
            seen += Int64(n)
        }

        if seen != copied || hasher.finalize() != expected {
            unlink(tmpDst)
            if copied > 0 { state.addLiveBytes(-copied) }
            return .failure(EIO, "Verifica del contenuto non riuscita", true)
        }
        return nil
    }
}
