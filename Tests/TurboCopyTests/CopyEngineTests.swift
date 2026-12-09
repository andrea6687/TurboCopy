import CryptoKit
import Darwin
import XCTest
@testable import TurboCopyCore

final class CopyEngineTests: XCTestCase {
    private var tempDir: URL!

    override func setUpWithError() throws {
        tempDir = FileManager.default.temporaryDirectory
            .appendingPathComponent("TurboCopyTests-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        if let tempDir {
            try? FileManager.default.removeItem(at: tempDir)
        }
    }

    func testParallelCopyAndResume() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        let sub = src.appendingPathComponent("sub")
        let sb = src.appendingPathComponent("Backup.sparsebundle")

        try FileManager.default.createDirectory(at: sub, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: sb, withIntermediateDirectories: true)

        let data1 = Data(repeating: 0x41, count: 64 * 1024)
        let data2 = Data(repeating: 0x42, count: 128 * 1024)
        try data1.write(to: src.appendingPathComponent("file1.bin"))
        try data2.write(to: sub.appendingPathComponent("file2.bin"))
        try Data("junk".utf8).write(to: src.appendingPathComponent(".DS_Store"))
        try Data("apple".utf8).write(to: src.appendingPathComponent("._file1.bin"))
        try Data("band".utf8).write(to: sb.appendingPathComponent("band0"))

        let engine = CopyEngine()

