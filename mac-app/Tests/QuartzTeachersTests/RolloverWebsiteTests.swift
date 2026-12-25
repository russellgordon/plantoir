import XCTest
@testable import QuartzTeachers

/// Rolling a section over to a new year, and the one question it asks.
///
/// The decision (Russell, 2026-09-08) is that a rollover ASKS whether this
/// should be a new website or last year's, and guesses neither. These pin the
/// two things that make that safe rather than dangerous: an ordinary re-date
/// must never be asked the question, and a section cut loose must not be left
/// with a publish scheduled to run overnight with nobody to answer it.
final class RolloverWebsiteTests: XCTestCase {

    // MARK: - The question is asked of rollovers only

    /// Three of the four phrasings that reach `re_date_classes` are NOT
    /// rollovers, and this is the regression that would hurt most.
    ///
    /// A teacher re-dating after a snow day is mid-semester. Asking them
    /// whether they want a new website — and worse, letting "a new website" be
    /// answered — abandons the address their students are reading right now.
    /// So the ordinary phrasings carry no `rollover`, and the tool must say
    /// nothing about websites when it is absent.
    @MainActor
    func testAnOrdinaryReDateCarriesNoRolloverFlagAndSoIsNeverAskedAboutWebsites() throws {
        let ordinary: [String] = [
            "re-date my classes", "redate my classes", "re-date this section",
        ]
        for phrasing in ordinary {
            let command: AssistCardCommand? = AssistCardCommand.matching(phrasing)
            XCTAssertEqual(command?.toolName, "re_date_classes", phrasing)
            XCTAssertNil(
                command?.arguments["rollover"],
                "“\(phrasing)” is an ordinary re-date. Marking it a rollover would ask a teacher "
                + "mid-semester whether to abandon the address students are reading."
            )
        }
    }

    /// The rollover phrasing carries the flag, and the two answers carry the
    /// answer as well.
    @MainActor
    func testTheRolloverPhrasingsCarryWhatTheyMean() throws {
        let bare: AssistCardCommand? = AssistCardCommand.matching("roll this section over to a new year")
        XCTAssertEqual(bare?.arguments["rollover"], "yes")
        XCTAssertNil(bare?.arguments["website"], "The bare phrasing has not answered anything yet.")

        let fresh: AssistCardCommand? = AssistCardCommand.matching(
            AssistCardCommand.rollOverOntoANewWebsite
        )
        XCTAssertEqual(fresh?.arguments["rollover"], "yes")
        XCTAssertEqual(fresh?.arguments["website"], "new")

        let same: AssistCardCommand? = AssistCardCommand.matching(
            AssistCardCommand.rollOverKeepingTheSameWebsite
        )
        XCTAssertEqual(same?.arguments["rollover"], "yes")
        XCTAssertEqual(same?.arguments["website"], "same")
    }

    /// The sentences the assistant offers back must be sentences it accepts.
    ///
    /// The reply tells a teacher to say one of two things word for word. If
    /// the matcher did not take those exact strings, the feature would invite
    /// a sentence it then failed to understand — which is worse than not
    /// offering one.
    @MainActor
    func testTheOfferedAnswersAreAcceptedVerbatim() throws {
        for offered in [AssistCardCommand.rollOverOntoANewWebsite,
                        AssistCardCommand.rollOverKeepingTheSameWebsite] {
            XCTAssertNotNil(
                AssistCardCommand.matching(offered),
                "The reply offers “\(offered)” — the matcher must accept it."
            )
        }
    }

    // MARK: - Cutting a section loose

