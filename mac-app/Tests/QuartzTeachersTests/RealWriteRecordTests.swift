import XCTest
@testable import QuartzTeachers

/// What `StateDirectoryUITests` may conclude from the record the copy under
/// test kept of its own writes (#985). Only text and made-up paths: nothing
/// here launches a Plantoir or opens a real record.
final class RealWriteRecordTests: XCTestCase {

    // MARK: - Functions

    private func changedFile(_ path: String) -> RealStateDifference {
        return RealStateDifference(subject: .file(path: path), sentence: path)
    }

    private func changedSetting(_ key: String) -> RealStateDifference {
        return RealStateDifference(subject: .setting(key: key), sentence: key)
    }

    /// How many of the sentences name this path or key.
    private func count(of name: String, in sentences: [String]) -> Int {
        var found: Int = 0
        for sentence in sentences {
            if sentence.contains(name) {
                found += 1
            }
        }
        return found
    }

    // MARK: - Files

    /// With another Plantoir open, a file the record names is a leak. One it
    /// does not name is that copy's, or a program's that macOS started for
    /// this one (nothing records those), so it is said and never passed over.
    func testTheRecordTellsALeakFromAnotherPlantoirsOwnWrite() {
        let record: RealWriteRecord = RealWriteRecord(text: "watching\nfile /home/ours\nheld /home/open\nended\nfinished\n")
        let differences: [RealStateDifference] = [
            changedFile("/home/ours"), changedFile("/home/open"), changedFile("/home/theirs"), changedSetting("aSetting"),
        ]
        let withAnother = record.verdict(on: differences, anotherPlantoirWasOpen: true)
        XCTAssertEqual(withAnother.leaks, ["/home/ours", "/home/open"])
        XCTAssertEqual(withAnother.cannotTell.count, 2, "\(withAnother.cannotTell)")
        XCTAssertEqual(count(of: "/home/theirs", in: withAnother.cannotTell), 1)
        XCTAssertEqual(count(of: "a program macOS started", in: withAnother.cannotTell), 1)
        XCTAssertEqual(count(of: "aSetting", in: withAnother.cannotTell), 1)
        let alone = record.verdict(on: differences, anotherPlantoirWasOpen: false)
        XCTAssertEqual(alone.leaks, ["/home/ours", "/home/open", "/home/theirs", "aSetting"])
        XCTAssertEqual(alone.cannotTell, [])
    }

    /// Each reason a file cannot be told apart is the one that is said.
    func testAFileNobodyCanAnswerForSaysWhy() {
        let reasons: [String: String] = [
            "": "not complete",
            "watching\n": "not complete",
            "finished\n": "not complete",
            "watching\nmissed\nfinished\n": "not complete",
            "watching\nchild\nfinished\n": "a program the app under test started",
        ]
        for (text, reason) in reasons {
            let verdict = RealWriteRecord(text: text).verdict(on: [changedFile("/home/theirs")], anotherPlantoirWasOpen: true)
            XCTAssertEqual(verdict.leaks, [], text)
            XCTAssertEqual(verdict.cannotTell.count, 1, text)
            XCTAssertEqual(count(of: reason, in: verdict.cannotTell), 1, "\(text): \(verdict.cannotTell)")
        }
    }

    /// Only Plantoir's own records count, and each does with nothing changed
    /// in the comparison at all.
    func testAWriteToARealRecordIsALeakByItself() {
        let home: URL = URL(fileURLWithPath: "/home/teacher", isDirectory: true)
        let trail: String = "/home/teacher/Library/Logs/Plantoir/activity.txt"
        let agent: String = "/home/teacher/Library/LaunchAgents/ca.russellgordon.Plantoir.x.plist"
        let record: RealWriteRecord = RealWriteRecord(
            text: "watching\nfile \(trail)\nfile \(agent)\nfile /home/teacher/Library/Caches/other\nended\nfinished\n"
        )
        XCTAssertEqual(record.leakedFiles(home: home), [trail, agent])
    }

    // MARK: - Settings

    /// A real setting the record names counts though the saved file never
    /// showed it: not written yet, or changed and put back. The comparison
    /// here holds only the other copy's trail, then nothing.
    func testARecordedSettingCountsByItself() {
        let record: RealWriteRecord = RealWriteRecord(
            text: "watching\nsetting assistantAsksBeforeChanging\nended\nfinished\n"
        )
        for differences in [[changedFile("/home/trail")], []] {
            let withAnother = record.verdict(on: differences, anotherPlantoirWasOpen: true)
            XCTAssertEqual(withAnother.leaks, [])
            XCTAssertEqual(count(of: "assistantAsksBeforeChanging", in: withAnother.cannotTell), 1, "\(withAnother.cannotTell)")
            let alone = record.verdict(on: differences, anotherPlantoirWasOpen: false)
            XCTAssertEqual(count(of: "assistantAsksBeforeChanging", in: alone.leaks), 1, "\(alone.leaks)")
            XCTAssertEqual(alone.cannotTell, [])
        }
    }

    /// One in both is said once.
    func testASettingInTheRecordAndTheComparisonIsSaidOnce() {
        let record: RealWriteRecord = RealWriteRecord(text: "watching\nsetting aSetting\nended\nfinished\n")
        for anotherWasOpen in [true, false] {
            let verdict = record.verdict(on: [changedSetting("aSetting")], anotherPlantoirWasOpen: anotherWasOpen)
            XCTAssertEqual(count(of: "aSetting", in: verdict.leaks + verdict.cannotTell), 1)
        }
    }

