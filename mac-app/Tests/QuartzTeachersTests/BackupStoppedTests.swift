import XCTest
@testable import QuartzTeachers

/// `contracts/course-management.json` → `backups.stoppedByTheBackup` on the
/// Mac: the title, the sentence and the two buttons (rulings 222.2 and 223.1).
/// The row and the sentences for a file in use are Windows' alone.
@MainActor
final class BackupStoppedTests: XCTestCase {

    // MARK: - Helpers

    private func wording() throws -> [String: Any] {
        return try WorkLeaseLivenessTests.contract("course-management.json", ["backups", "stoppedByTheBackup", "wording"])
    }

    // MARK: - Tests

    func testTheWordsAreTheContracts() throws {
        let wording: [String: Any] = try wording()
        XCTAssertEqual(BackupStopped.Wording.title(course: "{CODE}", notDone: "{NOT_DONE}"), wording["title"] as? String)
        XCTAssertEqual(BackupStopped.Wording.anyOther, wording["anyOther"] as? String)
        XCTAssertEqual(BackupStopped.Wording.tryAgainButton, wording["tryAgainButton"] as? String)
        XCTAssertEqual(BackupStopped.Wording.cancelButton, wording["cancelButton"] as? String)
        let endings: [String: String] = try XCTUnwrap(wording["notDone"] as? [String: String])
        for notDone in BackupStopped.NotDone.allCases {
            XCTAssertEqual(notDone.words, endings[notDone.rawValue], notDone.rawValue)
        }
    }

    /// Roll Over, Get Ready and Links to Hidden Pages: nothing was changed,
    /// never "no dates were changed".
    func testEachPlaceSaysThatNothingWasChanged() throws {
        let rule: [String: Any] = try WorkLeaseLivenessTests.contract("course-management.json", ["backups", "stoppedByTheBackup"])
        let places: [[String: Any]] = try XCTUnwrap(rule["places"] as? [[String: Any]])
        XCTAssertEqual(places.count, 3)
        for place in places {
            XCTAssertEqual(place["notDone"] as? String, BackupStopped.NotDone.nothingChanged.rawValue)
        }
    }

    /// Any reason the system gives is the ruled sentence, never its own words;
    /// a reason Plantoir names itself keeps its sentence.
    func testWhatIsSaidForEachReason() {
        let reasons: [Error?] = [
            nil, CocoaError(.fileWriteOutOfSpace), SharedMediaStore.Problem.couldNotSave("RAW-SYSTEM-WORDS"),
        ]
        for reason in reasons {
            let stopped: BackupStopped = BackupStopped(course: "ICS3U", notDone: .nothingChanged, error: reason)
            XCTAssertEqual(stopped.title, "ICS3U could not be backed up, so nothing was changed.")
            XCTAssertEqual(stopped.sentence, "Make sure your working folder is available and has free space, then try again.")
        }
        let named: SharedMediaStore.Problem = .mediaNameCannotBeKept("a\\b.png")
        XCTAssertEqual(
            BackupStopped(course: "ICS3U", notDone: .nothingChanged, error: named).sentence, named.errorDescription
        )
    }

    /// The alert: the title, the one sentence, Cancel and Try Again.
    func testTheAlertsWords() {
        let said: StoppedChange = StoppedChange(BackupStopped(course: "ICS3U", notDone: .nothingChanged, error: nil))
        XCTAssertEqual(said.title, "ICS3U could not be backed up, so nothing was changed.")
        XCTAssertEqual(said.paragraphs, ["Make sure your working folder is available and has free space, then try again."])
        XCTAssertEqual(said.leaveButton, "Cancel")
        XCTAssertEqual(said.tryAgainButton, "Try Again")
        XCTAssertNil(said.leftPartWay)
    }
}
