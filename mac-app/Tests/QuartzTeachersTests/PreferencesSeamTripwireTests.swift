import XCTest
@testable import QuartzTeachers

/// The tripwire for the preferences door (#154): nothing but
/// `PlantoirDefaults` picks a preferences store.
///
/// **Why it matters.** `--state-dir` moves the home, and preferences do not
/// follow the home (`cfprefsd` resolves it itself, measured). So a product
/// file that reaches for `UserDefaults.standard`, opens a suite of its own,
/// or declares an `@AppStorage` without a store writes the teacher's REAL
/// preferences from the app a UI test drives — exactly what the prompt
/// history and window frames for the fixture course EXC2O found in the real
/// domain on 2026-09-26 were consistent with.
///
/// Read the same way `RealHomeTripwireTests` reads: comments skipped, counts
/// per FILE and per NEEDLE, stale allowances red.
final class PreferencesSeamTripwireTests: XCTestCase {

    // MARK: - Stored properties

    /// Every way a product file could open a preferences store of its own.
    static let storeLookups: [String] = [
        "UserDefaults.standard",
        "NSUserDefaults",
        "CFPreferences",
        "UserDefaults(suiteName:",
        ".defaultAppStorage(",
        "UserDefaults()",
        "UserDefaults.init(",
        ".init(suiteName:",
        PreferencesSeamTripwireTests.standardByItself,
    ]

    /// `.standard` with no type before it, which Swift reads as the standard
    /// store wherever a `UserDefaults` is expected: a default argument, a
    /// typed `let`, an argument, a returned value.
    static let standardByItself: String = ".standard"

    /// Lookups that are the start of many longer names.
    static let lookupsThatStartAName: [String] = ["NSUserDefaults", "CFPreferences"]

    /// The file that IS the seam.
    static let seamFileName: String = "Models/PlantoirDefaults.swift"

    /// Store lookups allowed outside the seam, by file and needle.
    static let allowances: [String: Int] = [
        // The one-time import from the app's earlier bundle identifier. It
        // READS the old domain and writes through the seam, and it is
        // skipped under tests and under a state folder
        // (`WorkspaceModel.mayMigratePreferences`).
        "Models/WorkspaceModel.swift | UserDefaults(suiteName:": 1,
    ]

    /// What a test file may not name (#1270). The unit suite's host is the
    /// app under its own identifier, so for a test the standard store IS the
    /// settings of the Plantoir installed on the computer running the suite.
    /// `PlantoirDefaults.shared` is that same store by another name.
    static let testStoreLookups: [String] = storeLookups + [
        "PlantoirDefaults.shared",
        "suite(name: \"",
        // The app's store by its name, and the types that take it when none
        // is given. `AppUpdates` has no such default, so the compiler holds
        // that one. `WorkspaceModel()` is not here: about 20 tests make one,
        // and it refuses to write to the app's store under the suite
        // (`canRememberChoice`).
        ".theApps",
        "AppSettings()",
        "AppSettings.shared",
        "UndoAppPreferences()",
        // Two views that keep a setting in an `@AppStorage`, which nothing
        // can refuse, so no test may draw them as they are.
        "AssistWindowView(",
        "AssistPromptShelfView(",
    ]

