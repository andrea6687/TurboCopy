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
}
