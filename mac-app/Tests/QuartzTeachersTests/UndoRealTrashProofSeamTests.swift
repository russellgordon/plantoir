import XCTest
@testable import QuartzTeachers

/// The real-Trash proof of #899 U5b step 0 exists only in a Debug build: the
/// whole file sits inside `#if DEBUG`, and so does its one call in
/// `PlantoirMain`, so a Release build holds none of it. Read as source text,
/// as the sweep's seams are judged.
final class UndoRealTrashProofSeamTests: XCTestCase {

    // MARK: - Computed properties

    private var appSource: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers", isDirectory: true)
    }

    // MARK: - Functions

    func testTheProofFileIsWhollyDebugOnly() throws {
        let fileURL: URL = appSource.appendingPathComponent("Models/Undo/UndoRealTrashProof.swift")
        let text: String = try String(contentsOf: fileURL, encoding: .utf8)
        let trimmed: String = text.trimmingCharacters(in: .whitespacesAndNewlines)
        XCTAssertTrue(trimmed.hasPrefix("#if DEBUG"), "the proof must start inside #if DEBUG")
        XCTAssertTrue(trimmed.hasSuffix("#endif"), "the proof must end with its #endif")
    }

    func testTheProofIsCalledOnlyInsideDebug() throws {
        let fileURL: URL = appSource.appendingPathComponent("App/PlantoirMain.swift")
        let text: String = try String(contentsOf: fileURL, encoding: .utf8)
        var insideDebug: Bool = false
        var calls: Int = 0
        for line in text.components(separatedBy: "\n") {
            let trimmed: String = line.trimmingCharacters(in: .whitespaces)
            if trimmed == "#if DEBUG" {
                insideDebug = true
            } else if trimmed == "#endif" {
                insideDebug = false
            } else if trimmed.contains("UndoRealTrashProof.") {
                calls += 1
                XCTAssertTrue(insideDebug, "a call to the proof outside #if DEBUG: \(trimmed)")
            }
        }
        XCTAssertEqual(calls, 2)
    }
}
