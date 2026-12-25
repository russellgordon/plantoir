import XCTest
@testable import QuartzTeachers

/// `contracts/course-management.json` → `backups.stoppedByTheBackup` on the
/// Mac: the title, the sentence and the two buttons (rulings 222.2, 223.1, 223.2, 224.G4, 224.2 and 225.2).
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

    /// Every place's ending is one the Mac can say; Roll Over, Get Ready and
    /// Links to Hidden Pages say nothing was changed, never "no dates".
    func testEachPlaceHasAnEndingTheMacSays() throws {
        let rule: [String: Any] = try WorkLeaseLivenessTests.contract("course-management.json", ["backups", "stoppedByTheBackup"])
        let places: [[String: Any]] = try XCTUnwrap(rule["places"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(places.count, 15)
        let nothingChanged: Set<String> = ["rollOverFromTheMenu", "getReadyForTheStartOfTheYear", "linksToHiddenPages"]
        for place in places {
            let name: String = try XCTUnwrap(place["place"] as? String)
            let ending: BackupStopped.NotDone = try XCTUnwrap(
                BackupStopped.NotDone(rawValue: try XCTUnwrap(place["notDone"] as? String)), name
            )
            if name == "renameUnitWord" {
                XCTAssertEqual(ending, .nothingRenamed, name)
            }
            if nothingChanged.contains(name) {
                XCTAssertEqual(ending, .nothingChanged, name)
            }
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
