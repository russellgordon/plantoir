import XCTest
@testable import QuartzTeachers

/// u7-11b-2 of #899 (Round 19 number 2): a sheet's button while the Undo
/// list is busy. "The sheet stays open, its Save (or Rename, Add, Remove)
/// greyed with a small spinner beside it, until the change is made; then it
/// closes as today."
///
/// The list's lock is held as another process holds it (a second `flock`
/// open of the lock file). A main-actor probe, scheduled once the step is
/// waiting, reads the sheet: still open, its button greyed. Then the lock
/// is let go, the change is made once and the sheet closes. No timed wait:
/// every wait is on an expectation the events fulfil.
@MainActor
final class SheetWaitsInSightTests: XCTestCase {

    // MARK: - Types

    /// What a sheet did, in order, as its button and its probe saw it.
    @MainActor
    final class SheetSeen {

        // MARK: - Stored properties

        var lines: [String] = []
        var closings: Int = 0
        var secondPressesRun: Int = 0
    }

    // MARK: - Stored properties

    var folders: [URL] = []

    // MARK: - Setting up

    override func tearDown() async throws {
        UndoLock.aWaitBegins = nil
        UndoJournalLocation.folderOverride = nil
        for folder in folders {
            try? FileManager.default.removeItem(at: folder)
        }
        folders = []
    }

    // MARK: - Helpers

