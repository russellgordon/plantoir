import XCTest
import AppKit

/// The redirect, proved through the real app (#154): a launch through
/// `IsolatedLaunch` fills its OWN state folder and leaves the teacher's real
/// trail, preferences, agents and Application Support exactly as they were.
///
/// **Both halves, because either alone passes vacuously.** "The real files
/// did not change" is trivially true of files this runner cannot read, or of
/// an app that wrote nothing at all. So the POSITIVE controls come first —
/// the redirected trail has lines, the redirected preferences hold the
/// setting the test just changed — and every read of a real file must
/// SUCCEED, or the test fails naming the path it could not read. (The runner
/// is sandboxed, but its entitlements carry a read-only exception for `/`;
/// that is measured here on every run rather than assumed.)
///
/// **It tolerates nothing** (since #361, v1.4.1). AppKit and SwiftUI still
/// write their own window bookkeeping straight to the real domain, but a run
/// a test drives puts each of those keys back the moment it changes
/// (`AppKitBookkeepingGuard`, in the product). So the test RESIZES the main
/// window — a positive control: a resize that did not happen proves nothing
/// — and checks the real frame WHILE the app still runs, which is what
/// catches a guard that only repairs at quit (XCUITest's own terminate never
/// reaches `willTerminate`). Until #361 it tolerated eight key prefixes by
/// name; the list now lives in the product as
/// `PlantoirDefaults.appKitOwnedKeyPrefixes`, as what the guard restores.
///
/// Not opt-in: it takes seconds and needs no model, the standing of its
/// neighbours. **It runs whether or not the teacher's own Plantoir is open**
/// (#985): the copy under test records what it writes itself
/// (`RealWriteRecorder`, in the product), so its own write to a real record
/// fails the test whoever else is running, and a file the teacher's copy
/// changed meanwhile is not taken for a leak. It skips only when that copy was
/// open AND something changed that the record cannot answer for, and it says
/// what; and, whoever is running, when macOS dropped file events, so that the
/// record is not complete. It never quits the teacher's copy. A run beside an open Plantoir
/// proves less than one alone: see "The recorder" in
/// `documentation/09-mac-app.md`.
final class StateDirectoryUITests: XCTestCase {

    // MARK: - Stored properties

    /// The real folders compared by name and modification time.
    static let realFoldersWatched: [String] = [
        "Library/Logs/Plantoir/runs",
        "Library/Application Support/Plantoir/scheduled",
        "Library/Application Support/Plantoir/assist",
        "Library/Application Support/Plantoir/builds",
    ]

    // MARK: - The test

