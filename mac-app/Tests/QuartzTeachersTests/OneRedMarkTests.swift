import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one red mark (rulings 221.2, 221.3 and 221.16): a sheet's sentence and
/// a task's panel have no sign, and a row or a line has the red circle with an
/// exclamation mark. The sign with a cross is nowhere. A place a deploy could
/// not reach is the one row without the circle: it wears a cross (223.14).
@MainActor
final class OneRedMarkTests: XCTestCase {

    // MARK: - Functions

    /// The circle is already the filled one: asking for ".fill" once more
    /// names a symbol that does not exist and draws nothing.
    func testTheMarkIsTheFilledCircleInBothForms() {
        XCTAssertEqual(StatusColour.blocking.symbolName, "exclamationmark.circle.fill")
        XCTAssertEqual(StatusColour.blocking.filledSymbolName, "exclamationmark.circle.fill")
        XCTAssertEqual(StatusColour.blocking.symbolName, RefusedEntry.symbolName)
        XCTAssertNotNil(NSImage(systemSymbolName: StatusColour.blocking.filledSymbolName, accessibilityDescription: nil))
        XCTAssertEqual(StatusColour.warning.symbolName, "exclamationmark.triangle")
        XCTAssertEqual(StatusColour.warning.filledSymbolName, "exclamationmark.triangle.fill")
        XCTAssertEqual(StatusColour.finished.filledSymbolName, "checkmark.circle.fill")
    }

