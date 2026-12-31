import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Every sheet `help/outline.json` gives a Help page has one round Help
/// button at the lower left, level with its buttons, and it opens that page
/// (#886). The outline's `opensFrom` lines are the one list both apps read:
/// a line added there for a sheet fails here until the sheet has its button.
///
/// Every `NSAlert` it gives a page (the "alert:" lines) has the system's own
/// Help button, which opens that page too.
@MainActor
final class DialogHelpButtonTests: XCTestCase {

    // MARK: - Types

    /// Where a sheet draws its Help button.
    struct Place {

        // MARK: - Stored properties

        /// The file, inside `Views`.
        let file: String

        /// The view, or the function, that draws the sheet's buttons.
        let view: String

        /// What is written between the button's brackets.
        let page: String
    }

    /// A sheet shown in a window of its own, and what was read there.
    struct ShownSheet {

        // MARK: - Stored properties

        let read: AccessibilityTree
        let helpButtons: [AccessibilityTree.Element]
        let frame: CGRect
        let pagesAskedFor: [String]
    }

    // MARK: - Stored properties

    static let verbs: String = "Section/SectionVerbSheet.swift"
    static let steps: String = "Planning/PlanShareSteps.swift"
    static let credentials: String = "Console/CredentialRequestSheet.swift"

    /// Each view that draws a Help button, once for each time it is written.
    static let places: [Place] = [
        Place(file: "AgentGuidanceSheet.swift", view: "AgentGuidanceSheet", page: ".reviseWith"),
        Place(file: "AllBackupsView.swift", view: "AllBackupsView", page: ".backups"),
        Place(file: credentials, view: "CredentialRequestSheet", page: "pageOfHelp"),
        Place(file: "Console/WebsiteAddressQuestionSheet.swift", view: "WebsiteAddressQuestionSheet", page: ".siteAddress"),
        Place(file: "Backups/PicturesMissingSheet.swift", view: "PicturesMissingSheet", page: ".backups"),
        Place(file: "CopyPage/CopyPageSheet.swift", view: "CopyPageSheet", page: ".copyAPage"),
        Place(file: "CourseSettings/SpecialFoldersHelpView.swift", view: "SpecialFoldersHelpView", page: ".specialFolders"),
        Place(file: "CourseSettings/StringListEditorView.swift", view: "StringListEditorView", page: ".courseFolders"),
        Place(file: "CourseSettings/UnitWordRenameSheet.swift", view: "UnitWordRenameSheet", page: ".unitWord"),
        Place(file: "Helpers/FactsQuestionSheet.swift", view: "FactsQuestionSheet", page: "helpPage"),
        Place(file: "ObsidianWaitingSheet.swift", view: "ObsidianWaitingSheet", page: ".writeInObsidian"),
        Place(file: "Planning/PlanShareFilesStep.swift", view: "PlanShareFilesStep", page: ".sharePlan"),
        Place(file: "Planning/PlanShareAnswerSteps.swift", view: "PlanShareLastNameStep", page: ".sharePlan"),
        Place(file: "Planning/PlanShareAnswerSteps.swift", view: "PlanShareUsernameAndPasswordStep", page: ".sharePlan"),
        Place(file: steps, view: "PlanShareWorkingStep", page: ".sharePlan"),
        Place(file: steps, view: "PlanShareCredentialStep", page: ".sharePlan"),
        Place(file: steps, view: "PlanSharePlainQuestionStep", page: ".sharePlan"),
        Place(file: steps, view: "PlanShareQuestionStep", page: ".sharePlan"),
        Place(file: steps, view: "PlanShareResultStep", page: ".sharePlan"),
        Place(file: "Section/CourseFolderNotOpenedSheet.swift", view: "CourseFolderNotOpenedSheet", page: ".deployFailed"),
        Place(file: "Section/LinksChecklistSheet.swift", view: "LinksChecklistSheet", page: ".linksChecklist"),
        Place(file: "Section/ScheduleDeploySheet.swift", view: "ScheduleDeploySheet", page: ".scheduleDeploy"),
        Place(file: "Section/SectionScheduleSheet.swift", view: "SectionScheduleSheet", page: ".classDates"),
        Place(file: "Section/SectionScheduleSheet.swift", view: "SectionScheduleCourseMissingView", page: ".classDates"),
        Place(file: verbs, view: "SectionVerbSheet", page: "model.kind.helpPage"),
        Place(file: "Section/StartOfYearSheet.swift", view: "StartOfYearSheet", page: ".startOfYear"),
        Place(file: "Section/VersionsKeptSheet.swift", view: "VersionsKeptSheet", page: ".undo"),
        Place(file: "Settings/OtherAssistantsSettingsView.swift", view: "AssistantSetUpSheet", page: ".setUpAssistant"),
        Place(file: "Wizard/AddSectionSheet.swift", view: "AddSectionSheet", page: ".addSection"),
        // Its five stages, one on screen at a time.
        Place(file: "Wizard/ImportCoursesForReferenceSheet.swift", view: "ImportCoursesForReferenceSheet", page: ".importForReference"),
        Place(file: "Wizard/ImportCoursesForReferenceSheet.swift", view: "ImportCoursesForReferenceSheet", page: ".importForReference"),
        Place(file: "Wizard/ImportCoursesForReferenceSheet.swift", view: "ImportCoursesForReferenceSheet", page: ".importForReference"),
        Place(file: "Wizard/ImportCoursesForReferenceSheet.swift", view: "ImportCoursesForReferenceSheet", page: ".importForReference"),
        Place(file: "Wizard/ImportCoursesForReferenceSheet.swift", view: "ImportCoursesForReferenceSheet", page: ".importForReference"),
        Place(file: "Wizard/KeepACopyForReferenceSheet.swift", view: "KeepACopyForReferenceSheet", page: ".keepForReference"),
        Place(
            file: "Wizard/NewCourseWizardView.swift", view: "NewCourseWizardView",
            page: "cameForReference ? .importForReference : .newCourse"
        ),
        Place(file: "Wizard/ReferenceGroupNameSheet.swift", view: "ReferenceGroupNameSheet", page: ".referenceGroups"),
        Place(file: "Wizard/SetSchoolYearSheet.swift", view: "SetSchoolYearSheet", page: ".schoolYear"),
    ]

