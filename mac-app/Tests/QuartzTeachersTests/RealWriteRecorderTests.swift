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
        // Runs before the folders go. A test that throws half-way would
        // otherwise leave macOS reporting to a recorder that is gone.
        addTeardownBlock {
            await recorder.finish()
        }
        return (recorder: recorder, home: home, state: state)
    }

    private func lines(of recorder: RealWriteRecorder) throws -> [String] {
        let text: String = try String(contentsOf: recorder.recordURL, encoding: .utf8)
        return text.components(separatedBy: "\n")
    }

    /// A settings domain of the test's own, as a path under `/private/tmp`:
    /// the one place a path is honoured, so nothing is written among the
    /// teacher's real preferences (`PlantoirDefaults.honouredParent`).
    private func makeDomain() throws -> String {
        let folder: URL = URL(fileURLWithPath: "/private/tmp/recorder-test-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let domain: String = folder.appendingPathComponent("settings").path
        addTeardownBlock {
            UserDefaults(suiteName: domain)?.removePersistentDomain(forName: domain)
            try? FileManager.default.removeItem(at: folder)
        }
        return domain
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

    /// The lines of a product file, and whether each is compiled only when
    /// `DEBUG` is defined.
    private func productLines(_ relativePath: String) throws -> [(text: String, isDebugOnly: Bool)] {
        let fileURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers").appendingPathComponent(relativePath)
        var result: [(text: String, isDebugOnly: Bool)] = []
        var conditions: [Bool] = []
        for line in try String(contentsOf: fileURL, encoding: .utf8).components(separatedBy: "\n") {
            let text: String = line.trimmingCharacters(in: .whitespaces)
            if text.hasPrefix("#if") {
                conditions.append(text == "#if DEBUG")
            } else if text.hasPrefix("#else") {
                conditions[conditions.count - 1] = false
            } else if text.hasPrefix("#endif") {
                conditions.removeLast()
            } else if text.isEmpty == false && text.hasPrefix("//") == false {
                result.append((text: text, isDebugOnly: conditions.contains(true)))
            }
        }
        return result
    }

    // MARK: - Tests

    /// A release build holds none of the recorder: its whole file, its call
    /// and the two doors made for it are inside `#if DEBUG`.
    func testTheRecorderIsInADebugBuildOnly() throws {
        for line in try productLines("Models/RealWriteRecorder.swift") {
            XCTAssertTrue(line.isDebugOnly, "outside #if DEBUG: \(line.text)")
        }
        // The door's name is cut short: spelt whole, it would count as a
        // caller in `RealHomeTripwireTests`, which reads strings too.
        let places: [(file: String, code: String)] = [
            (file: "Models/RealWriteRecorder.swift", code: "final class RealWriteRecorder {"),
            (file: "Models/RealHome.swift", code: "static var realHomeFor"),
            (file: "Models/PlantoirDefaults.swift", code: "static func savedSettings("),
            (file: "App/PlantoirMain.swift", code: "RealWriteRecorder.startIfAsked("),
        ]
        for place in places {
            var found: Int = 0
            for line in try productLines(place.file) where line.text.contains(place.code) {
                found += 1
                XCTAssertTrue(line.isDebugOnly, "\(place.file), outside #if DEBUG: \(line.text)")
            }
            XCTAssertEqual(found, 1, "\(place.code) in \(place.file)")
        }
    }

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
        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertTrue(holds("held", "open.txt", in: recorded), "\(recorded)")
        XCTAssertFalse(recorded.contains("child"), "No process was started, and the record says one was.")
    }

    /// A file opened while the recorder waits for the last events, and still
    /// open when they have come, is in the second look at the open files.
    func testAFileOpenedDuringTheLastWaitIsRecorded() throws {
        let made = try makeRecorder()
        let path: String = made.home.appendingPathComponent("late.txt").path
        made.recorder.start()
        var descriptor: Int32 = -1
        // Runs only in the mode `finish()` waits in, so after its first look.
        CFRunLoopPerformBlock(CFRunLoopGetMain(), RealWriteRecorder.finishingMode.rawValue) {
            descriptor = open(path, O_WRONLY | O_CREAT | O_APPEND, 0o644)
        }
        made.recorder.finish()
        XCTAssertNotEqual(descriptor, -1, "The file was never opened, so nothing was checked.")
        XCTAssertEqual(close(descriptor), 0)
        XCTAssertTrue(holds("held", "late.txt", in: try lines(of: made.recorder)))
    }

    func testAChangedSettingIsRecordedByNameAndNeverItsValue() throws {
        let domain: String = try makeDomain()
        let store: UserDefaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        let made = try makeRecorder(domain: domain)
        made.recorder.start()
        store.set("zq-the-value-985", forKey: "aSetting")
        made.recorder.finish()
        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertTrue(recorded.contains("setting aSetting"), "\(recorded)")
        XCTAssertFalse(recorded.joined().contains("zq-the-value-985"), "\(recorded)")
    }

    /// A setting put back before the end differs in no last look: only the
    /// notice of the change itself can name it.
    func testASettingChangedAndPutBackIsRecorded() throws {
        let domain: String = try makeDomain()
        let store: UserDefaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        let made = try makeRecorder(domain: domain)
        made.recorder.start()
        store.set(true, forKey: "aSettingPutBack")
        store.removeObject(forKey: "aSettingPutBack")
        made.recorder.finish()
        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertTrue(recorded.contains("setting aSettingPutBack"), "\(recorded)")
    }

    /// A setting whose notice never reached the recorder is still named: it
    /// looks once more as it ends. `CFPreferences` posts no notice at all,
    /// which stands here for one from another thread that comes too late.
    func testASettingChangedWithNoNoticeIsNamedAtTheEnd() throws {
        let domain: String = try makeDomain()
        let made = try makeRecorder(domain: domain)
        made.recorder.start()
        CFPreferencesSetValue(
            "aLateSetting" as CFString, true as CFBoolean, domain as CFString,
            kCFPreferencesCurrentUser, kCFPreferencesAnyHost
        )
        made.recorder.finish()
        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertTrue(recorded.contains("setting aLateSetting"), "\(recorded)")
        XCTAssertEqual(recorded.firstIndex(of: "finished"), recorded.count - 2, "`finished` is not the last line: \(recorded)")
    }

    /// AppKit's own keys are marked as such, so the test can leave the ones
    /// that were put back to the comparison (#361).
    func testAppKitsOwnSettingIsMarkedAsAppKits() throws {
        let domain: String = try makeDomain()
        let store: UserDefaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        let made = try makeRecorder(domain: domain)
        made.recorder.start()
        store.set("1 2 3 4", forKey: "NSWindow Frame main-AppWindow-1")
        made.recorder.finish()
        let recorded: [String] = try lines(of: made.recorder)
        XCTAssertTrue(recorded.contains("appkit NSWindow Frame main-AppWindow-1"), "\(recorded)")
        XCTAssertFalse(recorded.contains("setting NSWindow Frame main-AppWindow-1"), "\(recorded)")
    }

    /// The flag is spelt once in the product and once in the runner, which
    /// cannot import the product.
    func testTheRunnerAsksWithTheFlagTheProductReads() {
        XCTAssertEqual(RealWriteRecord.flag, RealWriteRecorder.flag)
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
