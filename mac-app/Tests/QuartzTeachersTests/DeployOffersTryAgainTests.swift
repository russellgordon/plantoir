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
/// So does a front page that could not follow (ruling 227.2): Cancel there
/// publishes the classes again. After a change left part way Finish goes on
/// with the deploy (ruling 228.2).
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
        var answers: [LaterClassesAnswer] = []
        var tries: Int = 0
        var endings: [SectionVerbSheetModel.AfterTheHideAtDeploy] = []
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
            await end(await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                return await model.hideTheUntickedClasses(with: verbs, isTryingAgain: isTryingAgain)
            })
            tries += 1
        }

        func end(_ ending: SectionVerbSheetModel.AfterTheHideAtDeploy) async {
            endings.append(ending)
            switch ending {
            case .waits:
                return
            case .goesOn:
                model.letTheDeployGoAhead()
                closeTheSheet()
            case .isOver:
                closeTheSheet()
            }
        }

        func goOn() {
            Task { @MainActor in
                await end(await model.goOnAfterFinish(with: verbs))
            }
        }

        func tryAgain() {
            if let behind = model.stoppedChange?.frontPage {
                Task { @MainActor in
                    await end(await model.tryTheFrontPageAgainAtDeploy(behind, with: verbs))
                    tries += 1
                }
                return
            }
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
        // Undo, and so Cancel, moves a step only when it can keep the front page true.
        UndoMaintainers.registerTheAppsFrontPage()
    }

    override func tearDown() async throws {
        StartOfYearLeftPartWayTests.Door.open()
        UndoKillPoints.beforeTheRename = nil
        UndoMaintainers.forget("sectionFrontPage")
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
        unticked: [String], of made: AssistFixture.Made, folder: URL? = nil, flaggedCount: Int = 2
    ) throws -> Asking {
        let today: CalendarDay = try XCTUnwrap(CalendarDay(year: 2026, month: 9, day: 8))
        let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today)
        XCTAssertEqual(flagged.count, flaggedCount)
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
            },
            goOnWithTheDeploy: {
                asking.goOn()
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
        let page: URL = try writeTheFrontPage(showing: "Unit 2, Day 6", of: made)
        lockedPages.append(page)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
        return page
    }

    private func writeTheFrontPage(showing title: String, of made: AssistFixture.Made) throws -> URL {
        let page: URL = SectionIndexPointer.indexURL(forSection: 1, in: made.course)
        try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-12T07:00:00.000-0400\n---\n\n![[\(title)]]\n"
            .write(to: page, atomically: true, encoding: .utf8)
        return page
    }

    /// Unit 2, Day 6 unticked and hidden, the front page locked while it still
    /// shows it: the message is up. With what the class held before.
    private func aFrontPageThatHoldsTheDeploy() async throws -> (AssistFixture.Made, Asking, SheetHost, Data) {
        let made: AssistFixture.Made = try aSection()
        let before: Data = try Data(contentsOf: AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course))
        _ = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let shown: SheetHost = sheet(of: asking)
        await asking.hide()
        XCTAssertTrue(asking.model.stoppedChange?.holdsTheDeploy ?? false, "the front page does not hold the deploy")
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        return (made, asking, shown, before)
    }

    /// Another window's Hide Pages… or Publish Pages….
    private func change(_ title: String, hiding: Bool, in made: AssistFixture.Made) async throws {
        let others: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: StubSiteWork())
        let place: String = "section1/All Classes/" + title
        let call: AssistToolCall = hiding
            ? SectionVerbs.hidePages(course: made.course.code, section: 1, names: [place], planning: false)
            : SectionVerbs.publishPages(course: made.course.code, section: 1, names: [place], planning: false)
        _ = await others.perform(
            call, item: hiding ? .hidePages : .publishPages, courseCode: made.course.code, sectionNumber: 1
        )
        XCTAssertEqual(try isHidden(title, in: made), hiding, "the other window's change was not made")
    }

    private func cancelAndWait(_ asking: Asking) async {
        asking.model.cancelTheDeploy()
        while asking.answers.isEmpty {
            await Task.yield()
        }
    }

    private func writeALinkedPage(in made: AssistFixture.Made) throws {
        try AssistFixture.write(
            page: "Unit 2, Day 6", publish: "true", date: "2026-09-14", body: "See [[Notes]].", in: made.course
        )
        try "---\ntitle: Notes\npublish: true\n---\nNotes.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), atomically: true, encoding: .utf8
        )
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

    /// Each line the trail has for the unticked classes after Cancel, from its
    /// sentence on.
    private func linesAfterCancel() -> [String] {
        var lines: [String] = []
        for line in StartOfYearTests.trail().components(separatedBy: "\n") where line.contains("after Cancel at Deploy") {
            lines.append(line.components(separatedBy: "ICS3U/1 · ").last ?? line)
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
        XCTAssertEqual(asking.answers, asking.model.sheetHasGone ? [.cancelled] : [], "the deploy did not wait")
        XCTAssertEqual(kept(in: made), [])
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

    /// One of the table's buttons, by the contract's name, as the sheet does it.
    private func press(
        _ button: String, of left: ChangeLeftPartWay, in asking: Asking, works: Bool, _ what: String
    ) async throws {
        if button == "notNowButton" {
            asking.model.notNow()
            asking.cancel()
            return
        }
        let wishes: [String: UndoSettleWish] = ["finishButton": .everythingMade, "putEverythingBackButton": .everythingBack]
        let wish: UndoSettleWish = try XCTUnwrap(wishes[button], "a button this test does not know: \(button)")
        let hasWorked: Bool = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await asking.model.settle(left, wish)
        }
        XCTAssertEqual(hasWorked, works, what)
        guard hasWorked else {
            return
        }
        if asking.model.finishHasWorkedAtDeploy {
            await asking.end(await asking.model.goOnAfterFinish(with: asking.verbs))
        } else {
            asking.cancel()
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

    // MARK: - Tests: the front page (ruling 227.2)

    /// Another change stops the hide, Try Again hides the class, and the front
    /// page is locked: nothing is deployed, and the message has Cancel and Try
    /// Again. Still locked, it is said again; then Return changes the front
    /// page alone, with no backup and no step of its own, and the deploy goes
    /// on. MUST FAIL with the deploy not waiting, and with Done back.
    func testTheDeployWaitsForTheFrontPageAndTryAgainGoesOn() async throws {
        let made: AssistFixture.Made = try aSection()
        let frontPage: URL = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let shown: SheetHost = sheet(of: asking)
        let theOtherChange: Int32 = try holdTheListsLock()
        await asking.hide()
        close(theOtherChange)
        XCTAssertNotNil(asking.model.saveStopped, "the other change did not stop the hide")

        try press("\r", code: 36, in: try await alert(over: shown, "the other change"))
        let isHiddenNow: Bool = await until(shown) { return asking.tries == 2 }
        XCTAssertTrue(isHiddenNow, "Return did not try again")
        let first: NSWindow = try await alert(over: shown, "the front page")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
        XCTAssertTrue(words.contains("The section’s front page still shows “Unit 2, Day 6”."), words)
        XCTAssertTrue(words.contains("The page was hidden, but the front page is locked."), words)
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(asking.answers, [], "the deploy did not wait")
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(asking.model.stage, .askingAboutLaterClasses, "the question is not behind the alert")
        let theChangesBackup: Set<String> = backups(of: made)
        XCTAssertEqual(theChangesBackup.count, 1)

        try press("\r", code: 36, in: first)
        let isTriedAgain: Bool = await until(shown) { return asking.tries == 3 }
        XCTAssertTrue(isTriedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "still locked")
        XCTAssertEqual(asking.answers, [])

        try RollOverLastStepTests.putRight(frontPage)
        try press("\r", code: 36, in: second)
        let hasGoneOn: Bool = await until(shown) { return !asking.answers.isEmpty && shown.sheet == nil }
        XCTAssertTrue(hasGoneOn, "Try Again did not go on with the deploy")
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertTrue(try String(contentsOf: frontPage, encoding: .utf8).contains("![[Unit 2, Day 5]]"))
        XCTAssertEqual(backups(of: made), theChangesBackup, "the front page alone saved a backup, or took the change's")
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages", "keepClassesDatedLater"])
        XCTAssertEqual(kept(in: made), [DeployOffersTryAgainTests.dayFive])
        XCTAssertEqual(askedLines(), ["2 flagged, 1 hidden, 1 kept published"])
        XCTAssertTrue(asking.verbs.toolRunner.previewFollowsAChange)
    }

    /// Escape: the class is published as it was, byte for byte, its step is on
    /// neither list, and the deploy is told once, when that is done.
    func testCancelAtTheFrontPagePublishesTheClassAgain() async throws {
        let (made, asking, shown, before): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        var isHiddenAtTheAnswer: Bool = true
        let tells: ((LaterClassesAnswer) -> Void)? = asking.model.answerAtDeploy
        asking.model.answerAtDeploy = { (answer: LaterClassesAnswer) in
            isHiddenAtTheAnswer = (try? self.isHidden("Unit 2, Day 6", in: made)) ?? true
            tells?(answer)
        }
        try press("\u{1b}", code: 53, in: try await alert(over: shown, "the front page"))
        let isOver: Bool = await until(shown) { return !asking.answers.isEmpty && shown.sheet == nil }
        XCTAssertTrue(isOver, "Cancel left the question up, or the deploy waiting")
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertFalse(isHiddenAtTheAnswer, "told before the class was published again")
        XCTAssertEqual(try Data(contentsOf: AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)), before)
        XCTAssertEqual(try changesOnTheUndoList(), [])
        XCTAssertEqual(try UndoJournalLocation.theOneListOfATest().read().offer(now: Date()).redo, .nothing, "Redo has it")
        XCTAssertNil(asking.verbs.lastChange, "the window's commands still have it")
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
    }

    /// The window closing under the message is Cancel.
    func testTheWindowClosedUnderTheFrontPagePublishesTheClassAgain() async throws {
        let (made, asking, shown, before): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        _ = try await alert(over: shown, "the front page")
        shown.window.close()
        let isTold: Bool = await until(shown) { return !asking.answers.isEmpty }
        XCTAssertTrue(isTold, "the deploy waits for ever")
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(try Data(contentsOf: AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)), before)
        XCTAssertEqual(try changesOnTheUndoList(), [])
    }

    /// The window closed while the class was being hidden, and then the front
    /// page could not follow: nobody can be told, so the class is published,
    /// and only then is the deploy answered. MUST FAIL with the answer given
    /// as the window closes, while pages are still being written.
    func testTheWindowClosedWhileTheHideWorksIsAnsweredAtItsEnd() async throws {
        let made: AssistFixture.Made = try aSection()
        _ = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        var stepsAtTheAnswer: [String]?
        let tells: ((LaterClassesAnswer) -> Void)? = asking.model.answerAtDeploy
        asking.model.answerAtDeploy = { (answer: LaterClassesAnswer) in
            stepsAtTheAnswer = try? self.changesOnTheUndoList()
            tells?(answer)
        }
        var answersAsItClosed: [LaterClassesAnswer]?
        asking.verbs.toolRunner.backUpACourse = { (course: Course, folder: URL, occasion: BackupOccasion) in
            asking.model.theSheetWentAway()
            answersAsItClosed = asking.answers
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
        }
        await asking.hide()
        XCTAssertEqual(answersAsItClosed, [], "answered while the class was being hidden")
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(stepsAtTheAnswer, [], "answered before the class was published again")
        XCTAssertEqual(asking.endings, [.waits])
        XCTAssertFalse(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
    }

    /// Another change was made meanwhile, on a page the hide did not write:
    /// Cancel still publishes the class again, and that change stays.
    func testCancelTakesTheHideBackUnderALaterChange() async throws {
        let (made, asking, _, before): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        try await change("Unit 2, Day 3", hiding: true, in: made)
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages", "hidePages"])
        await cancelAndWait(asking)
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(try Data(contentsOf: AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)), before)
        XCTAssertTrue(try isHidden("Unit 2, Day 3", in: made), "the later change was undone")
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages"])
    }

    /// The later change wrote the class itself: nothing is moved, and the
    /// Undo list keeps both.
    func testCancelLeavesAClassALaterChangeWrote() async throws {
        let (made, asking, _, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        try await change("Unit 2, Day 6", hiding: false, in: made)
        await cancelAndWait(asking)
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages", "publishPages"])
    }

    /// Whether the class is published was changed by hand under the message:
    /// it cannot be put back, and nothing leaves the Undo list for it.
    func testACancelThatCannotPutTheClassBackKeepsTheUndoList() async throws {
        let (made, asking, _, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        let page: URL = AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)
        let edited: String = try String(contentsOf: page, encoding: .utf8)
            .replacingOccurrences(of: "publish: false", with: "publish: tomorrow")
        try edited.write(to: page, atomically: true, encoding: .utf8)
        await cancelAndWait(asking)
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), edited)
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages"], "a refused taking back cleared the list")
    }

    /// Words added to the class by hand under the message stay on it, as Undo
    /// leaves them.
    func testCancelKeepsWhatWasWrittenOnTheClassMeanwhile() async throws {
        let (made, asking, _, before): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        let page: URL = AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)
        let added: String = "\nAdded by hand.\n"
        try (try String(contentsOf: page, encoding: .utf8) + added).write(to: page, atomically: true, encoding: .utf8)
        await cancelAndWait(asking)
        XCTAssertEqual(try Data(contentsOf: page), before + Data(added.utf8))
        XCTAssertEqual(try changesOnTheUndoList(), [])
    }

    /// A page that only the class links to is hidden with it: several pages.
    func testALinkedPageHiddenTooIsCounted() async throws {
        let made: AssistFixture.Made = try aSection()
        try writeALinkedPage(in: made)
        _ = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        await asking.hide()
        XCTAssertEqual(asking.model.stoppedChange?.frontPage?.change, .hidden(isSeveral: true))
        XCTAssertEqual(asking.model.hideAtDeploy?.pagesHidden, 2)
    }

    /// A front page that cannot be read has not followed when it showed the
    /// class; one that showed the right class already holds nothing up; and
    /// one that could not be read before either ends it, the class published
    /// again. MUST FAIL with "cannot be read" taken for "nothing to change".
    func testAFrontPageThatCannotBeRead() async throws {
        for (shows, isUnreadableBefore, expected) in [
            ("Unit 2, Day 6", false, SectionVerbSheetModel.AfterTheHideAtDeploy.waits),
            ("Unit 2, Day 5", false, .goesOn),
            ("Unit 2, Day 6", true, .isOver),
        ] {
            let name: String = "\(shows), \(isUnreadableBefore)"
            let made: AssistFixture.Made = try aSection()
            let frontPage: URL = try writeTheFrontPage(showing: shows, of: made)
            lockedPages.append(frontPage)
            if isUnreadableBefore {
                try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: frontPage.path)
            }
            let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
            asking.verbs.toolRunner.backUpACourse = { (course: Course, folder: URL, _: BackupOccasion) in
                // After the first look at it, and before the hide.
                try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: frontPage.path)
                return folder.appendingPathComponent("_backups/\(course.code)/not-made.zip")
            }
            await asking.hide()
            XCTAssertEqual(asking.endings, [expected], name)
            switch expected {
            case .waits:
                let behind: FrontPageStillShows? = asking.model.stoppedChange?.frontPage
                XCTAssertEqual(behind?.stillShows, "Unit 2, Day 6", name)
                XCTAssertEqual(behind?.problem, .notTold, name)
                XCTAssertEqual(asking.answers, [], name)
                let again: SectionVerbSheetModel.AfterTheHideAtDeploy = await asking.model.tryTheFrontPageAgainAtDeploy(
                    try XCTUnwrap(behind), with: asking.verbs
                )
                XCTAssertEqual(again, .waits, "Try Again took a front page that cannot be read for one put right")
                XCTAssertTrue(asking.model.stoppedChange?.holdsTheDeploy ?? false)
            case .goesOn:
                XCTAssertEqual(asking.answers, [.goAhead], name)
            case .isOver:
                await cancelAndWait(asking)
                XCTAssertEqual(asking.answers, [.cancelled], name)
                XCTAssertFalse(try isHidden("Unit 2, Day 6", in: made), name)
            }
        }
    }

    /// The class was hidden in another way meanwhile, so the hide moves
    /// nothing: the front page the teacher chose is not written.
    func testAHideThatMovedNothingLeavesTheFrontPageAlone() async throws {
        let made: AssistFixture.Made = try aSection()
        let frontPage: URL = try writeTheFrontPage(showing: "Unit 2, Day 3", of: made)
        let chosen: Data = try Data(contentsOf: frontPage)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let page: URL = AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)
        try String(contentsOf: page, encoding: .utf8).replacingOccurrences(of: "publish: true", with: "publish: false")
            .write(to: page, atomically: true, encoding: .utf8)
        await asking.hide()
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertEqual(try Data(contentsOf: frontPage), chosen)
    }

    /// The working folder goes under the message: Try Again says that, in its
    /// own words, and once it is back the front page is looked at again.
    func testTheFolderGoneAfterTheHideIsSaidAndLookedAtAgain() async throws {
        let (made, asking, _, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        let behind: FrontPageStillShows = try XCTUnwrap(asking.model.stoppedChange?.frontPage)
        let elsewhere: URL = made.root.deletingLastPathComponent().appendingPathComponent("moved-\(UUID().uuidString)")
        try FileManager.default.moveItem(at: made.root, to: elsewhere)
        let ending: SectionVerbSheetModel.AfterTheHideAtDeploy = await asking.model.tryTheFrontPageAgainAtDeploy(
            behind, with: asking.verbs
        )
        try FileManager.default.moveItem(at: elsewhere, to: made.root)
        XCTAssertEqual(ending, .waits)
        XCTAssertEqual(
            asking.model.stoppedChange?.title, FolderAwayWording.title(folderName: made.root.lastPathComponent)
        )
        XCTAssertEqual(asking.answers, [], "the folder going was taken for an answer")

        asking.model.letGoOfTheStop()
        await asking.hide()
        XCTAssertEqual(asking.answers, [], "deployed with the front page behind")
        XCTAssertNotNil(asking.model.stoppedChange?.frontPage, "the front page was not looked at again")
    }

    /// Finish works and the front page is locked: that message comes next, and
    /// its Cancel takes back the whole hide.
    func testFinishThatMeetsALockedFrontPageStillWaits() async throws {
        let made: AssistFixture.Made = try aSection()
        let page: URL = AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course)
        let before: Data = try Data(contentsOf: page)
        _ = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made
        )
        let shown: SheetHost = sheet(of: asking)
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
        ]).shut()
        await asking.hide()
        StartOfYearLeftPartWayTests.Door.open()
        XCTAssertNotNil(asking.model.leftPartWay, "no table: \(asking.model.stage)")
        await shown.settle()
        try press("\r", code: 36, in: try XCTUnwrap(shown.sheet))
        let next: NSWindow = try await alert(over: shown, "the front page after Finish")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: next), ["Cancel": "\u{1b}", "Try Again": "\r"])
        XCTAssertEqual(asking.model.stoppedChange?.frontPage?.change, .hidden(isSeveral: true))
        XCTAssertTrue(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(asking.answers, [], "Finish went on over the front page")
        try press("\u{1b}", code: 53, in: next)
        let isOver: Bool = await until(shown) { return !asking.answers.isEmpty }
        XCTAssertTrue(isOver)
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertFalse(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertEqual(try Data(contentsOf: page), before)
        XCTAssertEqual(try changesOnTheUndoList(), [])
    }

    /// Finish keeps another program's version: that is said first, and OK goes
    /// on with the deploy; after Put Everything Back OK only closes.
    func testClosingWhatFinishSaidGoesOn() throws {
        let made: AssistFixture.Made = try aSection()
        for (hasWorked, expected) in [(true, "goes on"), (false, "closes")] {
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .laterClassesAtDeploy, course: made.course, sectionNumber: 1, title: "", item: nil
            )
            model.finishHasWorkedAtDeploy = hasWorked
            var done: String = ""
            SectionVerbSheet(model: model, pressDefault: {}, cancel: {
                done = "closes"
            }, goOnWithTheDeploy: {
                done = "goes on"
            }).closeOrGoOn()
            XCTAssertEqual(done, expected)
        }
    }

    /// Deploy is grey in every window of the section while the question, or
    /// the message over it, is up.
    func testDeployIsGreyInAnotherWindowWhileTheQuestionIsUp() {
        let run: SectionDeployRun = SectionDeployRun()
        for waits in [false, true] {
            run.waitsForAnAnswer = waits
            XCTAssertEqual(SectionDetailView.deployIsAvailable(
                run: run, folderPath: nil, courseCode: "ICS3U", sectionNumber: 1, isBeingCopied: false,
                folderIsGettingReady: false, heldElsewhere: false, deployFoldersAreUsable: true
            ), !waits)
        }
    }

    // MARK: - Tests: a class seen again (rulings 226.1 and 225.10)

    /// Finish hid the class, and another window publishes it again under the
    /// front page's message: Try Again there says so, with the title alone.
    private func aClassSeenAgain() async throws -> (AssistFixture.Made, Asking, SheetHost, NSWindow) {
        let (made, asking, shown, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        let front: NSWindow = try await alert(over: shown, "the front page")
        try await change("Unit 2, Day 6", hiding: false, in: made)
        try RollOverLastStepTests.putRight(SectionIndexPointer.indexURL(forSection: 1, in: made.course))
        let triesBefore: Int = asking.tries
        try press("\r", code: 36, in: front)
        let isTried: Bool = await until(shown) {
            return asking.tries == triesBefore + 1 && shown.sheet?.attachedSheet !== front
        }
        XCTAssertTrue(isTried, "Return did not try again")
        XCTAssertEqual(asking.answers, [], "the deploy did not wait")
        let seen: NSWindow = try await alert(over: shown, "seen again")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: seen), ["Cancel": "\u{1b}", "Try Again": "\r"])
        XCTAssertEqual(asking.model.stoppedChange?.title, "Unit 2, Day 6 was not hidden.")
        XCTAssertEqual(asking.model.stoppedChange?.paragraphs, [])
        XCTAssertEqual(asking.model.stage, .askingAboutLaterClasses, "the question is not behind the alert")
        return (made, asking, shown, seen)
    }

    /// Try Again hides the same class again and the deploy goes on. MUST FAIL
    /// with the sheet closed and nothing said.
    func testAClassSeenAgainIsSaidAndTryAgainHidesIt() async throws {
        let (made, asking, shown, seen): (AssistFixture.Made, Asking, SheetHost, NSWindow) = try await aClassSeenAgain()
        try press("\r", code: 36, in: seen)
        let hasGoneOn: Bool = await until(shown) { return !asking.answers.isEmpty && shown.sheet == nil }
        XCTAssertTrue(hasGoneOn, "Try Again did not go on with the deploy")
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(kept(in: made), [DeployOffersTryAgainTests.dayFive])
        XCTAssertEqual(askedLines(), ["2 flagged, 1 hidden, 1 kept published"])
    }

    /// Cancel deploys nothing, keeps nothing and leaves the page as the other
    /// window left it, with the one line.
    func testCancelAtAClassSeenAgainDeploysNothing() async throws {
        let (made, asking, shown, seen): (AssistFixture.Made, Asking, SheetHost, NSWindow) = try await aClassSeenAgain()
        try press("\u{1b}", code: 53, in: seen)
        let isOver: Bool = await until(shown) { return !asking.answers.isEmpty && shown.sheet == nil }
        XCTAssertTrue(isOver, "Cancel left the question up")
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertFalse(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
    }

    /// Every case of `seenAgain`: after Finish, on real pages.
    func testEveryCaseOfSeenAgainHasItsTitle() async throws {
        let rule: [String: Any] = try XCTUnwrap(
            try SharedRulesContractTests.section("classesDatedLater")["seenAgain"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 7)
        let order: [String: [String]] = try XCTUnwrap(rule["buttonOrder"] as? [String: [String]])
        XCTAssertEqual(order["mac"], ["cancelButton", "tryAgainButton"])
        let titles: [String] = ["Unit 3, Day 1", "Unit 3, Day 2", "Unit 3, Day 3", "Unit 4, Day 1"]
        for testCase in cases {
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
            try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
            if testCase["noun"] as? String == "meeting" {
                made.course.configuration.classNoun = .meeting
                try made.course.configuration.write(
                    to: made.course.directoryURL.appendingPathComponent("course_config.json")
                )
            }
            // The next class, which is never asked about.
            try AssistFixture.write(
                page: "Unit 1, Day 1", publish: "true", date: "2026-09-09", body: "Body.", in: made.course
            )
            var day: Int = 14
            for title in titles {
                try AssistFixture.write(
                    page: title, publish: "true", date: "2026-09-\(day)", body: "Body.", in: made.course
                )
                day += 1
            }
            var unticked: [String] = []
            for title in try XCTUnwrap(testCase["unticked"] as? [String]) {
                unticked.append("section1/All Classes/" + title)
            }
            let asking: Asking = try asking(unticked: unticked, of: made, flaggedCount: 4)
            let seen: [String] = try XCTUnwrap(testCase["seen"] as? [String])
            for title in try XCTUnwrap(testCase["unticked"] as? [String]) where !seen.contains(title) {
                try AssistFixture.write(
                    page: title, publish: "false", date: "2026-09-14", body: "Body.", in: made.course
                )
            }
            await asking.end(await asking.model.goOnAfterFinish(with: asking.verbs))
            XCTAssertEqual(asking.answers, [], expected)
            let said: StoppedChange = try XCTUnwrap(asking.model.stoppedChange, expected)
            XCTAssertEqual(said.title, expected)
            XCTAssertEqual(said.paragraphs, [], expected)
            XCTAssertEqual(said.leaveButton, "Cancel", expected)
            XCTAssertEqual(said.tryAgainButton, "Try Again", expected)
        }
    }

    // MARK: - Tests: which message comes first (ruling 223.7)

    /// Every case of `messagesInOrder`, on real pages: what is said, in order
    /// and once each, and the deploy goes on after the last. MUST FAIL with
    /// another program's change said once the sheet has gone.
    func testEveryCaseOfMessagesInOrder() async throws {
        let rule: [String: Any] = try XCTUnwrap(
            try SharedRulesContractTests.section("classesDatedLater")["messagesInOrder"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3)
        for testCase in cases {
            let what: String = "\(testCase)"
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let made: AssistFixture.Made = try aSection()
            var frontPage: URL?
            if testCase["frontPageIsLocked"] as? Bool == true {
                frontPage = try lockTheFrontPage(of: made)
            } else {
                _ = try writeTheFrontPage(showing: "Unit 2, Day 6", of: made)
            }
            let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
            let shown: SheetHost = sheet(of: asking)
            if testCase["anotherProgramSavedThePage"] as? Bool == true {
                UndoUITestSeam.installIfAsked(
                    arguments: [RealHome.stateDirectoryFlag, "/x", UndoUITestSeam.flag, "Unit 2, Day 6.md"]
                )
            }
            await asking.hide()
            UndoKillPoints.beforeTheRename = nil
            UndoKillPoints.putBackFailsAt = nil

            for message in try XCTUnwrap(testCase["says"] as? [String]) {
                XCTAssertEqual(asking.answers, [], "\(what): deployed before \(message)")
                let alert: NSWindow = try await alert(over: shown, what)
                let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
                if message == "anotherProgram" {
                    XCTAssertTrue(words.contains("Another change reached “Unit 2, Day 6” as it was hidden."), words)
                    XCTAssertEqual(StoppedChangeAlertTests.keys(in: alert), ["OK": "\r", "Show in Finder": ""], what)
                    try press("\r", code: 36, in: alert)
                    let isRead: Bool = await until(shown) {
                        return asking.model.stoppedChange?.anotherProgram == nil && shown.sheet?.attachedSheet !== alert
                    }
                    XCTAssertTrue(isRead, what)
                } else {
                    XCTAssertEqual(message, "frontPage", what)
                    XCTAssertTrue(words.contains("The section’s front page still shows “Unit 2, Day 6”."), words)
                    try RollOverLastStepTests.putRight(try XCTUnwrap(frontPage))
                    try press("\r", code: 36, in: alert)
                }
            }
            let hasGoneOn: Bool = await until(shown) { return !asking.answers.isEmpty && shown.sheet == nil }
            XCTAssertTrue(hasGoneOn, what)
            XCTAssertEqual(asking.answers, [.goAhead], what)
            XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made), what)
        }
    }

    /// The window closing under that message is a Cancel: nothing is deployed.
    func testTheWindowClosedUnderAnotherProgramsMessageDeploysNothing() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        UndoUITestSeam.installIfAsked(
            arguments: [RealHome.stateDirectoryFlag, "/x", UndoUITestSeam.flag, "Unit 2, Day 6.md"]
        )
        await asking.hide()
        XCTAssertNotNil(asking.model.stoppedChange?.anotherProgram)
        XCTAssertEqual(asking.answers, [])
        asking.model.theSheetWentAway(asking.verbs)
        XCTAssertEqual(asking.answers, [.cancelled])
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
    }

    /// The front page's message at Deploy is on the activity trail, once each
    /// time it is said. MUST FAIL with no line from Deploy.
    func testTheFrontPagesMessageAtDeployIsOnTheTrail() async throws {
        let (_, asking, shown, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        XCTAssertEqual(FrontPageStillShowsTests.linesOfAFrontPageStillShowing().count, 1)
        try press("\r", code: 36, in: try await alert(over: shown, "the front page"))
        let isTried: Bool = await until(shown) { return asking.tries == 2 }
        XCTAssertTrue(isTried)
        let lines: [String] = FrontPageStillShowsTests.linesOfAFrontPageStillShowing()
        XCTAssertEqual(lines.count, 2, "\(lines)")
        XCTAssertTrue(
            lines.last?.hasSuffix("ICS3U/1 · the section’s front page still shows “Unit 2, Day 6”") == true, "\(lines)"
        )
    }

    // MARK: - Tests: the trail after Cancel (ruling 240.3)

    /// Every case of `unticked classes after Cancel at Deploy`, word for word.
    func testEveryCaseOfTheLineAfterCancel() throws {
        let trail: [String: Any] = try SharedRulesContractTests.section("activityTrail")
        var entry: [String: Any]?
        for row in try XCTUnwrap(trail["mustRecord"] as? [[String: Any]])
        where row["event"] as? String == ActivityTrail.Event.untickedClassesAfterCancel.rawValue {
            entry = row
        }
        let cases: [[String: Any]] = try XCTUnwrap(entry?["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 9)
        for testCase in cases {
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            let hiddenPlaces: [String] = try XCTUnwrap(testCase["stillHidden"] as? [String])
            var unticked: [ClassesDatedLater.Flagged] = []
            var pagesNow: [ClassesDatedLater.Page] = []
            for place in try XCTUnwrap(testCase["unticked"] as? [String]) {
                let day: CalendarDay = try XCTUnwrap(CalendarDay(year: 2026, month: 9, day: 14))
                unticked.append(ClassesDatedLater.Flagged(place: place, title: "a title", date: day))
                pagesNow.append(ClassesDatedLater.Page(
                    place: place, title: "a title", isVisible: !hiddenPlaces.contains(place), date: day
                ))
            }
            let line: String? = ClassesDatedLater.afterCancelLine(
                unticked: unticked, stillHidden: ClassesDatedLater.stillHidden(unticked, among: pagesNow),
                isTakenBack: try XCTUnwrap(testCase["isTakenBack"] as? Bool),
                noun: ClassNoun.reading(testCase["noun"] as? String)
            )
            XCTAssertEqual(line, expected)
        }
    }

    /// Cancel publishes the class again, and the trail says so once, before
    /// the question's own line. MUST FAIL with no line, or with it after.
    func testCancelPutsThePublishingOnTheTrail() async throws {
        let (_, asking, _, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        XCTAssertEqual(linesAfterCancel(), [])
        await cancelAndWait(asking)
        XCTAssertEqual(linesAfterCancel(), ["after Cancel at Deploy, published 1 class again"])
        let trail: String = StartOfYearTests.trail()
        let published: Range<String.Index> = try XCTUnwrap(trail.range(of: "after Cancel at Deploy"))
        let asked: Range<String.Index> = try XCTUnwrap(trail.range(of: "asked about "))
        XCTAssertLessThan(published.lowerBound, asked.lowerBound)
    }

    /// Two classes unticked and one locked under the message: nothing can be
    /// taken back, and the trail names both. MUST FAIL with the publishing
    /// said whatever came of it.
    func testACancelThatCannotPublishNamesTheClassesOnTheTrail() async throws {
        let made: AssistFixture.Made = try aSection()
        _ = try lockTheFrontPage(of: made)
        let asking: Asking = try asking(
            unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made
        )
        _ = sheet(of: asking)
        await asking.hide()
        XCTAssertTrue(asking.model.stoppedChange?.holdsTheDeploy ?? false, "the front page does not hold the deploy")
        try lock("Unit 2, Day 6", in: made)
        await cancelAndWait(asking)
        XCTAssertTrue(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(linesAfterCancel(), [
            "after Cancel at Deploy, could not publish 2 classes again, so they are still hidden: "
                + DeployOffersTryAgainTests.dayFive + "; " + DeployOffersTryAgainTests.daySix,
        ])
    }

    /// Somebody else published the class again under the message: it is not
    /// hidden, and Cancel did not publish it, so neither is said. MUST FAIL
    /// with the classes unticked named without looking.
    func testAClassPublishedByAnotherWindowIsNotSaidToBeHidden() async throws {
        let (made, asking, _, _): (AssistFixture.Made, Asking, SheetHost, Data) = try await aFrontPageThatHoldsTheDeploy()
        try await change("Unit 2, Day 6", hiding: false, in: made)
        await cancelAndWait(asking)
        XCTAssertEqual(linesAfterCancel(), [])
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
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
    /// title; the deploy waits for the answer, and nothing is kept.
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
        XCTAssertEqual(asking.answers, [], "the deploy did not wait")
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), [])
        XCTAssertNil(asking.model.stoppedChange)
        await shown.settle()
        XCTAssertNil(shown.sheet?.attachedSheet, "an alert over the table")
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2)
    }

    /// One class unticked, and the page only it links to: the class is named
    /// over the table of both, since there is no "some" of one class.
    func testOneClassWithItsLinkedPageIsNamedOverTheTable() async throws {
        let made: AssistFixture.Made = try aSection()
        try writeALinkedPage(in: made)
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let shown: SheetHost = sheet(of: asking)
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
        ]).shut()
        await asking.hide()
        StartOfYearLeftPartWayTests.Door.open()
        let left: ChangeLeftPartWay = try XCTUnwrap(asking.model.leftPartWay, "no table: \(asking.model.stage)")
        XCTAssertEqual(left.title, "Plantoir could not finish hiding “Unit 2, Day 6”.")
        XCTAssertEqual(asking.answers, [], "the deploy did not wait")
        await shown.settle()
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2)
    }

    /// `classesDatedLater.leftPartWay.cases`: Days 5 and 6 unticked, one of
    /// them hidden, and Day 7 ticked. Each button, working or not: what the
    /// classes are afterwards, whether the deploy goes on, and whether the
    /// ticked class is kept. One that did not work leaves the deploy waiting,
    /// and the sheet closed then ends it.
    func testEachButtonOfTheTableDoesWhatTheContractSays() async throws {
        let rule: [String: Any] = try XCTUnwrap(
            try SharedRulesContractTests.section("classesDatedLater")["leftPartWay"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 5)
        for testCase in cases {
            let button: String = try XCTUnwrap(testCase["button"] as? String)
            let works: Bool = try XCTUnwrap(testCase["works"] as? Bool)
            let what: String = "\(button), works: \(works)"
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let made: AssistFixture.Made = try aSection()
            try AssistFixture.write(
                page: "Unit 2, Day 7", publish: "true", date: "2026-09-16", body: "Day 7.", in: made.course
            )
            let asking: Asking = try asking(
                unticked: [DeployOffersTryAgainTests.dayFive, DeployOffersTryAgainTests.daySix], of: made, flaggedCount: 3
            )
            StartOfYearLeftPartWayTests.Door([
                "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
            ]).shut()
            await asking.hide()
            let left: ChangeLeftPartWay = try XCTUnwrap(asking.model.leftPartWay, "\(what): no table")
            if works {
                StartOfYearLeftPartWayTests.Door.open()
            }
            try await press(button, of: left, in: asking, works: works, what)

            var hiddenCount: Int = 0
            for title in ["Unit 2, Day 5", "Unit 2, Day 6"] {
                if try isHidden(title, in: made) {
                    hiddenCount += 1
                }
            }
            let expectedHidden: [String: Int] = ["hidden": 2, "some of them hidden": 1, "published": 0]
            let unticked: String = try XCTUnwrap(testCase["unticked"] as? String)
            XCTAssertEqual(hiddenCount, try XCTUnwrap(expectedHidden[unticked], unticked), what)
            if !works {
                XCTAssertEqual(asking.answers, [], "\(what): the deploy did not wait")
                XCTAssertNotNil(asking.model.leftPartWay, "\(what): the same message is not said again")
                asking.model.theSheetWentAway()
            }
            let deploys: Bool = try XCTUnwrap(testCase["deploys"] as? Bool)
            XCTAssertEqual(asking.answers, [deploys ? .goAhead : .cancelled], what)
            let tickedAreKept: Bool = try XCTUnwrap(testCase["tickedAreKept"] as? Bool)
            XCTAssertEqual(kept(in: made), tickedAreKept ? ["section1/All Classes/Unit 2, Day 7"] : [], what)
            StartOfYearLeftPartWayTests.Door.open()
            ChangesLeftPartWay.shared.forgetAll()
        }
    }

    // MARK: - Tests: one class alone, left part way (ruling 224.G3)

    /// The alert Hide Pages… has, over the question: the class by its name,
    /// the likely cause and the three buttons. Finish hides the class, as one
    /// change on Edit > Undo, and the deploy goes on (ruling 228.2).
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
        XCTAssertEqual(try changesOnTheUndoList(), ["hidePages", "keepClassesDatedLater"])
        XCTAssertNil(banner(of: made))
        XCTAssertEqual(asking.answers, [.goAhead], "Finish did not go on with the deploy")
        XCTAssertEqual(kept(in: made), [DeployOffersTryAgainTests.dayFive])
        XCTAssertEqual(askedLines(), ["2 flagged, 1 hidden, 1 kept published"])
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
        XCTAssertEqual(asking.answers, [.cancelled], "deployed after Not Now")
        XCTAssertNil(asking.model.hideAtDeploy, "Not Now took back what was hidden")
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
                asking.model.theSheetWentAway()
            }
        )
        XCTAssertNotNil(banner(of: made), "nothing says it")
        XCTAssertNil(asking.model.stoppedChange, "an alert with no window")
    }

    // MARK: - Tests: put back by another window

    /// Finish at the table finds the pages put back by another window. Try
    /// Again hides the same classes, says unticked when it is stopped again,
    /// and once they are hidden the deploy goes on.
    func testTryAgainAfterTheTableHidesTheClassesAndGoesOn() async throws {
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
        XCTAssertEqual(asking.answers, [], "the deploy did not wait")
        await asking.hide(isTryingAgain: true)
        XCTAssertEqual(asking.model.stoppedChange?.title, "The classes you unticked were not hidden.")

        try RollOverLastStepTests.putRight(AssistFixture.pageURL(of: "Unit 2, Day 6", in: made.course))
        await asking.hide(isTryingAgain: true)
        XCTAssertEqual(backups(of: made).count, 1, "one backup belongs to the hide")
        XCTAssertTrue(try isHidden("Unit 2, Day 5", in: made))
        XCTAssertTrue(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(asking.answers, [.goAhead])
        XCTAssertEqual(kept(in: made), [])
        XCTAssertEqual(askedLines(), ["2 flagged, 2 hidden, 0 kept published"])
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

    /// The window closed with only the question up, no button pressed yet: a
    /// Cancel, told as the window closes, or Deploy would stay grey in every
    /// window of the section.
    func testTheWindowClosedUnderTheQuestionIsACancel() async throws {
        let made: AssistFixture.Made = try aSection()
        let asking: Asking = try asking(unticked: [DeployOffersTryAgainTests.daySix], of: made)
        let shown: SheetHost = sheet(of: asking)
        await shown.settle()
        XCTAssertNotNil(shown.sheet, "the question is not up")
        shown.window.close()
        XCTAssertEqual(asking.answers, [.cancelled], "the deploy waits, and Deploy stays grey")
        XCTAssertFalse(try isHidden("Unit 2, Day 6", in: made))
        XCTAssertEqual(askedLines(), ["2 flagged, cancelled"])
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