    func testTheSignWithACrossIsNowhere() throws {
        let files: [URL] = ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL())
        XCTAssertGreaterThan(files.count, 100, "the scan found the app's sources")
        for file in files {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            XCTAssertFalse(source.contains("octagon"), file.lastPathComponent)
        }
    }

    /// A cross for something that failed is in one place, the list of places
    /// a deploy goes to (ruling 223.14). The others are "Cancelled",
    /// "Cancelling…" and the menu's clock for a scheduled deploy taken away.
    func testACrossForAFailureIsInTheListOfPlacesAlone() throws {
        let expected: [String: Int] = [
            "DeployDestinationChecklist.swift": 1,
            "TaskProgressView.swift": 2,
            "ScheduledDeployRemovalWording.swift": 1,
        ]
        var found: [String: Int] = [:]
        for file in ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL()) {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            let count: Int = source.components(separatedBy: "xmark").count - 1
            if count > 0 {
                found[file.lastPathComponent] = count
            }
        }
        XCTAssertEqual(found, expected)
        let panel: String = try AccessibilityNamesTests.source("Views/Console/TaskProgressView.swift")
        XCTAssertTrue(panel.contains("Label(\"Cancelled\", systemImage: \"xmark.circle.fill\")"))
        XCTAssertTrue(panel.contains("Label(\"Cancelling…\", systemImage: \"xmark.circle\")"))
    }

    /// Only a row of a list and a status line lead a red sentence with the
    /// mark. A new place is added here when it is one of those; a sheet that
    /// is being filled in says it with `RefusedEntry.sentence`.
    func testOnlyRowsAndStatusLinesLeadARedSentenceWithTheMark() throws {
        let expected: [String: Int] = [
            "WorkspacePickerView.swift": 1,
            "AssistantSettingsView.swift": 1,
            "AssistSupportingViews.swift": 1,
            "TaskConsoleView.swift": 1,
            "TaskProgressView.swift": 1,
            "ImportCoursesForReferenceSheet.swift": 3,
            "CourseSettingsView.swift": 2,
        ]
        var found: [String: Int] = [:]
        for file in ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL()) {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            let count: Int = source.components(separatedBy: "StatusColour.blocking.sentence(").count - 1
            if count > 0 {
                found[file.lastPathComponent] = count
            }
        }
        XCTAssertEqual(found, expected)
    }

    /// The three panels a task ends badly in: nothing in them has a colour,
    /// so neither the red sign nor the orange triangle is drawn.
    func testThePanelsOfATaskThatEndedBadlyHaveNoSign() throws {
        for (name, panel) in OneRedMarkTests.panels() {
            XCTAssertEqual(try colouredPixels(in: panel), 0, name)
        }
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(StatusColour.warning.sentence("Words"))), 20, "the count sees a triangle")
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(StatusColour.blocking.sentence("Words"))), 20, "the count sees a red sentence")
    }

    /// Add Section draws a stop and a caution on the same line: only the stop
    /// has no sign. Both of its stops are drawn as one: a number refused, and
    /// a press of Add that failed.
    func testAddSectionsStopHasNoSignAndItsCautionKeepsItsTriangle() throws {
        let words: String = "Section 2 of ICS3U already exists."
        let plain: CGFloat = width(of: Text(words))
        XCTAssertEqual(width(of: AddSectionSheet.line(words, wornAs: .blocking)), plain, accuracy: 0.5, "a sign before a stop")
        XCTAssertGreaterThan(width(of: AddSectionSheet.line(words, wornAs: .warning)), plain + 8, "no triangle before a caution")

        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let pressed: AddSectionSheet = AddSectionSheet(
            course: made.course, onAdd: { (_: Int) in }, entry: "77", addProblem: words
        )
        XCTAssertEqual(pressed.entryProblemKind, .blocking)
        let refused: AddSectionSheet = AddSectionSheet(course: made.course, onAdd: { (_: Int) in }, entry: "0")
        XCTAssertEqual(refused.entryProblemKind, .blocking)
        let addable: AddSectionSheet = AddSectionSheet(course: made.course, onAdd: { (_: Int) in }, entry: "77")
        XCTAssertNil(addable.entryProblemKind)
    }

    /// While a change of the course holds it, Add Section's line that says why
    /// the button waits is drawn with nothing red; an Add that failed is red
    /// (ruling 281.3). The sheet is taller by the line, so it is there.
    func testAddSectionsWaitingLineIsGreyAndItsFailureRed() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let sheet: AddSectionSheet = AddSectionSheet(course: made.course, onAdd: { (_: Int) in }, entry: "77")
        let height: CGFloat = NSHostingView(rootView: sheet).fittingSize.height
        let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: made.course.workingFolderPath, courseCode: made.course.code)
        )
        defer {
            CourseActivity.endUnitWordRename(claim)
        }
        XCTAssertNotNil(sheet.whyAddWaits)
        XCTAssertGreaterThan(NSHostingView(rootView: sheet).fittingSize.height, height + 8, "the line is not drawn")
        XCTAssertEqual(try colouredPixels(in: AnyView(sheet)), 0, "the waiting line has a colour")

        // The number the sheet opens with: another would be changed to it as
        // the sheet appears, and typing takes the failure away.
        let offered: String = "\(SectionAdder.suggestedNumber(existing: made.course.sectionNumbers))"
        let failed: AddSectionSheet = AddSectionSheet(
            course: made.course, onAdd: { (_: Int) in }, entry: offered, addProblem: "Section \(offered) could not be added."
        )
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(failed)), 20, "an Add that failed is not red")
    }

    /// Copy a Page's line is the same quiet grey, and the contract names both
    /// (`savingSettings.refusedEntry.waitingLine`).
    func testCopyAPagesWaitingLineIsGreyAndTheContractSaysSo() throws {
        let sheet: String = try AccessibilityNamesTests.source("Views/CopyPage/CopyPageSheet.swift")
        XCTAssertTrue(sheet.contains("""
                    if let refusal {
                        Text(refusal)
                            .foregroundStyle(.secondary)
                            .accessibilityIdentifier("copyPageRefusal")
                    }
            """), "Copy a Page's line")
        let savingSettings: [String: Any] = try SharedRulesContractTests.section("savingSettings")
        let refusedEntry: [String: Any] = try XCTUnwrap(savingSettings["refusedEntry"] as? [String: Any])
        let waitingLine: [String: Any] = try XCTUnwrap(refusedEntry["waitingLine"] as? [String: Any])
        let rule: String = try XCTUnwrap(waitingLine["rule"] as? String)
        XCTAssertTrue(rule.contains("in the grey of the quiet text beside it, with NO sign, on both computers"), rule)
        let lines: [String] = try XCTUnwrap(waitingLine["lines"] as? [String])
        XCTAssertFalse(lines.isEmpty)
        for line in lines {
            XCTAssertTrue(line.hasPrefix("Add Section: ") || line.hasPrefix("Copy a Page: ") || line.hasPrefix("Rename Folder: "), line)
        }
    }

    /// While something else holds the course, Rename Folder's line that says
    /// why Rename waits is drawn with nothing red, whichever of the five it is;
    /// a name that is refused and a rename that failed stay red (ruling 282.1).
    func testRenameFoldersWaitingLineIsGreyAndARefusedNameAndAFailureAreRed() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        CourseActivity.reset()
        defer {
            CourseActivity.reset()
            try? FileManager.default.removeItem(at: made.root)
        }
        let folder: String = made.course.workingFolderPath
        let code: String = made.course.code
        let page: CourseSettingsView = CourseSettingsView(course: made.course, session: CourseSettingsSession())
        let free: AnyView = renameFolderSheet(on: page, newName: "Ideas")
        let height: CGFloat = NSHostingView(rootView: free).fittingSize.height
        XCTAssertNil(page.whyAFolderRenameWaits())
        XCTAssertEqual(try colouredPixels(in: free), 0, "the sheet has a colour with nothing to say")

        let folderRename: String = "A folder in \(code) is being renamed right now. Try again once the rename has finished."
        let courseRename: String = "\(code) is being renamed right now. Try again once the rename has finished."
        let copy: String = "A copy of \(code) is being saved in Plantoir. Wait for that to finish, then try again."
        let holds: [(why: String, begin: () -> Void)] = [
            (folderRename, { _ = CourseActivity.beginFolderRename(folderPath: folder, courseCode: code) }),
            (courseRename, { _ = CourseActivity.beginCourseRename(folderPath: folder, from: code, to: "NEW1O") }),
            ("Available once the course restore has finished", {
                CourseActivity.beginRestore(folderPath: folder, courseCode: code)
            }),
            ("Available once the Unit word has been renamed", {
                _ = CourseActivity.beginUnitWordRename(folderPath: folder, courseCode: code)
            }),
            (copy, { CourseActivity.beginCopy(folderPath: folder, courseCode: code) }),
        ]
        for hold in holds {
            hold.begin()
            XCTAssertEqual(page.whyAFolderRenameWaits(), hold.why)
            let waiting: AnyView = renameFolderSheet(on: page, newName: "Ideas")
            XCTAssertGreaterThan(NSHostingView(rootView: waiting).fittingSize.height, height + 8, "not drawn: \(hold.why)")
            XCTAssertEqual(try colouredPixels(in: waiting), 0, "in a colour: \(hold.why)")
            // A rename that failed keeps its red, whatever holds the course by then.
            let failed: AnyView = renameFolderSheet(on: page, newName: "Ideas", failure: hold.why)
            XCTAssertGreaterThan(try colouredPixels(in: failed), 20, "a rename that failed is not red: \(hold.why)")
            CourseActivity.reset()
        }

        // The box is marked in red for any refused name, so its sentence is
        // told apart by its length: other words, another amount of red.
        let empty: Int = try colouredPixels(in: renameFolderSheet(on: page, newName: ""))
        let withASlash: Int = try colouredPixels(in: renameFolderSheet(on: page, newName: "Ideas/More"))
        XCTAssertGreaterThan(empty, 20, "a refused name is not marked")
        XCTAssertNotEqual(empty, withASlash, "a refused name's sentence is not red")
    }

    /// The Rename Folder sheet, asking `page` what Course Settings has its
    /// own list ask.
    func renameFolderSheet(on page: CourseSettingsView, newName: String, failure: String? = nil) -> AnyView {
        let editor: StringListEditorView = StringListEditorView(
            title: "Shared folders (all sections)",
            removalTrail: RemovalTrail(place: .courseSettings, courseCode: page.course.code, list: .sharedFolders),
            items: .constant(["Concepts"]),
            renameProblem: { oldName, proposed, finishing in
                return page.folderRenameProblem(oldName, to: proposed, scope: .shared, finishing: finishing)
            },
            courseIsBusy: {
                return page.whyAFolderRenameWaits() != nil
            },
            proposedName: newName,
            renameFailure: failure
        )
        return AnyView(editor.renameSheet(for: "Concepts", interruptedTarget: nil))
    }

    /// The line that says a task ended badly is bold, in the ordinary colour,
    /// after the red mark (`problemMarks.resultLine`, ruling 278.4).
    func testAnOutcomeThatWentWrongWearsTheMark() throws {
        let panel: String = try AccessibilityNamesTests.source("Views/Console/TaskProgressView.swift")
        XCTAssertTrue(panel.contains("EndedBadlyLine(words: \"Something went wrong\")"))
        let console: String = try AccessibilityNamesTests.source("Views/Console/TaskConsoleView.swift")
        XCTAssertTrue(console.contains("EndedBadlyLine(words: \"Failed (exit \\(exitCode))\")"))
        let rules: [String: Any] = try SharedRulesContractTests.section("problemMarks")
        let resultLine: [String: Any] = try XCTUnwrap(rules["resultLine"] as? [String: Any])
        XCTAssertEqual(resultLine["lines"] as? [String], [
            "Something went wrong", "unitPlanning.share.oneSheet.failed.says",
        ])
        XCTAssertEqual(resultLine["onTheMacAlso"] as? [String], ["Failed (exit {code})"])

        // The line and a share's own: the mark, hidden from VoiceOver, then
        // the words in bold.
        let look: String = """
        Image(systemName: StatusColour.blocking.filledSymbolName)
        .foregroundStyle(StatusColour.blocking.style)
        """
        for file in ["Views/Console/TaskPanelParts.swift", "Views/Planning/PlanShareSteps.swift"] {
            var lines: [String] = []
            for line in try AccessibilityNamesTests.source(file).components(separatedBy: "\n") {
                lines.append(line.trimmingCharacters(in: .whitespaces))
            }
            let source: String = lines.joined(separator: "\n")
            XCTAssertEqual(AccessibilityNamesTests.count(of: look, followedWithin: 120, by: ".accessibilityHidden(true)", in: source), 1, file)
            XCTAssertEqual(AccessibilityNamesTests.count(of: look, followedWithin: 160, by: ".bold()", in: source), 1, file)
        }

        // Only the mark has a colour: longer words add none.
        let short: Int = try colouredPixels(in: AnyView(EndedBadlyLine(words: "S").frame(width: 480, alignment: .leading)))
        let long: Int = try colouredPixels(in: AnyView(
            EndedBadlyLine(words: "Something went wrong").frame(width: 480, alignment: .leading)
        ))
        XCTAssertGreaterThan(short, 20, "the red mark is drawn")
        XCTAssertEqual(long, short, "the words have a colour")
    }

    /// In the list of places a deploy goes to, a place that failed wears a
    /// plain cross in the colour of ordinary words, as on Windows; the red
    /// circle is the outcome line's alone (ruling 223.14). The place that
    /// worked wears a plain tick (ruling 225.G3).
    func testAPlaceThatFailedWearsACrossAndNotTheRedMark() throws {
        let failed: MultiDestinationDeployRunner.Leg = OneRedMarkTests.leg("cloudflare_pages", succeeded: false)
        let worked: MultiDestinationDeployRunner.Leg = OneRedMarkTests.leg("netlify", succeeded: true)
        XCTAssertEqual(DeployDestinationChecklist.symbolName(for: failed), "xmark")
        XCTAssertNotNil(NSImage(systemSymbolName: "xmark", accessibilityDescription: nil))
        XCTAssertEqual(DeployDestinationChecklist.symbolName(for: worked), "checkmark")
        XCTAssertEqual(try colouredPixels(in: AnyView(DeployDestinationChecklist(legs: [failed]))), 0, "red in the list of places")
        // VoiceOver hears the state, never the symbol's name.
        XCTAssertEqual(
            DeployDestinationChecklist.stateName(isFinished: failed.isFinished, succeeded: failed.succeeded, isRunning: false),
            "Failed"
        )
        let list: String = try AccessibilityNamesTests.source("Views/Section/DeployDestinationChecklist.swift")
        XCTAssertTrue(list.contains(".accessibilityLabel(Text(DeployDestinationChecklist.stateName("))
    }

    /// The tick and the cross are plain and of one weight, bold (ruling
    /// 225.G3), and one colour, that of ordinary words: no green. A place
    /// still waiting keeps its thin circle.
    func testTheTickAndTheCrossAreDrawnInOneWeight() throws {
        let worked: MultiDestinationDeployRunner.Leg = OneRedMarkTests.leg("netlify", succeeded: true)
        let failed: MultiDestinationDeployRunner.Leg = OneRedMarkTests.leg("netlify", succeeded: false)
        var waiting: MultiDestinationDeployRunner.Leg = OneRedMarkTests.leg("netlify", succeeded: false)
        waiting.isFinished = false
        let ordinary: AnyShapeStyle = AnyShapeStyle(Color.primary)
        let quiet: AnyShapeStyle = AnyShapeStyle(Color.secondary)

        let tick: Data = try drawing(of: DeployDestinationChecklist(legs: [worked]))
        XCTAssertEqual(tick, try drawing(of: OneRedMarkTests.row("checkmark", .bold, ordinary)), "the tick")
        let cross: Data = try drawing(of: DeployDestinationChecklist(legs: [failed]))
        XCTAssertEqual(cross, try drawing(of: OneRedMarkTests.row("xmark", .bold, ordinary)), "the cross")
        let circle: Data = try drawing(of: DeployDestinationChecklist(legs: [waiting]))
        XCTAssertEqual(circle, try drawing(of: OneRedMarkTests.row("circle", .regular, quiet)), "the circle")

        XCTAssertNotEqual(cross, try drawing(of: OneRedMarkTests.row("xmark", .regular, ordinary)), "the drawing shows a weight")
    }

    /// One row of the list of places, as it should be drawn.
    static func row(_ symbolName: String, _ weight: Font.Weight, _ colour: AnyShapeStyle) -> some View {
        return HStack(spacing: 4) {
            Image(systemName: symbolName)
                .fontWeight(weight)
                .foregroundStyle(colour)
            Text(DeployCommand.destinationDescription(for: CourseConfiguration.DeployDestination(type: "netlify", path: "")))
                .font(.caption)
                .foregroundStyle(.secondary)
        }
        .padding(.horizontal, 12)
        .padding(.top, 10)
    }

    /// A view as it is drawn in Light, to compare with another.
    func drawing(of content: some View) throws -> Data {
        let view: NSHostingView = NSHostingView(rootView: AnyView(content.fixedSize()))
        view.appearance = NSAppearance(named: .aqua)
        view.frame = NSRect(origin: .zero, size: view.fittingSize)
        view.layoutSubtreeIfNeeded()
        let picture: NSBitmapImageRep = try XCTUnwrap(view.bitmapImageRepForCachingDisplay(in: view.bounds))
        view.cacheDisplay(in: view.bounds, to: picture)
        return try XCTUnwrap(picture.tiffRepresentation)
    }

    /// One place of a deploy that has ended.
    static func leg(_ type: String, succeeded: Bool) -> MultiDestinationDeployRunner.Leg {
        var leg: MultiDestinationDeployRunner.Leg = MultiDestinationDeployRunner.Leg(
            destination: CourseConfiguration.DeployDestination(type: type, path: "")
        )
        leg.isFinished = true
        leg.succeeded = succeeded
        return leg
    }

    /// `savingSettings.refusedEntry.notMarked` says the same.
    func testTheContractSaysASheetsSentenceHasNoSign() throws {
        let url: URL = ActivityTrailWiringTests.productSourceFolderURL()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let savingSettings: [String: Any] = try XCTUnwrap(rules["savingSettings"] as? [String: Any])
        let refusedEntry: [String: Any] = try XCTUnwrap(savingSettings["refusedEntry"] as? [String: Any])
        let notMarked: String = try XCTUnwrap(refusedEntry["notMarked"] as? String)
        XCTAssertTrue(notMarked.contains("in the same red, with NO sign before it (ruling 221.2)"), notMarked)
        XCTAssertTrue(notMarked.contains("On the Mac, beside a row of a list and on a status line, a problem that stops is marked with a filled red circle with an exclamation mark (ruling 221.16)"), notMarked)
        XCTAssertTrue(notMarked.contains("the Mac draws no sign with a cross for one, with one exception"), notMarked)
        XCTAssertTrue(notMarked.contains("The exception, on both computers: in the list of the places a deploy goes to, a place that failed wears a cross as a place that worked wears a tick (ruling 223.14)."), notMarked)
    }

    /// The builder that could not start, a share not put back, and plans that
    /// may still be open, in the contract's words.
    static func panels() -> [(name: String, panel: AnyView)] {
        let notPutBack: PlanSharing.Notice = PlanSharing.Notice(
            title: PlanSharingWording.notPutBackTitle,
            lines: [PlanSharingWording.notPutBackOpen, PlanSharingWording.notPutBackAdvice, PlanSharingWording.notPutBackKeepsTrying],
            isCaution: true
        )
        let stillOpen: PlanSharing.Notice = PlanSharing.Notice(
            title: PlanSharingWording.stopUnconfirmedTitle,
            lines: [PlanSharingWording.stopUnconfirmedMessage, PlanSharingWording.stopUnconfirmedAdvice],
            isCaution: true
        )
        return [
            ("builder", AnyView(BuilderTroubleView(trouble: .couldNotStart, task: .newCourse(named: "ICS3U")))),
            ("notPutBack", AnyView(PlanNotPutBackSummary(notice: notPutBack))),
            ("stillOpen", AnyView(PlanStillOpenSummary(notice: stillOpen))),
        ]
    }

    func width(of words: Text) -> CGFloat {
        return NSHostingView(rootView: words.fixedSize()).fittingSize.width
    }

    /// How many points of a view, drawn in Light, are not a grey.
    func colouredPixels(in panel: AnyView) throws -> Int {
        let view: NSHostingView = NSHostingView(rootView: panel.frame(width: 480))
        view.appearance = NSAppearance(named: .aqua)
        view.frame = NSRect(origin: .zero, size: view.fittingSize)
        view.layoutSubtreeIfNeeded()
        let picture: NSBitmapImageRep = try XCTUnwrap(view.bitmapImageRepForCachingDisplay(in: view.bounds))
        view.cacheDisplay(in: view.bounds, to: picture)
        var count: Int = 0
        for x in 0..<picture.pixelsWide {
            for y in 0..<picture.pixelsHigh {
                guard let colour = picture.colorAt(x: x, y: y)?.usingColorSpace(.sRGB) else {
                    continue
                }
                if colour.alphaComponent > 0.5 && colour.redComponent > colour.blueComponent + 0.3 {
                    count += 1
                }
            }
        }
        return count
    }
}
