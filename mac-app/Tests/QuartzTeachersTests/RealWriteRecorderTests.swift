import XCTest
@testable import QuartzTeachers

/// What the recorder sees and does not see (#985), on folders of the test's
/// own standing for the home folder and the state folder.
@MainActor
final class RealWriteRecorderTests: XCTestCase {

    // MARK: - Functions

    /// A home, a state folder inside it as a UI runner's is, and a recorder.
    private func makeRecorder(domain: String = "ca.russellgordon.recorder-test-unused") throws
        -> (recorder: RealWriteRecorder, home: URL, state: URL) {
        let home: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("recorder-\(UUID().uuidString)", isDirectory: true)
        let state: URL = home.appendingPathComponent("Library/state", isDirectory: true)
        try FileManager.default.createDirectory(at: state, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: home)
        }
        let recorder: RealWriteRecorder = RealWriteRecorder(
            recordURL: state.appendingPathComponent("record.txt"), home: home, stateDirectory: state, preferencesDomain: domain
        )
        return (recorder: recorder, home: home, state: state)
    }

    private func lines(of recorder: RealWriteRecorder) throws -> [String] {
        let text: String = try String(contentsOf: recorder.recordURL, encoding: .utf8)
        return text.components(separatedBy: "\n")
    }

    private func append(_ text: String, to file: URL, asAnotherProcess: Bool) throws {
        if asAnotherProcess {
            let process: Process = Process()
            process.executableURL = URL(fileURLWithPath: "/bin/sh")
            process.arguments = ["-c", "echo \"$1\" >> \"$2\"", "sh", text, file.path]
            try process.run()
            process.waitUntilExit()
            return
        }
        let descriptor: Int32 = open(file.path, O_WRONLY | O_CREAT | O_APPEND, 0o644)
        XCTAssertNotEqual(descriptor, -1)
        XCTAssertEqual(write(descriptor, text, text.utf8.count), text.utf8.count)
        XCTAssertEqual(close(descriptor), 0)
    }

    /// True when a recorded line of this kind ends with the file's name.
    private func holds(_ kind: String, _ name: String, in lines: [String]) -> Bool {
        for line in lines {
            if line.hasPrefix(kind + " ") && line.hasSuffix("/" + name) {
                return true
            }
        }
        return false
    }

    // MARK: - Tests

    func testItRecordsThisCopysOwnWritesAndNobodyElses() throws {
        let made = try makeRecorder()
        made.recorder.start()
        try append("ours", to: made.home.appendingPathComponent("ours.txt"), asAnotherProcess: false)
        try Data("whole".utf8).write(to: made.home.appendingPathComponent("whole.txt"), options: .atomic)
        try append("theirs", to: made.home.appendingPathComponent("theirs.txt"), asAnotherProcess: true)
        // One file written by both: ours is still seen between theirs.
        let shared: URL = made.home.appendingPathComponent("shared.txt")
        try append("theirs", to: shared, asAnotherProcess: true)
        try append("ours", to: shared, asAnotherProcess: false)
        try append("theirs", to: shared, asAnotherProcess: true)
        try append("state", to: made.state.appendingPathComponent("kept.txt"), asAnotherProcess: false)
        made.recorder.finish()

        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertEqual(recorded.first, "watching")
        XCTAssertTrue(recorded.contains("finished"), "\(recorded)")
        XCTAssertFalse(recorded.contains("missed"), "\(recorded)")
        XCTAssertTrue(holds("file", "ours.txt", in: recorded), "\(recorded)")
        XCTAssertTrue(holds("file", "whole.txt", in: recorded), "\(recorded)")
        XCTAssertTrue(holds("file", "shared.txt", in: recorded), "\(recorded)")
        XCTAssertFalse(holds("file", "theirs.txt", in: recorded), "\(recorded)")
        XCTAssertFalse(holds("file", "kept.txt", in: recorded), "\(recorded)")
        XCTAssertTrue(recorded.contains("child"), "Another process was started, and the record does not say so.")
    }

    func testAFileStillOpenForWritingIsRecorded() throws {
        let made = try makeRecorder()
        let file: URL = made.home.appendingPathComponent("open.txt")
        try append("before", to: file, asAnotherProcess: false)
        made.recorder.start()
        let descriptor: Int32 = open(file.path, O_WRONLY | O_APPEND)
        XCTAssertNotEqual(descriptor, -1)
        XCTAssertEqual(write(descriptor, "x", 1), 1)
        made.recorder.finish()
        XCTAssertEqual(close(descriptor), 0)
        XCTAssertTrue(holds("held", "open.txt", in: try lines(of: made.recorder)))
    }

    func testAChangedSettingIsRecordedByNameAndNeverItsValue() throws {
        let domain: String = "ca.russellgordon.recorder-test-\(UUID().uuidString)"
        let store: UserDefaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        addTeardownBlock {
            UserDefaults(suiteName: domain)?.removePersistentDomain(forName: domain)
        }
        let made = try makeRecorder(domain: domain)
        made.recorder.start()
        store.set("zq-the-value-985", forKey: "aSetting")
        made.recorder.finish()
        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertTrue(recorded.contains("setting aSetting"), "\(recorded)")
        XCTAssertFalse(recorded.joined().contains("zq-the-value-985"), "\(recorded)")
    }

    /// A teacher's launch, and any other launch without both flags, asks for
    /// nothing.
    func testOnlyALaunchWithBothFlagsAsksForARecorder() {
        let flag: String = RealWriteRecorder.flag
        XCTAssertNil(RealWriteRecorder.request(from: ["Plantoir"]))
        XCTAssertNil(RealWriteRecorder.request(from: ["Plantoir", "--state-dir", "/tmp/a"]))
        XCTAssertNil(RealWriteRecorder.request(from: ["Plantoir", flag, "/tmp/a/record.txt"]))
        XCTAssertNil(RealWriteRecorder.request(from: ["Plantoir", "--state-dir", "/tmp/a", flag]))
        let asked = RealWriteRecorder.request(from: ["Plantoir", "--state-dir", "/tmp/a", flag, "/tmp/a/record.txt"])
        XCTAssertEqual(asked?.record.path, "/tmp/a/record.txt")
        XCTAssertEqual(asked?.stateDirectory.path, "/tmp/a")
        XCTAssertNil(RealWriteRecorder.running, "The unit suite's own launch started a recorder.")
    }
}