        // 1. Copy excluding sparsebundle and junk
        let cfg1 = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 4,
            bufferMB: 1,
            resume: true,
            includeJunk: false,
            excludeSparsebundle: true,
            dryRun: false
        )
        let snap1 = try engine.run(config: cfg1)
        XCTAssertEqual(snap1.filesCopied, 2)
        XCTAssertEqual(snap1.filesSkipped, 0)
        XCTAssertEqual(snap1.filesFailed, 0)
        XCTAssertEqual(try Data(contentsOf: dst.appendingPathComponent("file1.bin")), data1)
        XCTAssertEqual(try Data(contentsOf: dst.appendingPathComponent("sub/file2.bin")), data2)
        XCTAssertFalse(FileManager.default.fileExists(atPath: dst.appendingPathComponent(".DS_Store").path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: dst.appendingPathComponent("._file1.bin").path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: dst.appendingPathComponent("Backup.sparsebundle").path))

        // 2. Resume run should skip identical files
        let snap2 = try engine.run(config: cfg1)
        XCTAssertEqual(snap2.filesCopied, 0)
        XCTAssertEqual(snap2.filesSkipped, 2)
        XCTAssertEqual(snap2.filesFailed, 0)

        // 3. Include sparsebundle -> copies only band0
        var cfg3 = cfg1
        cfg3.excludeSparsebundle = false
        let snap3 = try engine.run(config: cfg3)
        XCTAssertEqual(snap3.filesCopied, 1)
        XCTAssertEqual(snap3.filesSkipped, 2)
        XCTAssertTrue(FileManager.default.fileExists(atPath: dst.appendingPathComponent("Backup.sparsebundle/band0").path))
    }

    func testRejectDestinationInsideSource() {
        let src = tempDir.appendingPathComponent("src")
        try? FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        let cfg = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: src.appendingPathComponent("nested").path
        )
        XCTAssertThrowsError(try CopyEngine().run(config: cfg))
    }

    func testSkipsTurboCopyTempFiles() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)

        let keepData = Data("real content".utf8)
        let keepURL = src.appendingPathComponent("photo.jpg")
        try keepData.write(to: keepURL)

        let tidTempPath = CopyEngine.tempFilePath(for: keepURL.path, threadID: 4242)
        let tidTempURL = URL(fileURLWithPath: tidTempPath)
        try Data("partial tid".utf8).write(to: tidTempURL)

        let bareTempURL = src.appendingPathComponent("legacy.bin.turbocopy.tmp")
        try Data("partial bare".utf8).write(to: bareTempURL)

        XCTAssertTrue(CopyEngine.isTempFileName(tidTempURL.lastPathComponent))
        XCTAssertTrue(CopyEngine.isTempFileName(bareTempURL.lastPathComponent))
        XCTAssertFalse(CopyEngine.isTempFileName("photo.jpg"))
        XCTAssertFalse(CopyEngine.isTempFileName("photo.jpg.turbocopy.tmp.bak"))

        for includeJunk in [false, true] {
            let runDst = dst.appendingPathComponent(includeJunk ? "with-junk" : "default")
            let cfg = CopyConfiguration(
                sourcePath: src.path,
                destinationPath: runDst.path,
                workers: 2,
                bufferMB: 1,
                includeJunk: includeJunk
            )
            let snap = try CopyEngine().run(config: cfg)
            XCTAssertEqual(snap.filesCopied, 1)
            XCTAssertEqual(snap.filesFailed, 0)
            XCTAssertTrue(FileManager.default.fileExists(atPath: runDst.appendingPathComponent("photo.jpg").path))
            XCTAssertFalse(FileManager.default.fileExists(atPath: runDst.appendingPathComponent(tidTempURL.lastPathComponent).path))
            XCTAssertFalse(FileManager.default.fileExists(atPath: runDst.appendingPathComponent(bareTempURL.lastPathComponent).path))
        }
    }

    func testRejectDestinationInsideSourceViaSymlink() throws {
        let src = tempDir.appendingPathComponent("src")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        try Data("hello".utf8).write(to: src.appendingPathComponent("file.txt"))

        let linkToSrc = tempDir.appendingPathComponent("link_to_src")
        try FileManager.default.createSymbolicLink(at: linkToSrc, withDestinationURL: src)

        let sameViaSymlink = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: linkToSrc.path
        )
        XCTAssertThrowsError(try CopyEngine().run(config: sameViaSymlink)) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }

        let nestedViaSymlink = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: linkToSrc.appendingPathComponent("nested/deep").path
        )
        XCTAssertThrowsError(try CopyEngine().run(config: nestedViaSymlink)) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }

        let srcViaSymlink = CopyConfiguration(
            sourcePath: linkToSrc.path,
            destinationPath: src.appendingPathComponent("nested").path
        )
        XCTAssertThrowsError(try CopyEngine().run(config: srcViaSymlink)) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }

        let sibling = tempDir.appendingPathComponent("src2")
        let siblingCfg = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: sibling.path,
            workers: 2,
            bufferMB: 1
        )
        let snap = try CopyEngine().run(config: siblingCfg)
        XCTAssertEqual(snap.filesCopied, 1)
        XCTAssertEqual(snap.filesFailed, 0)
    }

    func testCancelDuringConcurrentRun() throws {
        let src = tempDir.appendingPathComponent("src")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)

        let payload = Data(repeating: 0x55, count: 64 * 1024)
        for i in 0..<20 {
            try payload.write(to: src.appendingPathComponent("file_\(i).bin"))
        }

        let engine = CopyEngine()
        let stopCancelling = NSLock()
        var keepCancelling = true

        let cancelDone = expectation(description: "canceller finishes")
        DispatchQueue.global(qos: .utility).async {
            while stopCancelling.withLock({ keepCancelling }) {
                engine.cancel()
                Thread.sleep(forTimeInterval: 0.0005)
            }
            cancelDone.fulfill()
        }

        for iter in 0..<8 {
            let dst = tempDir.appendingPathComponent("dst_\(iter)")
            let cfg = CopyConfiguration(
                sourcePath: src.path,
                destinationPath: dst.path,
                workers: 4,
                bufferMB: 1
            )
            let snap = try engine.run(config: cfg)
            XCTAssertTrue(snap.isFinished)
            XCTAssertEqual(snap.filesFailed, 0)
            if let entries = try? FileManager.default.contentsOfDirectory(at: dst, includingPropertiesForKeys: nil) {
                for entry in entries where !entry.lastPathComponent.contains(".turbocopy.tmp") {
                    XCTAssertEqual(try Data(contentsOf: entry), payload)
                }
            }
        }

        stopCancelling.withLock { keepCancelling = false }
        wait(for: [cancelDone], timeout: 5.0)
    }

    func testRetriesReadAndWriteOnEINTR() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)

        let payload = Data((0..<(128 * 1024)).map { UInt8($0 & 0xFF) })
        try payload.write(to: src.appendingPathComponent("sample.bin"))

        final class Counters: @unchecked Sendable {
            let lock = NSLock()
            var readInjected = false
            var writeInjected = false
        }
        let counters = Counters()

        let io = POSIXIO(
            read: { fd, buf, count in
                let shouldInterrupt = counters.lock.withLock { () -> Bool in
                    if !counters.readInjected {
                        counters.readInjected = true
                        return true
                    }
                    return false
                }
                if shouldInterrupt {
                    errno = EINTR
                    return -1
                }
                return Darwin.read(fd, buf, count)
            },
            write: { fd, buf, count in
                let shouldInterrupt = counters.lock.withLock { () -> Bool in
                    if !counters.writeInjected {
                        counters.writeInjected = true
                        return true
                    }
                    return false
                }
                if shouldInterrupt {
                    errno = EINTR
                    return -1
                }
                return Darwin.write(fd, buf, count)
            },
            close: { Darwin.close($0) }
        )

        let cfg = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 1,
            bufferMB: 1,
            retries: 0
        )
        let snap = try CopyEngine(posixIO: io).run(config: cfg)
        XCTAssertTrue(counters.readInjected)
        XCTAssertTrue(counters.writeInjected)
        XCTAssertEqual(snap.filesCopied, 1)
        XCTAssertEqual(snap.filesFailed, 0)
        XCTAssertEqual(try Data(contentsOf: dst.appendingPathComponent("sample.bin")), payload)
    }

    func testFailsAndDoesNotPublishWhenCloseFails() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)

        try Data("important data".utf8).write(to: src.appendingPathComponent("doc.txt"))

        let io = POSIXIO(
            read: { Darwin.read($0, $1, $2) },
            write: { Darwin.write($0, $1, $2) },
            close: { fd in
                _ = Darwin.close(fd)
                errno = ENOSPC
                return -1
            }
        )

        let cfg = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 1,
            bufferMB: 1,
            retries: 0
        )
        let snap = try CopyEngine(posixIO: io).run(config: cfg)
        XCTAssertEqual(snap.filesCopied, 0)
        XCTAssertEqual(snap.filesFailed, 1)
        XCTAssertFalse(FileManager.default.fileExists(atPath: dst.appendingPathComponent("doc.txt").path))
        let remaining = try FileManager.default.contentsOfDirectory(atPath: dst.path)
        XCTAssertTrue(remaining.isEmpty, "Temp files should be cleaned up on close failure, found: \(remaining)")
    }

    func testTreeHashesMatchSourceIncludingUnicodeSpacesAndEmptyFiles() throws {
        let src = tempDir.appendingPathComponent("src")
        let nested = src
            .appendingPathComponent("sotto cartella")
            .appendingPathComponent("名前")
        let emptyDir = nested.appendingPathComponent("vuoti")
        try FileManager.default.createDirectory(at: emptyDir, withIntermediateDirectories: true)

        let large = Data(repeating: 0xA5, count: 4 * 1024 * 1024)
        let small = Data([0x01])
        try large.write(to: src.appendingPathComponent("large.bin"))
        try small.write(to: src.appendingPathComponent("piccolo.dat"))
        try Data().write(to: src.appendingPathComponent("vuoto"))
        try Data("spazi nel nome".utf8).write(to: src.appendingPathComponent("nome con spazi.bin"))
        try Data("ユニコード èà".utf8).write(to: nested.appendingPathComponent("file èà ß.txt"))
        try Data().write(to: emptyDir.appendingPathComponent("empty.txt"))

        let sourceBefore = try fileHashes(under: src)
        XCTAssertEqual(sourceBefore.count, 6)

        let dst = tempDir.appendingPathComponent("dst")
        let cfg = CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 4,
            bufferMB: 1,
            retries: 0,
            resume: true
        )
        let snap = try CopyEngine().run(config: cfg)
        XCTAssertEqual(snap.filesCopied, 6)
        XCTAssertEqual(snap.filesFailed, 0)
        XCTAssertEqual(try fileHashes(under: dst), sourceBefore)
        XCTAssertEqual(try fileHashes(under: src), sourceBefore)

        let replacement = Data(repeating: 0x5A, count: 48 * 1024)
        try replacement.write(to: src.appendingPathComponent("large.bin"))
        let overwrittenSource = try fileHashes(under: src)
        XCTAssertNotEqual(overwrittenSource["large.bin"], sourceBefore["large.bin"])

        let snapOverwrite = try CopyEngine().run(config: cfg)
        XCTAssertEqual(snapOverwrite.filesCopied, 1)
        XCTAssertEqual(snapOverwrite.filesSkipped, 5)
        XCTAssertEqual(snapOverwrite.filesFailed, 0)
        XCTAssertEqual(try fileHashes(under: dst), overwrittenSource)

        try Data("diverso".utf8).write(to: dst.appendingPathComponent("nome con spazi.bin"))
        var force = cfg
        force.resume = false
        let snapForce = try CopyEngine().run(config: force)
        XCTAssertEqual(snapForce.filesCopied, 6)
        XCTAssertEqual(snapForce.filesFailed, 0)
        XCTAssertEqual(try fileHashes(under: dst), overwrittenSource)
        XCTAssertEqual(try fileHashes(under: src), overwrittenSource)
    }

    func testDestinationBoundaryUsesNormalizedComponents() throws {
        let src = tempDir.appendingPathComponent("src")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        try Data("a".utf8).write(to: src.appendingPathComponent("a.txt"))

        let sibling = tempDir.appendingPathComponent("src-dest")
        let siblingSnap = try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: sibling.path,
            workers: 1,
            bufferMB: 1,
            retries: 0
        ))
        XCTAssertEqual(siblingSnap.filesCopied, 1)
        XCTAssertEqual(siblingSnap.filesFailed, 0)
        XCTAssertEqual(try Data(contentsOf: sibling.appendingPathComponent("a.txt")), Data("a".utf8))

        let viaParent = src.appendingPathComponent("../src-other")
        let viaSnap = try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: viaParent.path,
            workers: 1,
            bufferMB: 1,
            retries: 0
        ))
        XCTAssertEqual(viaSnap.filesCopied, 1)
        XCTAssertEqual(viaSnap.filesFailed, 0)

        let nfcName = "caf\u{00E9}"
        let nfdName = "cafe\u{0301}"
        let nfcSrc = tempDir.appendingPathComponent(nfcName)
        try FileManager.default.createDirectory(at: nfcSrc, withIntermediateDirectories: true)
        try Data("b".utf8).write(to: nfcSrc.appendingPathComponent("b.txt"))
        let nfdSibling = tempDir.appendingPathComponent(nfdName + "-dest")
        let unicodeSnap = try CopyEngine().run(config: CopyConfiguration(
            sourcePath: nfcSrc.path,
            destinationPath: nfdSibling.path,
            workers: 1,
            bufferMB: 1,
            retries: 0
        ))
        XCTAssertEqual(unicodeSnap.filesCopied, 1)
        XCTAssertEqual(unicodeSnap.filesFailed, 0)

        let sameNfd = tempDir.appendingPathComponent(nfdName)
        XCTAssertThrowsError(try CopyEngine().run(config: CopyConfiguration(
            sourcePath: nfcSrc.path,
            destinationPath: sameNfd.path,
            workers: 1,
            bufferMB: 1
        ))) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }

        XCTAssertThrowsError(try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: src.path,
            workers: 1,
            bufferMB: 1
        ))) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }

        XCTAssertThrowsError(try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: src.appendingPathComponent("nested").path,
            workers: 1,
            bufferMB: 1
        ))) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: src.appendingPathComponent("nested").path))

        let link = tempDir.appendingPathComponent("src-link")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: src)
        XCTAssertThrowsError(try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: link.appendingPathComponent("inside").path,
            workers: 1,
            bufferMB: 1
        ))) { error in
            guard case CopyEngineError.destinationInsideSource = error else {
                return XCTFail("Expected destinationInsideSource, got \(error)")
            }
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: src.appendingPathComponent("inside").path))
    }

    func testMissingSourceThrowsAndWritesNothing() {
        let dst = tempDir.appendingPathComponent("dst")
        let cfg = CopyConfiguration(
            sourcePath: tempDir.appendingPathComponent("missing").path,
            destinationPath: dst.path,
            workers: 2,
            bufferMB: 1
        )
        XCTAssertThrowsError(try CopyEngine().run(config: cfg)) { error in
            guard case CopyEngineError.sourceNotFound = error else {
                return XCTFail("Expected sourceNotFound, got \(error)")
            }
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: dst.path))
    }

    func testUnwritableDestinationRecordsFailure() throws {
        let src = tempDir.appendingPathComponent("src")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        try Data("data".utf8).write(to: src.appendingPathComponent("a.txt"))

        let locked = tempDir.appendingPathComponent("locked")
        try FileManager.default.createDirectory(at: locked, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: locked.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: locked.path)
        }

        let dst = locked.appendingPathComponent("out")
        let snap = try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 2,
            bufferMB: 1,
            retries: 0
        ))
        XCTAssertEqual(snap.filesCopied, 0)
        XCTAssertGreaterThan(snap.filesFailed, 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: dst.appendingPathComponent("a.txt").path))
    }

    func testCorruptedFileAfterWriteIsNotPublished() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: dst, withIntermediateDirectories: true)

        let payload = Data(repeating: 0xAB, count: 1500 * 1024)
        try payload.write(to: src.appendingPathComponent("data.bin"))
        let previous = Data("previous-contents".utf8)
        let published = dst.appendingPathComponent("data.bin")
        try previous.write(to: published)

        let engine = CopyEngine()
        engine.beforeVerify = { path in
            Self.flipLastByte(path)
        }
        let snap = try engine.run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 1,
            bufferMB: 1,
            retries: 0,
            resume: false
        ))

        XCTAssertEqual(snap.filesCopied, 0)
        XCTAssertEqual(snap.filesFailed, 1)
        XCTAssertTrue(snap.recentErrors.first?.message.lowercased().contains("verifica") == true)
        XCTAssertEqual(try Data(contentsOf: published), previous)
        let leftovers = try FileManager.default.contentsOfDirectory(atPath: dst.path)
            .filter { $0.contains(".turbocopy.tmp") }
        XCTAssertTrue(leftovers.isEmpty)
    }

    func testVerificationMismatchIsRetried() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        let payload = Data(repeating: 0xCD, count: 64 * 1024)
        try payload.write(to: src.appendingPathComponent("data.bin"))

        let counter = AttemptCounter()
        let engine = CopyEngine()
        engine.beforeVerify = { path in
            if counter.next() == 1 {
                Self.flipLastByte(path)
            }
        }
        let snap = try engine.run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 1,
            bufferMB: 1,
            retries: 1,
            resume: false
        ))

        XCTAssertEqual(counter.count, 2)
        XCTAssertEqual(snap.filesCopied, 1)
        XCTAssertEqual(snap.filesFailed, 0)
        XCTAssertEqual(try Data(contentsOf: dst.appendingPathComponent("data.bin")), payload)
    }

    func testVerifyOffDoesNotReadTheDestinationBack() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        try FileManager.default.createDirectory(at: src, withIntermediateDirectories: true)
        let payload = Data(repeating: 0x11, count: 32 * 1024)
        try payload.write(to: src.appendingPathComponent("data.bin"))

        let counter = AttemptCounter()
        let engine = CopyEngine()
        engine.beforeVerify = { path in
            counter.next()
            Self.flipLastByte(path)
        }
        let snap = try engine.run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 1,
            bufferMB: 1,
            retries: 0,
            resume: false,
            verify: false
        ))

        XCTAssertEqual(counter.count, 0)
        XCTAssertEqual(snap.filesCopied, 1)
        XCTAssertEqual(snap.filesFailed, 0)
        XCTAssertEqual(try Data(contentsOf: dst.appendingPathComponent("data.bin")), payload)
    }

    func testManySmallFilesMatchSource() throws {
        let src = tempDir.appendingPathComponent("src")
        let dst = tempDir.appendingPathComponent("dst")
        let count = 400
        for i in 0..<count {
            let dir = src.appendingPathComponent("g\(i % 10)")
            try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
            let size = i % 11 == 0 ? 0 : (i * 977) % (200 * 1024)
            var data = Data(count: size)
            if size > 0 {
                data[0] = UInt8(i & 0xFF)
                data[size - 1] = UInt8((i >> 8) & 0xFF)
                if size > 2 {
                    data[size / 2] = UInt8((i * 3) & 0xFF)
                }
            }
            try data.write(to: dir.appendingPathComponent("f\(i).bin"))
        }

        let snap = try CopyEngine().run(config: CopyConfiguration(
            sourcePath: src.path,
            destinationPath: dst.path,
            workers: 8,
            bufferMB: 8,
            retries: 0,
            resume: false
        ))
        XCTAssertEqual(snap.filesFailed, 0)
        XCTAssertEqual(snap.filesCopied, count)
        XCTAssertEqual(snap.filesSkipped, 0)
        XCTAssertEqual(try fileHashes(under: src), try fileHashes(under: dst))
    }

    private final class AttemptCounter: @unchecked Sendable {
        private let lock = NSLock()
        private var value = 0

        var count: Int { lock.withLock { value } }

        func next() -> Int {
            lock.withLock {
                value += 1
                return value
            }
        }
    }

    private static func flipLastByte(_ path: String) {
        let fd = open(path, O_RDWR)
        precondition(fd >= 0, "open \(path) failed")
        defer { _ = close(fd) }
        let end = lseek(fd, 0, SEEK_END)
        precondition(end > 0)
        precondition(lseek(fd, end - 1, SEEK_SET) == end - 1)
        var byte: UInt8 = 0
        precondition(read(fd, &byte, 1) == 1)
        byte ^= 0xFF
        precondition(lseek(fd, end - 1, SEEK_SET) == end - 1)
        precondition(write(fd, &byte, 1) == 1)
    }

    private func fileHashes(under root: URL) throws -> [String: String] {
        let resolvedRoot = root.resolvingSymlinksInPath().standardizedFileURL
        let rootPath = resolvedRoot.path
        let prefix = rootPath.hasSuffix("/") ? rootPath : rootPath + "/"
        let keys: Set<URLResourceKey> = [.isRegularFileKey]
        guard let enumerator = FileManager.default.enumerator(
            at: resolvedRoot,
            includingPropertiesForKeys: Array(keys),
            options: []
        ) else {
            return [:]
        }
        var hashes: [String: String] = [:]
        for case let url as URL in enumerator {
            let values = try url.resourceValues(forKeys: keys)
            guard values.isRegularFile == true else { continue }
            let resolved = url.resolvingSymlinksInPath().standardizedFileURL
            let path = resolved.path
            guard path.hasPrefix(prefix) else {
                XCTFail("Expected \(path) to be inside \(prefix)")
                continue
            }
            let key = String(path.dropFirst(prefix.count)).precomposedStringWithCanonicalMapping
            hashes[key] = SHA256.hash(data: try Data(contentsOf: resolved))
                .map { String(format: "%02x", $0) }
                .joined()
        }
        return hashes
    }
}
