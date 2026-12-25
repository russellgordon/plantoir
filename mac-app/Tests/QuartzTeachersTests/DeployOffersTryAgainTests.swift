import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Classes unticked at Deploy that could not be hidden (rulings 225.10 and
/// 226.1): the deploy waits, the system's alert over the question offers
/// Cancel and Try Again, and nothing said there says the teacher ticked them.
/// The real sheet, the menu's real runner and real pages; the window's own
/// few lines are read from its source (`DeployAsksAboutLaterClassesTests`).
///
/// MUST FAIL with Done back, with the deploy cancelled before Try Again, with
/// the deploy going on after Cancel, with a class recorded as kept after a
/// Cancel, and with the trail's line written at each try.
@MainActor
final class DeployOffersTryAgainTests: XCTestCase {

    // MARK: - Types

    /// The section window's part of the question: what Deploy Ticked, Cancel
    /// and Try Again do, and what the deploy was told.
    @MainActor
    private final class Asking {

        // MARK: - Stored properties

        let model: SectionVerbSheetModel
        let verbs: SectionVerbs
        let run: SectionDeployRun = SectionDeployRun()
        var answers: [LaterClassesAnswer] = []
        var tries: Int = 0
        var closeTheSheet: () -> Void = {
        }

        // MARK: - Initializer

        init(model: SectionVerbSheetModel, verbs: SectionVerbs) {
            self.model = model
            self.verbs = verbs
            model.answerAtDeploy = { (answer: LaterClassesAnswer) in
                self.answers.append(answer)
                model.answerAtDeploy = nil
            }
        }

        // MARK: - Functions

        func hide(isTryingAgain: Bool = false) async {
            model.stage = .working
            let hide: AssistToolOutcome? = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                return await model.hideTheUntickedClasses(with: verbs, for: run, isTryingAgain: isTryingAgain)
            }
            tries += 1
            if hide != nil {
                model.letTheDeployGoAhead()
                closeTheSheet()
            }
        }

        func tryAgain() {
            let theSaveStopped: Bool = model.saveStopped != nil
            model.letGoOfTheStop()
            Task { @MainActor in
                await hide(isTryingAgain: theSaveStopped)
            }
        }

        func cancel() {
            model.cancelTheDeploy()
            closeTheSheet()
        }
    }

    // MARK: - Stored properties

    private static let dayFive: String = "section1/All Classes/Unit 2, Day 5"
    private static let daySix: String = "section1/All Classes/Unit 2, Day 6"

    private var hosts: [SheetHost] = []
    private var lockedPages: [URL] = []
    private var listFolder: URL = URL(fileURLWithPath: "/")

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "deploy-offers-try-again-trail")
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("deploy-offers-try-again-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        StartOfYearLeftPartWayTests.Door.open()
        UndoKillPoints.beforeTheRename = nil
        ChangesLeftPartWay.shared.forgetAll()
        for host in hosts {
            if let sheet = host.sheet, let alert = sheet.attachedSheet {
                sheet.endSheet(alert)
            }
            host.close()
        }
        for page in lockedPages {
            try? RollOverLastStepTests.putRight(page)
        }
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Helpers

    /// Unit 2, Days 3 to 6, asked about on the day of Day 3: Days 5 and 6 are
    /// dated later. `unticked` are the places the teacher unticks.
    private func asking(
        unticked: [String], of made: AssistFixture.Made, folder: URL? = nil
    ) throws -> Asking {
        let today: CalendarDay = try XCTUnwrap(CalendarDay(year: 2026, month: 9, day: 8))
        let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today)
        XCTAssertEqual(flagged.count, 2)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .laterClassesAtDeploy, course: made.course, sectionNumber: 1,
            title: AssistWording.laterClassesTitle(noun: made.course.configuration.classNoun), item: nil
        )
        model.ask(about: flagged, nextDay: CalendarDay(year: 2026, month: 9, day: 9))
        model.dayAsked = today
        model.route = "Deploy"
        for page in flagged where unticked.contains(page.place) {
            model.laterBinding(for: page).wrappedValue = false
        }
        XCTAssertEqual(model.laterHidden.count, unticked.count)
        let verbs: SectionVerbs = SectionVerbs(folderPath: (folder ?? made.root).path, siteWork: StubSiteWork())
        return Asking(model: model, verbs: verbs)
    }

    private func aSection() throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        try SectionVerbsFixesTests.writeTwoClassesDatedLater(in: made.course)
        return made
    }

    private func sheet(of asking: Asking) -> SheetHost {
        let host: SheetHost = SheetHost(SectionVerbSheet(
            model: asking.model,
            pressDefault: {
            },
            cancel: {
                asking.cancel()
            },
            tryAgain: {
                asking.tryAgain()
            }
        ))
        hosts.append(host)
        asking.closeTheSheet = {
            host.presentation.isShown = false
        }
        return host
    }

    private func until(_ host: SheetHost, _ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while !condition() && Date() < end {
            await host.settle(turns: 1)
        }
        return condition()
    }

    /// The alert over the question, once Return is its button's.
    private func alert(over host: SheetHost, _ what: String) async throws -> NSWindow {
        let isUp: Bool = await until(host) {
            guard let alert = host.sheet?.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert).values.contains("\r")
        }
        XCTAssertTrue(isUp, what + ": no alert over the question")
        return try XCTUnwrap(host.sheet?.attachedSheet, what + ": no alert over the question")
    }

    private func press(_ characters: String, code: UInt16, in window: NSWindow) throws {
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0,
            windowNumber: window.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters,
            isARepeat: false, keyCode: code
        ))
        if !window.performKeyEquivalent(with: event) {
            window.sendEvent(event)
        }
    }

    private func lock(_ title: String, in made: AssistFixture.Made) throws {
        let page: URL = AssistFixture.pageURL(of: title, in: made.course)
        lockedPages.append(page)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
    }

    private func isHidden(_ title: String, in made: AssistFixture.Made) throws -> Bool {
        let text: String = try String(contentsOf: AssistFixture.pageURL(of: title, in: made.course), encoding: .utf8)
        return PageVisibilityReader.answer(in: text, forSection: 1) == .hidden
    }

    /// The places recorded as kept, or none when there is no record.
    private func kept(in made: AssistFixture.Made) -> [String] {
        var places: [String] = []
        let record: ClassesDatedLater.KeptRecord? = ClassesDatedLater.KeptRecord.read(
            courseDirectory: made.course.directoryURL, section: 1
        )
        for entry in record?.kept ?? [] {
            places.append(entry.place)
        }
        return places
    }

    /// The section's front page, locked while it shows Unit 2, Day 6.
    private func lockTheFrontPage(of made: AssistFixture.Made) throws -> URL {
        let page: URL = SectionIndexPointer.indexURL(forSection: 1, in: made.course)
        try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-12T07:00:00.000-0400\n---\n\n![[Unit 2, Day 6]]\n"
            .write(to: page, atomically: true, encoding: .utf8)
        lockedPages.append(page)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
        return page
    }

    /// The keys of the changes on the Undo list, the first made first.
    private func changesOnTheUndoList() throws -> [String] {
        var records: [UndoStepRecord] = []
        for (_, record) in try UndoJournalLocation.theOneListOfATest().read().records where record.phase == .done {
            records.append(record)
        }
        records.sort { (first: UndoStepRecord, second: UndoStepRecord) -> Bool in
            return first.step.seq < second.step.seq
        }
        var keys: [String] = []
        for record in records {
            keys.append(record.step.action?.key ?? "")
        }
        return keys
    }

    /// The course's backups on the disk now, by name.
    private func backups(of made: AssistFixture.Made) -> Set<String> {
        let folder: URL = made.course.directoryURL.deletingLastPathComponent()
            .appendingPathComponent("_backups/\(made.course.code)")
        return Set((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [])
    }

    /// Another change being made: the Undo list's lock, held until it is closed.
    private func holdTheListsLock() throws -> Int32 {
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let lockURL: URL = UndoJournal(folderURL: listFolder).lockFileURL
        let descriptor: Int32 = open(lockURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        XCTAssertGreaterThanOrEqual(descriptor, 0)
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")
        return descriptor
    }

    /// Each line the trail has for the question, from its dash on.
    private func askedLines() -> [String] {
        var lines: [String] = []
        for line in StartOfYearTests.trail().components(separatedBy: "\n") where line.contains("asked about ") {
            lines.append(line.components(separatedBy: " — ").last ?? line)
        }
        return lines
    }

    /// Unit 2, Day 6 alone, unticked, and the drive goes as it is hidden: only
    /// part of it is done, and nothing can be put back.
    private func oneClassAloneLeftPartWay(
        whenItStarts: (Asking) -> Void = { (_: Asking) in }
    ) async throws -> (AssistFixture.Made, Asking, SheetHost) {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let shown: SheetHost = sheet(of: asking)
        whenItStarts(asking)
        StartOfYearLeftPartWayTests.Door.theDriveGoes()
        await asking.hide()
        XCTAssertEqual(asking.answers, [.cancelled], "the deploy was not cancelled")
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
        return (made, asking, shown)
    }

    private func theDriveIsBack(in made: AssistFixture.Made) throws {
        StartOfYearLeftPartWayTests.Door.open()
        UndoKillPoints.beforeTheRename = nil
        // What the page held is kept beside it, hidden, until a button works.
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) {
            try FileManager.default.setAttributes(
                [.posixPermissions: 0o644], ofItemAtPath: folder.appendingPathComponent(name).path
            )
        }
    }

    private func banner(of made: AssistFixture.Made) -> ChangeLeftPartWay? {
        return ChangesLeftPartWay.shared.change(
            folderPath: made.root.path, courseCode: made.course.code, sectionNumber: 1
        )
    }

    private func press(_ title: String, in alert: NSWindow) {
        for button in StoppedChangeAlertTests.buttons(in: alert) where button.title == title {
            button.performClick(nil)
        }
    }

    // MARK: - Tests: the backup

    /// No room for the backup: the deploy waits behind the alert, the
    /// question and its ticks as they were; a second stop is said again; then
    /// Return hides the same class and the deploy goes on.
    func testABackupThatCouldNotBeMadeIsTriedAgainAndTheDeployGoesOn() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        asking.verbs.toolRunner.backUpACourse = { (_: Course, _: URL, _: BackupOccasion) in
            throw CocoaError(.fileWriteOutOfSpace)
        }
        let shown: SheetHost = sheet(of: asking)
        await asking.hide()

        let first: NSWindow = try await alert(over: shown, "the first stop")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: [String] = StoppedChangeAlertTests.words(in: first)
        XCTAssertTrue(words.contains("ICS3U could not be backed up, so nothing was changed."), "\(words)")
        XCTAssertTrue(words.contains("Make sure your working folder is available and has free space, then try again."), "\(words)")
        XCTAssertEqual(asking.answers, [], "the deploy did not wait")
        XCTAssertEqual(asking.model.stage, .askingAboutLaterClasses, "the question is not behind the alert")
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2)
        XCTAssertEqual(asking.model.laterTicked, [DeployOffersTryAgainTests.dayFive], "the ticks changed")
        XCTAssertEqual(kept(in: made), [], "kept, though nothing was changed")
        XCTAssertEqual(askedLines(), [], "the answer is written before there is one")
        XCTAssertTrue(asking.verbs.toolRunner.previewFollowsAChange)

        try press("\r", code: 36, in: first)
        let isTriedAgain: Bool = await until(shown) { return asking.tries == 2 }
        XCTAssertTrue(isTriedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "the second stop")
        XCTAssertEqual(asking.answers, [])
        XCTAssertEqual(askedLines(), [])

        asking.verbs.toolRunner.backUpACourse = { (course: Course, folder: URL, occasion: BackupOccasion) in
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
        }
        try press("\r", code: 36, in: second)
        let hasGoneOn: Bool = await until(shown) { return !asking.answers.isEmpty && shown.sheet == nil }
        XCTAssertTrue(hasGoneOn, "Try Again did not go on with the deploy")
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertFalse(try isHidden("Unit 2, Day 5", in: made), "a class left ticked was hidden")
        XCTAssertEqual(kept(in: made), [DeployOffersTryAgainTests.dayFive])
        XCTAssertEqual(askedLines(), ["2 flagged, 1 hidden, 1 kept published"])
        XCTAssertTrue(asking.verbs.toolRunner.previewFollowsAChange)
    }

    /// Escape on the alert: the question goes too, nothing is hidden, nothing
    /// kept, and the deploy is told once.
    func testCancelEndsTheHideAndTheDeploy() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        asking.verbs.toolRunner.backUpACourse = { (_: Course, _: URL, _: BackupOccasion) in
            throw CocoaError(.fileWriteOutOfSpace)
        }
        let shown: SheetHost = sheet(of: asking)
        await asking.hide()
        try press("\u{1b}", code: 53, in: try await alert(over: shown, "the stop"))
        let isClosed: Bool = await until(shown) { return shown.sheet == nil }
        XCTAssertTrue(isClosed, "Cancel left the question up")
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(asking.tries, 1, "Cancel tried again")
        XCTAssertFalse(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(kept(in: made), [], "a class is kept after Cancel")
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
        XCTAssertNil(asking.verbs.lastChange, "something to undo after Cancel")
    }

    /// Another change stops the hide twice, then the new backup cannot be
    /// saved, then it works: one backup of the course, the newest, however
    /// often it was tried (`theCopyOfTheCourse`). MUST FAIL with the stopped
    /// attempt's backup used again, and with it left beside the new one.
    func testOneBackupBelongsToTheHideHoweverOftenAnotherChangeStopsIt() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made
        )
        let shown: SheetHost = sheet(of: asking)
        let theOtherChange: Int32 = try holdTheListsLock()
        var isStillBeingMade: Bool = true
        defer {
            if isStillBeingMade {
                close(theOtherChange)
            }
        }
        await asking.hide()
        let first: NSWindow = try await alert(over: shown, "the first stop")
        let words: [String] = StoppedChangeAlertTests.words(in: first)
        XCTAssertTrue(
            words.contains("The classes you unticked could not be hidden because another change is still being made."), "\(words)"
        )
        let firstBackup: Set<String> = backups(of: made)
        XCTAssertEqual(firstBackup.count, 1)

        try press("\r", code: 36, in: first)
        let isTriedAgain: Bool = await until(shown) { return asking.tries == 2 }
        XCTAssertTrue(isTriedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "the second stop")
        let secondBackup: Set<String> = backups(of: made)
        XCTAssertEqual(secondBackup.count, 1, "the first backup was left over")
        XCTAssertNotEqual(secondBackup, firstBackup, "the backup made before the other change finished was used again")
        close(theOtherChange)
        isStillBeingMade = false

        let saves: @MainActor (Course, URL, BackupOccasion) async throws -> URL = asking.verbs.toolRunner.backUpACourse
        asking.verbs.toolRunner.backUpACourse = { (_: Course, _: URL, _: BackupOccasion) in
            throw CocoaError(.fileWriteOutOfSpace)
        }
        try press("\r", code: 36, in: second)
        let isNotBackedUp: Bool = await until(shown) { return asking.tries == 3 }
        XCTAssertTrue(isNotBackedUp, "Return did not try again")
        let third: NSWindow = try await alert(over: shown, "the backup that could not be made")
        XCTAssertEqual(backups(of: made), secondBackup, "the old backup went before there was a new one")

        asking.verbs.toolRunner.backUpACourse = saves
        try press("\r", code: 36, in: third)
        let hasGoneOn: Bool = await until(shown) { return !asking.answers.isEmpty }
        XCTAssertTrue(hasGoneOn, "Try Again did not go on with the deploy")
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertTrue(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        let lastBackup: Set<String> = backups(of: made)
        XCTAssertEqual(lastBackup.count, 1, "an old backup was left over")
        XCTAssertNotEqual(lastBackup, secondBackup, "the backup made before the other change finished was used again")
    }

    /// Another change stops the hide, Try Again hides the class, and the front
    /// page cannot follow: the deploy goes on, the section's run keeps the
    /// message until it is over, and the front page's own Try Again saves no
    /// backup and leaves the change's (#1175 with `theCopyOfTheCourse`). MUST
    /// FAIL with the front page not handed to the run.
    func testTheFrontPageLeftBehindByTheHideIsKeptAndItsTryAgainSavesNoBackup() async throws {
        let made: AssistFixture.Made = try aSection()
        let frontPage: URL = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let theOtherChange: Int32 = try holdTheListsLock()
        await asking.hide()
        close(theOtherChange)
        XCTAssertNotNil(asking.model.saveStopped, "the other change did not stop the hide")
        XCTAssertNil(asking.run.frontPageLeftBehind, "nothing was hidden, so no front page was left behind")
        let firstBackup: Set<String> = backups(of: made)

        await asking.hide(isTryingAgain: true)
        XCTAssertEqual(asking.answers, [.goAhead])
        let behind: FrontPageStillShows = try XCTUnwrap(asking.run.frontPageLeftBehind, "nothing says the front page is behind")
        XCTAssertEqual(behind.stillShows, "Unit 2, Day 6")
        XCTAssertNil(asking.run.frontPageToShow, "said before the deploy is over")
        asking.run.noteTheDeployIsOver()
        XCTAssertEqual(asking.run.frontPageToShow, behind)
        let theChangesBackup: Set<String> = backups(of: made)
        XCTAssertEqual(theChangesBackup.count, 1)
        XCTAssertNotEqual(theChangesBackup, firstBackup)

        let stillBehind: FrontPageStillShows? = await asking.verbs.tryTheFrontPageAgain(behind, item: .hidePages).stillBehind
        XCTAssertEqual(stillBehind, behind)
        try RollOverLastStepTests.putRight(frontPage)
        let nowBehind: FrontPageStillShows? = await asking.verbs.tryTheFrontPageAgain(behind, item: .hidePages).stillBehind
        XCTAssertNil(nowBehind)
        XCTAssertTrue(try String(contentsOf: frontPage, encoding: .utf8).contains("![[Unit 2, Day 5]]"))
        XCTAssertEqual(backups(of: made), theChangesBackup, "the front page alone saved a backup, or took the change's")
    }

    // MARK: - Tests: a page

    /// Two classes unticked and one locked: the title says what the teacher
    /// did, and Try Again hides both with the backup already made.
    func testALockedPageSaysTheClassesUntickedAndIsTriedAgain() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made
        )
        var copies: Int = 0
        asking.verbs.toolRunner.backUpACourse = { (course: Course, folder: URL, occasion: BackupOccasion) in
            copies += 1
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
        }
        try lock("Unit 2, Day 6", in: made)
        let shown: SheetHost = sheet(of: asking)
        await asking.hide()
        let alert: NSWindow = try await alert(over: shown, "the locked page")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: alert), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: [String] = StoppedChangeAlertTests.words(in: alert)
        XCTAssertTrue(words.contains("The classes you unticked were not hidden."), "\(words)")
        XCTAssertTrue(words.contains("Nothing was changed.\n\n" + AssistWording.rollOverPageLocked("Unit 2, Day 6")), "\(words)")
        XCTAssertFalse(words.joined().contains("you ticked"), "\(words)")
        XCTAssertFalse(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertEqual(asking.answers, [])

        try RollOverLastStepTests.putRight(AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course))
        try press("\r", code: 36, in: alert)
        let hasGoneOn: Bool = await until(shown) { return !asking.answers.isEmpty }
        XCTAssertTrue(hasGoneOn, "Try Again did not go on with the deploy")
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertTrue(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(copies, 1, "Try Again saved another backup")
        XCTAssertEqual(askedLines(), ["2 flagged, 2 hidden, 0 kept published"])
    }

    /// A club unticks meetings; and Hide Pages, in the same window straight
    /// after, still says the pages were ticked.
    func testAClubUnticksMeetingsAndHidePagesStillSaysTicked() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        try AssistFixture.setClubNaming(.meeting, in: made.course)
        let days: [String] = ["2026-09-08", "2026-09-09", "2026-09-11", "2026-09-14"]
        for number in 1...4 {
            try AssistFixture.write(
                page: "Week \(number)", publish: "true", date: days[number - 1], body: "Body.", in: made.course
            )
        }
        let places: [String] = ["section1/All Classes/Week 3", "section1/All Classes/Week 4"]
        let asking: Asking = try asking(unticked: places, of: made)
        try lock("Week 4", in: made)
        await asking.hide()
        XCTAssertEqual(asking.model.stoppedChange?.title, "The meetings you unticked were not hidden.")
        XCTAssertEqual(asking.answers, [])

        let hidePages: AssistToolOutcome = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await asking.verbs.perform(
                SectionVerbs.hidePages(course: "ICS3U", section: 1, names: places, planning: false),
                item: .hidePages, courseCode: "ICS3U", sectionNumber: 1
            )
        }
        XCTAssertEqual(hidePages.saveStopped?.title, "The pages you ticked were not hidden.", hidePages.summary)
    }

    /// Some were hidden and then it stopped: the table, with Deploy's own
    /// title; the deploy is cancelled and nothing is kept.
    func testOnlySomeHiddenSaysTheClassesUnticked() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made
        )
        let shown: SheetHost = sheet(of: asking)
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
        ]).shut()
        await asking.hide()
        StartOfYearLeftPartWayTests.Door.open()
        let left: ChangeLeftPartWay = try XCTUnwrap(asking.model.leftPartWay, "no table: \(asking.model.stage)")
        XCTAssertEqual(left.title, "Only some of the classes you unticked were hidden.")
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
        XCTAssertNil(asking.model.stoppedChange)
        await shown.settle()
        XCTAssertNil(shown.sheet?.attachedSheet, "an alert over the table")
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2)
    }

    /// One class unticked, and the page only it links to: the class is named
    /// over the table of both, since there is no "some" of one class.
    func testOneClassWithItsLinkedPageIsNamedOverTheTable() async throws {
        let made: AssistFixture.Made = try aSection()
        try AssistFixture.write(
            page: "Unit 2, Day 6", publish: "true", date: "2026-09-14", body: "See [[Notes]].", in: made.course
        )
        try "---\ntitle: Notes\npublish: true\n---\nNotes.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), atomically: true, encoding: .utf8
        )
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let shown: SheetHost = sheet(of: asking)
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
        ]).shut()
        await asking.hide()
        StartOfYearLeftPartWayTests.Door.open()
        let left: ChangeLeftPartWay = try XCTUnwrap(asking.model.leftPartWay, "no table: \(asking.model.stage)")
        XCTAssertEqual(left.title, "Plantoir could not finish hiding “Unit 2, Day 6”.")
        XCTAssertEqual(asking.answers, [.cancelled])
        await shown.settle()
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2)
    }

    // MARK: - Tests: one class alone, left part way (ruling 224.G3)

    /// The alert Hide Pages… has, over the question: the class by its name,
    /// the likely cause and the three buttons. Finish hides the class, as one
    /// change on Edit > Undo, and deploys nothing.
    func testOneClassAloneHasTheThreeButtonsAndFinishHidesIt() async throws {
        let (made, asking, shown): (AssistFixture.Made, Asking, SheetHost) = try await oneClassAloneLeftPartWay()
        let alert: NSWindow = try await alert(over: shown, "one class alone")
        XCTAssertEqual(
            StoppedChangeAlertTests.keys(in: alert), ["Not Now": "\u{1b}", "Put Everything Back": "", "Finish": "\r"]
        )
        let words: [String] = StoppedChangeAlertTests.words(in: alert)
        XCTAssertTrue(words.contains("Plantoir could not finish hiding “Unit 2, Day 6”."), "\(words)")
        XCTAssertTrue(words.joined(separator: "|").contains("Likely cause: The drive was disconnected"), "\(words)")
        XCTAssertNil(banner(of: made), "the banner is up behind the message")

        try theDriveIsBack(in: made)
        try press("\r", code: 36, in: alert)
        let isClosed: Bool = await until(shown) { return shown.sheet == nil }
        XCTAssertTrue(isClosed, "Finish left the sheet up")
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages"])
        XCTAssertNil(banner(of: made))
        XCTAssertEqual(asking.answers, [.cancelled], "a deploy that was cancelled went on")
    }

    /// Put Everything Back: the class is published as before, and there is
    /// nothing to undo.
    func testPutEverythingBackLeavesTheOneClassPublished() async throws {
        let (made, asking, shown): (AssistFixture.Made, Asking, SheetHost) = try await oneClassAloneLeftPartWay()
        let alert: NSWindow = try await alert(over: shown, "one class alone")
        try theDriveIsBack(in: made)
        press("Put Everything Back", in: alert)
        let isClosed: Bool = await until(shown) { return shown.sheet == nil }
        XCTAssertTrue(isClosed, "Put Everything Back left the sheet up")
        XCTAssertFalse(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(try changesOnTheUndoList(), [])
        XCTAssertNil(banner(of: made))
        XCTAssertEqual(asking.answers, [.cancelled])
    }

    /// Escape: the section's banner stands, and the sheet closes. Its closing
    /// is not Not Now a second time, or a change put right meanwhile would
    /// have its banner back.
    func testNotNowLeavesTheOneClassToTheBannerOnce() async throws {
        let (made, asking, shown): (AssistFixture.Made, Asking, SheetHost) = try await oneClassAloneLeftPartWay()
        let alert: NSWindow = try await alert(over: shown, "one class alone")
        var titleOnTheBanner: String? = nil
        asking.closeTheSheet = {
            titleOnTheBanner = self.banner(of: made)?.title
            ChangesLeftPartWay.shared.forgetAll()
            shown.presentation.isShown = false
        }
        try press("\u{1b}", code: 53, in: alert)
        let isClosed: Bool = await until(shown) { return asking.model.sheetHasGone && shown.sheet == nil }
        XCTAssertTrue(isClosed, "Not Now left the sheet up")
        XCTAssertEqual(titleOnTheBanner, "Plantoir could not finish hiding “Unit 2, Day 6”.")
        XCTAssertEqual(ChangesLeftPartWay.shared.waiting.count, 0, "Not Now twice")
    }

    /// A button that cannot work yet says the same again; the window closed
    /// under it, no button pressed, is Not Now.
    func testTheOneClassIsSaidAgainAndTheWindowClosingIsNotNow() async throws {
        let (made, asking, shown): (AssistFixture.Made, Asking, SheetHost) = try await oneClassAloneLeftPartWay()
        let first: NSWindow = try await alert(over: shown, "one class alone")
        let firstStop: StoppedChange = try XCTUnwrap(asking.model.stoppedChange)
        press("Put Everything Back", in: first)
        let isSaidAgain: Bool = await until(shown) {
            guard let stop = asking.model.stoppedChange else {
                return false
            }
            return stop != firstStop
        }
        XCTAssertTrue(isSaidAgain, "Put Everything Back could not work, and nothing says so")
        XCTAssertEqual(asking.model.stoppedChange?.leftPartWay?.title, "Plantoir could not finish hiding “Unit 2, Day 6”.")
        _ = try await alert(over: shown, "one class alone, again")
        XCTAssertNil(banner(of: made))
        shown.window.close()
        let isOnTheBanner: Bool = await until(shown) { return self.banner(of: made) != nil }
        XCTAssertTrue(isOnTheBanner, "the window closed, and nothing says it any more")
        XCTAssertEqual(asking.answers, [.cancelled])
    }

    /// The window closed while the class was being hidden: nobody is there to
    /// answer, so the section's banner says it.
    func testTheWindowClosedWhileTheOneClassWasBeingHiddenIsNotNow() async throws {
        let (made, asking, _): (AssistFixture.Made, Asking, SheetHost) = try await oneClassAloneLeftPartWay(
            whenItStarts: { (asking: Asking) in
                asking.model.sheetHasGone = true
            }
        )
        XCTAssertNotNil(banner(of: made), "nothing says it")
        XCTAssertNil(asking.model.stoppedChange, "an alert with no window")
    }

    // MARK: - Tests: put back by another window

    /// Finish at the table finds the pages put back by another window. The
    /// deploy is over; Try Again hides the same classes, says unticked when it
    /// is stopped again, and then says what it did. No deploy follows.
    func testTryAgainAfterTheTableHidesTheClassesAndDeploysNothing() async throws {
        // Recovery settles only a step whose front page it can keep true.
        UndoMaintainers.registerTheAppsFrontPage()
        defer { UndoMaintainers.forget("sectionFrontPage") }
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made
        )
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
        ]).shut()
        await asking.hide()
        StartOfYearLeftPartWayTests.Door.open()
        let left: ChangeLeftPartWay = try XCTUnwrap(asking.model.leftPartWay, "no table: \(asking.model.stage)")
        await UndoRecovery.recoverAndRederive(
            UndoJournalLocation.theOneListOfATest(), resolveRoot: { (folder: UndoWorkingFolder) -> URL? in UndoReach.root(for: folder) },
            settlingStepsLeftHere: true
        )
        let hasWorked: Bool = await asking.model.settle(left, .everythingMade)
        XCTAssertFalse(hasWorked)
        XCTAssertEqual(asking.model.stoppedChange?.title, "The classes you unticked were not hidden.")

        try lock("Unit 2, Day 6", in: made)
        await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            await asking.model.hideAgainWithTheDeployOver(with: asking.verbs, isTryingAgain: true)
        }
        XCTAssertEqual(asking.model.stoppedChange?.title, "The classes you unticked were not hidden.")

        // It works, and the front page cannot follow: said over this sheet,
        // whose Try Again needs the item the question itself has not got.
        try RollOverLastStepTests.putRight(AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course))
        let frontPage: URL = try lockTheFrontPage(of: made)
        await asking.model.hideAgainWithTheDeployOver(with: asking.verbs, isTryingAgain: true)
        let behind: FrontPageStillShows = try XCTUnwrap(asking.model.stoppedChange?.frontPage)
        XCTAssertNil(asking.run.frontPageLeftBehind, "it would be said a second time")
        XCTAssertEqual(asking.model.itemTheFrontPageFollows, .hidePages, "Try Again only closes the sheet")
        try RollOverLastStepTests.putRight(frontPage)
        await asking.model.tryTheFrontPageAgain(behind) {
            return await asking.verbs.tryTheFrontPageAgain(behind, item: .hidePages)
        }
        XCTAssertEqual(backups(of: made).count, 1, "one backup belongs to the hide, the front page included")
        XCTAssertNil(asking.model.stoppedChange)
        XCTAssertEqual(asking.model.stage, .finished)
        XCTAssertFalse(asking.model.body.isEmpty, "nothing says what was done")
        XCTAssertTrue(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(asking.answers, [.cancelled], "a deploy that was cancelled went on")
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
        XCTAssertFalse(asking.verbs.toolRunner.hidesWhatWasUntickedAtDeploy)
    }

    // MARK: - Tests: the answer

    /// A hide that was refused for a reason with no Try Again, judged by the
    /// day the question was put: these classes are long past today, and are
    /// still not hidden. MUST FAIL with today's day asked in its place.
    func testAClassStillShowingIsJudgedByTheDayAsked() async throws {
        let made: AssistFixture.Made = try aSection()
        let elsewhere: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        try FileManager.default.removeItem(at: elsewhere.course.directoryURL)
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.daySix], of: made, folder: elsewhere.root
        )
        await asking.hide()
        XCTAssertEqual(asking.answers, [.cancelled], "deployed with the class still published")
        XCTAssertEqual(asking.model.stage, .finished)
        XCTAssertFalse(asking.model.body.isEmpty)
        XCTAssertNil(asking.model.stoppedChange)
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
    }

    /// Undo takes back the keeping first, and then the hide: Help says so
    /// (`help/pages/later-classes.md`). MUST FAIL with the ticked classes kept
    /// before the hide.
    func testTheKeepingIsAboveTheHideOnTheUndoList() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        await asking.hide()
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages", "keepClassesDatedLater"])
    }

    /// Return with every class ticked keeps them all, and nothing waits.
    func testNothingUntickedKeepsThemAll() throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [], of: made)
        asking.model.letTheDeployGoAhead()
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertEqual(kept(in: made).count, 2)
        XCTAssertEqual(askedLines(), ["2 flagged, 0 hidden, 2 kept published"])
    }

    /// The window closed while the alert waited is a Cancel, told and written
    /// once; a hide that ends after it keeps nothing.
    func testTheWindowClosedUnderTheAlertIsACancel() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        asking.verbs.toolRunner.backUpACourse = { (_: Course, _: URL, _: BackupOccasion) in
            throw CocoaError(.fileWriteOutOfSpace)
        }
        let shown: SheetHost = sheet(of: asking)
        await asking.hide()
        _ = try await alert(over: shown, "the stop")
        shown.window.close()
        let isTold: Bool = await until(shown) { return !asking.answers.isEmpty }
        XCTAssertTrue(isTold, "the deploy waits for ever")
        asking.model.letTheDeployGoAhead()
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
    }
}
