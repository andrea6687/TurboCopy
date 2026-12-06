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
}
