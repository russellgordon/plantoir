import XCTest
@testable import QuartzTeachers

/// U4d-7b of #899: a Settings change is one step. Each change of one of the
/// seven choices Settings shows is ONE step with no working folder (7a's
/// `JournaledStep(maker:)`) of one `external` op `preference:<key>`, its
/// before and after as stored, made by the sheet as `changeSetting`. The
/// Cloudflare Account ID is one step at each commit (Return, the box left,
/// the pane closed, "Use This ID"), never one per letter. Plantoir's own
/// counts and a token's end date never go on the list. After an Undo or a
/// Redo writes one of these keys, `AppSettings` shows the value, and makes
/// no new step doing so.
///
/// Every test uses a store of its own (never the app's) and a list in a
/// folder of its own.
@MainActor
final class UndoSettingsStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var suiteName: String = ""

    var store: UserDefaults = UserDefaults.standard

    var previousHook: ((_ action: String, _ course: String, _ section: Int?, _ change: UndoUnrecordedChange, _ why: String) -> Void)?

    // MARK: - Setting up

    override func setUp() async throws {
        previousHook = UndoTrailHook.couldNotRecordLine
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-settings-list-\(unique)", isDirectory: true)
        suiteName = "UndoSettingsStepTests-\(unique)"
        store = try XCTUnwrap(UserDefaults(suiteName: suiteName))
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        UndoTrailHook.couldNotRecordLine = previousHook
        store.removePersistentDomain(forName: suiteName)
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    var places: UndoAppPreferences {
        return UndoAppPreferences(store: store)
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// Asserts the newest step is the one Settings change of `key`, from
    /// `before` to `after` as stored, with no course and no working folder.
    func assertTheNewestStep(changes key: String, from before: UndoJSON?, to after: UndoJSON?, file: StaticString = #filePath, line: UInt = #line) throws {
        let records: [UndoStepRecord] = try steps()
        let newest: UndoStepRecord = try XCTUnwrap(records.last, "\(key): no step", file: file, line: line)
        XCTAssertEqual(newest.step.action?.key, "changeSetting", file: file, line: line)
        XCTAssertNil(newest.step.workingFolder, file: file, line: line)
        XCTAssertNil(newest.step.course, file: file, line: line)
        XCTAssertNil(newest.step.section, file: file, line: line)
        XCTAssertEqual(newest.step.ops.count, 1, "\(key): one op", file: file, line: line)
        let op: UndoOp? = newest.step.ops.first
        XCTAssertEqual(op?.knownKind, .external, file: file, line: line)
        XCTAssertEqual(op?.target, "preference:" + key, file: file, line: line)
        XCTAssertEqual(op?.valueBefore, before, "\(key): before as stored", file: file, line: line)
        XCTAssertEqual(op?.valueAfter, after, "\(key): after as stored", file: file, line: line)
    }

    // MARK: - Functions

    /// Each of the six toggles and pickers: one step each, one `external` op
    /// `preference:<key>`, its before and after as stored. MUST FAIL with any
    /// one of them written with `defaults.set` again instead of the step.
    func testEachChoiceIsOneStepOfItsPreference() throws {
        let settings: AppSettings = AppSettings(defaults: store)

        settings.previewOpensAt = .lastViewed
        try assertTheNewestStep(changes: AppSettings.previewOpensAtKey, from: nil, to: .string(PreviewOpensAt.lastViewed.rawValue))

        settings.obsidianFigureAddOns = .yes
        try assertTheNewestStep(changes: AppSettings.obsidianFigureAddOnsKey, from: nil, to: .string(ObsidianFigureAddOnsAnswer.yes.rawValue))

        let otherChoice: AssistModelChoice = settings.assistantModelChoice == .automatic ? .smaller : .automatic
        settings.assistantModelChoice = otherChoice
        try assertTheNewestStep(changes: AppSettings.assistantModelChoiceKey, from: nil, to: .string(otherChoice.rawValue))

        settings.assistantAsksBeforeChanging = false
        try assertTheNewestStep(changes: AppSettings.assistantAsksBeforeChangingKey, from: nil, to: .bool(false))

        settings.asksBeforeStoppingADeploy = false
        try assertTheNewestStep(changes: AppSettings.asksBeforeStoppingADeployKey, from: nil, to: .bool(false))

        settings.asksBeforeStoppingAShare = false
        try assertTheNewestStep(changes: AppSettings.asksBeforeStoppingAShareKey, from: nil, to: .bool(false))

        // And back: the before is what the first step stored.
        settings.asksBeforeStoppingAShare = true
        try assertTheNewestStep(changes: AppSettings.asksBeforeStoppingAShareKey, from: .bool(false), to: .bool(true))

        XCTAssertEqual(try steps().count, 7)
        XCTAssertEqual(store.string(forKey: AppSettings.previewOpensAtKey), PreviewOpensAt.lastViewed.rawValue)
        XCTAssertEqual(store.object(forKey: AppSettings.assistantAsksBeforeChangingKey) as? Bool, false)
        XCTAssertEqual(store.object(forKey: AppSettings.asksBeforeStoppingADeployKey) as? Bool, false)
        XCTAssertEqual(store.object(forKey: AppSettings.asksBeforeStoppingAShareKey) as? Bool, true)
        XCTAssertEqual(AppSettings(defaults: store).obsidianFigureAddOns, .yes, "remembered")
    }

    /// Setting a choice to what it already is makes no step.
    func testAChoiceSetToWhatItIsMakesNoStep() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.asksBeforeStoppingADeploy = true
        settings.previewOpensAt = settings.previewOpensAt
        settings.assistantAsksBeforeChanging = settings.assistantAsksBeforeChanging
        settings.cloudflareAccountID = ""
        settings.commitCloudflareAccountID()
        XCTAssertEqual(try steps().count, 0)
    }

    /// The Account ID typed letter by letter is ONE step at its commit, from
    /// the value at the last commit to the value now, and nothing reaches the
    /// store until then. MUST FAIL with the ID written on every letter.
    func testTheAccountIDTypedLetterByLetterIsOneStepAtItsCommit() throws {
        store.set("first", forKey: AppSettings.cloudflareAccountIDKey)
        let settings: AppSettings = AppSettings(defaults: store)
        var typed: String = ""
        for letter in "0123abcd" {
            typed.append(letter)
            settings.cloudflareAccountID = typed
            XCTAssertEqual(store.string(forKey: AppSettings.cloudflareAccountIDKey), "first", "nothing stored while typing")
        }
        XCTAssertEqual(try steps().count, 0, "no step while typing")

        settings.commitCloudflareAccountID()
        XCTAssertEqual(try steps().count, 1)
        try assertTheNewestStep(changes: AppSettings.cloudflareAccountIDKey, from: .string("first"), to: .string("0123abcd"))
        XCTAssertEqual(store.string(forKey: AppSettings.cloudflareAccountIDKey), "0123abcd")

        // A second commit with nothing typed since makes no step.
        settings.commitCloudflareAccountID()
        XCTAssertEqual(try steps().count, 1)
    }

    /// The four moments the Account ID is committed call the one commit
    /// function: Return, the box left (the field's own focus), the pane
    /// closing and "Use This ID" in the help sheet.
    func testThePaneCommitsTheAccountIDAtEachOfTheFourMoments() throws {
        let source: String = TextFieldStyleScanTests.codeWithoutComments(try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Settings/DeployingSettingsView.swift"),
            encoding: .utf8
        ))
        XCTAssertEqual(
            source.components(separatedBy: "commitTheAccountID()").count - 1, 6,
            "four calls, the window closing (#899 eve-a) and the function itself"
        )
        XCTAssertTrue(source.contains(".onSubmit {\n                            commitTheAccountID()"), "Return")
        XCTAssertTrue(source.contains(".focused($accountFieldIsFocused)"), "the visible field carries its own focus")
        XCTAssertTrue(source.contains(".onChange(of: accountFieldIsFocused)"), "the box left")
        XCTAssertTrue(source.contains(".onDisappear {\n            commitTheAccountID()"), "the pane closing")
        XCTAssertTrue(source.contains("settings.cloudflareAccountID = typed\n                    isShowingAccountHelp = false\n                    commitTheAccountID()"), "Use This ID")
        XCTAssertTrue(source.contains("settings.commitCloudflareAccountID()"), "the view's commit goes through the settings")
    }

    /// (#899 eve-a) An Account ID typed and never committed by Return or by
    /// leaving the box is stored when a quit goes ahead, as ONE step from the
    /// value at the last commit, exactly as Return stores it. MUST FAIL with
    /// the quit's commit doing nothing.
    func testAnAccountIDTypedIsStoredWhenTheQuitGoesAhead() throws {
        store.set("first", forKey: AppSettings.cloudflareAccountIDKey)
        let settings: AppSettings = AppSettings(defaults: store)
        let valid: String = String(repeating: "b2", count: 16)
        settings.cloudflareAccountID = valid
        XCTAssertEqual(store.string(forKey: AppSettings.cloudflareAccountIDKey), "first", "nothing stored while typing")

        let noted: Bool = AppDelegate.storeWhatSettingsStillHolds(settings)
        XCTAssertTrue(noted, "the change is written on the trail, as at Return")
        XCTAssertEqual(store.string(forKey: AppSettings.cloudflareAccountIDKey), valid, "stored at the quit")
        XCTAssertEqual(try steps().count, 1, "one step")
        try assertTheNewestStep(changes: AppSettings.cloudflareAccountIDKey, from: .string("first"), to: .string(valid))

        // A second quit request, or the pane closing as the windows go,
        // finds nothing left to store.
        XCTAssertFalse(AppDelegate.storeWhatSettingsStillHolds(settings))
        XCTAssertEqual(try steps().count, 1)
    }

    /// (#899 eve-a) The quit stores what Settings still holds once it is
    /// going ahead: after the work-under-way question (a quit called off
    /// stores nothing) and before any wait, on the app's own settings.
    func testTheQuitStoresWhatSettingsHoldsOnceItGoesAhead() throws {
        let appURL: URL = UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("QuartzTeachers/App/AppDelegate.swift")
        let source: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: appURL, encoding: .utf8))
        let call: String = "AppDelegate.storeWhatSettingsStillHolds(AppSettings.shared)"
        XCTAssertEqual(source.components(separatedBy: call).count - 1, 1, "the quit calls it once")
        let question: Range<String.Index> = try XCTUnwrap(source.range(of: "return .terminateCancel"))
        let goingAhead: Range<String.Index> = try XCTUnwrap(source.range(of: "AppDelegate.closingReason = closing"))
        let store: Range<String.Index> = try XCTUnwrap(source.range(of: call))
        let wait: Range<String.Index> = try XCTUnwrap(source.range(of: "if AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans() {"))
        XCTAssertLessThan(question.upperBound, store.lowerBound, "after the question")
        XCTAssertLessThan(goingAhead.upperBound, store.lowerBound, "once the quit goes ahead")
        XCTAssertLessThan(store.upperBound, wait.lowerBound, "before any wait")
        XCTAssertTrue(
            source.contains("DeployingSettingsView.commitTheTypedAccountID(in: settings)"),
            "through the pane's own commit, so the trail line is the same"
        )
    }

    /// (#899 eve-a) Closing the Settings window commits the ID typed in it:
    /// the pane follows its own window's close, not only its own
    /// disappearance, and not any other window's.
    func testThePaneCommitsWhenItsWindowCloses() throws {
        let source: String = TextFieldStyleScanTests.codeWithoutComments(try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Settings/DeployingSettingsView.swift"),
            encoding: .utf8
        ))
        XCTAssertTrue(source.contains("NSWindow.willCloseNotification"), "the window closing is the event")
        XCTAssertTrue(source.contains("closingWindow === paneWindow"), "its own window only")
        XCTAssertTrue(source.contains("if closingWindow === paneWindow {\n                commitTheAccountID()"), "commits there")
        XCTAssertTrue(source.contains("DeployingSettingsView.commitTheTypedAccountID(in: AppSettings.shared)"), "the one commit")
    }

    /// (#899 U4d-78fix) The pane's trail line is written only for a change
    /// the teacher made in the box: from what its commit actually changed,
    /// never from a value the pane remembered from when it opened, which an
    /// Undo or a Redo with Settings open makes stale.
    func testThePaneNotesOnlyWhatItsCommitChanged() throws {
        let source: String = TextFieldStyleScanTests.codeWithoutComments(try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Settings/DeployingSettingsView.swift"),
            encoding: .utf8
        ))
        XCTAssertFalse(source.contains("accountIDWhenNoted"), "no remembered value to compare with")
        XCTAssertTrue(
            source.contains("if let change = settings.commitCloudflareAccountID() {"),
            "the line comes from the change the commit made"
        )
        XCTAssertTrue(
            source.contains("DeployingSettingsView.trailLine(before: change.before, after: change.after)"),
            "and from nothing else"
        )
    }

    /// (#899 U4d-78fix) A commit reports what the teacher changed, and
    /// nothing after an Undo or a Redo of the ID: the pane's line, "the
    /// Cloudflare Account ID was changed", comes from that report alone.
    /// MUST FAIL with the commit reporting the ID as shown, whoever moved it.
    func testACommitReportsOnlyWhatTheTeacherChanged() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        let valid: String = String(repeating: "a1", count: 16)

        XCTAssertNil(settings.commitCloudflareAccountID(), "a visit changes nothing")

        settings.cloudflareAccountID = valid
        let typed: AppSettings.AccountIDChange? = settings.commitCloudflareAccountID()
        XCTAssertEqual(typed, AppSettings.AccountIDChange(before: "", after: valid))
        XCTAssertEqual(
            DeployingSettingsView.trailLine(before: typed?.before ?? "", after: typed?.after ?? ""),
            "Settings ▸ Deploying — the Cloudflare Account ID was changed"
        )

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in nil }, places: places), .undone(seq: 1))
        XCTAssertEqual(settings.cloudflareAccountID, "", "the box shows the Undo")
        XCTAssertNil(settings.commitCloudflareAccountID(), "the Undo is not the teacher's change")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in nil }, places: places), .redone(seq: 1))
        XCTAssertEqual(settings.cloudflareAccountID, valid, "the box shows the Redo")
        XCTAssertNil(settings.commitCloudflareAccountID(), "nor is the Redo")
        XCTAssertEqual(try steps().count, 1)
    }

    /// Plantoir's own count, whether the setting was mentioned and a token's
    /// end date never go on the list. MUST FAIL with `plansAccepted` put
    /// through the step.
    func testTheOffListKeysMakeNoStep() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.plansAccepted = 3
        settings.hasBeenToldAboutTheSetting = true
        settings.cloudflareTokenEndsOn = "2027-01-01T00:00:00Z"
        XCTAssertEqual(try steps().count, 0)
        XCTAssertEqual(store.integer(forKey: AppSettings.plansAcceptedKey), 3, "still remembered")
        XCTAssertTrue(store.bool(forKey: AppSettings.toldAboutTheSettingKey))
        XCTAssertEqual(store.string(forKey: AppSettings.cloudflareTokenEndsOnKey), "2027-01-01T00:00:00Z")
    }

    /// Undo, then Redo: the store and `AppSettings` show the old value, then
    /// the new one, and neither makes a new step. MUST FAIL with the re-read
    /// after a store change making a step.
    func testUndoAndRedoAreShownAndMakeNoNewStep() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.asksBeforeStoppingADeploy = false
        settings.cloudflareAccountID = "0123"
        settings.commitCloudflareAccountID()
        XCTAssertEqual(try steps().count, 2)

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in nil }, places: places), .undone(seq: 2))
        XCTAssertNil(store.string(forKey: AppSettings.cloudflareAccountIDKey))
        XCTAssertEqual(settings.cloudflareAccountID, "", "the settings show the Undo")
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in nil }, places: places), .undone(seq: 1))
        XCTAssertNil(store.object(forKey: AppSettings.asksBeforeStoppingADeployKey))
        XCTAssertTrue(settings.asksBeforeStoppingADeploy, "the settings show the Undo")
        XCTAssertEqual(try steps().count, 2, "no new step from showing an Undo")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in nil }, places: places), .redone(seq: 1))
        XCTAssertFalse(settings.asksBeforeStoppingADeploy, "the settings show the Redo")
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in nil }, places: places), .redone(seq: 2))
        XCTAssertEqual(settings.cloudflareAccountID, "0123", "the settings show the Redo")
        XCTAssertEqual(try steps().count, 2, "no new step from showing a Redo")

        // A commit now finds nothing changed since the Redo.
        settings.commitCloudflareAccountID()
        XCTAssertEqual(try steps().count, 2)
    }

    /// The contract's table of Settings steps names exactly the seven keys
    /// `AppSettings` puts through a step, and none of the keys left off.
    func testTheContractTableHoldsTheSevenKeys() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let table: [String: Any] = try XCTUnwrap(undo["settingsSteps"] as? [String: Any])
        let rows: [[String: Any]] = try XCTUnwrap(table["steps"] as? [[String: Any]])
        var keys: Set<String> = []
        for row in rows {
            let key: String = try XCTUnwrap(row["key"] as? String)
            keys.insert(key)
            XCTAssertNotNil(row["pane"] as? String, "\(key): the pane it is on")
            XCTAssertNil(row["menuName"], "\(key): no action name (Russell: \"No, just Undo.\")")
        }
        XCTAssertEqual(keys, Set(AppSettings.keysThatAreSteps))
        XCTAssertEqual(AppSettings.keysThatAreSteps.count, 7)
        for offList in [AppSettings.plansAcceptedKey, AppSettings.toldAboutTheSettingKey, AppSettings.cloudflareTokenEndsOnKey] {
            XCTAssertFalse(keys.contains(offList), "\(offList) is never on the list")
        }
    }

    /// A course needing both figure add-ons, with Plantoir's carried copy
    /// beside it (`recordTheFigureAddOnsActions`' fixture).
    func figureAddOnsCourse() throws -> (courseURL: URL, carriedURL: URL, addOns: [ObsidianFigureAddOn]) {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let courseURL: URL = root.appendingPathComponent("courses/MPM2D", isDirectory: true)
        let settingsURL: URL = courseURL.appendingPathComponent(".obsidian", isDirectory: true)
        try FileManager.default.createDirectory(at: settingsURL.appendingPathComponent("plugins"), withIntermediateDirectories: true)
        try Data("{}".utf8).write(to: settingsURL.appendingPathComponent("app.json"))
        try Data("[\n  \"dataview\"\n]".utf8).write(to: settingsURL.appendingPathComponent(ObsidianFigureAddOns.listName))
        let carriedURL: URL = root.appendingPathComponent("carried", isDirectory: true)
        var addOns: [ObsidianFigureAddOn] = []
        for pinned in ObsidianFigureAddOns.pinned {
            let addOnURL: URL = carriedURL.appendingPathComponent(pinned.id)
            try FileManager.default.createDirectory(at: addOnURL, withIntermediateDirectories: true)
            var files: [ObsidianFigureAddOn.CarriedFile] = []
            for file in pinned.files {
                let text: String = file.name == "manifest.json"
                    ? "{\"id\":\"\(pinned.id)\",\"version\":\"\(pinned.version)\"}"
                    : "Plantoir's copy of \(pinned.id)/\(file.name)"
                let data: Data = Data(text.utf8)
                try data.write(to: addOnURL.appendingPathComponent(file.name))
                files.append(ObsidianFigureAddOn.CarriedFile(name: file.name, bytes: data.count, sha256: ObsidianFigureAddOns.sha256(of: data)))
            }
            addOns.append(ObsidianFigureAddOn(kind: pinned.kind, id: pinned.id, name: pinned.name, version: pinned.version, files: files))
        }
        return (courseURL: courseURL, carriedURL: carriedURL, addOns: addOns)
    }

    /// "Add Them" rides in the Add Figure Add-Ons step it starts: shown at
    /// once, no step of its own, and ONE step holding the add-ons and the
    /// choice; releasing the press afterwards makes no second step.
    func testAddThemRidesInTheAddFigureAddOnsStep() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.holdTheFigureAddOnsChoice(.yes)
        XCTAssertEqual(settings.obsidianFigureAddOns, .yes, "shown at once")
        XCTAssertNil(store.string(forKey: AppSettings.obsidianFigureAddOnsKey), "not stored until its step")
        XCTAssertEqual(try steps().count, 0)

        let course: (courseURL: URL, carriedURL: URL, addOns: [ObsidianFigureAddOn]) = try figureAddOnsCourse()
        let results: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
            course.addOns, inCourseAt: course.courseURL, carriedFrom: course.carriedURL, defaultsFrom: nil,
            riding: settings.handOverTheFigureAddOnsChoice()
        )
        for result in results {
            XCTAssertEqual(result.outcome, .added, result.addOn.id)
        }
        XCTAssertNil(settings.handOverTheFigureAddOnsChoice(), "handed to one pass only")
        settings.releaseTheFigureAddOnsChoice()

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one press, one step")
        let step: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(step.step.action?.key, "addFigureAddOns")
        var externals: [UndoOp] = []
        for op in step.step.ops where op.knownKind == .external {
            externals.append(op)
        }
        XCTAssertEqual(externals.count, 1)
        XCTAssertEqual(externals.first?.target, "preference:" + AppSettings.obsidianFigureAddOnsKey)
        XCTAssertNil(externals.first?.valueBefore)
        XCTAssertEqual(externals.first?.valueAfter, .string(ObsidianFigureAddOnsAnswer.yes.rawValue))
        XCTAssertEqual(store.string(forKey: AppSettings.obsidianFigureAddOnsKey), ObsidianFigureAddOnsAnswer.yes.rawValue)
        XCTAssertEqual(settings.obsidianFigureAddOns, .yes)
    }

    /// "Add Them" with no add-ons added after all: the choice is a step of
    /// its own when the press ends.
    func testAddThemWithNothingAddedIsAStepOfItsOwn() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.holdTheFigureAddOnsChoice(.yes)
        // Another key changing meanwhile does not take the shown choice away.
        settings.asksBeforeStoppingADeploy = false
        XCTAssertEqual(settings.obsidianFigureAddOns, .yes)
        settings.releaseTheFigureAddOnsChoice()
        XCTAssertEqual(try steps().count, 2)
        try assertTheNewestStep(changes: AppSettings.obsidianFigureAddOnsKey, from: nil, to: .string(ObsidianFigureAddOnsAnswer.yes.rawValue))
        XCTAssertEqual(store.string(forKey: AppSettings.obsidianFigureAddOnsKey), ObsidianFigureAddOnsAnswer.yes.rawValue)
    }

    /// #1075 (n9b): "Add Them" held, then the switch turned off in Settings,
    /// then the press ends: the switch wins. The store holds off, the switch
    /// shows off, and the Settings change is its own one step.
    func testTheSettingsSwitchWinsOverAHeldAddThem() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.holdTheFigureAddOnsChoice(.yes)
        settings.obsidianFigureAddOns = .no
        XCTAssertNil(settings.heldFigureAddOnsChoice, "the Settings change drops the held choice")
        settings.releaseTheFigureAddOnsChoice()
        XCTAssertEqual(store.string(forKey: AppSettings.obsidianFigureAddOnsKey), ObsidianFigureAddOnsAnswer.no.rawValue)
        XCTAssertEqual(settings.obsidianFigureAddOns, .no)
        XCTAssertEqual(try steps().count, 1, "the Settings change only")
        try assertTheNewestStep(changes: AppSettings.obsidianFigureAddOnsKey, from: nil, to: .string(ObsidianFigureAddOnsAnswer.no.rawValue))
    }

    /// #1075 (n9b): the held choice already handed to a pass, then the switch
    /// turned off in Settings, then the pass makes its step: the step does
    /// not carry the dropped choice, and the store holds off.
    func testAPassDoesNotCarryAChoiceDroppedInSettings() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.holdTheFigureAddOnsChoice(.yes)
        let handedOver: HeldChoice? = settings.handOverTheFigureAddOnsChoice()
        XCTAssertNotNil(handedOver)
        settings.obsidianFigureAddOns = .no

        let course: (courseURL: URL, carriedURL: URL, addOns: [ObsidianFigureAddOn]) = try figureAddOnsCourse()
        let results: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
            course.addOns, inCourseAt: course.courseURL, carriedFrom: course.carriedURL, defaultsFrom: nil,
            riding: handedOver
        )
        for result in results {
            XCTAssertEqual(result.outcome, .added, result.addOn.id)
        }
        settings.releaseTheFigureAddOnsChoice()

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 2, "the Settings change, then the add-ons")
        let newest: UndoStepRecord = try XCTUnwrap(records.last)
        XCTAssertEqual(newest.step.action?.key, "addFigureAddOns")
        for op in newest.step.ops {
            XCTAssertNotEqual(op.knownKind, .external, "the add-ons step carries no choice")
        }
        XCTAssertEqual(store.string(forKey: AppSettings.obsidianFigureAddOnsKey), ObsidianFigureAddOnsAnswer.no.rawValue)
        XCTAssertEqual(settings.obsidianFigureAddOns, .no)
    }

    /// #1075 (n9b), guard: the store changing while "Add Them" is held (an
    /// echo of another key's change) keeps the hold and the shown "yes".
    func testAStoreEchoKeepsTheHeldAddThem() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.holdTheFigureAddOnsChoice(.yes)
        store.set(false, forKey: AppSettings.asksBeforeStoppingADeployKey)
        XCTAssertNotNil(settings.heldFigureAddOnsChoice, "an echo keeps the hold")
        XCTAssertEqual(settings.obsidianFigureAddOns, .yes)
        settings.releaseTheFigureAddOnsChoice()
        XCTAssertEqual(store.string(forKey: AppSettings.obsidianFigureAddOnsKey), ObsidianFigureAddOnsAnswer.yes.rawValue)
    }

    /// The same choices changed outside Settings are steps too: "Don't ask
    /// again" on a stop question, and the assistant's offer to stop asking.
    func testTheSameChoicesOutsideSettingsAreSteps() throws {
        let settings: AppSettings = AppSettings(defaults: store)
        settings.asksBeforeStoppingADeploy = false
        try assertTheNewestStep(changes: AppSettings.asksBeforeStoppingADeployKey, from: nil, to: .bool(false))
        let source: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().deletingLastPathComponent().appendingPathComponent("Models/OpenInObsidianRoute.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(source.contains("settings.holdTheFigureAddOnsChoice(.yes)"), "Add Them holds its choice")
        XCTAssertEqual(source.components(separatedBy: "settings.releaseTheFigureAddOnsChoice()").count - 1, 4, "released at every end of the press")
        XCTAssertTrue(source.contains("riding: settings.handOverTheFigureAddOnsChoice()"), "and rides in the pass")
        XCTAssertTrue(source.contains("settings.obsidianFigureAddOns = .no"), "Not Now, Don't Ask Again is a step through the setting")
    }

    /// With the switch off and a list that cannot be written, the choice
    /// still changes and is remembered.
    func testInShadowAListThatCannotBeWrittenStillRemembersTheChoice() throws {
        JournaledStep.modeOverride = .shadow
        let blocked: URL = listFolder.deletingLastPathComponent()
            .appendingPathComponent("undo-settings-blocked-\(UUID().uuidString)")
        try Data("a file, not a folder".utf8).write(to: blocked)
        defer {
            try? FileManager.default.removeItem(at: blocked)
        }
        UndoJournalLocation.folderOverride = blocked.appendingPathComponent("undo", isDirectory: true)
        var lines: Int = 0
        UndoTrailHook.couldNotRecordLine = { _, _, _, _, _ in
            lines += 1
        }

        let settings: AppSettings = AppSettings(defaults: store)
        settings.asksBeforeStoppingADeploy = false
        settings.cloudflareAccountID = "0123"
        settings.commitCloudflareAccountID()

        XCTAssertFalse(settings.asksBeforeStoppingADeploy)
        XCTAssertEqual(store.object(forKey: AppSettings.asksBeforeStoppingADeployKey) as? Bool, false)
        XCTAssertEqual(store.string(forKey: AppSettings.cloudflareAccountIDKey), "0123")
        XCTAssertEqual(lines, 2, "one trail line per step that could not be recorded")
    }
}