    func testALaunchKeepsItsStateInItsOwnFolder() throws {
        endTheCopyAnEarlierTestLeft()
        var anotherPlantoirWasOpen: Bool = IsolatedLaunch.otherCopiesRunningNow().isEmpty == false
        var cannotTell: [String] = []

        let before: RealStateSnapshot = try RealStateSnapshot.take()

        // Without `-assistantAsksBeforeChanging`: an argument-domain value
        // would mask the write this test watches for.
        let recordURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-state-\(UUID().uuidString)", isDirectory: true)
            .appendingPathComponent("real-writes.txt")
        try FileManager.default.createDirectory(
            at: recordURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        UITestFolders.removeWhenThisTestEnds(recordURL.deletingLastPathComponent())
        let launch: IsolatedLaunch = try IsolatedLaunch.launch(
            extraArguments: [RealWriteRecord.flag, recordURL.path]
        )
        let application: XCUIApplication = launch.application
        // The app draws nothing until its recorder has heard from macOS or
        // given up, so that is what is waited for, not a longer look for the
        // row. It gives up by itself: the ceiling is for an app that is stuck.
        let recorderHasAnswered: Bool = StateDirectoryUITests.waitUntil(seconds: 60) {
            let soFar: RealWriteRecord = RealWriteRecord(text: (try? String(contentsOf: recordURL, encoding: .utf8)) ?? "")
            return soFar.isWatching || soFar.isUnheard
        }
        XCTAssertTrue(recorderHasAnswered, "The app under test never began recording its own writes.")
        let courseRow: XCUIElement = application.outlines.staticTexts["EXC2O"]
        XCTAssertTrue(courseRow.waitForExistence(timeout: 20), "The fixture course never appeared.")

        // A setting changed twice, so the teacher's value is never at stake
        // and the redirected file must hold the key.
        application.typeKey(",", modifierFlags: .command)
        // Settings opens on General (#851), or on the pane last chosen: the
        // switch is on the Assistant pane, so that pane is chosen first.
        let settingsWindow: XCUIElement = application.windows
            .containing(.any, identifier: "plantoirSettings").firstMatch
        let assistantPane: XCUIElement = settingsWindow.toolbars.buttons["Assistant"].firstMatch
        XCTAssertTrue(assistantPane.waitForExistence(timeout: 15), "Settings never showed its Assistant pane's button.")
        assistantPane.click()
        let asks: XCUIElement = application.descendants(matching: .any)
            .matching(identifier: "assistantAsksBeforeChanging").firstMatch
        XCTAssertTrue(asks.waitForExistence(timeout: 15), "Settings never showed the assistant's ask-first switch.")
        let toggle: XCUIElement = asks.checkBoxes.firstMatch.exists ? asks.checkBoxes.firstMatch : asks
        toggle.click()
        toggle.click()
        application.typeKey("w", modifierFlags: .command)

        // A section selected, so a window has something to remember.
        courseRow.click()
        application.typeKey(.rightArrow, modifierFlags: [])
        let sectionRow: XCUIElement = application.outlines.staticTexts["Section 1"]
        if sectionRow.waitForExistence(timeout: 10) {
            sectionRow.click()
        }

        // #361: make AppKit write the main window's frame, and check the
        // teacher's saved frame is put back WHILE the app runs.
        let frameKey: String = IsolatedLaunch.mainWindowFrameKey
        let savedFrameBefore: String? = IsolatedLaunch.realPreference(named: frameKey) as? String
        let window: XCUIElement = application.windows.firstMatch
        let sizeBefore: CGSize = window.frame.size
        window.coordinate(withNormalizedOffset: CGVector(dx: 1, dy: 1))
            .withOffset(CGVector(dx: -2, dy: -2))
            .press(forDuration: 0.3, thenDragTo: window.coordinate(withNormalizedOffset: CGVector(dx: 1, dy: 1))
                .withOffset(CGVector(dx: -80, dy: -60)))
        XCTAssertNotEqual(
            window.frame.size, sizeBefore,
            "The main window did not resize, so AppKit had nothing to save and the check below would prove nothing."
        )
        // Sampled for the WHOLE ten seconds, never "until it matches": the
        // preferences daemon writes the file lazily, so an early read of an
        // unflushed file matches trivially. Any sample that differs fails.
        var framesSeen: [String] = []
        let frameDeadline: Date = Date().addingTimeInterval(10)
        while Date() < frameDeadline {
            let savedFrameNow: String? = IsolatedLaunch.realPreference(named: frameKey) as? String
            if savedFrameNow != savedFrameBefore {
                framesSeen.append(savedFrameNow ?? "(absent)")
            }
            Thread.sleep(forTimeInterval: 0.5)
        }
        if IsolatedLaunch.otherCopiesRunningNow().isEmpty == false {
            anotherPlantoirWasOpen = true
        }
        if anotherPlantoirWasOpen && framesSeen.isEmpty == false {
            cannotTell.append("the saved main-window frame, which another Plantoir's window may have changed")
        } else {
            XCTAssertEqual(
                framesSeen, [],
                "The teacher's saved main-window frame changed while the app under test was running (#361)."
            )
        }

        // ⌘Q rather than `terminate()`, so the app's own quit path runs —
        // the one that writes the open folders and would stop containers.
        let processes: [Int32] = LaunchProcesses.copiesOfPlantoir(naming: [launch.stateDirectory.path])
        XCTAssertEqual(processes.count, 1, "The app under test was not found among the running processes.")
        application.typeKey("q", modifierFlags: .command)
        XCTAssertTrue(
            application.wait(for: .notRunning, timeout: 90),
            "The app did not quit on ⌘Q, so its quit path was not exercised."
        )
        // `finished` is the last thing the process writes, after macOS may
        // already call the app "not running": wait for the process to go. It
        // may itself wait `RealWriteRecorder.longestWaitAtTheEnd`, 60 s.
        XCTAssertEqual(
            LaunchProcesses.waitForExit(of: processes, until: Date().addingTimeInterval(90)), [],
            "The app under test was still ending 90 seconds after it quit."
        )

        // POSITIVE controls — what makes the negative half able to fail.
        let record: RealWriteRecord = RealWriteRecord(text: try String(contentsOf: recordURL, encoding: .utf8))
        XCTAssertNil(record.whyItShowsNothing)
        XCTAssertGreaterThanOrEqual(
            launch.trailLines().count, 1,
            "Nothing in the redirected trail at \(launch.trailURL.path): the app is not keeping its trail there."
        )
        let redirectedHasTheSetting: Bool = StateDirectoryUITests.waitUntil(seconds: 10) {
            return launch.preferences()["assistantAsksBeforeChanging"] != nil
        }
        XCTAssertTrue(
            redirectedHasTheSetting,
            "The redirected preferences at \(launch.preferencesURL?.path ?? "(no location note in the state folder)") never held assistantAsksBeforeChanging: "
            + "the app is not keeping its preferences there."
        )

        // NEGATIVE: the real state, looked at for the same ten seconds, since
        // the preferences daemon writes to disk lazily. Never cut short by a
        // first difference: that may be another Plantoir's, with this copy's
        // still to come.
        let differences: [RealStateDifference] = try RealStateDifference.everySeen(inLooks: 11, secondsBetween: 1) {
            return before.differences(from: try RealStateSnapshot.take())
        }
        if IsolatedLaunch.otherCopiesRunningNow().isEmpty == false {
            anotherPlantoirWasOpen = true
        }
        XCTAssertEqual(
            record.leakedFiles(home: IsolatedLaunch.realHome()), [],
            "The app under test itself wrote to the teacher's REAL records."
        )
        let verdict = record.verdict(on: differences, anotherPlantoirWasOpen: anotherPlantoirWasOpen)
        XCTAssertEqual(
            verdict.leaks, [],
            "The app under test changed the teacher's REAL state. (With no other Plantoir seen, two things of the "
            + "teacher's own would also show here: a scheduled publish that fired during the run, as a changed file under "
            + "scheduled/, and a Plantoir opened and quit between two of this test's looks for one.)"
        )
        cannotTell += verdict.cannotTell
        // A test that has already failed stays failed; one whose failures
        // cannot be read is skipped, never passed.
        let failuresSoFar: Int = testRun?.failureCount ?? 0
        if let message = record.skipMessage(cannotTell: cannotTell), failuresSoFar == 0 {
            throw XCTSkip(message)
        }
    }

    // MARK: - Functions

    /// The copy a previous UI test left running is this runner's own, not
    /// the teacher's: end it first. Only it — never a copy this runner did
    /// not launch.
    func endTheCopyAnEarlierTestLeft() {
        guard let leftOver = IsolatedLaunch.lastLaunched else {
            return
        }
        // Only while a copy this runner launched is still running: once it
        // has gone, the proxy may report somebody else's (#985).
        IsolatedLaunch.forgetCopiesThatHaveEnded()
        if IsolatedLaunch.copiesLaunchedHere.isEmpty == false {
            leftOver.terminate()
        }
        IsolatedLaunch.lastLaunched = nil
    }

    /// Polls a condition for up to `seconds`.
    static func waitUntil(seconds: TimeInterval, condition: () -> Bool) -> Bool {
        let deadline: Date = Date().addingTimeInterval(seconds)
        while Date() < deadline {
            if condition() {
                return true
            }
            Thread.sleep(forTimeInterval: 0.5)
        }
        return condition()
    }
}

/// The teacher's real state, by size, name and time — never contents, and
/// never attached to a result.
struct RealStateSnapshot {