    /// AppKit's own keys are written on every run and put back at once
    /// (#361), so only the comparison judges those.
    func testAppKitsOwnSettingCountsOnlyWhenItStaysChanged() {
        let key: String = "NSWindow Frame main-AppWindow-1"
        let record: RealWriteRecord = RealWriteRecord(text: "watching\nappkit \(key)\nended\nfinished\n")
        for anotherWasOpen in [true, false] {
            let putBack = record.verdict(on: [], anotherPlantoirWasOpen: anotherWasOpen)
            XCTAssertEqual(putBack.leaks + putBack.cannotTell, [])
        }
        XCTAssertEqual(record.verdict(on: [changedSetting(key)], anotherPlantoirWasOpen: false).leaks, [key])
        XCTAssertEqual(record.verdict(on: [changedSetting(key)], anotherPlantoirWasOpen: true).cannotTell.count, 1)
    }

    // MARK: - The look at the real state, and what a skip says

    /// The first difference does not end the look: a setting reaches the disk
    /// seconds after the other copy's trail has already changed. What was
    /// seen once stays seen, and each thing is said once, as last seen.
    func testTheLookGoesOnPastTheFirstDifference() {
        let trailNow: RealStateDifference = RealStateDifference(subject: .file(path: "/trail"), sentence: "trail, later")
        let looks: [[RealStateDifference]] = [
            [RealStateDifference(subject: .file(path: "/trail"), sentence: "trail, early")],
            [trailNow, changedSetting("aSetting")],
            [trailNow],
        ]
        var looksTaken: Int = 0
        let seen: [RealStateDifference] = RealStateDifference.everySeen(inLooks: looks.count, secondsBetween: 0) {
            looksTaken += 1
            return looks[looksTaken - 1]
        }
        XCTAssertEqual(looksTaken, looks.count)
        var sentences: [String] = []
        for difference in seen {
            sentences.append(difference.sentence)
        }
        XCTAssertEqual(sentences, ["trail, later", "aSetting"])
    }

    /// A skip names what it could not tell and never says the rest is right.
    func testASkipClaimsNoMoreThanWasChecked() throws {
        let record: RealWriteRecord = RealWriteRecord(text: "watching\nended\nfinished\n")
        XCTAssertNil(record.skipMessage(cannotTell: []), "A run with nothing left to tell was skipped.")
        let words: String = try XCTUnwrap(record.skipMessage(cannotTell: ["one thing", "another thing"]))
        XCTAssertTrue(words.contains("one thing"))
        XCTAssertTrue(words.contains("another thing"))
        XCTAssertTrue(words.contains("with no other Plantoir open"))
        XCTAssertFalse(words.contains("Everything else"))
        XCTAssertFalse(words.contains("is right"))
        XCTAssertFalse(words.contains("dropped"))
    }

    /// A record that lost file events never passes, though nothing differs:
    /// it is the only witness for the folders the comparison leaves out. It
    /// says so in its own words, which hold with no other Plantoir open.
    func testARecordThatLostFileEventsIsNeverAPass() throws {
        let record: RealWriteRecord = RealWriteRecord(text: "watching\nmissed\nended\nfinished\n")
        for anotherWasOpen in [true, false] {
            let verdict = record.verdict(on: [], anotherPlantoirWasOpen: anotherWasOpen)
            XCTAssertEqual(verdict.leaks, [])
            let words: String = try XCTUnwrap(record.skipMessage(cannotTell: verdict.cannotTell), "This would have passed.")
            XCTAssertTrue(words.contains("macOS dropped some file events"), words)
            for folder in ["undo", "tools", "toolchain-index", "set-up", "models"] {
                XCTAssertTrue(words.contains(folder), words)
            }
            XCTAssertFalse(words.contains("Another Plantoir"), words)
        }
        // The last event can be among the dropped ones: the same skip.
        let noEnd: RealWriteRecord = RealWriteRecord(text: "watching\nmissed\nended\n")
        XCTAssertNil(noEnd.whyItShowsNothing)
        XCTAssertNotNil(noEnd.skipMessage(cannotTell: []))
        let both: String = try XCTUnwrap(record.skipMessage(cannotTell: ["one thing"]))
        XCTAssertTrue(both.contains("one thing") && both.contains("macOS dropped some file events"), both)
    }

    /// Never heard, not heard to the end, or an app that ended early: each a
    /// failure with its own sentence, though events were dropped too.
    func testARecordThatShowsNothingIsAFailureAndSaysWhich() throws {
        let texts: [String: String] = [
            "unheard\nended\n": "never heard one",
            "unheard\nmissed\nended\n": "never heard one",
            "watching\n": "stops before the app ended",
            "watching\nmissed\n": "stops before the app ended",
            "": "stops before the app ended",
            "watching\nended\n": "the last of its file events",
        ]
        for (text, words) in texts {
            let why: String = try XCTUnwrap(RealWriteRecord(text: text).whyItShowsNothing, "This would not have failed: \(text)")
            XCTAssertTrue(why.contains(words), "\(text): \(why)")
            XCTAssertFalse(why.contains("dropped"), "\(text): \(why)")
        }
        XCTAssertNil(RealWriteRecord(text: "watching\nended\nfinished\n").whyItShowsNothing)
    }
}