    /// The view and the page behind each of the outline's "sheet:" lines.
    static let sheetOfLine: [String: (view: String, page: DialogHelpPage)] = [
        "sheet: CredentialRequestSheet (cloudflareToken)": ("CredentialRequestSheet", .cloudflare),
        "sheet: CredentialRequestSheet (cloudflareAccountID)": ("CredentialRequestSheet", .cloudflare),
        "sheet: CredentialRequestSheet (cloudflareAccountIDHelp)": ("CredentialRequestSheet", .cloudflare),
        "sheet: DeployingSettingsView's account help (CredentialRequestSheet)": ("CredentialRequestSheet", .cloudflare),
        "sheet: CredentialRequestSheet (netlifyToken)": ("CredentialRequestSheet", .netlify),
        "sheet: CredentialRequestSheet (teacherSurname)": ("CredentialRequestSheet", .siteAddress),
        "sheet: CredentialRequestSheet (siteName)": ("WebsiteAddressQuestionSheet", .siteAddress),
        "sheet: CredentialRequestSheet (siteNameConflict)": ("WebsiteAddressQuestionSheet", .siteAddress),
        "sheet: CredentialRequestSheet (repositoryNameConflict)": ("CredentialRequestSheet", .siteAddress),
        "sheet: the Change Token sheet's Help button (DeployTokenWording.helpAnchor)": ("CredentialRequestSheet", .deployTokens),
        "sheet: SectionVerbSheet (.addClass: the ways, then the answer or the copy's plan)": ("SectionVerbSheet", .addNextClass),
        "sheet: SectionVerbSheet (.publishPages)": ("SectionVerbSheet", .publishPages),
        "sheet: SectionVerbSheet (.hidePages)": ("SectionVerbSheet", .publishPages),
        "sheet: SectionVerbSheet (.publishClass)": ("SectionVerbSheet", .publishClassForDate),
        "sheet: SectionVerbSheet (.result after a refused Rebuild Preview)": ("SectionVerbSheet", .preview),
        "sheet: SectionVerbSheet (.laterClassesAtDeploy)": ("SectionVerbSheet", .laterClasses),
        "sheet: SectionVerbSheet (.classDates)": ("SectionScheduleSheet", .classDates),
        "sheet: SectionVerbSheet (.reDateClasses)": ("SectionVerbSheet", .reDate),
        "sheet: SectionVerbSheet (.makeRoom)": ("SectionVerbSheet", .makeRoom),
        "sheet: SectionVerbSheet (.rollOver)": ("SectionVerbSheet", .rollOver),
        "sheet: LinksChecklistSheet (from the section window)": ("LinksChecklistSheet", .linksChecklist),
        "sheet: LinksChecklistSheet (from the menu)": ("LinksChecklistSheet", .linksChecklist),
        "sheet: ScheduleDeploySheet": ("ScheduleDeploySheet", .scheduleDeploy),
        "sheet: SectionScheduleSheet": ("SectionScheduleSheet", .classDates),
        "sheet: SectionScheduleCourseMissingView": ("SectionScheduleCourseMissingView", .classDates),
        "sheet: StartOfYearSheet": ("StartOfYearSheet", .startOfYear),
        "sheet: NewCourseWizardView (a new course or club)": ("NewCourseWizardView", .newCourse),
        "sheet: NewCourseWizardView (started for reference, #572a)": ("NewCourseWizardView", .importForReference),
        "sheet: AddSectionSheet": ("AddSectionSheet", .addSection),
        "sheet: StringListEditorView renameSheet": ("StringListEditorView", .courseFolders),
        "sheet: SpecialFoldersHelpView": ("SpecialFoldersHelpView", .specialFolders),
        "sheet: UnitWordRenameSheet": ("UnitWordRenameSheet", .unitWord),
        "sheet: KeepACopyForReferenceSheet": ("KeepACopyForReferenceSheet", .keepForReference),
        "sheet: SetSchoolYearSheet": ("SetSchoolYearSheet", .schoolYear),
        "sheet: ImportCoursesForReferenceSheet": ("ImportCoursesForReferenceSheet", .importForReference),
        "sheet: CopyPageSheet": ("CopyPageSheet", .copyAPage),
        "sheet: ReferenceGroupNameSheet (make)": ("ReferenceGroupNameSheet", .referenceGroups),
        "sheet: ReferenceGroupNameSheet (rename)": ("ReferenceGroupNameSheet", .referenceGroups),
        "sheet: FactsQuestionSheet (the name is taken)": ("FactsQuestionSheet", .replaceReferenceCourse),
        "sheet: AllBackupsView": ("AllBackupsView", .backups),
        "sheet: the set-up sheet (#855)": ("AssistantSetUpSheet", .setUpAssistant),
        "sheet: AgentGuidanceSheet": ("AgentGuidanceSheet", .reviseWith),
        "sheet: PlanShareSheet": ("PlanShareSheet", .sharePlan),
        "sheet: FactsQuestionSheet (restoring a backup)": ("FactsQuestionSheet", .backups),
        "sheet: FactsQuestionSheet (a new token and the class websites)": ("FactsQuestionSheet", .deployTokens),
        "sheet: FactsQuestionSheet (removing a token)": ("FactsQuestionSheet", .deployTokens),
        "sheet: FactsQuestionSheet (removing an outside assistant)": ("FactsQuestionSheet", .setUpAssistant),
        "sheet: FactsQuestionSheet (removing a local assistant)": ("FactsQuestionSheet", .localAssistant),
        "sheet: FactsQuestionSheet (stopping a share)": ("FactsQuestionSheet", .sharePlan),
        "sheet: PicturesMissingSheet": ("PicturesMissingSheet", .backups),
        "sheet: CourseFolderNotOpenedSheet": ("CourseFolderNotOpenedSheet", .deployFailed),
        "sheet: VersionsKeptSheet": ("VersionsKeptSheet", .undo),
        "sheet: ObsidianWaitingSheet": ("ObsidianWaitingSheet", .writeInObsidian),
    ]