    // MARK: - Stored properties

    /// Path → "size mtime", or "absent".
    var files: [String: String] = [:]

    /// The real preferences' keys and their values' descriptions — every key,
    /// AppKit's own included (#361).
    var preferences: [String: String] = [:]

    // MARK: - Functions

    /// Reads everything. A read that fails for any reason but "not there"
    /// throws, naming the path: an unreadable file would make "unchanged"
    /// trivially true.
    static func take() throws -> RealStateSnapshot {
        let home: URL = IsolatedLaunch.realHome()
        var snapshot: RealStateSnapshot = RealStateSnapshot()

        let trail: URL = home.appendingPathComponent("Library/Logs/Plantoir/activity.txt")
        snapshot.files[trail.path] = try describe(trail)
        // Where the redirected preferences would land if the daemon refused
        // the path it was given: `~/Library/Preferences/<last component>`.
        let misrouted: URL = home.appendingPathComponent("Library/Preferences/preferences.plist")
        snapshot.files[misrouted.path] = try describe(misrouted)

        for relative in StateDirectoryUITests.realFoldersWatched {
            let folder: URL = home.appendingPathComponent(relative)
            let entries: [String]
            do {
                entries = try FileManager.default.contentsOfDirectory(atPath: folder.path)
            } catch let error as NSError where isMissing(error) {
                snapshot.files[folder.path] = "absent"
                continue
            } catch {
                throw RealStateUnreadable(path: folder.path, error: error)
            }
            snapshot.files[folder.path] = "\(entries.count) entries"
            for entry in entries {
                let entryURL: URL = folder.appendingPathComponent(entry)
                snapshot.files[entryURL.path] = try describe(entryURL)
            }
        }

        let agents: URL = home.appendingPathComponent("Library/LaunchAgents")
        var agentNames: [String] = []
        do {
            agentNames = try FileManager.default.contentsOfDirectory(atPath: agents.path)
        } catch let error as NSError where isMissing(error) {
            // A fresh account has no LaunchAgents folder: absent, compared as such.
            snapshot.files[agents.path] = "absent"
        } catch {
            throw RealStateUnreadable(path: agents.path, error: error)
        }
        for name in agentNames where name.hasPrefix("ca.russellgordon.Plantoir") {
            let agentURL: URL = agents.appendingPathComponent(name)
            snapshot.files[agentURL.path] = try describe(agentURL)
        }

        let plist: URL = IsolatedLaunch.realPreferencesURL
        let data: Data
        do {
            data = try Data(contentsOf: plist)
        } catch let error as NSError where isMissing(error) {
            // A fresh account has no preferences yet: absent, compared as such.
            snapshot.files[plist.path] = "absent"
            return snapshot
        } catch {
            throw RealStateUnreadable(path: plist.path, error: error)
        }
        let parsed: Any = try PropertyListSerialization.propertyList(from: data, options: [], format: nil)
        let dictionary: [String: Any] = (parsed as? [String: Any]) ?? [:]
        for (key, value) in dictionary {
            snapshot.preferences[key] = String(describing: value)
        }
        return snapshot
    }