    /// Every destination type, not just the course's primary one.
    ///
    /// Markers are keyed by destination TYPE, and a course can carry
    /// additional targets, so releasing only the primary would leave an
    /// additional destination still overwriting last year's site. This is the
    /// deliberate divergence from Windows, whose `ReleaseSite` returns inside
    /// the first folder that has a marker.
    @MainActor
    func testReleasingASectionReleasesEveryDestinationNotJustThePrimary() throws {
        let (root, course, _, _) = try makeCourseWithMarkers(netlify: true, cloudflare: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let release: DeployCommand.SiteRelease = DeployCommand.releaseSite(
            forSection: 1, in: course
        )

        XCTAssertEqual(release.keptFiles.count, 2, "Both destinations should have been released.")
        XCTAssertTrue(release.releasedAnything)
        for folder in [".netlify_sites", ".cloudflare_sites"] {
            let live: URL = course.directoryURL.appendingPathComponent("\(folder)/section1.json")
            XCTAssertFalse(
                FileManager.default.fileExists(atPath: live.path),
                "\(folder) is still pinned to last year's website."
            )
        }
    }

    /// Renamed aside, never deleted — the file holds the way back.
    @MainActor
    func testTheReleasedFileIsKeptRatherThanDeleted() throws {
        let (root, course, _, _) = try makeCourseWithMarkers(netlify: true, cloudflare: false)
        defer { try? FileManager.default.removeItem(at: root) }

        let release: DeployCommand.SiteRelease = DeployCommand.releaseSite(
            forSection: 1, in: course
        )
        let kept: [URL] = try FileManager.default.contentsOfDirectory(
            at: course.directoryURL.appendingPathComponent(".netlify_sites"),
            includingPropertiesForKeys: nil
        )
        XCTAssertEqual(kept.count, 1, "The details must still be on disk somewhere.")
        XCTAssertTrue(kept[0].lastPathComponent.contains(".previous-"))
        XCTAssertEqual(
            try String(contentsOf: kept[0], encoding: .utf8), "{\"site\":\"last-year\"}",
            "The kept file must still hold last year's details."
        )
        XCTAssertEqual(release.keptFiles.count, 1)
    }

    /// A section nobody has published has nothing to be cut loose from, and
    /// that is not a failure.
    @MainActor
    func testReleasingASectionThatWasNeverPublishedDoesNothing() throws {
        let (root, course, _, _) = try makeCourseWithMarkers(netlify: false, cloudflare: false)
        defer { try? FileManager.default.removeItem(at: root) }

        let release: DeployCommand.SiteRelease = DeployCommand.releaseSite(
            forSection: 1, in: course
        )
        XCTAssertFalse(release.releasedAnything)
        XCTAssertTrue(release.savedFiles.isEmpty)
    }

    /// The kept name is frozen and shared with Windows, so a teacher is told
    /// the same filename whichever app they are sitting at.
    @MainActor
    func testTheKeptNameMatchesTheNameWindowsWrites() throws {
        var parts: DateComponents = DateComponents()
        parts.year = 2026; parts.month = 9; parts.day = 8
        parts.hour = 7; parts.minute = 15; parts.second = 0
        let moment: Date = Calendar.current.date(from: parts) ?? Date()

        XCTAssertEqual(
            DeployCommand.releasedMarkerName(forSection: 3, at: moment),
            "section3.previous-2026-09-08_071500.json"
        )
    }

    // MARK: - Undo

    /// A move is two entries, and until `after` was widened the source half
    /// could not be expressed at all.
    ///
    /// The file is gone from the source path, so it reads back as nil — which
    /// matched no `String`, so `undo()` skipped it every time and a release
    /// could never be taken back. Windows' undo has always put the section
    /// back on last year's site; this is the mac doing the same.
    @MainActor
    func testAReleaseCanBeUndone() throws {
        let (root, course, _, _) = try makeCourseWithMarkers(netlify: true, cloudflare: false)
        defer { try? FileManager.default.removeItem(at: root) }

        let release: DeployCommand.SiteRelease = DeployCommand.releaseSite(
            forSection: 1, in: course
        )
        XCTAssertEqual(release.savedFiles.count, 2, "A move is recorded as two halves.")

        let history: AssistChangeHistory = AssistChangeHistory()
        history.record(
            AssistChange(
                whatHappened: "started a new website for Section 1",
                courseCode: course.code,
                sectionNumber: 1,
                rebuildsThePreview: false,
                files: release.savedFiles
            )
        )
        let undone: AssistUndoResult = history.undo()

        XCTAssertTrue(undone.succeeded, "The release should be undoable.")
        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: live.path),
            "Undoing must put the section back on last year's website."
        )
        XCTAssertEqual(
            try String(contentsOf: live, encoding: .utf8), "{\"site\":\"last-year\"}"
        )
    }


    // MARK: - What the tool actually says and does

    /// An ordinary re-date must say NOTHING about websites.
    ///
    /// This is the wiring half of the first test above: the phrasing carries
    /// no `rollover`, and the tool must therefore stay silent on the subject
    /// rather than volunteering a question.
    @MainActor
    func testAnOrdinaryReDateSaysNothingAboutWebsites() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating()
        defer { try? FileManager.default.removeItem(at: root) }

        let said: String = await reDate(runner, course: course, arguments: [:])
        for fragment in ["website", "Website"] {
            XCTAssertFalse(
                said.contains(fragment),
                "An ordinary re-date must not raise websites at all: \(said)"
            )
        }
    }

    /// A rollover with no answer yet asks, offers both sentences, and says
    /// plainly that nothing about the website changed.
    ///
    /// The last part is what stops this feature quietly recreating the defect
    /// it was built to fix: the re-dating has already happened by now, so a
    /// teacher who ignores the question — or a Claude Code session, which can
    /// see no sheet at all — must not be left believing it was dealt with.
    @MainActor
    func testARolloverWithNoAnswerAsksAndChangesNoWebsite() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let said: String = await reDate(runner, course: course, arguments: ["rollover": "yes"])

        XCTAssertTrue(said.contains(AssistWording.rolloverWebsiteQuestion), said)
        XCTAssertTrue(said.contains(AssistCardCommand.rollOverOntoANewWebsite), said)
        XCTAssertTrue(said.contains(AssistCardCommand.rollOverKeepingTheSameWebsite), said)
        XCTAssertTrue(said.contains(AssistWording.rolloverWebsiteNotDecided), said)

        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: live.path),
            "An unanswered question must not cut the section loose."
        )
    }

    /// Answering "the same one" changes nothing and says so.
    @MainActor
    func testKeepingTheSameWebsiteLeavesItAlone() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "same"]
        )
        XCTAssertTrue(said.contains(AssistWording.rolloverKeptTheSameWebsite), said)
        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertTrue(FileManager.default.fileExists(atPath: live.path))
    }

    /// A rollover sets aside the published-pages record, whichever website
    /// answer is given, and taking the rollover back brings it back (#379,
    /// plan review finding 12): a new year's site has published nothing yet.
    @MainActor
    func testARolloverSetsAsideThePublishedPagesRecordAndUndoBringsItBack() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let folder: URL = PublishedPagesRecord.folderURL(courseDirectory: course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let fragment: URL = folder.appendingPathComponent("20260601T120000Z-netlify.json")
        try "{\"places\": [\"Concepts/Worksheet\"]}".write(to: fragment, atomically: true, encoding: .utf8)
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: course.directoryURL, section: 1), ["Concepts/Worksheet"])

        _ = await reDate(runner, course: course, arguments: ["rollover": "yes", "website": "same"])
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: course.directoryURL, section: 1), [],
                       "Keeping last year's website must still start this year's record empty")

        _ = await runTool(runner, course: course, arguments: [:], tool: "undo_last_change")
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: course.directoryURL, section: 1), ["Concepts/Worksheet"],
                       "Taking the rollover back must bring the record back")
    }

    /// A rollover whose pages are already on their days moves nothing — and
    /// still sets the record aside, as its own change that undo takes back
    /// (the `already` path; implementation review, N11).
    @MainActor
    func testARolloverThatMovesNothingStillSetsTheRecordAside() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }
        // First rollover: pages move onto their days.
        _ = await reDate(runner, course: course, arguments: ["rollover": "yes", "website": "same"])
        let folder: URL = PublishedPagesRecord.folderURL(courseDirectory: course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try "{\"places\": [\"Concepts/Worksheet\"]}".write(
            to: folder.appendingPathComponent("20260901T120000Z-folder.json"), atomically: true, encoding: .utf8
        )
        // Second rollover: nothing moves.
        let said: String = await reDate(runner, course: course, arguments: ["rollover": "yes", "website": "same"])
        XCTAssertTrue(said.contains(AssistWording.everyPageIsAlreadyOnItsDay(course: course.code, section: 1)),
                      "The second rollover should have moved nothing: \(said)")
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: course.directoryURL, section: 1), [])
        _ = await runTool(runner, course: course, arguments: [:], tool: "undo_last_change")
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: course.directoryURL, section: 1), ["Concepts/Worksheet"])
    }

    /// Answering "a new website" cuts the section loose, says the old website's
    /// details are kept, and names no file (ruling 189).
    @MainActor
    func testStartingANewWebsiteCutsTheSectionLoose() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )
        XCTAssertTrue(said.contains(AssistWording.rolloverIsOnANewWebsite), said)
        XCTAssertTrue(said.contains(AssistWording.rolloverStartedANewWebsite), "It must say there is a way back: \(said)")
        XCTAssertFalse(said.contains(".netlify_sites"), "It must name no file: \(said)")

        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertFalse(FileManager.default.fileExists(atPath: live.path))
    }

    /// A section that was never published is told so, rather than being told
    /// about a move that did not happen.
    @MainActor
    func testStartingANewWebsiteForASectionThatNeverHadOne() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: false)
        defer { try? FileManager.default.removeItem(at: root) }

        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )
        XCTAssertTrue(said.contains(AssistWording.rolloverHadNoWebsiteYet), said)
    }


    /// Cutting a section loose turns off a publish set to happen on its own,
    /// and says so.
    ///
    /// **The most consequential behaviour here and it had no test.** A section
    /// with no agreed website and a scheduled run has nobody to ask what the
    /// new one should be called — and `deploy.py`'s prompt returns its DEFAULT
    /// with no terminal rather than failing, so the overnight run would create
    /// a website nobody named while the address students read stopped updating.
    @MainActor
    func testStartingANewWebsiteTurnsOffAScheduledPublish() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // A REAL agent rather than the `<plist/>` stub this used to write.
        // Since 2026-09-20 the rollover asks each agent WHICH WORKING FOLDER
        // it belongs to, so a file that says nothing is a file that belongs to
        // nobody — see `testARolloverNeverTouchesAnotherFoldersScheduledDeploy`.
        let plistURL: URL = ScheduledDeploy.plistURL(courseCode: course.code, sectionNumber: 1, inWorkingFolder: root)
        try RolloverWebsiteTests.writeAgent(
            courseCode: course.code, sectionNumber: 1, workingFolder: root, at: plistURL
        )

        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )

        XCTAssertTrue(
            said.contains(AssistWording.rolloverTurnedOffTheScheduledPublish),
            "A teacher must be told their scheduled deploy was turned off: \(said)"
        )
        XCTAssertFalse(
            FileManager.default.fileExists(atPath: plistURL.path),
            "The scheduled deploy must actually be gone, not just described as gone."
        )
    }

    /// Rolling a section over in ONE working folder must not destroy another
    /// folder's live scheduled deploy.
    ///
    /// **The case the rest of issue #236 was written for, in the one cancel
    /// path its first pass missed.** An agent's label was the course code and
    /// the section number and nothing else until #237, so `plistURL` named one
    /// file per code and section for the whole Mac — which is why the other
    /// folder's job below carries that old label. A teacher holding last year's
    /// working folder and this year's, both with ICS3U section 1, with the
    /// live deploy in LAST year's, used to roll section 1 over in this year's
    /// and have the other folder's deploy deleted — and be told it had been
    /// turned off. Nothing ran the contract sentence that forbade it, so the
    /// sentence read as true and was false.
    @MainActor
    func testARolloverNeverTouchesAnotherFoldersScheduledDeploy() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let otherFolder: URL = root.deletingLastPathComponent()
            .appendingPathComponent("last-years-working-folder-\(UUID().uuidString)")
        // Under the label every release before #237 wrote — the one name a
        // section had for the whole Mac, and so the one another folder's job
        // could share with this folder's. A job of the other folder's under
        // today's label could not be confused by name at all.
        let plistURL: URL = ScheduledDeploy.plistURL(
            label: ScheduledDeploy.legacyAgentLabel(courseCode: course.code, sectionNumber: 1)
        )
        try RolloverWebsiteTests.writeAgent(
            courseCode: course.code, sectionNumber: 1, workingFolder: otherFolder, at: plistURL
        )

        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )

        XCTAssertTrue(
            FileManager.default.fileExists(atPath: plistURL.path),
            "The OTHER working folder's live scheduled deploy was destroyed by a rollover here."
        )
        XCTAssertFalse(
            said.contains(AssistWording.rolloverTurnedOffTheScheduledPublish),
            "Nothing of this folder's was turned off, so nothing may say it was: \(said)"
        )
    }

    /// One agent on disk, in the shape every release since v1.0.0 writes.
    static func writeAgent(
        courseCode: String, sectionNumber: Int, workingFolder: URL, at plistURL: URL
    ) throws {
        let plist: [String: Any] = [
            // The label the file is named for, as every plist of ours is.
            "Label": plistURL.deletingPathExtension().lastPathComponent,
            "WorkingDirectory": workingFolder.path,
            "ProgramArguments": [
                "/Applications/Plantoir.app/Contents/MacOS/Plantoir",
                ScheduledDeploy.runFlag,
                "/tmp/scheduled.sh",
                ScheduledDeploy.sectionFlag,
                workingFolder.path,
                courseCode,
                String(sectionNumber),
            ],
        ]
        try PropertyListSerialization.data(
            fromPropertyList: plist, format: .xml, options: 0
        ).write(to: plistURL)
    }

    /// A section with no scheduled deploy is told nothing about one.
    ///
    /// Named by the constants rather than by a phrase typed here: a typed
    /// phrase goes on passing, vacuously, the day the product's words change
    /// (#443 found the old "set to publish on its own" doing exactly that).
    @MainActor
    func testWithNoScheduledPublishNothingIsSaidAboutOne() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )
        XCTAssertFalse(said.contains(AssistWording.rolloverTurnedOffTheScheduledPublish), said)
        XCTAssertFalse(said.contains(AssistWording.rolloverCouldNotTurnOffTheScheduledPublish), said)
    }

    /// Answering the question is the SECOND turn, and by then the pages are
    /// already on their dates.
    ///
    /// The plan then changes nothing, and an early return on that made the
    /// whole answer a no-op: the reply talked about dates, never mentioned the
    /// website, and left the section pinned to last year's — with an offer that
    /// looked like it had worked.
    @MainActor
    func testAnsweringTheQuestionOnASecondTurnStillCutsTheSectionLoose() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // First turn: re-dates, and asks.
        let asked: String = await reDate(runner, course: course, arguments: ["rollover": "yes"])
        XCTAssertTrue(asked.contains(AssistWording.rolloverWebsiteQuestion), asked)

        // Second turn: the teacher says one of the two sentences back.
        let answered: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )
        XCTAssertTrue(
            answered.contains(AssistWording.rolloverIsOnANewWebsite),
            "Answering must settle the website even though the re-date now changes nothing: \(answered)"
        )
        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertFalse(
            FileManager.default.fileExists(atPath: live.path),
            "The section is still pinned — the answer did nothing."
        )
    }

    /// A destination that could not be released must not be reported as one
    /// that was never published.
    @MainActor
    func testAMarkerThatCannotBeReleasedIsNotCalledNeverPublished() throws {
        let (root, course, _, _) = try makeCourseWithMarkers(netlify: true, cloudflare: false)
        defer { try? FileManager.default.removeItem(at: root) }

        // A directory sitting where the kept file would go makes the move fail
        // without touching the marker.
        var parts: DateComponents = DateComponents()
        parts.year = 2026; parts.month = 9; parts.day = 8
        parts.hour = 7; parts.minute = 15; parts.second = 0
        let moment: Date = try XCTUnwrap(Calendar.current.date(from: parts))
        let blocker: URL = course.directoryURL
            .appendingPathComponent(".netlify_sites")
            .appendingPathComponent(DeployCommand.releasedMarkerName(forSection: 1, at: moment))
        try FileManager.default.createDirectory(at: blocker, withIntermediateDirectories: true)

        let release: DeployCommand.SiteRelease = DeployCommand.releaseSite(
            forSection: 1, in: course, at: moment
        )
        XCTAssertFalse(release.releasedAnything)
        XCTAssertTrue(release.somethingIsStillPinned, "The section is still pinned and must say so.")
        XCTAssertEqual(release.stillPinned, [".netlify_sites/section1.json"])
        XCTAssertEqual(release.couldNotRead, [], "A record that was read is not one that could not be read.")
    }

    /// A record that exists and cannot be read is kept apart from one that
    /// could not be moved (#899 night-2): nothing about it can be told.
    /// MUST FAIL with the read failure appended to `stillPinned` again.
    @MainActor
    func testARecordThatCannotBeReadIsNotCalledStillPinned() throws {
        let (root, course, _, _) = try makeCourseWithMarkers(netlify: true, cloudflare: false)
        let marker: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: marker.path)
            try? FileManager.default.removeItem(at: root)
        }
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
        let release: DeployCommand.SiteRelease = DeployCommand.releaseSite(forSection: 1, in: course)
        XCTAssertFalse(release.releasedAnything)
        XCTAssertEqual(release.couldNotRead, [".netlify_sites/section1.json"])
        XCTAssertEqual(release.stillPinned, [])
    }

    /// The assistant's rollover onto a new website, meeting a record it
    /// cannot read, says it could not tell, in Russell's words of
    /// 2026-12-12 (round 5, Q-N2), and leaves the record where it is
    /// (#899 night-2). MUST FAIL with the read failure in `stillPinned`.
    @MainActor
    func testARolloverThatCannotReadTheRecordSaysItCouldNotTell() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        let marker: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: marker.path)
            try? FileManager.default.removeItem(at: root)
        }
        // A backup holds the record too, so one made now would fail and stop
        // the rollover (ruling 223.2): this conversation has its backup.
        runner.backUpACourse = { (_: Course, folder: URL, _: BackupOccasion) in
            let copy: URL = folder.appendingPathComponent("made earlier.zip")
            try Data("a copy".utf8).write(to: copy)
            return copy
        }
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
        let said: String = await reDate(
            runner, course: course, arguments: ["rollover": "yes", "website": "new"]
        )
        XCTAssertTrue(said.contains(AssistWording.rolloverCouldNotTell), said)
        XCTAssertFalse(said.contains(AssistWording.rolloverCouldNotStartANewWebsite), said)
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "The record must stay where it is.")
    }


    // MARK: - The teacher has to be able to SEE it

    /// The question must be in the SUMMARY, not the detail.
    ///
    /// `AssistToolOutcome.wrote` leaves `teacherDetail` nil, and the window
    /// renders `entry.detail` from that — so anything put only in `detail` is
    /// invisible in the app and the feature works over MCP alone. The first
    /// version of this did exactly that: a teacher saw "Re-dated 3 classes…"
    /// and no question at all.
    @MainActor
    func testTheQuestionIsInWhatTheTeacherActuallyReads() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let outcome: AssistToolOutcome = await runTool(
            runner, course: course, arguments: ["rollover": "yes"]
        )
        XCTAssertTrue(
            outcome.summary.contains(AssistWording.rolloverWebsiteQuestion),
            "The question must be in the summary, which is what a teacher reads: \(outcome.summary)"
        )
    }

    /// An MCP client has no card, so `website` alone must be enough.
    ///
    /// It is the one surface that cannot show a sheet — which is the whole
    /// stated reason this is answered in words — so a caller that could not
    /// say which website the teacher chose could not roll a section over at
    /// all. `website` is on the published schema for exactly this.
    @MainActor
    func testAnMCPCallerCanRollOverWithWebsiteAlone() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // No `rollover` key, as an MCP client would call it.
        let said: String = await reDate(runner, course: course, arguments: ["website": "new"])
        XCTAssertTrue(said.contains(AssistWording.rolloverIsOnANewWebsite), said)
        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertFalse(FileManager.default.fileExists(atPath: live.path))
    }

    /// `website` is on the schema so a Claude Code session can set it.
    @MainActor
    func testWebsiteIsOnThePublishedSchemaButRolloverIsNot() throws {
        let tool: AssistToolDefinition = try XCTUnwrap(
            AssistToolRunner.tools.first(where: { $0.name == "re_date_classes" })
        )
        XCTAssertNotNil(tool.parameters["website"], "An MCP client must be able to answer.")
        XCTAssertNil(
            tool.parameters["rollover"],
            "`rollover` stays off the schema: the app's card supplies it and no model needs it."
        )
    }

    /// Under plan mode — which is ON by default — the answer turn must still
    /// reach the real call.
    ///
    /// `showPlan` returns early whenever the twin hands back something that is
    /// not a plan. The twin's "already on the day it should be" is a write, so
    /// the answer turn dead-ended and the website was never settled: in the
    /// DEFAULT configuration the release was unreachable.
    @MainActor
    func testThePlanTwinStillPlansWhenOnlyTheWebsiteWouldChange() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // First turn re-dates, so the pages are already right by the second.
        _ = await reDate(runner, course: course, arguments: ["rollover": "yes"])

        let outcome: AssistToolOutcome = await runTool(
            runner, course: course,
            arguments: ["rollover": "yes", "website": "new"],
            tool: "plan_re_date_classes"
        )
        XCTAssertTrue(
            outcome.isPlan,
            "The twin must still offer a PLAN, or plan mode swallows the answer and the "
            + "website is never settled: \(outcome.summary)"
        )
    }

    /// A bare rollover on a section whose dates are already right must STILL
    /// ask about the website — and that is the state a teacher is in on their
    /// SECOND attempt.
    ///
    /// **The mirror of the trap above, one branch higher up, and fixing that
    /// one left this one standing.** That one was about the ANSWER turn
    /// returning early; this is about the ASKING turn. `showPlan` returns
    /// early on anything the twin hands back that is not a plan, so a twin
    /// that said only "already on the day it should be" ended the turn there:
    /// the real call never ran, and the teacher read nothing whatever about
    /// the website while the section stayed pinned to last year's site. With
    /// asking-before-changing turned OFF the same request went straight to the
    /// write path and was asked properly — so the question existed or not
    /// depending on a setting, which is what made it worth fixing rather than
    /// documenting.
    ///
    /// Driven through the real agent because that is where the defect lived:
    /// every direct-to-the-tool test passed while this was broken.
    @MainActor
    func testABareRolloverStillAsksWhenTheDatesAreAlreadyRight() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let agent: AssistAgent = AssistFixture.makeAgent(tools: runner)

        // First attempt: re-dates, and asks. The teacher ignores the question,
        // which is the ordinary thing to do with a question you were not
        // expecting.
        await agent.say("roll this section over to a new year")
        await agent.approvePending()

        // Second attempt, with the pages already on their days by now.
        await agent.say("roll this section over to a new year")

        var transcript: [String] = []
        for entry in agent.entries {
            transcript.append(entry.text)
        }
        let readTheSecondTime: String = transcript[transcript.count - 1]
        XCTAssertTrue(
            readTheSecondTime.contains(AssistWording.rolloverWebsiteQuestion),
            "Asking again must ask again: \(readTheSecondTime)"
        )
        XCTAssertTrue(
            readTheSecondTime.contains(AssistCardCommand.rollOverOntoANewWebsite),
            readTheSecondTime
        )
        XCTAssertTrue(
            readTheSecondTime.contains(AssistCardCommand.rollOverKeepingTheSameWebsite),
            readTheSecondTime
        )
        XCTAssertTrue(
            readTheSecondTime.contains(AssistWording.rolloverWebsiteNotDecided),
            "A teacher who does not answer must be told the website is unchanged: \(readTheSecondTime)"
        )

        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: live.path),
            "An unanswered question must not cut the section loose."
        )
    }

    /// The twin ANSWERS rather than proposing, and both halves of that matter.
    ///
    /// There is nothing here to press Go on: the dates need no change, and the
    /// website is settled by SAYING one of the two sentences. So the twin
    /// hands back a reply — which `showPlan` puts in the transcript verbatim —
    /// rather than a plan with a Go button that would do nothing. Pinned
    /// separately from the agent test above because it is the reason that one
    /// passes, and a twin that started returning a PLAN carrying the question
    /// would show the teacher `forTheCard` instead and quietly lose it.
    @MainActor
    func testTheTwinAnswersTheWebsiteQuestionRatherThanProposingIt() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        _ = await reDate(runner, course: course, arguments: ["rollover": "yes"])

        let twin: AssistToolOutcome = await runTool(
            runner, course: course, arguments: ["rollover": "yes"], tool: "plan_re_date_classes"
        )
        XCTAssertFalse(
            twin.isPlan,
            "There is nothing to agree to — a plan card here offers a Go that changes nothing."
        )
        XCTAssertTrue(twin.summary.contains(AssistWording.rolloverWebsiteQuestion), twin.summary)
        XCTAssertTrue(twin.summary.contains(AssistWording.rolloverWebsiteNotDecided), twin.summary)

        // And the write says the same thing, so the question does not depend
        // on whether asking-before-changing is switched on.
        let written: AssistToolOutcome = await runTool(
            runner, course: course, arguments: ["rollover": "yes"]
        )
        XCTAssertTrue(written.summary.contains(AssistWording.rolloverWebsiteQuestion), written.summary)
        XCTAssertTrue(written.summary.contains(AssistWording.rolloverWebsiteNotDecided), written.summary)
    }

    /// A `website` value nobody recognises asks the question back rather than
    /// being ignored.
    ///
    /// **An MCP client has no card, so `website` is the whole of what it can
    /// say — and a model asked which website a teacher chose will sooner or
    /// later send "a new one" rather than "new".** Reading only the two
    /// recognised words made that an ORDINARY re-date: no question, no error,
    /// and nothing said about the website at all, on the one call that was
    /// plainly about the website. Any value at all now counts as a rollover,
    /// so an unrecognised one gets the question — an answer a caller can act
    /// on — instead of silence.
    @MainActor
    func testAWebsiteValueNobodyRecognisesAsksRatherThanBeingIgnored() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // No `rollover` key, as an MCP client would call it.
        let said: String = await reDate(runner, course: course, arguments: ["website": "a new one"])
        XCTAssertTrue(said.contains(AssistWording.rolloverWebsiteQuestion), said)
        XCTAssertTrue(said.contains(AssistWording.rolloverWebsiteNotDecided), said)

        let live: URL = course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: live.path),
            "A value nobody recognised must not be read as “start a new website”."
        )
    }

    /// A `website` that is not a string at all is not an answer.
    ///
    /// **The cost of widening "what counts as a rollover", and it lands on the
    /// request that must never be asked.** Arguments arrive as JSON, and the
    /// runner renders a number into text — so `website: false`, an ordinary
    /// way for a caller to spell "no answer here", would read as "0", which is
    /// not empty. A teacher re-dating after a snow day would then be asked
    /// whether to abandon the address their students are reading right now.
    @MainActor
    func testAWebsiteThatIsNotATextAnswerIsNotReadAsOne() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        for notAnAnswer in [false, 0] as [Any] {
            let said: String = await reDate(
                runner, course: course, arguments: ["website": notAnAnswer]
            )
            for fragment in ["website", "Website"] {
                XCTAssertFalse(
                    said.contains(fragment),
                    "“\(notAnAnswer)” is not an answer — this must stay an ordinary re-date: \(said)"
                )
            }
        }
    }

    /// The other half of the same change: widening what counts as a rollover
    /// must not start asking an ORDINARY re-date about websites.
    ///
    /// The existing test above covers the turn where pages actually move. This
    /// covers the one where they do not — a teacher re-dating a section that
    /// is already right — because that is the branch the fix rewrote, and a
    /// mid-semester snow day landing there must still hear nothing about
    /// abandoning the address students are reading right now.
    @MainActor
    func testAnOrdinaryReDateWhoseDatesAreAlreadyRightStillSaysNothingAboutWebsites() async throws {
        let (root, course, runner) = try makeSectionNeedingReDating(withMarker: true)
        defer { try? FileManager.default.removeItem(at: root) }

        _ = await reDate(runner, course: course, arguments: [:])

        let twin: AssistToolOutcome = await runTool(
            runner, course: course, arguments: [:], tool: "plan_re_date_classes"
        )
        let written: AssistToolOutcome = await runTool(runner, course: course, arguments: [:])
        for said in [twin.summary, twin.detail, written.summary, written.detail] {
            for fragment in ["website", "Website"] {
                XCTAssertFalse(
                    said.contains(fragment),
                    "An ordinary re-date must not raise websites at all: \(said)"
                )
            }
        }
    }

    // MARK: - Helpers


    /// A section with class dates on file and one page sitting on the wrong
    /// day — the shared fixture, which the card-argument walk uses too (#150).
    @MainActor
    private func makeSectionNeedingReDating(
        withMarker: Bool = false
    ) throws -> (root: URL, course: Course, runner: AssistToolRunner) {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(
            withMarker: withMarker, for: self
        )
        return (made.root, made.course, made.runner)
    }

    /// Run a tool and hand back the whole outcome.
    @MainActor
    private func runTool(
        _ runner: AssistToolRunner, course: Course, arguments: [String: Any],
        tool: String = "re_date_classes"
    ) async -> AssistToolOutcome {
        var full: [String: Any] = arguments
        full["course"] = course.code
        full["section"] = 1
        let encoded: Data = (try? JSONSerialization.data(withJSONObject: full)) ?? Data("{}".utf8)
        return await runner.run(
            call: AssistToolCall(
                id: UUID().uuidString,
                type: "function",
                function: AssistToolCall.Function(
                    name: tool, arguments: String(decoding: encoded, as: UTF8.self)
                )
            )
        )
    }

    /// Run `re_date_classes` and hand back what the teacher would read.
    @MainActor
    private func reDate(
        _ runner: AssistToolRunner, course: Course, arguments: [String: Any]
    ) async -> String {
        var full: [String: Any] = arguments
        full["course"] = course.code
        full["section"] = 1
        let encoded: Data = (try? JSONSerialization.data(withJSONObject: full)) ?? Data("{}".utf8)
        let outcome: AssistToolOutcome = await runner.run(
            call: AssistToolCall(
                id: UUID().uuidString,
                type: "function",
                function: AssistToolCall.Function(
                    name: "re_date_classes", arguments: String(decoding: encoded, as: UTF8.self)
                )
            )
        )
        return outcome.detail
    }

    /// A course with whichever site markers the test needs.
    @MainActor
    private func makeCourseWithMarkers(
        netlify: Bool, cloudflare: Bool
    ) throws -> (root: URL, course: Course, courseURL: URL, sectionURL: URL) {
        let fileManager: FileManager = FileManager.default
        let root: URL = fileManager.temporaryDirectory
            .appendingPathComponent("rollover-\(UUID().uuidString)")
        let courseURL: URL = root.appendingPathComponent("courses").appendingPathComponent("ICS3U")
        let sectionURL: URL = courseURL.appendingPathComponent("section1")
        try fileManager.createDirectory(at: sectionURL, withIntermediateDirectories: true)

        for (wanted, folder) in [(netlify, ".netlify_sites"), (cloudflare, ".cloudflare_sites")]
        where wanted {
            let markerFolder: URL = courseURL.appendingPathComponent(folder)
            try fileManager.createDirectory(at: markerFolder, withIntermediateDirectories: true)
            try "{\"site\":\"last-year\"}".write(
                to: markerFolder.appendingPathComponent("section1.json"),
                atomically: true, encoding: .utf8
            )
        }

        // Written and read back the way the app and the shared Python both
        // see it, rather than hand-built, so the destination types this walks
        // are the real ones.
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        try JSONSerialization.data(
            withJSONObject: ["course_code": "ICS3U"], options: [.prettyPrinted, .sortedKeys]
        ).write(to: configURL)
        let course: Course = Course(
            code: "ICS3U",
            directoryURL: courseURL,
            configuration: try CourseConfiguration(contentsOf: configURL)
        )
        return (root, course, courseURL, sectionURL)
    }
}