    /// Where a test may, by file and needle. None of them writes to the
    /// app's own store.
    static let testAllowances: [String: Int] = [
        // The one place a test store is made, opened and removed.
        "QuartzTeachersTests/TestDefaults.swift | UserDefaults(suiteName:": 2,
        // Which object the app's store is: compared, never read or written.
        "QuartzTeachersTests/SuiteStaysOutOfRealFoldersTests.swift | UserDefaults.standard": 1,
        "QuartzTeachersTests/SuiteStaysOutOfRealFoldersTests.swift | PlantoirDefaults.shared": 1,
        "QuartzTeachersTests/PreferenceStoreTests.swift | PlantoirDefaults.shared": 1,
        "QuartzTeachersTests/TestDefaultsTests.swift | PlantoirDefaults.shared": 2,
        // Which store the name stands for, with and without a state folder;
        // the helper's refusal to open it; and a property's value before
        // `setUp` gives it a store.
        "QuartzTeachersTests/PreferenceStoreTests.swift | .theApps": 2,
        "QuartzTeachersTests/StateDirectoryTests.swift | .theApps": 2,
        "QuartzTeachersTests/TestDefaults.swift | .theApps": 1,
        "QuartzTeachersTests/PlanShareSheetTests.swift | .theApps": 1,
        // Read, to say what the real menu bar should show: right whichever
        // way the developer has it.
        "QuartzTeachersTests/MenuBarTreeTests.swift | AppSettings.shared": 1,
        // Held, emptied and put back in memory; the suite never stores it
        // (`AppSettings.canRemember`).
        "QuartzTeachersTests/AssistSettingsFreshnessTests.swift | AppSettings.shared": 3,
        // Source text these tests look for.
        "QuartzTeachersTests/UndoSettingsStepTests.swift | AppSettings.shared": 2,
        // A row's prominence, not a store.
        "QuartzTeachersTests/StatusColourTests.swift | .standard": 1,
        // Compared twice and once, and read once each to show that a write
        // made to another store never reached this one.
        "QuartzTeachersTests/PreferenceStoreTests.swift | UserDefaults.standard": 2,
        "QuartzTeachersTests/StateDirectoryTests.swift | UserDefaults.standard": 3,
        "QuartzTeachersTests/UndoOpKindsTests.swift | UserDefaults.standard": 1,
        // The app's own refusals to touch its store under the suite: handed
        // the store to refuse it, and read before and after.
        "QuartzTeachersTests/RecentWorkingFoldersTests.swift | PlantoirDefaults.shared": 1,
        "QuartzTeachersTests/ReopeningTheLastWorkingFolderTests.swift | UserDefaults.standard": 4,
        "QuartzTeachersTests/WindowFolderMemoryTests.swift | UserDefaults.standard": 2,
        "QuartzTeachersTests/WorkspaceInitializationTests.swift | UserDefaults.standard": 2,
        // Stores named by a path under `/private/tmp`, which are the subject
        // of these tests, each removed by the test itself.
        "QuartzTeachersTests/PreferenceStoreTests.swift | UserDefaults(suiteName:": 2,
        "QuartzTeachersTests/AppKitBookkeepingGuardTests.swift | UserDefaults(suiteName:": 1,
        "QuartzTeachersTests/RealWriteRecorderTests.swift | UserDefaults(suiteName:": 4,
        "QuartzTeachersTests/RealWriteRecorderTests.swift | CFPreferences": 1,
        // Whether the Mac is in dark mode, read by the UI tests' own runner,
        // whose standard store is not Plantoir's.
        "QuartzTeachersUITests/MarketingScreenshotTests.swift | UserDefaults.standard": 1,
    ]

    // MARK: - The product opens stores only through the seam

