import XCTest
@testable import QuartzTeachers

/// U4d-9 of #899: a pass of `ObsidianFigureAddOns.install` that adds at
/// least one add-on lands as ONE step, whole or absent, planned from what it
/// read before anything is written: each add-on's folder a `createTree`
/// from bytes in memory (the carried files, the marker and the manifest),
/// the list a write planned from the bytes read (a new file when there was
/// none), and with no `.obsidian` ONE tree holding the course defaults, the
/// list and the add-ons. A pass that adds nothing makes no step.
///
/// The course sits in `courses/` of a working folder of its own, with the
/// list in a folder of its own and the door live, so every step is recorded
/// and can be read back, undone and redone.
final class UndoFigureAddOnsStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore?

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/MPM2D", isDirectory: true)
    }

    var settingsURL: URL {
        return courseURL.appendingPathComponent(".obsidian", isDirectory: true)
    }

    var pluginsURL: URL {
        return settingsURL.appendingPathComponent("plugins", isDirectory: true)
    }

    var listURL: URL {
        return settingsURL.appendingPathComponent(ObsidianFigureAddOns.listName)
    }

    // MARK: - Setting up

    @MainActor
    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        JournaledStep.modeOverride = .live
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-figure-add-ons-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-figure-add-ons-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    @MainActor
    override func tearDown() async throws {
        ObsidianFigureAddOns.afterThePassHasRead = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        let fileManager: FileManager = FileManager.default
        for folder in madeFolders {
            // A read-only folder made by a test is made writable again first.
            if let walker = fileManager.enumerator(atPath: folder.path) {
                while let relative = walker.nextObject() as? String {
                    try? fileManager.setAttributes(
                        [.posixPermissions: 0o755], ofItemAtPath: folder.appendingPathComponent(relative).path
                    )
                }
            }
            try? fileManager.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    /// Small stand-ins for the pinned add-ons (their ids and versions, a few
    /// bytes each, pinned to their own hashes), carried in the test's folder.
    func fakeAddOns() throws -> (addOns: [ObsidianFigureAddOn], carried: URL) {
        let carriedURL: URL = root.appendingPathComponent("carried")
        var addOns: [ObsidianFigureAddOn] = []
        for pinned in ObsidianFigureAddOns.pinned {
            let addOnURL: URL = carriedURL.appendingPathComponent(pinned.id)
            try FileManager.default.createDirectory(at: addOnURL, withIntermediateDirectories: true)
            var files: [ObsidianFigureAddOn.CarriedFile] = []
            for file in pinned.files {
                let text: String
                if file.name == "manifest.json" {
                    text = "{\"id\":\"\(pinned.id)\",\"version\":\"\(pinned.version)\"}"
                } else {
                    text = "Plantoir's copy of \(pinned.id)/\(file.name)"
                }
                let data: Data = Data(text.utf8)
                try data.write(to: addOnURL.appendingPathComponent(file.name))
                files.append(ObsidianFigureAddOn.CarriedFile(
                    name: file.name, bytes: data.count, sha256: ObsidianFigureAddOns.sha256(of: data)
                ))
            }
            addOns.append(ObsidianFigureAddOn(
                kind: pinned.kind, id: pinned.id, name: pinned.name, version: pinned.version, files: files
            ))
        }
        return (addOns: addOns, carried: carriedURL)
    }

    /// Course defaults with a folder inside, in the test's folder.
    func fakeDefaults() throws -> URL {
        let defaultsURL: URL = root.appendingPathComponent("defaults/.obsidian")
        try FileManager.default.createDirectory(
            at: defaultsURL.appendingPathComponent("themes/Minimal"), withIntermediateDirectories: true
        )
        try Data("{\"attachmentFolderPath\":\"Media\"}".utf8).write(to: defaultsURL.appendingPathComponent("app.json"))
        try Data("{}".utf8).write(to: defaultsURL.appendingPathComponent("appearance.json"))
        try Data("/* theme */".utf8).write(to: defaultsURL.appendingPathComponent("themes/Minimal/theme.css"))
        return defaultsURL
    }

    /// A course with `.obsidian` (its `app.json`) and, when given, a list.
    func makeSettings(list: String?, plugins: Bool) throws {
        try FileManager.default.createDirectory(at: settingsURL, withIntermediateDirectories: true)
        try Data("{}".utf8).write(to: settingsURL.appendingPathComponent("app.json"))
        if let list {
            try Data(list.utf8).write(to: listURL)
        }
        if plugins {
            try FileManager.default.createDirectory(at: pluginsURL, withIntermediateDirectories: true)
        }
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Every step on the list that went in, oldest first.
    func doneSteps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records where record.phase == .done {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The paths of the ops of one kind, in op order.
    func paths(of kind: UndoOpKind, in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == kind {
            result.append(op.path ?? "")
        }
        return result
    }

    /// The paths of the ops that change a file in place.
    func filesChanged(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .editLine || op.knownKind == .writeFile {
            let path: String = op.path ?? ""
            if !result.contains(path) {
                result.append(path)
            }
        }
        return result
    }

    /// Every folder and every file's bytes under a folder, by path inside it.
    func tree(at folder: URL) -> (folders: [String], files: [String: Data]) {
        var folders: [String] = []
        var files: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return (folders, files)
        }
        while let relative = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(relative)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) {
                if isFolder.boolValue {
                    folders.append(relative)
                } else {
                    files[relative] = (try? Data(contentsOf: url)) ?? Data()
                }
            }
        }
        folders.sort()
        return (folders, files)
    }

    /// The files today's pass leaves in an add-on's folder.
    func expectedFolder(of addOn: ObsidianFigureAddOn, carried: URL) throws -> [String: Data] {
        var files: [String: Data] = [:]
        for file in addOn.files {
            files[file.name] = try Data(contentsOf: carried.appendingPathComponent("\(addOn.id)/\(file.name)"))
        }
        files[ObsidianFigureAddOns.markerName] = Data(ObsidianFigureAddOns.markerText(version: addOn.version).utf8)
        return files
    }

    func install(_ addOns: [ObsidianFigureAddOn], carried: URL, defaults: URL?) -> [ObsidianFigureAddOns.Result] {
        return ObsidianFigureAddOns.install(addOns, inCourseAt: courseURL, carriedFrom: carried, defaultsFrom: defaults)
    }

    func undo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("Undo came to \(outcome)", file: file, line: line)
            return
        }
    }

    func redo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("Redo came to \(outcome)", file: file, line: line)
            return
        }
    }

    // MARK: - 1: two add-ons into a course with `.obsidian` and a list

    /// 1. One step: a `createTree` per add-on folder and one change of the
    /// list; every folder holds the carried files, the marker and the
    /// manifest, and the list is today's text.
    func testTwoAddOnsAreOneStepOfTwoFoldersAndTheList() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: "[\"dataview\"]", plugins: true)

        let results: [ObsidianFigureAddOns.Result] = install(made.addOns, carried: made.carried, defaults: try fakeDefaults())
        for result in results {
            XCTAssertEqual(result.outcome, .added, result.addOn.id)
        }

        let steps: [UndoStepRecord] = try doneSteps()
        XCTAssertEqual(steps.count, 1, "steps on the list")
        let record: UndoStepRecord = try XCTUnwrap(steps.last)
        XCTAssertEqual(record.step.action?.key, "addFigureAddOns")
        XCTAssertEqual(record.step.madeBy, "sheet")
        XCTAssertEqual(record.step.course, "MPM2D")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertNil(record.step.section)
        XCTAssertEqual(
            paths(of: .createTree, in: record).sorted(),
            ["courses/MPM2D/.obsidian/plugins/obsidian-functionplot", "courses/MPM2D/.obsidian/plugins/obsidian-tikzjax"]
        )
        XCTAssertEqual(filesChanged(in: record), ["courses/MPM2D/.obsidian/community-plugins.json"])

        for addOn in made.addOns {
            XCTAssertEqual(
                tree(at: pluginsURL.appendingPathComponent(addOn.id)).files,
                try expectedFolder(of: addOn, carried: made.carried), "\(addOn.id) is not what today's pass leaves"
            )
        }
        XCTAssertEqual(
            try String(contentsOf: listURL, encoding: .utf8),
            "[\n  \"dataview\",\n  \"obsidian-tikzjax\",\n  \"obsidian-functionplot\"\n]"
        )
    }

    // MARK: - 2: no `.obsidian`

    /// 2. No `.obsidian`: one step whose one tree is `.obsidian`, holding
    /// the defaults, the list and both add-ons.
    func testWithNoSettingsTheOneTreeIsTheSettingsFolder() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        let defaults: URL = try fakeDefaults()

        let results: [ObsidianFigureAddOns.Result] = install(made.addOns, carried: made.carried, defaults: defaults)
        for result in results {
            XCTAssertEqual(result.outcome, .added, result.addOn.id)
        }
        let steps: [UndoStepRecord] = try doneSteps()
        XCTAssertEqual(steps.count, 1, "steps on the list")
        let record: UndoStepRecord = try XCTUnwrap(steps.last)
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/MPM2D/.obsidian"])
        XCTAssertEqual(filesChanged(in: record), [], "the list is inside the one tree")

        var expected: [String: Data] = tree(at: defaults).files
        expected[ObsidianFigureAddOns.listName] = Data("[\n  \"obsidian-tikzjax\",\n  \"obsidian-functionplot\"\n]".utf8)
        for addOn in made.addOns {
            for (name, data) in try expectedFolder(of: addOn, carried: made.carried) {
                expected["plugins/\(addOn.id)/\(name)"] = data
            }
        }
        let landed: (folders: [String], files: [String: Data]) = tree(at: settingsURL)
        XCTAssertEqual(landed.files, expected, "the settings folder is not what today's pass leaves")
        XCTAssertEqual(
            landed.folders,
            ["plugins", "plugins/obsidian-functionplot", "plugins/obsidian-tikzjax", "themes", "themes/Minimal"]
        )
    }

    // MARK: - 3: whole or absent

    /// 3a. An add-on's place taken after the plan and before the step:
    /// nothing is written, not the list, not any folder.
    func testAPlaceTakenAfterThePlanWritesNothing() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: "[]", plugins: true)
        let takenURL: URL = pluginsURL.appendingPathComponent("obsidian-functionplot")
        ObsidianFigureAddOns.afterThePassHasRead = {
            try? FileManager.default.createDirectory(at: takenURL, withIntermediateDirectories: false)
        }

        let results: [ObsidianFigureAddOns.Result] = install(made.addOns, carried: made.carried, defaults: try fakeDefaults())
        for result in results {
            guard case .couldNotWrite = result.outcome else {
                XCTFail("\(result.addOn.id): \(result.outcome)")
                continue
            }
        }
        XCTAssertEqual(try String(contentsOf: listURL, encoding: .utf8), "[]", "the list changed")
        XCTAssertFalse(FileManager.default.fileExists(atPath: pluginsURL.appendingPathComponent("obsidian-tikzjax").path))
        XCTAssertEqual(tree(at: takenURL).files.count, 0)
        XCTAssertEqual(try doneSteps().count, 0)
    }

    /// 3c. The list saved after the pass read it: the step refuses, the
    /// list keeps what was saved, and no folder is made.
    func testAListSavedAfterTheReadIsNeverWrittenOver() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: "[]", plugins: true)
        let saved: String = "[\n  \"dataview\"\n]"
        let list: URL = listURL
        ObsidianFigureAddOns.afterThePassHasRead = {
            try? Data(saved.utf8).write(to: list)
        }

        let results: [ObsidianFigureAddOns.Result] = install(made.addOns, carried: made.carried, defaults: try fakeDefaults())
        for result in results {
            guard case .couldNotWrite = result.outcome else {
                XCTFail("\(result.addOn.id): \(result.outcome)")
                continue
            }
        }
        XCTAssertEqual(try String(contentsOf: listURL, encoding: .utf8), saved, "the saved list was written over")
        XCTAssertEqual(tree(at: pluginsURL).folders, [])
        XCTAssertEqual(try doneSteps().count, 0)
    }

    /// 3b. `plugins` read-only: nothing is written, not the list either.
    func testAReadOnlyPluginsFolderWritesNothing() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: nil, plugins: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: pluginsURL.path)

        let results: [ObsidianFigureAddOns.Result] = install(made.addOns, carried: made.carried, defaults: try fakeDefaults())
        XCTAssertEqual(results.count, 2)
        for result in results {
            guard case .couldNotWrite = result.outcome else {
                XCTFail("\(result.addOn.id): \(result.outcome)")
                continue
            }
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: listURL.path), "the list was written")
        XCTAssertEqual(tree(at: pluginsURL).folders, [])
        XCTAssertEqual(try doneSteps().count, 0)
    }

    // MARK: - 3b: an older Plantoir's unfinished copy (ruled 2026-12-12, Q-F)

    /// An unfinished `obsidian-tikzjax` (the marker, no manifest), as an
    /// older Plantoir could leave it at the add-on's real place.
    func makeUnfinishedCopy(withMarker: Bool) throws -> URL {
        let folder: URL = pluginsURL.appendingPathComponent("obsidian-tikzjax")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("half a main.js".utf8).write(to: folder.appendingPathComponent("main.js"))
        if withMarker {
            try Data(ObsidianFigureAddOns.markerText(version: "0.0.1").utf8)
                .write(to: folder.appendingPathComponent(ObsidianFigureAddOns.markerName))
        }
        return folder
    }

    /// 3b. The unfinished copy is cleared first, then the add-on lands as
    /// the ONE `addFigureAddOns` step every other pass makes: the folder is
    /// the carried add-on byte for byte, and nothing else in the course
    /// changed outside the step's one tree.
    func testAnUnfinishedCopyIsClearedThenTheAddOnIsOneStep() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: "[\n  \"obsidian-tikzjax\"\n]", plugins: true)
        _ = try makeUnfinishedCopy(withMarker: true)
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        var tikzjax: [ObsidianFigureAddOn] = []
        for addOn in made.addOns where addOn.id == "obsidian-tikzjax" {
            tikzjax.append(addOn)
        }
        let addOn: ObsidianFigureAddOn = try XCTUnwrap(tikzjax.first)

        let results: [ObsidianFigureAddOns.Result] = install(tikzjax, carried: made.carried, defaults: nil)
        XCTAssertEqual(results.count, 1)
        XCTAssertEqual(results.first?.outcome, .added)

        let steps: [UndoStepRecord] = try doneSteps()
        XCTAssertEqual(steps.count, 1, "steps on the list")
        let record: UndoStepRecord = try XCTUnwrap(steps.last)
        XCTAssertEqual(record.step.action?.key, "addFigureAddOns")
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/MPM2D/.obsidian/plugins/obsidian-tikzjax"])
        XCTAssertEqual(filesChanged(in: record), [], "the list already named it")
        XCTAssertEqual(record.step.ops.count, 1, "the step holds only the add-on's tree")

        let landed: [String: Data] = try expectedFolder(of: addOn, carried: made.carried)
        XCTAssertEqual(tree(at: pluginsURL.appendingPathComponent("obsidian-tikzjax")).files, landed)

        // The course after: the course before, less the unfinished copy,
        // plus the step's one tree. Nothing else was written.
        let place: String = ".obsidian/plugins/obsidian-tikzjax/"
        var expected: [String: Data] = [:]
        for (path, data) in before.files where !path.hasPrefix(place) {
            expected[path] = data
        }
        for (name, data) in landed {
            expected[place + name] = data
        }
        XCTAssertEqual(tree(at: courseURL).files, expected)
        XCTAssertEqual(tree(at: courseURL).folders, before.folders)
    }

    /// 3c. A folder at the same place WITHOUT the marker is the teacher's:
    /// never removed, never written, and no step.
    func testAFolderWithoutTheMarkerIsNeverRemoved() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: "[\n  \"obsidian-tikzjax\"\n]", plugins: true)
        _ = try makeUnfinishedCopy(withMarker: false)
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        var tikzjax: [ObsidianFigureAddOn] = []
        for addOn in made.addOns where addOn.id == "obsidian-tikzjax" {
            tikzjax.append(addOn)
        }

        let results: [ObsidianFigureAddOns.Result] = install(tikzjax, carried: made.carried, defaults: nil)
        XCTAssertEqual(results.first?.outcome, .leftAloneUnreadable)
        XCTAssertEqual(try doneSteps().count, 0)
        XCTAssertEqual(tree(at: courseURL).files, before.files)
        XCTAssertEqual(tree(at: courseURL).folders, before.folders)
    }

    // MARK: - 4: nothing to add

    /// 4. Every add-on already there: no step, no byte changed.
    func testAPassThatAddsNothingMakesNoStep() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        let defaults: URL = try fakeDefaults()
        _ = install(made.addOns, carried: made.carried, defaults: defaults)
        XCTAssertEqual(try doneSteps().count, 1)
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)

        let second: [ObsidianFigureAddOns.Result] = install(made.addOns, carried: made.carried, defaults: defaults)
        for result in second {
            XCTAssertEqual(result.outcome, .alreadyThere, result.addOn.id)
        }
        XCTAssertEqual(try doneSteps().count, 1, "a pass that adds nothing made a step")
        let after: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(after.folders, before.folders)
        XCTAssertEqual(after.files, before.files)
    }

    // MARK: - 5: Undo and Redo

    /// 5. Undo puts the course back as it was; Redo lands it again byte for
    /// byte.
    func testUndoTakesTheAddOnsOutAndRedoPutsThemBack() throws {
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        try makeSettings(list: "[\"dataview\"]", plugins: false)
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)

        _ = install(made.addOns, carried: made.carried, defaults: try fakeDefaults())
        let added: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertNotEqual(added.files.count, before.files.count)

        undo()
        let undone: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(undone.folders, before.folders, "Undo did not leave the course's folders as they were")
        XCTAssertEqual(undone.files, before.files, "Undo did not leave the course's files as they were")
        redo()
        let redone: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(redone.folders, added.folders)
        XCTAssertEqual(redone.files, added.files, "Redo did not land the add-ons again byte for byte")
    }

    // MARK: - 6: every trigger

    /// 6. The three triggers reach one pass through the one queue, and the
    /// pass the queue runs names `addFigureAddOns`, made by the sheet.
    @MainActor
    func testEveryTriggerNamesTheSameActionAndMaker() async throws {
        let route: String = try String(
            contentsOf: UserFacingLabelWordsTests.macAppRoot()
                .appendingPathComponent("QuartzTeachers/Models/OpenInObsidianRoute.swift"),
            encoding: .utf8
        )
        let code: String = TextFieldStyleScanTests.codeWithoutComments(route)
        XCTAssertEqual(SaveEnablesTests.occurrences(of: "ObsidianFigureAddOnsQueue.shared.install(", in: code), 1)
        for trigger in ["trigger: .openInObsidian)", "trigger: .afterAPreview)", "trigger: .afterReopening)"] {
            XCTAssertTrue(code.contains(trigger), "\(trigger) does not reach the one pass")
        }

        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns()
        let defaults: URL = try fakeDefaults()
        let results: [ObsidianFigureAddOns.Result] = await ObsidianFigureAddOnsQueue.shared.install(
            made.addOns, inCourseAt: courseURL.path, carriedFrom: made.carried, defaultsFrom: defaults
        )
        XCTAssertEqual(results.count, 2)
        let steps: [UndoStepRecord] = try doneSteps()
        XCTAssertEqual(steps.count, 1)
        XCTAssertEqual(steps.last?.step.action?.key, "addFigureAddOns")
        XCTAssertEqual(steps.last?.step.madeBy, "sheet")
    }
}
