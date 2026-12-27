import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one red mark (rulings 221.2, 221.3 and 221.16): a sheet's sentence and
/// a task's panel have no sign, and a row or a line has the red circle with an
/// exclamation mark. The sign with a cross is nowhere. A place a deploy could
/// not reach is the one row without the circle: it wears a cross (223.14). The
/// line that says a finished sheet failed has no mark at all (273.1).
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

    /// A share that failed says so in words alone, with a reason, without
    /// one, and when only the reason is said (ruling 273.1).
    func testAShareThatFailedHasNoMark() throws {
        let summaries: [(name: String, summary: PlanShareFailureSummary)] = [
            ("a reason", PlanShareFailureSummary(says: PlanSharingWording.notShared, why: PlanSharingWording.tooLarge)),
            ("no known cause", PlanShareFailureSummary(says: PlanSharingWording.notShared, why: nil)),
            ("the reason alone", PlanShareFailureSummary(says: nil, why: PlanSharingWording.tooLarge)),
        ]
        for each in summaries {
            XCTAssertEqual(try colouredPixels(in: AnyView(each.summary)), 0, each.name)
        }
        // A mark of any colour, a grey one too, would push the words along.
        let alone: NSHostingView = NSHostingView(rootView: Text(PlanSharingWording.notShared).bold().fixedSize())
        let drawn: NSHostingView = NSHostingView(
            rootView: PlanShareFailureSummary(says: PlanSharingWording.notShared, why: "Why.").fixedSize()
        )
        XCTAssertEqual(drawn.fittingSize.width, alone.fittingSize.width, accuracy: 0.5, "something stands before the words")
    }

    /// "Something went wrong" is the words alone in a sheet (ruling 273.1),
    /// and keeps its mark in a section's window.
    func testSomethingWentWrongHasTheMarkInAWindowAndNotInASheet() throws {
        let words: Text = Text("Something went wrong").foregroundStyle(StatusColour.blocking.style)
        let inASheet: Data = try drawing(of: TaskWentWrongLine(isInASheet: true))
        XCTAssertEqual(inASheet, try drawing(of: words), "a mark before the words in a sheet")
        let inAWindow: Data = try drawing(of: TaskWentWrongLine(isInASheet: false))
        XCTAssertEqual(
            inAWindow,
            try drawing(of: Label("Something went wrong", systemImage: "exclamationmark.circle.fill")
                .foregroundStyle(StatusColour.blocking.style)),
            "the mark in a window"
        )
        XCTAssertNotEqual(inASheet, inAWindow)
    }

    /// The panel hands on where it stands, and is in a window unless told.
    func testThePanelDrawsTheMarkOnlyWhenItIsNotInASheet() throws {
        let runner: ScriptRunner = ScriptRunner()
        runner.lastExitCode = 1
        let inASheet: Int = try colouredPixels(
            in: AnyView(TaskProgressView(runner: runner, title: "Creating ICS3U", isInASheet: true))
        )
        let inAWindow: Int = try colouredPixels(
            in: AnyView(TaskProgressView(runner: runner, title: "Creating ICS3U"))
        )
        XCTAssertGreaterThan(inASheet, 0, "the words are drawn")
        XCTAssertGreaterThan(inAWindow, inASheet + 20, "the mark is drawn in a window alone")
    }

    /// A new course that could not start says only why: words alone in the
    /// sheet, with the mark in a section's window (ruling 273.1).
    func testATaskThatCouldNotStartHasNoMarkInASheet() throws {
        let runner: ScriptRunner = ScriptRunner()
        runner.launchProblem = ScriptRunner.couldNotGetStarted
        let inASheet: Int = try colouredPixels(
            in: AnyView(TaskProgressView(runner: runner, title: "Creating ICS3U", isInASheet: true))
        )
        let inAWindow: Int = try colouredPixels(
            in: AnyView(TaskProgressView(runner: runner, title: "Creating ICS3U"))
        )
        XCTAssertGreaterThan(inASheet, 0, "the words are drawn")
        XCTAssertGreaterThan(inAWindow, inASheet + 20, "the mark is drawn in a window alone")
    }

    /// Every place that shows the panel, and whether it says it is a sheet: a
    /// new one is added here once it has been looked at.
    func testOnlyNewCourseShowsThePanelInASheet() throws {
        var inASheet: [String: Int] = [:]
        var inAWindow: [String: Int] = [:]
        for file in ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL()) {
            let name: String = file.lastPathComponent
            let source: String = try String(contentsOf: file, encoding: .utf8)
            if !source.contains("TaskProgressView(") {
                continue
            }
            for chain in SheetConventionScanTests.chains(of: "TaskProgressView(", in: source, file: name) {
                if chain.arguments.contains("isInASheet: true") {
                    inASheet[name, default: 0] += 1
                } else {
                    inAWindow[name, default: 0] += 1
                }
            }
        }
        XCTAssertEqual(inASheet, ["NewCourseWizardView.swift": 1])
        XCTAssertEqual(inAWindow, ["SectionDetailView.swift": 2])
    }

    /// The line inside Show Details keeps its mark.
    func testAFailureInTheDetailsWearsTheMark() throws {
        let console: String = try AccessibilityNamesTests.source("Views/Console/TaskConsoleView.swift")
        XCTAssertTrue(console.contains("Label(\"Failed (exit \\(exitCode))\", systemImage: StatusColour.blocking.filledSymbolName)"))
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
        XCTAssertTrue(notMarked.contains("has NO sign before it, on both computers (ruling 273.1, which changes 221.16 and 222.8 for that line)"), notMarked)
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