    /// Each question asked with `FactsQuestionSheet`: its file, its
    /// identifier as it is written there, its line in the outline, and the
    /// page it is given; no line and no page for one Help has no page about.
    static let questions: [(file: String, identifier: String, line: String?, page: String?)] = [
        (
            "SidebarView.swift", "\"restoreBackup\"",
            "sheet: FactsQuestionSheet (restoring a backup)", ".backups"
        ),
        (
            "Settings/DeployTokenRows.swift", "\"\\(panel.destination.rawValue)TokenWebsites\"",
            "sheet: FactsQuestionSheet (a new token and the class websites)", ".deployTokens"
        ),
        (
            "Settings/DeployTokenRows.swift", "\"\\(panel.destination.rawValue)RemoveToken\"",
            "sheet: FactsQuestionSheet (removing a token)", ".deployTokens"
        ),
        (
            "Settings/OtherAssistantsSettingsView.swift", "\"otherAssistantRemove\"",
            "sheet: FactsQuestionSheet (removing an outside assistant)", ".setUpAssistant"
        ),
        (
            "Settings/AssistantSettingsView.swift", "\"assistantRemove\"",
            "sheet: FactsQuestionSheet (removing a local assistant)", ".localAssistant"
        ),
        (
            "Planning/PlanShareBar.swift", "\"planShareStop\"",
            "sheet: FactsQuestionSheet (stopping a share)", ".sharePlan"
        ),
        (
            "Wizard/ReplaceReferenceCourseAlert.swift", "\"replaceReferenceCourse\"",
            "sheet: FactsQuestionSheet (the name is taken)", ".replaceReferenceCourse"
        ),
        // No page of Help is about websites left behind at Roll Over.
        ("Section/DeleteAnOldWebsiteSheet.swift", "\"deleteOldWebsite\"", nil, nil),
    ]

    /// The views that draw one step of a sheet, and the sheet.
    static let sheetOfStep: [String: String] = [
        "PlanShareFilesStep": "PlanShareSheet",
        "PlanShareLastNameStep": "PlanShareSheet",
        "PlanShareUsernameAndPasswordStep": "PlanShareSheet",
        "PlanShareWorkingStep": "PlanShareSheet",
        "PlanShareCredentialStep": "PlanShareSheet",
        "PlanSharePlainQuestionStep": "PlanShareSheet",
        "PlanShareQuestionStep": "PlanShareSheet",
        "PlanShareResultStep": "PlanShareSheet",
    ]

    /// The files that write the system's Help button themselves: the one for
    /// sheets, and the one for the panes of Settings.
    static let filesWithTheSystemsButton: [String] = ["DialogHelpButton.swift", "SettingsHelpButton.swift"]

    /// The outline's sheets the Mac does not have, and why.
    static let noSheetHere: [String: String] = [
        "sheet: SectionVerbSheet (.result after Undo Last Change)": "Edit > Undo took its place",
        "sheet: its credential sheet (#669)": "the sheet is there, and its page is not written yet",
    ]

    // MARK: - Functions

    /// The outline's "sheet:" lines, each with its page's id.
    static func sheetLines() throws -> [String: String] {
        return try outlineLines(startingWith: "sheet: ")
    }

    /// The outline's lines that start with `kind`, each with its page's id.
    static func outlineLines(startingWith kind: String) throws -> [String: String] {
        let data: Data = try Data(
            contentsOf: SettingsHelpButtonTests.repositoryRoot().appendingPathComponent("help/outline.json")
        )
        let outline: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        var found: [String: String] = [:]
        for section in try XCTUnwrap(outline["sections"] as? [[String: Any]]) {
            for page in try XCTUnwrap(section["pages"] as? [[String: Any]]) {
                let lines: [String] = page["opensFrom"] as? [String] ?? []
                for line in lines {
                    if !line.hasPrefix(kind) {
                        continue
                    }
                    XCTAssertNil(found[line], "the outline gives \(line) two pages")
                    found[line] = try XCTUnwrap(page["id"] as? String)
                }
            }
        }
        return found
    }

    static func source(_ file: String) throws -> String {
        return try String(contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent(file), encoding: .utf8)
    }

    /// The code of the view `name`, its comments left out: from its
    /// declaration to the end of it, a brace at the edge of the page.
    static func code(of name: String, in source: String) -> String {
        let code: String = TextFieldStyleScanTests.codeWithoutComments(source)
        guard let start = code.range(of: "struct \(name): View {") else {
            return ""
        }
        let rest: String = String(code[start.upperBound...])
        guard let end = rest.range(of: "\n}") else {
            return rest
        }
        return String(rest[rest.startIndex..<end.lowerBound])
    }

    /// The lines of `code` that say something, without their indents.
    static func lines(of code: String) -> [String] {
        var lines: [String] = []
        for line in code.components(separatedBy: "\n") {
            let trimmed: String = line.trimmingCharacters(in: .whitespaces)
            if !trimmed.isEmpty {
                lines.append(trimmed)
            }
        }
        return lines
    }

    /// The sheet a view draws its Help button on: its own, or the one it is a
    /// step of.
    static func sheet(drawnBy view: String) -> String {
        return sheetOfStep[view] ?? view
    }

    static func timesSaid(_ text: String, in code: String) -> Int {
        return code.components(separatedBy: text).count - 1
    }

    /// Shows `sheet` off screen, reads its Help buttons, and presses them.
    func show(_ sheet: some View, width: CGFloat, height: CGFloat = 640) throws -> ShownSheet {
        let askedFor: HelpPagesAskedFor = HelpPagesAskedFor()
        let shown: some View = sheet
            .environment(\.helpPagesAskedFor, askedFor)
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("shownSheet")
        let host: TableHost = TableHost(shown, size: NSSize(width: width, height: height))
        defer {
            host.close()
        }
        let title: String = "dialog-help-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let read: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(read.foundTheWindow, "the hosted window is not in the accessibility tree")
        _ = AccessibilityTree.press(identifiedAs: DialogHelpButton.identifier, inWindowTitled: title)
        host.pump(0.2)
        return ShownSheet(
            read: read,
            helpButtons: read.elements(identifiedAs: DialogHelpButton.identifier),
            frame: try XCTUnwrap(read.element(identifiedAs: "shownSheet")).frame,
            pagesAskedFor: askedFor.ids
        )
    }