    /// A course with sections 1 and 3, and the list in a folder of its own.
    func course() throws -> Course {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("sheet-waits-in-sight-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section3"), withIntermediateDirectories: true
        )
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1, 3],
            "num_sections": 2,
            "per_section_folders": ["All Classes"],
            "per_section_files": ["Snippets.md"],
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        try data.write(to: configURL)
        let listFolder: URL = root.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    /// Presses the sheet's button (`change`, then the sheet's closing) while
    /// the list's lock is held elsewhere, presses it again while it waits,
    /// and probes the sheet from the main actor while the step waits. Gives
    /// back what was seen, in order.
    func pressWhileTheListIsBusy(
        alsoProbing extra: @escaping @MainActor () -> String = { () -> String in "" },
        _ change: @escaping @MainActor () async throws -> Void
    ) async throws -> SheetSeen {
        let seen: SheetSeen = SheetSeen()
        let wait: ButtonWaitsForTheList = ButtonWaitsForTheList()
        let holder: UndoLock = try UndoLock.take(
            at: UndoJournalLocation.theOneListOfATest().lockFileURL, waitingAtMost: 1
        )
        let waiting: XCTestExpectation = expectation(description: "the step is waiting for the lock")
        waiting.assertForOverFulfill = false
        UndoLock.aWaitBegins = {
            waiting.fulfill()
        }
        let pressing: Task<Void, Never>? = wait.start {
            do {
                try await change()
                seen.closings += 1
                seen.lines.append("made, closed")
            } catch {
                seen.lines.append("refused: \(error)")
            }
        }
        let secondPress: Task<Void, Never>? = wait.start {
            seen.secondPressesRun += 1
        }
        XCTAssertNil(secondPress, "a second press while it waits does nothing")

        await fulfillment(of: [waiting], timeout: 10)
        let probe: XCTestExpectation = expectation(description: "the window answers while the step waits")
        Task { @MainActor in
            let button: String = wait.isWaiting ? "greyed" : "pressable"
            let sheet: String = seen.closings == 0 ? "open" : "closed"
            seen.lines.append("probe: sheet " + sheet + ", button " + button + extra())
            probe.fulfill()
        }
        await fulfillment(of: [probe], timeout: 10)
        holder.release()
        if let pressing {
            await pressing.value
        }
        UndoLock.aWaitBegins = nil
        XCTAssertFalse(wait.isWaiting, "the button comes back once the change is made")
        return seen
    }

    /// The number of steps on the list.
    func stepsOnTheList() throws -> Int {
        return try UndoJournalLocation.theOneListOfATest().read().records.count
    }

    // MARK: - Tests

    /// 1. Add Section (a sheet): open and greyed while the list is busy,
    /// then the section is added once and the sheet closes. MUST FAIL with
    /// the sheet's add waiting for the lock on the main actor.
    func testAddSectionStaysOpenGreyedThenAddsOnceAndCloses() async throws {
        let course: Course = try course()

        let sectionsShown: @MainActor () -> String = { () -> String in
            var spelled: [String] = []
            for number in course.sectionNumbers {
                spelled.append("\(number)")
            }
            return ", sections " + spelled.joined(separator: " ")
        }
        let seen: SheetSeen = try await pressWhileTheListIsBusy(alsoProbing: sectionsShown) {
            try await SectionAdder.addSectionOffTheMainActor(2, to: course)
        }

        // While it waits the sheet still shows the sections there are: the
        // new one is not "already" there (the look, 2026-12-17).
        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed, sections 1 3", "made, closed"])
        XCTAssertEqual(seen.closings, 1, "closed once")
        XCTAssertEqual(seen.secondPressesRun, 0)
        XCTAssertTrue(FileManager.default.fileExists(atPath: course.sectionDirectoryURL(forSection: 2).path))
        XCTAssertEqual(course.sectionNumbers, [1, 2, 3])
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 2. Save Course Settings (the Course Settings form's Save): greyed
    /// while the list is busy, then saved once. MUST FAIL with Save waiting
    /// for the lock on the main actor.
    func testSaveCourseSettingsStaysGreyedThenSavesOnce() async throws {
        let course: Course = try course()
        course.configuration.hiddenItems = ["Media"]

        let seen: SheetSeen = try await pressWhileTheListIsBusy {
            try await course.configuration.writeAsOneStepOffTheMainActor(
                to: course.configFileURL, madeBy: UndoStepMaker.sheet("saveCourseSettings")
            )
        }

        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed", "made, closed"])
        XCTAssertEqual(seen.secondPressesRun, 0)
        let onDisk: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(onDisk.hiddenItems, ["Media"])
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 5. What a teacher types into Course Settings while its Save waits is
    /// kept (#899 u7-11b-3, the review's LOW 1): the file holds what was
    /// handed over, the form holds what was typed since, and Save can be
    /// pressed again. The Save's report reads the file as saved, never the
    /// edit typed since. MUST FAIL with the edit replaced by the file.
    func testAnEditTypedWhileSaveWaitsIsKept() async throws {
        let course: Course = try course()
        course.configuration.hiddenItems = ["Media"]
        var reportedName: String = ""
        var reportedHidden: [String] = []

        let typeMeanwhile: @MainActor () -> String = { () -> String in
            course.configuration.values["course_name"] = "Typed While It Waits"
            return ""
        }
        let seen: SheetSeen = try await pressWhileTheListIsBusy(alsoProbing: typeMeanwhile) {
            try await course.configuration.writeAsOneStepOffTheMainActor(
                to: course.configFileURL, madeBy: UndoStepMaker.sheet("saveCourseSettings"),
                whileTheFileIsShown: {
                    reportedName = (course.configuration.values["course_name"] as? String) ?? ""
                    reportedHidden = course.configuration.hiddenItems
                }
            )
        }

        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed", "made, closed"])
        let onDisk: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(onDisk.values["course_name"] as? String, "Introduction to Computer Science")
        XCTAssertEqual(onDisk.hiddenItems, ["Media"])
        XCTAssertEqual(course.configuration.values["course_name"] as? String, "Typed While It Waits",
                       "the edit typed while the Save waited was lost")
        XCTAssertEqual(course.configuration.hiddenItems, ["Media"])
        XCTAssertTrue(course.configuration.hasUnsavedChanges, "Save cannot be pressed again for the edit")
        XCTAssertEqual(reportedName, "Introduction to Computer Science", "the report named the unsaved edit")
        XCTAssertEqual(reportedHidden, ["Media"])
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 6. A quit while a Save waits for the list waits for it, as a rename
    /// is waited for (#899 u7-11b-3, the review's LOW 2): the quit decides
    /// to wait, and its wait ends only once the settings are on disk.
    /// MUST FAIL with the waiting presses left out of the quit.
    func testAQuitWaitsForASaveInHand() async throws {
        let course: Course = try course()
        addTeardownBlock { @MainActor in
            FolderRenameRun.quitIsGoingAhead = false
        }
        course.configuration.hiddenItems = ["Media"]
        let wait: ButtonWaitsForTheList = ButtonWaitsForTheList()
        let holder: UndoLock = try UndoLock.take(
            at: UndoJournalLocation.theOneListOfATest().lockFileURL, waitingAtMost: 1
        )
        let waiting: XCTestExpectation = expectation(description: "the Save is waiting for the lock")
        waiting.assertForOverFulfill = false
        UndoLock.aWaitBegins = {
            waiting.fulfill()
        }
        let pressing: Task<Void, Never>? = wait.start {
            _ = try? await course.configuration.writeAsOneStepOffTheMainActor(
                to: course.configFileURL, madeBy: UndoStepMaker.sheet("saveCourseSettings")
            )
        }
        await fulfillment(of: [waiting], timeout: 10)

        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for the Save")
        let configURL: URL = course.configFileURL
        let quit: Task<[String], Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            let saved: CourseConfiguration? = try? CourseConfiguration(contentsOf: configURL)
            return saved?.hiddenItems ?? []
        }
        // The quit's wait reached before the lock is let go: a bound on
        // turns, not a time. Without the wait, the quit reads the file now.
        var turns: Int = 0
        while turns < 200 {
            await Task.yield()
            turns += 1
        }
        holder.release()
        let seenAtTheQuit: [String] = await quit.value
        if let pressing {
            await pressing.value
        }
        UndoLock.aWaitBegins = nil
        XCTAssertEqual(seenAtTheQuit, ["Media"], "the quit went on before the Save was made")
        XCTAssertFalse(ButtonWaitsForTheList.anyPressIsWaiting)
    }

    /// 7. Set School Year (a sheet): greyed while the list is busy, then
    /// the year is written once and the sheet closes (#899 u7-11b-3). MUST
    /// FAIL with the year written on the main actor.
    func testSetSchoolYearStaysOpenGreyedThenSetsOnceAndCloses() async throws {
        let course: Course = try course()
        let day: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-12-17"))
        var result: SettingWriteResult? = nil

        let seen: SheetSeen = try await pressWhileTheListIsBusy {
            result = await SetSchoolYearSheet.writeJudgedOffTheMainActor(2025, to: course, on: day)
        }

        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed", "made, closed"])
        guard case .saved? = result else {
            return XCTFail("not saved: \(String(describing: result))")
        }
        let onDisk: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(onDisk.referenceSchoolYear, 2025)
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 8. Course Settings' Add Folder (the add popover): greyed while the
    /// list is busy, then the folders are made once and the popover closes
    /// (#899 u7-11b-3). MUST FAIL with the folders made on the main actor.
    func testAddFolderStaysOpenGreyedThenMakesOnceAndCloses() async throws {
        let course: Course = try course()
        let view: CourseSettingsView = CourseSettingsView(course: course)
        var notice: String? = nil

        let seen: SheetSeen = try await pressWhileTheListIsBusy {
            // As the list's editor does: the name is in the list first, and
            // its folder is made in the step that writes it (#986).
            course.configuration.perSectionFolders.append("Labs")
            view.folderWasAdded("Labs", scope: .perSection)
            notice = await view.noticeAfterAddingAFolder("Labs", scope: .perSection)
        }

        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed", "made, closed"])
        XCTAssertEqual(notice, SpecialNames.addCreatesTheFolderMessage(name: "Labs"))
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: course.sectionDirectoryURL(forSection: 1).appendingPathComponent("Labs").path
        ))
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 9. The timetable sheet's Remember These Dates: greyed while the list
    /// is busy, then the dates are remembered once and the sheet closes
    /// (#899 mac-c). MUST FAIL with the dates written on the main actor.
    func testRememberTheseDatesStaysOpenGreyedThenRemembersOnceAndCloses() async throws {
        let course: Course = try course()
        let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08", "2026-09-10"], source: "typed", forSection: 1, in: course,
            today: try XCTUnwrap(CalendarDay(year: 2026, month: 9, day: 1))
        )
        var remembered: Bool = false

        let seen: SheetSeen = try await pressWhileTheListIsBusy {
            if case .remembered = await SectionScheduleSheet.saveOffTheMainActor(plan, noun: .class) {
                remembered = true
            }
        }

        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed", "made, closed"])
        XCTAssertTrue(remembered)
        XCTAssertTrue(FileManager.default.fileExists(atPath: plan.fileURL.path))
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 10. Course Settings' Create and Open for the How I Teach page:
    /// greyed while the list is busy, then the page is made once (#899
    /// mac-c). MUST FAIL with the page made on the main actor.
    func testCreateAndOpenHowITeachStaysGreyedThenMakesThePageOnce() async throws {
        let course: Course = try course()
        var created: Bool = false

        let seen: SheetSeen = try await pressWhileTheListIsBusy {
            created = try await HowITeachPage.startOrFindOffTheMainActor(for: course).created
        }

        XCTAssertEqual(seen.lines, ["probe: sheet open, button greyed", "made, closed"])
        XCTAssertTrue(created)
        XCTAssertNotNil(HowITeachPage.existingURL(for: course))
        XCTAssertEqual(try stepsOnTheList(), 1, "the change is made once")
    }

    /// 3. A press while one waits does nothing, and the button comes back
    /// once the action has ended, even when it threw. MUST FAIL with the
    /// second-press guard gone.
    func testASecondPressDoesNothingAndTheButtonComesBack() async throws {
        let wait: ButtonWaitsForTheList = ButtonWaitsForTheList()
        let seen: SheetSeen = SheetSeen()
        let first: Task<Void, Never>? = wait.start {
            seen.closings += 1
        }
        XCTAssertTrue(wait.isWaiting)
        let second: Task<Void, Never>? = wait.start {
            seen.secondPressesRun += 1
        }
        XCTAssertNil(second)
        await first?.value
        XCTAssertFalse(wait.isWaiting)
        XCTAssertEqual(seen.closings, 1)
        XCTAssertEqual(seen.secondPressesRun, 0)
    }

    /// 4. The sheets' buttons go through the wait and the off-the-main-actor
    /// forms; none calls the forms that wait on the main actor. MUST FAIL
    /// with a sheet back on `addSection(` or `writeAsOneStep(`.
    func testTheSheetsUseTheWaitInSight() throws {
        let testsFolder: URL = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
        let appFolder: URL = testsFolder.deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers", isDirectory: true)
        // Each also takes its button off the accent while it waits (#364:
        // a greyed accent button reads as enabled; the look, 2026-12-17).
        let sheets: [(file: String, mustUse: String, mustNotUse: String, offTheAccent: String)] = [
            ("Views/Wizard/AddSectionSheet.swift", "SectionAdder.addSectionOffTheMainActor(", "SectionAdder.addSection(",
             "whyAddWaits == nil && !addWait.isWaiting)"),
            ("Views/CourseSettings/StringListEditorView.swift", "Button(\"Add\") {\n                    addNewItemAndClose()",
             "Button(\"Add\") {\n                    addNewItem()\n",
             "canAdd && !addWait.isWaiting)"),
            ("Views/Wizard/SetSchoolYearSheet.swift", "SetSchoolYearSheet.writeJudgedOffTheMainActor(",
             "SetSchoolYearSheet.writeJudged(", "entryProblem == nil && !setWait.isWaiting)"),
            ("Views/CourseSettings/CourseSettingsView.swift", "HowITeachPage.startOrFindOffTheMainActor(",
             "HowITeachPage.startOrFind(for: course)", "|| howITeachWait.isWaiting || folderIsAway)"),
            ("Views/Section/SectionScheduleSheet.swift", "SectionScheduleSheet.saveOffTheMainActor(",
             "switch SectionScheduleSheet.save(", "!plan.changesNothing && !rememberWait.isWaiting)"),
        ]
        var waiting: [String] = []
        for sheet in sheets {
            let text: String = try String(contentsOf: appFolder.appendingPathComponent(sheet.file), encoding: .utf8)
            let usesTheWait: Bool = text.contains("greyedWithASpinner(whileWaiting:") && text.contains(".start {")
            if !text.contains(sheet.mustUse) || text.contains(sheet.mustNotUse) || !usesTheWait
                || !text.contains(sheet.offTheAccent) {
                waiting.append(sheet.file)
            }
        }
        XCTAssertEqual(waiting, [])
    }
}
