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
        XCTAssertEqual(source.components(separatedBy: "commitTheAccountID()").count - 1, 5, "four calls and the function itself")
        XCTAssertTrue(source.contains(".onSubmit {\n                            commitTheAccountID()"), "Return")
        XCTAssertTrue(source.contains(".focused($accountFieldIsFocused)"), "the visible field carries its own focus")
        XCTAssertTrue(source.contains(".onChange(of: accountFieldIsFocused)"), "the box left")
        XCTAssertTrue(source.contains(".onDisappear {\n            commitTheAccountID()"), "the pane closing")
        XCTAssertTrue(source.contains("settings.cloudflareAccountID = typed\n                    isShowingAccountHelp = false\n                    commitTheAccountID()"), "Use This ID")
        XCTAssertTrue(source.contains("settings.commitCloudflareAccountID()"), "the view's commit goes through the settings")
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