    /// Fails unless the sheet has one Help button, whole and at its lower
    /// left, level with `button` and before it, named once, that opens `page`
    /// when it is pressed as VoiceOver and Full Keyboard Access press it.
    func assertHelp(
        in shown: ShownSheet, opens page: DialogHelpPage, levelWith button: AccessibilityTree.Element?, _ what: String
    ) throws {
        XCTAssertEqual(shown.helpButtons.count, 1, "\(what) does not have one Help button")
        let help: AccessibilityTree.Element = try XCTUnwrap(shown.helpButtons.first)
        let other: AccessibilityTree.Element = try XCTUnwrap(button, "\(what): the button it is level with was not found")
        print("DialogHelpButtonTests: \(what), Help at \(help.frame) in \(shown.frame), \(other.names) at \(other.frame), named \(help.names)")
        XCTAssertEqual(help.role, "AXButton", what)
        XCTAssertTrue(help.actions.contains("AXPress"), "\(what): Help cannot be pressed without a pointer")
        for fault in shown.read.controlsNotNamedOnce() {
            XCTAssertFalse(fault.contains("id=[\(DialogHelpButton.identifier)]"), "\(what): \(fault)")
        }
        XCTAssertTrue(shown.frame.contains(help.frame), "\(what): Help is not whole")
        XCTAssertLessThan(help.frame.minX - shown.frame.minX, 40, "\(what): Help is not at the left")
        XCTAssertLessThan(shown.frame.maxY - help.frame.maxY, 40, "\(what): Help is not at the foot")
        XCTAssertLessThan(help.frame.maxX, other.frame.minX, "\(what): Help is not before the other buttons")
        XCTAssertEqual(help.frame.midY, other.frame.midY, accuracy: 2, "\(what): Help is not level with the other buttons")
        XCTAssertEqual(shown.pagesAskedFor, [page.rawValue], what)
    }

    /// The button of the sheet named `name`.
    func button(named name: String, in shown: ShownSheet) -> AccessibilityTree.Element? {
        for button in shown.read.elements(withRole: "AXButton") {
            if button.names == [name] {
                return button
            }
        }
        return nil
    }

    // MARK: - Tests: the outline's list

    /// Every sheet the outline names is known here with the page the outline
    /// gives it, and draws a Help button; and nothing is listed here that the
    /// outline does not name.
    func testEverySheetTheOutlineNamesHasItsHelpButton() throws {
        let outline: [String: String] = try DialogHelpButtonTests.sheetLines()
        XCTAssertGreaterThan(outline.count, 40, "the outline was not read")
        for (line, page) in outline {
            if DialogHelpButtonTests.noSheetHere[line] != nil {
                continue
            }
            guard let known = DialogHelpButtonTests.sheetOfLine[line] else {
                XCTFail("the outline gives \(line) the page \(page): give that sheet a Help button, and a line here")
                continue
            }
            XCTAssertEqual(known.page.rawValue, page, line)
            var drawsHelp: Bool = false
            for place in DialogHelpButtonTests.places {
                if DialogHelpButtonTests.sheet(drawnBy: place.view) == known.view {
                    drawsHelp = true
                }
            }
            XCTAssertTrue(drawsHelp, "\(line): \(known.view) draws no Help button")
        }
        for line in DialogHelpButtonTests.sheetOfLine.keys {
            XCTAssertNotNil(outline[line], "the outline no longer has \(line)")
        }
        for line in DialogHelpButtonTests.noSheetHere.keys {
            XCTAssertNotNil(outline[line], "the outline no longer has \(line)")
        }
        XCTAssertEqual(
            DialogHelpPage.forCredential(named: "githubToken") != nil, SettingsHelpButtonTests.isWritten("github-pages"),
            "the GitHub token's sheet gets its Help button with its page"
        )
    }

    /// Every page a button can open is in the outline, and is written.
    func testEveryPageAButtonOpensIsWritten() throws {
        var pagesGiven: Set<String> = []
        for kind in ["sheet: ", "alert: "] {
            for page in try DialogHelpButtonTests.outlineLines(startingWith: kind).values {
                pagesGiven.insert(page)
            }
        }
        for page in DialogHelpPage.allCases {
            XCTAssertTrue(pagesGiven.contains(page.rawValue), "the outline gives no sheet or alert the page \(page.rawValue)")
            XCTAssertTrue(SettingsHelpButtonTests.isWritten(page.rawValue), "\(page.rawValue) is not written")
        }
    }

    /// Each place writes its button with its own page, as the first thing in
    /// its row of buttons; and no other view draws one.
    func testEachHelpButtonLeadsItsSheetsRowOfButtons() throws {
        var expected: [String: Int] = [:]
        for place in DialogHelpButtonTests.places {
            let key: String = "\(place.file)|\(place.view)|\(place.page)"
            expected[key] = (expected[key] ?? 0) + 1
        }
        for (key, times) in expected {
            let parts: [String] = key.components(separatedBy: "|")
            let code: String = DialogHelpButtonTests.code(of: parts[1], in: try DialogHelpButtonTests.source(parts[0]))
            let call: String = "DialogHelpButton(\(parts[2]))"
            XCTAssertEqual(DialogHelpButtonTests.timesSaid(call, in: code), times, "\(parts[1]): \(call)")
            let lines: [String] = DialogHelpButtonTests.lines(of: code)
            for (index, line) in lines.enumerated() {
                if line != call {
                    continue
                }
                var before: String = lines[index - 1]
                if before.hasPrefix("if let ") {
                    before = lines[index - 2]
                }
                XCTAssertTrue(before.hasPrefix("HStack"), "\(parts[1]): Help does not lead its row, \(before) does")
            }
        }
        var drawn: Int = 0
        for file in UserFacingLabelWordsTests.swiftFiles(under: TextFieldStyleScanTests.viewsURL()) {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            drawn += DialogHelpButtonTests.timesSaid("DialogHelpButton(", in: code)
        }
        XCTAssertEqual(drawn, DialogHelpButtonTests.places.count, "a Help button is drawn somewhere this list does not name")
    }