    func testOnlyTheSeamPicksAPreferencesStore() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let productFiles: [URL] = ActivityTrailWiringTests.swiftFiles(under: productFolder)
        XCTAssertGreaterThan(productFiles.count, 50, "The scan found no product source at \(productFolder.path), so it checked nothing.")
        var found: [String: Int] = [:]
        var unexpected: [String] = []
        for fileURL in productFiles {
            let relativePath: String = RealHomeTripwireTests.path(of: fileURL, under: productFolder)
            if relativePath == PreferencesSeamTripwireTests.seamFileName {
                continue
            }
            let contents: String = try String(contentsOf: fileURL, encoding: .utf8)
            let hits: [RealHomeTripwireTests.Hit] = PreferencesSeamTripwireTests.storeHits(
                of: PreferencesSeamTripwireTests.storeLookups, in: contents
            )
            for hit in hits {
                let key: String = relativePath + " | " + hit.lookup
                found[key, default: 0] += 1
                if PreferencesSeamTripwireTests.allowances[key] == nil {
                    unexpected.append("\(relativePath):\(hit.lineNumber) opens a preferences store with `\(hit.lookup)`")
                }
            }
            for lineNumber in PreferencesSeamTripwireTests.appStorageWithoutAStore(in: contents) {
                unexpected.append("\(relativePath):\(lineNumber) declares an AppStorage without `store: PlantoirDefaults.shared`")
            }
        }
        XCTAssertEqual(
            unexpected, [],
            "Only PlantoirDefaults may pick a preferences store. Use PlantoirDefaults.shared — the standard store in the app, a file in the state folder under --state-dir."
        )
        RealHomeTripwireTests.assertCounts(found, match: PreferencesSeamTripwireTests.allowances, side: "allowances")
    }

    // MARK: - The tests use stores of their own

    /// Two tests once wrote to the standard store, and one of them removed a
    /// setting there: the developer's own open groups in the assistant folded
    /// shut after every run of the suite (#1270).
    func testNoTestUsesTheSettingsOfTheInstalledPlantoir() throws {
        let testsFolder: URL = RealHomeTripwireTests.testsFolderURL()
        let testFiles: [URL] = ActivityTrailWiringTests.swiftFiles(under: testsFolder)
        XCTAssertGreaterThan(testFiles.count, 50, "The scan found no test source at \(testsFolder.path), so it checked nothing.")
        var found: [String: Int] = [:]
        var unexpected: [String] = []
        for fileURL in testFiles {
            let relativePath: String = RealHomeTripwireTests.path(of: fileURL, under: testsFolder)
            // This file spells every lookup as the text it looks for, so it
            // is the one test file the scan cannot read.
            if relativePath == "QuartzTeachersTests/PreferencesSeamTripwireTests.swift" {
                continue
            }
            let contents: String = try String(contentsOf: fileURL, encoding: .utf8)
            let hits: [RealHomeTripwireTests.Hit] = PreferencesSeamTripwireTests.storeHits(
                of: PreferencesSeamTripwireTests.testStoreLookups, in: contents
            )
            for hit in hits {
                let key: String = relativePath + " | " + hit.lookup
                found[key, default: 0] += 1
                if PreferencesSeamTripwireTests.testAllowances[key] == nil {
                    unexpected.append("\(relativePath):\(hit.lineNumber) names a preferences store with `\(hit.lookup)`")
                }
            }
            for lineNumber in PreferencesSeamTripwireTests.suitesNamedByHand(in: contents) {
                unexpected.append("\(relativePath):\(lineNumber) opens a store whose name did not come from TestDefaults.makeStoreName()")
            }
            for lineNumber in PreferencesSeamTripwireTests.appStorageWithoutAStore(in: contents) {
                unexpected.append("\(relativePath):\(lineNumber) declares an AppStorage without a store")
            }
        }
        XCTAssertEqual(
            unexpected, [],
            "A test may not use the settings of the Plantoir installed on this computer, nor name a store of its own by hand. Use TestDefaults: make(), makeStore() or makeStoreName()."
        )
        RealHomeTripwireTests.assertCounts(found, match: PreferencesSeamTripwireTests.testAllowances, side: "testAllowances")
    }

    // MARK: - The app's own code refuses a write the suite makes

    /// The models a test can reach while they hold the app's own store: each
    /// change they make is behind the refusal (#1270). Read from the source,
    /// because a broken one could only be seen by changing the real settings.
    /// The fifth change in `AppSettings` is `githubTokenEndsOn` (#1275).
    func testEveryChangeToTheAppsStoreIsRefusedUnderTheSuite() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let files: [String: Int] = [
            "Models/AppSettings.swift": 5,
            "Models/AgentGuidance.swift": 2,
            "Models/AssistWindowPlacement.swift": 1,
            "Models/LockedPagesNote.swift": 2,
            "Models/Undo/UndoOpKinds.swift": 2,
            "App/AppUpdates.swift": 3,
            "App/UpdateReminders.swift": 2,
            "Models/UpdateTrail.swift": 2,
            "Models/Tips/TipsModel.swift": 7,
            "Models/DeployedFolder/DeployedFolderAddress.swift": 1,
            "Views/Settings/DeployingSettingsView.swift": 1,
        ]
        for (path, expectedCount) in files {
            let contents: String = try String(contentsOf: productFolder.appendingPathComponent(path), encoding: .utf8)
            let changes: (count: Int, unguarded: [Int]) = PreferencesSeamTripwireTests.changesToAStore(in: contents)
            XCTAssertEqual(changes.count, expectedCount, "\(path): the changes this reads are not the ones it was written for")
            XCTAssertEqual(changes.unguarded, [], "\(path): a change to the store on these lines is not behind mayChange or canRemember")
        }
    }

    // MARK: - The scan sees every way to a store (#1270)

    private func lookups(in source: String) -> [String] {
        var found: [String] = []
        for hit in PreferencesSeamTripwireTests.storeHits(of: PreferencesSeamTripwireTests.testStoreLookups, in: source) {
            found.append(hit.lookup)
        }
        return found
    }

    func testTheScanSeesTheStandardStoreByItself() {
        XCTAssertEqual(lookups(in: "let d: UserDefaults = .standard"), [".standard"])
        XCTAssertEqual(lookups(in: "SettingsPane.select(.backups, in: .standard)"), [".standard"])
        XCTAssertEqual(lookups(in: "remember(.standard)"), [".standard"])
        XCTAssertEqual(lookups(in: "return .standard"), [".standard"])
        XCTAssertEqual(lookups(in: "let d: UserDefaults =\n    .standard"), [".standard"])
        // Another type's, a longer name, and a comment.
        XCTAssertEqual(lookups(in: "let c = Calendar.standard"), [])
        XCTAssertEqual(lookups(in: "let u = folder.standardizedFileURL"), [])
        XCTAssertEqual(lookups(in: "// in: .standard"), [])
    }

    func testTheScanSeesAStoreInADefaultArgument() {
        XCTAssertEqual(lookups(in: "func read(in d: UserDefaults = .standard) {}"), [".standard"])
        XCTAssertEqual(lookups(in: "func read(in d: UserDefaults = PlantoirDefaults.shared) {}"), ["PlantoirDefaults.shared"])
        XCTAssertEqual(lookups(in: "let s = AppSettings()"), ["AppSettings()"])
        XCTAssertEqual(lookups(in: "let s = AppSettings(\n)"), ["AppSettings()"])
        XCTAssertEqual(lookups(in: "let p = UndoAppPreferences()"), ["UndoAppPreferences()"])
        XCTAssertEqual(lookups(in: "AppSettings(store: .theApps)"), [".theApps"])
        XCTAssertEqual(lookups(in: "AppSettings(store: TestDefaults.makeStore())"), [])
        XCTAssertEqual(lookups(in: "let s = makeAppSettings()"), [])
    }

    func testTheScanSeesAViewThatStoresASettingItself() {
        XCTAssertEqual(lookups(in: "ScreenUnderTest(showing: AssistWindowView(session: session))"), ["AssistWindowView("])
        XCTAssertEqual(lookups(in: "let shelf = AssistPromptShelfView(\n    course: course\n)"), ["AssistPromptShelfView("])
    }

    /// The reader itself: a change with no refusal before it in its own
    /// function is named, whichever name the store has.
    func testAChangeWithNoRefusalIsNamed() {
        let source: String = """
        static func select(_ pane: Pane, in store: UserDefaults) {
            store.set(pane.rawValue, forKey: key)
        }
        static func remember(_ port: Int, defaults: UserDefaults) {
            if !PlantoirDefaults.mayChange(defaults) {
                return
            }
            defaults.set(port, forKey: key)
        }
        static func forget(defaults: UserDefaults) {
            defaults.removeObject(forKey: key)
        }
        """
        let changes: (count: Int, unguarded: [Int]) = PreferencesSeamTripwireTests.changesToAStore(in: source)
        XCTAssertEqual(changes.count, 3)
        XCTAssertEqual(changes.unguarded, [2, 11])
    }

    func testTheScanSeesAStoreMadeWithNoName() {
        XCTAssertEqual(lookups(in: "let d = UserDefaults()"), ["UserDefaults()"])
        XCTAssertEqual(lookups(in: "let d = UserDefaults( )"), ["UserDefaults()"])
        XCTAssertEqual(lookups(in: "let d = UserDefaults.init()"), ["UserDefaults.init("])
        XCTAssertEqual(lookups(in: "let d: UserDefaults? = .init(suiteName: name)"), [".init(suiteName:"])
        XCTAssertEqual(lookups(in: "let c = NSUserDefaultsController.shared"), ["NSUserDefaults"])
        XCTAssertEqual(lookups(in: "made.clearFeedURLFromUserDefaults()"), [])
    }

    func testTheScanSeesACallBrokenOverLines() {
        XCTAssertEqual(lookups(in: "let d = UserDefaults\n    .standard"), ["UserDefaults.standard"])
        XCTAssertEqual(lookups(in: "let d = UserDefaults(\n    suiteName: name\n)"), ["UserDefaults(suiteName:"])
        XCTAssertEqual(lookups(in: "let d = PlantoirDefaults // the app's\n    .shared"), ["PlantoirDefaults.shared"])
        let hits: [RealHomeTripwireTests.Hit] = PreferencesSeamTripwireTests.storeHits(
            of: ["UserDefaults()"], in: "let a = 1\nUserDefaults()"
        )
        XCTAssertEqual(hits.first?.lineNumber, 2)
    }

    func testTheScanSeesAStoreNamedThroughAVariable() {
        let byHand: String = """
        let suiteName: String = "MyTests-" + UUID().uuidString
        TestDefaults.open(.suite(name: suiteName))
        """
        XCTAssertEqual(PreferencesSeamTripwireTests.suitesNamedByHand(in: byHand), [2])
        let fromTheHelper: String = """
        var suiteName: String = ""
        suiteName = TestDefaults.makeStoreName()
        let settings = AppSettings(store: .suite(name: suiteName))
        let other = AppSettings(store: .suite(name: TestDefaults.makeStoreName()))
        """
        XCTAssertEqual(PreferencesSeamTripwireTests.suitesNamedByHand(in: fromTheHelper), [])
        // A value the scan cannot follow is refused: take it from the helper.
        XCTAssertEqual(PreferencesSeamTripwireTests.suitesNamedByHand(in: "open(.suite(name: madeElsewhere()))"), [1])
        XCTAssertEqual(PreferencesSeamTripwireTests.suitesNamedByHand(in: "open(.suite(name: \"fixed\"))"), [1])
    }

    // MARK: - The AppStorage reader reads what Swift would compile

    func testAnAppStorageIsReadAcrossLines() {
        let withStore: String = """
        _stored = AppStorage(
            wrappedValue: "",
            "key",
            store: PlantoirDefaults.shared
        )
        """
        XCTAssertEqual(PreferencesSeamTripwireTests.appStorageWithoutAStore(in: withStore), [])
        let withoutStore: String = """
        let a = 1
        _stored = AppStorage(
            wrappedValue: "",
            "key(\\(n))"
        )
        """
        XCTAssertEqual(PreferencesSeamTripwireTests.appStorageWithoutAStore(in: withoutStore), [2])
        XCTAssertEqual(
            PreferencesSeamTripwireTests.appStorageWithoutAStore(in: "@AppStorage(\"k\") private var v: String = \"\""),
            [1]
        )
        XCTAssertEqual(
            PreferencesSeamTripwireTests.appStorageWithoutAStore(in: "@AppStorage(\"k\", store: PlantoirDefaults.shared) var v: Int = 0"),
            []
        )
        // A bare attribute names no key; its `AppStorage(` initialiser is
        // where the store is checked.
        XCTAssertEqual(PreferencesSeamTripwireTests.appStorageWithoutAStore(in: "@AppStorage private var v: String"), [])
        XCTAssertEqual(PreferencesSeamTripwireTests.appStorageWithoutAStore(in: "/// `@AppStorage(\"x\")` in a comment"), [])
    }

    // MARK: - Reading source

    /// One character of a file's code, with the line it is on.
    struct CodeCharacter {
        let character: Character
        let lineNumber: Int
        let followsASpace: Bool
    }

    /// A file's code with comments, spaces and line breaks taken out, so a
    /// call reads the same however it is laid out. Each character remembers
    /// whether a space or a line break came before it, where a name ends.
    static func codeWithoutSpaces(of contents: String) -> [CodeCharacter] {
        var result: [CodeCharacter] = []
        var lineNumber: Int = 0
        for rawLine in contents.components(separatedBy: "\n") {
            lineNumber += 1
            var followsASpace: Bool = true
            for character in RealHomeTripwireTests.codePart(of: rawLine) {
                if character.isWhitespace {
                    followsASpace = true
                    continue
                }
                result.append(CodeCharacter(character: character, lineNumber: lineNumber, followsASpace: followsASpace))
                followsASpace = false
            }
        }
        return result
    }

    /// Whether a character can be part of a Swift name.
    static func isInAName(_ character: Character) -> Bool {
        return character.isLetter || character.isNumber || character == "_"
    }

    /// Every place a file's code spells one of `lookups`, in order of lookup.
    static func storeHits(of lookups: [String], in contents: String) -> [RealHomeTripwireTests.Hit] {
        // Most files name no store at all, and reading one character by
        // character is slow, so only a lookup whose longest word is somewhere
        // in the file is looked for.
        var possible: [String] = []
        for lookup in lookups {
            if contents.contains(longestWord(in: lookup)) {
                possible.append(lookup)
            }
        }
        if possible.isEmpty {
            return []
        }
        let code: [CodeCharacter] = codeWithoutSpaces(of: contents)
        var result: [RealHomeTripwireTests.Hit] = []
        for lookup in possible {
            let wanted: [Character] = Array(lookup.replacingOccurrences(of: " ", with: ""))
            var start: Int = 0
            while start + wanted.count <= code.count {
                if isSpelled(wanted, at: start, in: code) && standsAlone(lookup, from: start, length: wanted.count, in: code) {
                    let lineNumber: Int = code[start].lineNumber
                    result.append(RealHomeTripwireTests.Hit(lineNumber: lineNumber, lookup: lookup, line: ""))
                }
                start += 1
            }
        }
        return result
    }

    private static func longestWord(in lookup: String) -> String {
        var longest: String = ""
        var word: String = ""
        for character in lookup {
            if isInAName(character) {
                word.append(character)
            } else {
                word = ""
            }
            if word.count > longest.count {
                longest = word
            }
        }
        return longest
    }

    private static func isSpelled(_ wanted: [Character], at start: Int, in code: [CodeCharacter]) -> Bool {
        for offset in 0..<wanted.count {
            if code[start + offset].character != wanted[offset] {
                return false
            }
        }
        return true
    }

    /// Whether what was found is the whole name, not a piece of a longer one.
    private static func standsAlone(_ lookup: String, from start: Int, length: Int, in code: [CodeCharacter]) -> Bool {
        let first: CodeCharacter = code[start]
        if start > 0 {
            let before: Character = code[start - 1].character
            if isInAName(first.character) && !first.followsASpace && isInAName(before) {
                return false
            }
            if lookup == standardByItself && !isReadByItself(at: start, in: code) {
                return false
            }
        }
        let end: Int = start + length
        if end < code.count && !lookupsThatStartAName.contains(lookup) && isInAName(code[end - 1].character) {
            let after: CodeCharacter = code[end]
            if !after.followsASpace && isInAName(after.character) {
                return false
            }
        }
        return true
    }

    /// Whether a member's dot has no value or type before it. After a name
    /// and a space it does only when that name is a Swift word, as in
    /// `return .standard`.
    private static func isReadByItself(at start: Int, in code: [CodeCharacter]) -> Bool {
        let before: Character = code[start - 1].character
        if before == ")" || before == "]" || before == "?" || before == "!" || before == "\"" {
            return before == "?" && code[start].followsASpace
        }
        if !isInAName(before) {
            return true
        }
        var name: String = ""
        var index: Int = start - 1
        while index >= 0 && isInAName(code[index].character) {
            name = String(code[index].character) + name
            if code[index].followsASpace {
                break
            }
            index -= 1
        }
        return ["return", "in", "else", "try", "await"].contains(name)
    }

    /// The line of every `.suite(name:` whose name is not one
    /// `TestDefaults.makeStoreName()` gave: the call itself, or a variable
    /// every value of which, in this file, is that call or the empty text a
    /// property starts with.
    static func suitesNamedByHand(in contents: String) -> [Int] {
        var codeLines: [String] = []
        for rawLine in contents.components(separatedBy: "\n") {
            codeLines.append(RealHomeTripwireTests.codePart(of: rawLine))
        }
        let makers: [String] = ["TestDefaults.makeStoreName()", "makeStoreName()"]
        var result: [Int] = []
        for hit in storeHits(of: ["suite(name:"], in: contents) {
            let line: String = codeLines[hit.lineNumber - 1]
            guard let call = line.range(of: "suite(name:") else {
                // Broken over lines, so it cannot be followed.
                result.append(hit.lineNumber)
                continue
            }
            let argument: String = line[call.upperBound...].trimmingCharacters(in: .whitespaces)
            var isFromTheHelper: Bool = false
            for maker in makers {
                if argument.hasPrefix(maker) {
                    isFromTheHelper = true
                }
            }
            if !isFromTheHelper {
                var name: String = ""
                for character in argument {
                    if !isInAName(character) {
                        break
                    }
                    name.append(character)
                }
                let isAVariable: Bool = argument == name || argument.hasPrefix(name + ")") || argument.hasPrefix(name + ",")
                isFromTheHelper = isAVariable && everyValue(of: name, in: codeLines, isOneOf: makers)
            }
            if !isFromTheHelper {
                result.append(hit.lineNumber)
            }
        }
        return result
    }

    /// Whether a variable is given a value in these lines, and only ever one
    /// of `makers` (or the empty text).
    private static func everyValue(of name: String, in codeLines: [String], isOneOf makers: [String]) -> Bool {
        var wasGivenOne: Bool = false
        for line in codeLines {
            for spelling in [name + " = ", name + ": String = "] {
                guard let assignment = line.range(of: spelling) else {
                    continue
                }
                if assignment.lowerBound > line.startIndex && isInAName(line[line.index(before: assignment.lowerBound)]) {
                    continue
                }
                let value: String = String(line[assignment.upperBound...])
                if value == "\"\"" {
                    continue
                }
                if !makers.contains(value) {
                    return false
                }
                wasGivenOne = true
            }
        }
        return wasGivenOne
    }

    /// Whether a line changes a store held as `defaults` or `store`, the two
    /// names these files give one.
    private static func makesAChange(_ code: String) -> Bool {
        for change in ["defaults.set(", "defaults.removeObject(", "store.set(", "store.removeObject("] {
            if code.contains(change) {
                return true
            }
        }
        return false
    }

    /// Every line that changes a store, counted, and those with no
    /// refusal between them and the start of their function.
    static func changesToAStore(in contents: String) -> (count: Int, unguarded: [Int]) {
        var isGuarded: Bool = false
        var count: Int = 0
        var unguarded: [Int] = []
        var lineNumber: Int = 0
        for rawLine in contents.components(separatedBy: "\n") {
            lineNumber += 1
            let code: String = RealHomeTripwireTests.codePart(of: rawLine)
            if code.contains("func ") || code.contains("didSet {") || code.contains("init(") {
                isGuarded = false
            }
            if code.contains("PlantoirDefaults.mayChange(") || code.contains("canRemember {") {
                isGuarded = true
            }
            if makesAChange(code) {
                count += 1
                if !isGuarded {
                    unguarded.append(lineNumber)
                }
            }
        }
        return (count: count, unguarded: unguarded)
    }

    /// The line numbers of every `AppStorage(` whose argument list — read
    /// across lines to the matching `)` — has no `store:`. Comments are
    /// skipped; a parenthesis inside a string literal is counted, which can
    /// only make the list longer, and that reads as a failure rather than a
    /// pass — the safe way round.
    static func appStorageWithoutAStore(in contents: String) -> [Int] {
        var codeLines: [String] = []
        for rawLine in contents.components(separatedBy: "\n") {
            codeLines.append(RealHomeTripwireTests.codePart(of: rawLine))
        }
        var result: [Int] = []
        var index: Int = 0
        while index < codeLines.count {
            let line: String = codeLines[index]
            if let start = line.range(of: "AppStorage(") {
                var arguments: String = ""
                var depth: Int = 0
                var lineIndex: Int = index
                var text: Substring = line[start.upperBound...]
                depth = 1
                var finished: Bool = false
                while !finished {
                    for character in text {
                        if character == "(" {
                            depth += 1
                        } else if character == ")" {
                            depth -= 1
                            if depth == 0 {
                                finished = true
                                break
                            }
                        }
                        arguments.append(character)
                    }
                    if finished {
                        break
                    }
                    lineIndex += 1
                    if lineIndex >= codeLines.count {
                        break
                    }
                    arguments.append(" ")
                    text = codeLines[lineIndex][...]
                }
                if !arguments.contains("store:") {
                    result.append(index + 1)
                }
            }
            index += 1
        }
        return result
    }
}
