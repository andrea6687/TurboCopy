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
}