    /// Everything that differs, as sentences that name the path or key but
    /// never a value's contents.
    func differences(from later: RealStateSnapshot) -> [RealStateDifference] {
        var result: [RealStateDifference] = []
        for (path, description) in files {
            let laterDescription: String = later.files[path] ?? "absent"
            if laterDescription != description {
                result.append(RealStateDifference(
                    subject: .file(path: path), sentence: "\(path): \(description) → \(laterDescription)"
                ))
            }
        }
        for (path, laterDescription) in later.files where files[path] == nil {
            result.append(RealStateDifference(subject: .file(path: path), sentence: "\(path): new (\(laterDescription))"))
        }
        for (key, value) in preferences {
            if later.preferences[key] != value {
                result.append(RealStateDifference(subject: .setting(key: key), sentence: "real preference \(key) changed"))
            }
        }
        for (key, _) in later.preferences where preferences[key] == nil {
            result.append(RealStateDifference(subject: .setting(key: key), sentence: "real preference \(key) was added"))
        }
        return result
    }

    static func describe(_ url: URL) throws -> String {
        do {
            let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: url.path)
            let size: Int = (attributes[.size] as? Int) ?? -1
            let modified: Double = (attributes[.modificationDate] as? Date)?.timeIntervalSince1970 ?? -1
            return "\(size) bytes @ \(modified)"
        } catch let error as NSError where isMissing(error) {
            return "absent"
        } catch {
            throw RealStateUnreadable(path: url.path, error: error)
        }
    }

    static func isMissing(_ error: NSError) -> Bool {
        if error.domain == NSCocoaErrorDomain && error.code == NSFileReadNoSuchFileError {
            return true
        }
        if error.domain == NSCocoaErrorDomain && error.code == NSFileNoSuchFileError {
            return true
        }
        if error.domain == NSPOSIXErrorDomain && error.code == Int(ENOENT) {
            return true
        }
        return false
    }
}

/// A real file the runner could not read, which fails the test rather than
/// letting "unchanged" pass for want of looking.
struct RealStateUnreadable: Error, CustomStringConvertible {
    let path: String
    let error: Error

    var description: String {
        return "Could not read \(path) (\(error.localizedDescription)); the comparison would be vacuous."
    }
}