    /// A view that draws a Help button is a sheet the outline names, or a
    /// step of one: a new sheet needs its line in the outline first, which
    /// gives the Windows app its button too.
    func testEveryHelpButtonIsOnASheetTheOutlineNames() {
        var named: Set<String> = []
        for known in DialogHelpButtonTests.sheetOfLine.values {
            named.insert(known.view)
        }
        for place in DialogHelpButtonTests.places {
            let sheet: String = DialogHelpButtonTests.sheet(drawnBy: place.view)
            XCTAssertTrue(named.contains(sheet), "\(place.view) has a Help button and no line in the outline")
        }
    }

    /// The system's button is written in two files only, so no sheet can have
    /// a Help button of its own that the lists here do not see.
    func testTheSystemsHelpButtonIsWrittenInTwoFilesOnly() throws {
        var files: [String] = []
        let app: URL = TextFieldStyleScanTests.viewsURL().deletingLastPathComponent()
        for file in UserFacingLabelWordsTests.swiftFiles(under: app) {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            var times: Int = DialogHelpButtonTests.timesSaid("HelpLink", in: code)
            while times > 0 {
                files.append(file.lastPathComponent)
                times -= 1
            }
        }
        files.sort()
        XCTAssertEqual(files, DialogHelpButtonTests.filesWithTheSystemsButton, "use DialogHelpButton in a sheet")
    }

    // MARK: - Tests: the system alerts

    /// Each alert the outline names, as the app makes it, by its line there.
    static func alerts() -> [String: NSAlert] {
        let closingObsidian: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: UndoObsidianHold.Question.undoNewCourse, from: "/scratch/courses/TST1O",
            after: UndoObsidianHold.FolderAfter.takenOut, openVaultPaths: ["/scratch/courses/TST1O"]
        )
        return [
            "alert: the update held notice (NSAlert, AppUpdates.showHeldNotice)":
                AppUpdates.shared.heldAlert(work: "deploying EXC2O Section 1"),
            "alert: needs an administrator (NSAlert, AppUpdates.showNeedsAdministrator)": AppUpdates.needsAdministratorAlert(),
            "alert: the quit question (NSAlert, AppDelegate)": AppDelegate.quitAlert(about: "deploying EXC2O Section 1"),
            "alert: what to include (NSAlert, ProblemReportCommands.askWhatToInclude)":
                ProblemReportPresenter.whatToIncludeAlert(after: nil),
            "alert: nothing to report yet (NSAlert)": ProblemReportPresenter.nothingYetAlert(),
            "alert: the report could not be saved (NSAlert)": ProblemReportPresenter.couldNotSaveAlert(),
            "alert: the report is saved (NSAlert, ProblemReportCommands.showSaved)":
                ProblemReportPresenter.savedAlert(URL(fileURLWithPath: "/x/Report.zip")),
            "alert: delete the new website too (NSAlert, EditUndoCommandsModel.newWebsiteQuestion)":
                EditUndoCommandsModel.newWebsiteQuestion(title: "Title", message: "Message"),
            "alert: the new website was not deleted (NSAlert, EditUndoCommandsModel.showTheNewWebsiteWasNotDeleted)":
                EditUndoCommandsModel.newWebsiteWasNotDeletedAlert(title: "Title", message: "Message"),
            "alert: close Obsidian before Undo or Redo (NSAlert, EditUndoCommandsModel.askToCloseObsidian)":
                EditUndoCommandsModel.closeObsidianQuestion(closingObsidian, .backward),
            "alert: Undo or Redo could not go ahead (NSAlert, EditUndoCommandsModel.sayOnce)":
                EditUndoCommandsModel.couldNotGoAheadAlert(title: "Title", message: "Message"),
        ]
    }

    /// The system's Help buttons in `view` and everything inside it.
    static func helpButtons(in view: NSView?) -> [NSButton] {
        guard let view else {
            return []
        }
        var found: [NSButton] = []
        if let button = view as? NSButton, button.bezelStyle == NSButton.BezelStyle.helpButton {
            found.append(button)
        }
        for child in view.subviews {
            found.append(contentsOf: helpButtons(in: child))
        }
        return found
    }

    /// Every alert the outline names has one Help button to be seen, and
    /// pressing it opens the page the outline gives it. Nothing else holds
    /// the alert's delegate here, so one let go of too soon fails.
    func testEveryAlertTheOutlineNamesHasAHelpButtonThatOpensItsPage() throws {
        let outline: [String: String] = try DialogHelpButtonTests.outlineLines(startingWith: "alert: ")
        XCTAssertFalse(outline.isEmpty, "the outline was not read")
        let alerts: [String: NSAlert] = DialogHelpButtonTests.alerts()
        for line in alerts.keys {
            XCTAssertNotNil(outline[line], "the outline no longer has \(line)")
        }
        defer {
            AlertHelp.pagesAskedFor = nil
        }
        for (line, page) in outline {
            guard let alert = alerts[line] else {
                XCTFail("the outline gives \(line) the page \(page): give that alert its Help button, and a line here")
                continue
            }
            let askedFor: HelpPagesAskedFor = HelpPagesAskedFor()
            AlertHelp.pagesAskedFor = askedFor
            alert.layout()
            let buttons: [NSButton] = DialogHelpButtonTests.helpButtons(in: alert.window.contentView)
            XCTAssertEqual(buttons.count, 1, "\(line) does not have one Help button")
            guard let help = buttons.first else {
                continue
            }
            XCTAssertFalse(help.isHiddenOrHasHiddenAncestor, line)
            XCTAssertTrue(help.isEnabled, line)
            XCTAssertTrue(help.keyEquivalent.isEmpty, "\(line): Help takes a key")
            help.performClick(nil)
            XCTAssertEqual(askedFor.ids, [page], line)
        }
    }

    /// What puts each alert up shows the one that is made, and so tested,
    /// above.
    func testTheAlertsShownAreTheOnesWithAHelpButton() throws {
        let app: URL = TextFieldStyleScanTests.viewsURL().deletingLastPathComponent().appendingPathComponent("App")
        let shown: [(file: String, call: String)] = [
            ("AppUpdates.swift", "let alert: NSAlert = heldAlert(work: work)"),
            ("AppUpdates.swift", "AppUpdates.needsAdministratorAlert().runModal()"),
            ("AppDelegate.swift", "let alert: NSAlert = quitAlert(about: workUnderWay)"),
            ("ProblemReportCommands.swift", "let alert: NSAlert = whatToIncludeAlert(after: run)"),
            ("ProblemReportCommands.swift", "nothingYetAlert().runModal()"),
            ("ProblemReportCommands.swift", "couldNotSaveAlert().runModal()"),
            ("ProblemReportCommands.swift", "let alert: NSAlert = savedAlert(destination)"),
            ("EditUndoCommands.swift", "let alert: NSAlert = newWebsiteQuestion(title: title, message: message)"),
            ("EditUndoCommands.swift", "let alert: NSAlert = newWebsiteWasNotDeletedAlert(title: title, message: message)"),
            ("EditUndoCommands.swift", "let alert: NSAlert = closeObsidianQuestion(request, direction)"),
            ("EditUndoCommands.swift", "let alert: NSAlert = couldNotGoAheadAlert(title: title, message: message)"),
        ]
        for one in shown {
            let source: String = try String(contentsOf: app.appendingPathComponent(one.file), encoding: .utf8)
            let code: String = TextFieldStyleScanTests.codeWithoutComments(source)
            XCTAssertEqual(DialogHelpButtonTests.timesSaid(one.call, in: code), 1, "\(one.file): \(one.call)")
        }
    }

    /// The messages of the `NSAlert`s that have no Help button, and why.
    static let alertsWithoutHelp: [String: String] = [
        "keptPageIsGone": "no page of Help is about a kept page that is no longer there",
    ]

    /// Every `NSAlert` the app makes takes its Help button on the line after
    /// its look, or is named above; and there are as many with the button as
    /// the outline has "alert:" lines, so a new one needs its line there.
    func testEveryAlertTheAppMakesHasHelpOrAReasonForNone() throws {
        var withHelp: Int = 0
        var withoutHelp: [String] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: AlertLookTests.appFolder()) {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            let lines: [String] = TextFieldStyleScanTests.codeWithoutComments(source).components(separatedBy: "\n")
            for index in 0..<lines.count {
                if !AlertLookTests.makesAnNSAlert(lines[index]) {
                    continue
                }
                if index + 2 < lines.count && lines[index + 2].contains("alert.wearHelp(opening: ") {
                    withHelp += 1
                    continue
                }
                let place: String = file.lastPathComponent + ":" + String(index + 1)
                let messages: [String] = AlertLookTests.ids(in: lines, from: index + 1, call: ".wearLook(of: ")
                XCTAssertFalse(messages.isEmpty, "\(place) names no message")
                for message in messages {
                    XCTAssertNotNil(
                        DialogHelpButtonTests.alertsWithoutHelp[message],
                        "\(place) has no Help button: give it one and a line in the outline, or its reason here"
                    )
                    withoutHelp.append(message)
                }
            }
        }
        XCTAssertEqual(withHelp, try DialogHelpButtonTests.outlineLines(startingWith: "alert: ").count)
        XCTAssertEqual(withoutHelp.sorted(), DialogHelpButtonTests.alertsWithoutHelp.keys.sorted())
    }

    // MARK: - Tests: where the keyboard starts

    /// Whether the view that has the keyboard in `window` is a Help button.
    static func helpHasTheKeyboard(in window: NSWindow) -> Bool {
        guard let button = window.firstResponder as? NSButton else {
            return false
        }
        return button.bezelStyle == NSButton.BezelStyle.helpButton
    }

    /// With Keyboard Navigation on, a sheet with no box opens with the
    /// keyboard on one of its other buttons, or Space would open Help; and
    /// Tab still reaches Help.
    func testHelpIsNotWhereTheKeyboardStarts() throws {
        if !NSApp.isFullKeyboardAccessEnabled {
            throw XCTSkip("Keyboard Navigation is off on this Mac: no button takes the keyboard")
        }
        let folder: CourseFolderNotOpened = CourseFolderNotOpened(
            purpose: .deploy, course: "ICS3U", section: 1, folder: "Handouts/Labs"
        )
        let sheets: [(name: String, view: AnyView)] = [
            ("A question", AnyView(FactsQuestionSheet(
                question: DeployTokenWording.removeQuestion(destination: .netlify), identifier: "test",
                helpPage: .deployTokens, goAhead: {}, cancel: {}
            ))),
            ("The name is taken", AnyView(FactsQuestionSheet(
                question: QuestionKeysTests.replaceQuestion(), identifier: "test", otherGoAhead: {},
                helpPage: .replaceReferenceCourse, goAhead: {}, cancel: {}
            ))),
            ("Waiting for Obsidian", AnyView(ObsidianWaitingSheet(courseCode: "ICS3U", cancel: {}))),
            ("A folder that could not be opened", AnyView(CourseFolderNotOpenedSheet(
                found: folder, courseName: "ICS3U", courseDirectory: URL(fileURLWithPath: "/w/courses/ICS3U")
            ))),
            ("Class Dates", AnyView(SectionScheduleCourseMissingView(courseCode: "ICS3U"))),
        ]
        for sheet in sheets {
            let host: TableHost = TableHost(sheet.view, size: NSSize(width: 480, height: 500))
            defer {
                host.close()
            }
            if host.window.firstResponder === host.window {
                host.window.selectNextKeyView(nil)
                host.pump(0.2)
            }
            let start: String = String(describing: host.window.firstResponder)
            print("DialogHelpButtonTests: \(sheet.name), the keyboard starts at \(start)")
            XCTAssertFalse(host.window.firstResponder === host.window, "\(sheet.name): nothing has the keyboard")
            XCTAssertFalse(DialogHelpButtonTests.helpHasTheKeyboard(in: host.window), "\(sheet.name) opens on Help")
            var reached: Bool = false
            for _ in 0..<8 {
                host.window.selectNextKeyView(nil)
                host.pump(0.1)
                if DialogHelpButtonTests.helpHasTheKeyboard(in: host.window) {
                    reached = true
                    break
                }
            }
            XCTAssertTrue(reached, "\(sheet.name): Tab does not reach Help")
        }
    }

    // MARK: - Tests: the sheets that are several

    /// Each question a deploy asks opens the page about it, and one Help has
    /// no page about has no button.
    func testEachDeployQuestionOpensItsOwnPage() {
        let expected: [String: DialogHelpPage] = [
            "netlifyToken": .netlify,
            "cloudflareToken": .cloudflare,
            "cloudflareAccountID": .cloudflare,
            "cloudflareAccountIDHelp": .cloudflare,
            "teacherSurname": .siteAddress,
            "siteName": .siteAddress,
            "siteNameConflict": .siteAddress,
            "repositoryNameConflict": .siteAddress,
        ]
        for request in CredentialRequest.all {
            let sheet: CredentialRequestSheet = CredentialRequestSheet(request: request, onSend: { (_: String) in }, onCancel: {})
            XCTAssertEqual(sheet.pageOfHelp, expected[request.name], request.name)
        }
        let changing: CredentialRequestSheet = CredentialRequestSheet(
            request: CredentialRequest.netlifyToken, helpPage: .deployTokens, onSend: { (_: String) in }, onCancel: {}
        )
        XCTAssertEqual(changing.pageOfHelp, .deployTokens, "Settings' Change Token opens the page about changing one")
    }

    /// Settings' Change Token hands in the page about changing a token.
    func testChangeTokenHandsInItsOwnPage() throws {
        let rows: String = TextFieldStyleScanTests.codeWithoutComments(
            try DialogHelpButtonTests.source("Settings/DeployTokenRows.swift")
        )
        let handedIn: String = "keepsTheAnswer: true,\n                    helpPage: .deployTokens,"
        XCTAssertEqual(DialogHelpButtonTests.timesSaid(handedIn, in: rows), 1)
    }

    /// Each command of the Classes menu opens the page about it.
    func testEachCommandOpensItsOwnPage() {
        let expected: [(kind: SectionVerbSheetModel.Kind, page: DialogHelpPage)] = [
            (.publishPages, .publishPages),
            (.hidePages, .publishPages),
            (.publishClass, .publishClassForDate),
            (.reDateClasses, .reDate),
            (.makeRoom, .makeRoom),
            (.addClass, .addNextClass),
            (.rollOver, .rollOver),
            (.laterClassesAtDeploy, .laterClasses),
            (.classDates, .classDates),
            (.result, .preview),
        ]
        for one in expected {
            XCTAssertEqual(one.kind.helpPage, one.page, "\(one.kind)")
        }
    }

    // MARK: - Tests: the sheets as they are drawn

    /// The commonest shape: Cancel and the action at the right.
    func testASheetWithCancelAndAnActionHasHelpAtItsLowerLeft() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let addSection: ShownSheet = try show(AddSectionSheet(course: made.course, onAdd: { (_: Int) in }), width: 320)
        try assertHelp(in: addSection, opens: .addSection, levelWith: button(named: "Cancel", in: addSection), "Add Section")

        let token: ShownSheet = try show(
            CredentialRequestSheet(request: CredentialRequest.netlifyToken, onSend: { (_: String) in }, onCancel: {}), width: 460
        )
        try assertHelp(
            in: token, opens: .netlify, levelWith: token.read.element(identifiedAs: "credentialSendButton"), "Connect to Netlify"
        )
    }

    /// A sheet with one button, which closes it.
    func testASheetWithOneButtonHasHelpAtItsLowerLeft() throws {
        let missing: ShownSheet = try show(SectionScheduleCourseMissingView(courseCode: "ICS3U"), width: 420)
        try assertHelp(in: missing, opens: .classDates, levelWith: button(named: "OK", in: missing), "Class Dates")
    }

    /// The sheets that say how something ended, or that it is being waited
    /// for.
    func testASheetThatOnlySaysSomethingHasHelpAtItsLowerLeft() throws {
        let missing: ShownSheet = try show(
            PicturesMissingSheet(
                report: PicturesMissingReport(picturesInTheCourse: ["Media/a.png", "Media/b.png"], keptFiles: nil), close: {}
            ),
            width: SectionVerbSheet.width
        )
        // Help is in the corner, and Copy List is beside it.
        try assertHelp(
            in: missing, opens: .backups, levelWith: missing.read.element(identifiedAs: "picturesMissingCopyList"),
            "The missing pictures"
        )

        let folder: CourseFolderNotOpened = CourseFolderNotOpened(
            purpose: .deploy, course: "ICS3U", section: 1, folder: "Handouts/Labs"
        )
        let notOpened: ShownSheet = try show(
            CourseFolderNotOpenedSheet(found: folder, courseName: "ICS3U", courseDirectory: URL(fileURLWithPath: "/w/courses/ICS3U")),
            width: 460
        )
        try assertHelp(
            in: notOpened, opens: .deployFailed, levelWith: notOpened.read.element(identifiedAs: "folderNotOpenedShowInFinder"),
            "A folder that could not be opened"
        )

        var kept: [UndoKeptVersion] = []
        for page in 1...2 {
            kept.append(UndoKeptVersion(
                page: "Page \(page)", relativePath: "Page \(page).md", fileURL: URL(fileURLWithPath: "/x/Page \(page).md"),
                kept: URL(fileURLWithPath: "/x/Page \(page) (kept by Undo).md")
            ))
        }
        let versions: AnotherProgramChangedAPage = try XCTUnwrap(AnotherProgramChangedAPage(keptAfterAButton: kept))
        let versionsKept: ShownSheet = try show(VersionsKeptSheet(kept: versions, close: {}), width: SectionVerbSheet.width)
        try assertHelp(
            in: versionsKept, opens: .undo, levelWith: versionsKept.read.element(identifiedAs: "versionsKeptShowInFinder"),
            "The versions kept"
        )

        let waiting: ShownSheet = try show(ObsidianWaitingSheet(courseCode: "ICS3U", cancel: {}), width: 380)
        try assertHelp(
            in: waiting, opens: .writeInObsidian, levelWith: waiting.read.element(identifiedAs: "obsidianWaitingCancelButton"),
            "Waiting for Obsidian"
        )
    }

    /// The two questions with the longest buttons still show every word
    /// beside Help.
    func testTheLongestButtonsOfAQuestionAreWholeBesideHelp() throws {
        let restore: FactsQuestion = FactsQuestion(
            title: "Restore?", message: "", rows: [FactsQuestionRow(label: "Made", value: "Today")],
            action: OneSectionRestoreWording.restoreSectionButton(section: 12), cancel: "Cancel",
            otherAction: OneSectionRestoreWording.restoreWholeCourseButton
        )
        let websites: FactsQuestion = DeployTokenWording.sitesNotCheckedQuestion(places: ["EXC2O Section 1"], destination: .cloudflare)
        let asked: [(question: FactsQuestion, page: DialogHelpPage)] = [(restore, .backups), (websites, .deployTokens)]
        for one in asked {
            let shown: ShownSheet = try show(
                FactsQuestionSheet(
                    question: one.question, identifier: "test", otherGoAhead: {}, helpPage: one.page, goAhead: {}, cancel: {}
                ),
                width: FactsQuestionSheet.width
            )
            try assertHelp(
                in: shown, opens: one.page, levelWith: shown.read.element(identifiedAs: "testCancel"), one.question.title
            )
            for title in [one.question.cancel, one.question.otherAction ?? "", one.question.action] {
                let button: AccessibilityTree.Element = try XCTUnwrap(button(named: title, in: shown), title)
                let needed: NSButton = NSButton(title: title, target: nil, action: nil)
                needed.controlSize = .large
                print("DialogHelpButtonTests: \(title) is \(button.frame.width) wide and needs \(needed.fittingSize.width)")
                XCTAssertGreaterThanOrEqual(button.frame.width, needed.fittingSize.width - 2, "\(title) is cut off")
                XCTAssertTrue(shown.frame.contains(button.frame), "\(title) is not whole")
            }
        }
    }

    /// A command's sheet, whose row of buttons changes from step to step.
    func testACommandsSheetHasHelpAtItsLowerLeftAtEveryStep() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let model: SectionVerbSheetModel = PageTablesSheetTests.pickerModel(course: made.course, classes: 3, pages: 2)
        for stage in [SectionVerbSheetModel.Stage.choosing, .finished] {
            model.stage = stage
            let shown: ShownSheet = try show(SectionVerbSheet(model: model, pressDefault: {}, cancel: {}), width: 560)
            try assertHelp(
                in: shown, opens: .publishPages, levelWith: shown.read.element(identifiedAs: "sectionVerbSheetDefault"),
                "Publish Pages, \(stage)"
            )
        }
    }

    /// Roll Over's Cancel is at the left too: Help comes before it.
    func testHelpComesBeforeACancelAtTheLeft() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: made.course, sectionNumber: 1, title: "Roll Over", item: .rollOverToANewYear, stage: .planned
        )
        let shown: ShownSheet = try show(SectionVerbSheet(model: model, pressDefault: {}, cancel: {}), width: 560)
        try assertHelp(
            in: shown, opens: .rollOver, levelWith: shown.read.element(identifiedAs: "sectionVerbSheetCancel"), "Roll Over"
        )
    }

    /// A question's buttons fill its row: Help is before them, and a question
    /// with no page has none.
    func testAQuestionsButtonsMakeRoomForHelp() throws {
        for page in [DialogHelpPage.replaceReferenceCourse, nil] {
            let shown: ShownSheet = try show(
                FactsQuestionSheet(
                    question: QuestionKeysTests.replaceQuestion(), identifier: "test", otherGoAhead: {}, helpPage: page,
                    goAhead: {}, cancel: {}
                ),
                width: FactsQuestionSheet.width
            )
            guard let page else {
                XCTAssertEqual(shown.helpButtons.count, 0)
                continue
            }
            try assertHelp(
                in: shown, opens: page, levelWith: shown.read.element(identifiedAs: "testOtherGoAhead"), "The name is taken"
            )
        }
    }

    /// Every question the app asks hands in its own page, and no question is
    /// asked that is not listed here.
    func testEachQuestionHandsInItsOwnPage() throws {
        let outline: [String: String] = try DialogHelpButtonTests.sheetLines()
        for question in DialogHelpButtonTests.questions {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try DialogHelpButtonTests.source(question.file))
            let parts: [String] = code.components(separatedBy: "identifier: \(question.identifier),")
            XCTAssertEqual(parts.count, 2, "\(question.file): \(question.identifier)")
            // What the question is given, up to what its action does.
            let given: String = (parts.last ?? "").components(separatedBy: " goAhead: {").first ?? ""
            guard let page = question.page, let line = question.line else {
                XCTAssertFalse(given.contains("helpPage:"), "\(question.identifier) has a page: give it its line in the outline")
                continue
            }
            XCTAssertTrue(given.contains("helpPage: \(page),"), "\(question.identifier) does not hand in \(page)")
            XCTAssertNotNil(outline[line], "the outline no longer has \(line)")
            let known: DialogHelpPage = try XCTUnwrap(DialogHelpButtonTests.sheetOfLine[line]?.page, line)
            XCTAssertEqual(".\(known)", page, line)
        }
        var asked: Int = 0
        for file in UserFacingLabelWordsTests.swiftFiles(under: TextFieldStyleScanTests.viewsURL()) {
            if file.lastPathComponent == "FactsQuestionSheet.swift" {
                continue
            }
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            asked += DialogHelpButtonTests.timesSaid(" FactsQuestionSheet(", in: code)
        }
        XCTAssertEqual(asked, DialogHelpButtonTests.questions.count, "a question is asked that this list does not name")
    }

    /// The question is remade as it is presented (`init(answering:)`): its
    /// page goes with it, from the modifier that asks it.
    func testTheQuestionAboutATakenNameKeepsItsPageWhenItIsAsked() throws {
        let asked: FactsQuestionSheet = FactsQuestionSheet(
            question: QuestionKeysTests.replaceQuestion(), identifier: "test", otherGoAhead: {},
            helpPage: .replaceReferenceCourse, goAhead: {}, cancel: {}
        )
        XCTAssertEqual(FactsQuestionSheet(answering: asked, answered: .constant(false)).helpPage, .replaceReferenceCourse)
        let modifier: String = TextFieldStyleScanTests.codeWithoutComments(
            try DialogHelpButtonTests.source("Wizard/ReplaceReferenceCourseAlert.swift")
        )
        XCTAssertEqual(DialogHelpButtonTests.timesSaid("helpPage: .replaceReferenceCourse,", in: modifier), 1)
    }
}
