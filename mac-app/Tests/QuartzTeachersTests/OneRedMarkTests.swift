import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one red mark (rulings 221.3, 221.16 and 282.2): a line that says
/// something failed has the red circle with an exclamation mark, on a row, on a
/// status line and in a sheet; what a box refuses, and a task's panel, have no
/// sign before the words. The sign with a cross is nowhere. A place a deploy could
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

    /// Every line that says something failed is led by the mark: on a row of
    /// a list, on a status line, and in a sheet still being filled in (ruling
    /// 282.2). A new one is added here; what a box refuses is
    /// `RefusedEntry.sentence`, which `RefusedEntryTests` counts.
    func testEveryLineThatSaysSomethingFailedIsLedByTheMark() throws {
        let expected: [String: Int] = [
            // Rows and status lines.
            "WorkspacePickerView.swift": 1,
            "AssistantSettingsView.swift": 1,
            "AssistSupportingViews.swift": 1,
            "TaskConsoleView.swift": 1,
            "TaskProgressView.swift": 1,
            "ImportCoursesForReferenceSheet.swift": 3,
            "CourseSettingsView.swift": 2,
            "ReferenceCourseSummaryView.swift": 1,
            // Sheets still being filled in.
            "CopyPageSheet.swift": 1,
            "CopyPageStoppedView.swift": 1,
            "CredentialRequestSheet.swift": 1,
            "KeepACopyForReferenceSheet.swift": 1,
            "NewCourseWizardView.swift": 3,
            "ReferenceGroupNameSheet.swift": 1,
            "ScheduleDeploySheet.swift": 1,
            "SetSchoolYearSheet.swift": 1,
            "StringListEditorView.swift": 1,
            "UnitWordRenameSheet.swift": 1,
        ]
        let found: [String: Int] = try OneRedMarkTests.places(of: "StatusColour.blocking.sentence(")
        XCTAssertEqual(found, expected)
        // Its words can be copied, so the mark is beside them. (Add Section's
        // line asks `StatusColour.sentence(_:wornAs:)`, tested below.)
        XCTAssertEqual(try OneRedMarkTests.places(of: "FailedLine(words: failure)"), ["SectionScheduleSheet.swift": 1])
        XCTAssertEqual(try OneRedMarkTests.places(of: "FailedLine(words: unreadable)"), ["ScheduleDeploySheet.swift": 1])
        XCTAssertEqual(try OneRedMarkTests.places(of: "FailedLine(words: plan.forTheTeacher)"), ["ScheduleDeploySheet.swift": 1])
    }

    /// Red with no mark is only the sentence of a box that wears the mark. A
    /// sheet with no such box says nothing that way (rulings 284.1 and 286.2).
    func testNoSentenceIsRedWithNoMarkAnywhere() throws {
        let sentences: [String: Int] = try OneRedMarkTests.places(of: "RefusedEntry.sentence(")
        let boxes: [String: Int] = try OneRedMarkTests.places(of: ".refusedEntry(")
        var withNoBox: [String] = []
        for file in sentences.keys where boxes[file] == nil && file != "RefusedEntry.swift" {
            withNoBox.append(file)
        }
        XCTAssertEqual(withNoBox.sorted(), [])
    }

    /// With no course ticked, Import's line that says what it waits for is the
    /// quiet grey of the notes above it, last in the sheet (ruling 284.1).
    func testImportsWaitingLineIsGrey() throws {
        let sheet: String = try AccessibilityNamesTests.source("Views/Wizard/ImportCoursesForReferenceSheet.swift")
        XCTAssertTrue(sheet.contains("""
                        if let entryProblem {
                            Text(entryProblem)
                                .foregroundStyle(.secondary)
                                .fixedSize(horizontal: false, vertical: true)
                                .accessibilityIdentifier("importProblem")
                        }

                        HStack {
                            DialogHelpButton(.importForReference)
            """), "Import's line")
    }

    /// Why a deploy cannot be scheduled yet is grey with no mark, whichever
    /// reason it is; a time that has already passed is red, with the red
    /// circle (rulings 286.2 and 287.2).
    func testScheduleADeploysReasonsAreGreyAndAPassedTimeIsRedWithTheMark() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let now: Date = Date()
        let later: Date = now.addingTimeInterval(86_400)
        func plan(at when: Date) -> ScheduledDeployPlan {
            return ScheduledDeploy.plan(
                course: made.course, sectionNumber: 1, when: when, now: now, cloudflareAccountID: "",
                tokens: .unknown, inWorkingFolder: made.root
            )
        }

        let reasons: [(words: String, target: String)] = [
            ("has never been deployed to", "netlify"),
            ("Account ID", "cloudflare_pages"),
            ("that folder needs attention first", "local_folder"),
        ]
        for reason in reasons {
            made.course.configuration.deployTarget = reason.target
            let waiting: ScheduledDeployPlan = plan(at: later)
            XCTAssertTrue(waiting.forTheTeacher.contains(reason.words), waiting.forTheTeacher)
            XCTAssertFalse(waiting.isSchedulable)
            XCTAssertFalse(waiting.timeHasPassed)
            let line: AnyView = AnyView(ScheduleDeploySheet.line(for: waiting))
            XCTAssertEqual(try colouredPixels(in: line), 0, "in a colour: \(waiting.forTheTeacher)")
            XCTAssertEqual(try drawing(of: line), try drawing(of: Text(waiting.forTheTeacher).foregroundStyle(.secondary)), reason.words)

            // The same course, at a time that has passed: that is said first.
            let passed: ScheduledDeployPlan = plan(at: now.addingTimeInterval(-60))
            XCTAssertTrue(passed.timeHasPassed)
            XCTAssertTrue(passed.forTheTeacher.hasSuffix("has already passed. Pick a time still to come."), passed.forTheTeacher)
            let red: AnyView = AnyView(ScheduleDeploySheet.line(for: passed))
            XCTAssertGreaterThan(try colouredPixels(in: red), 20, "a passed time is not red")
            XCTAssertEqual(try drawing(of: red), try drawing(of: FailedLine(words: passed.forTheTeacher)), "no circle before a passed time")
        }
        let sheet: String = try AccessibilityNamesTests.source("Views/Section/ScheduleDeploySheet.swift")
        XCTAssertTrue(sheet.contains("ScheduleDeploySheet.line(for: plan)"), "the sheet draws its plan another way")
    }

    /// A press that found what the sheet says by then does not say it again
    /// under it, in red.
    func testScheduleADeployDoesNotSayAReasonTwice() throws {
        let words: String = "Pick a time still to come."
        XCTAssertNil(ScheduleDeploySheet.failureToSay(words, saidAbove: words))
        XCTAssertEqual(ScheduleDeploySheet.failureToSay(words, saidAbove: nil), words)
        XCTAssertEqual(ScheduleDeploySheet.failureToSay(words, saidAbove: "Another reason."), words)
        XCTAssertNil(ScheduleDeploySheet.failureToSay(nil, saidAbove: words))
        let sheet: String = try AccessibilityNamesTests.source("Views/Section/ScheduleDeploySheet.swift")
        XCTAssertTrue(sheet.contains(
            "ScheduleDeploySheet.failureToSay(failure, saidAbove: shown.plan?.problem ?? shown.unreadable)"
        ))
    }

    /// A press's refusal is forgotten, and not only hidden, once the sheet's
    /// own line changes. Kept, it would come back in red as soon as the teacher
    /// had put the matter right and the deploy could be scheduled.
    func testScheduleADeployForgetsARefusalOnceItsOwnLineChanges() throws {
        let sheet: String = try AccessibilityNamesTests.source("Views/Section/ScheduleDeploySheet.swift")
        XCTAssertTrue(sheet.contains("""
                    .onChange(of: shown.plan?.problem ?? shown.unreadable) {
                        failure = nil
                    }
            """), "the refusal is never forgotten")
    }

    /// Where one line says what a box refuses and what failed, the mark is
    /// before what failed alone.
    func testALineThatIsEitherAsksWhichItIs() throws {
        let asks: [String: String] = [
            "Views/CourseSettings/UnitWordRenameSheet.swift":
                "(failure == nil ? RefusedEntry.sentence(sentence) : StatusColour.blocking.sentence(sentence))",
            "Views/CourseSettings/StringListEditorView.swift":
                "(nameProblem == nil ? StatusColour.blocking.sentence(sentence) : RefusedEntry.sentence(sentence))",
            "Views/Wizard/ReferenceGroupNameSheet.swift":
                "(refusedName == nil ? StatusColour.blocking.sentence(problem) : RefusedEntry.sentence(problem))",
            "Views/Wizard/KeepACopyForReferenceSheet.swift":
                "(refusedName == nil ? StatusColour.blocking.sentence(sentenceShown) : RefusedEntry.sentence(sentenceShown))",
            "Views/Console/CredentialRequestSheet.swift":
                "(problemIsTheAnswer ? RefusedEntry.sentence(problem) : StatusColour.blocking.sentence(problem))",
            "Views/Wizard/NewCourseWizardView.swift":
                "(aBoxIsMarkedForIt ? RefusedEntry.sentence(validationProblem) : StatusColour.blocking.sentence(validationProblem))",
        ]
        for (file, look) in asks {
            XCTAssertTrue(try AccessibilityNamesTests.source(file).contains(look), file)
        }
        // New Course says again what its four boxes refuse, and only that.
        let wizard: String = try AccessibilityNamesTests.source("Views/Wizard/NewCourseWizardView.swift")
        XCTAssertEqual(AccessibilityNamesTests.count(
            of: "validationProblem = problem\n", followedWithin: 40, by: "aBoxIsMarkedForIt = true", in: wizard
        ), 4)
        XCTAssertEqual(wizard.components(separatedBy: "aBoxIsMarkedForIt = true").count - 1, 4)
        XCTAssertEqual(wizard.components(separatedBy: "        aBoxIsMarkedForIt = false").count - 1, 2)
    }

    /// The sheets themselves, drawn: a rename that failed, a service that did
    /// not answer, dates that could not be read and a full disk have the
    /// circle; the same words about what a box refuses have only the box's.
    func testASheetsFailureIsDrawnWithTheMark() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        // One thin letter, so nearly all that is red is the mark.
        let words: String = "l"
        let alone: Int = try colouredPixels(in: AnyView(RefusedEntry.sentence(words)))
        XCTAssertLessThan(alone, 80)

        let rename: UnitWordRenameSheet = UnitWordRenameSheet(
            course: made.course, onRenamed: { (_: String) in }, proposedWord: "Module", failure: words
        )
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(rename)), alone + 80, "a rename that failed")
        let nothingWrong: UnitWordRenameSheet = UnitWordRenameSheet(
            course: made.course, onRenamed: { (_: String) in }, proposedWord: "Module"
        )
        XCTAssertEqual(try colouredPixels(in: AnyView(nothingWrong)), 0, "nothing is wrong")

        let noAnswer: CredentialRequestSheet = CredentialRequestSheet(
            request: CredentialRequest.netlifyToken, problem: words, onSend: { (_: String) in }, onCancel: {}
        )
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(noAnswer)), alone + 80, "a service that did not answer")

        let fullDisk: CopyStoppedByAFullDisk = try XCTUnwrap(CopyStoppedByAFullDisk(lines: [words]))
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(CopyPageStoppedView(stopped: fullDisk))), alone + 80, "a full disk")
        XCTAssertGreaterThan(try colouredPixels(in: AnyView(FailedLine(words: words))), alone + 80, "class dates")
    }

    /// The mark is before the words, on their first line, and long words wrap
    /// to the width they are given, at a large text size too.
    func testTheMarkKeepsToTheFirstLineOfWordsThatWrap() {
        let long: String = "The course could not be renamed, because another program has one of its pages open. Close it, then try again."
        for size in [CGFloat(13), CGFloat(30)] {
            let words: Text = Text(long).font(.system(size: size))
            let marked: Text = StatusColour.blocking.sentence(long).font(.system(size: size))
            let line: CGFloat = NSHostingView(rootView: Text("l").font(.system(size: size)).fixedSize()).fittingSize.height
            let plainHeight: CGFloat = height(of: words)
            XCTAssertGreaterThan(plainHeight, line * 1.5, "the words wrap")
            XCTAssertLessThanOrEqual(height(of: marked), plainHeight + line * 1.5, "\(size)")
            let beside: CGFloat = height(of: FailedLine(words: long).font(.system(size: size)))
            XCTAssertLessThanOrEqual(beside, plainHeight + line * 1.5, "\(size)")
        }
    }

    /// Which files of the app have a piece of code, and how many times.
    static func places(of code: String) throws -> [String: Int] {
        var found: [String: Int] = [:]
        for file in ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL()) {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            let count: Int = source.components(separatedBy: code).count - 1
            if count > 0 {
                found[file.lastPathComponent] = count
            }
        }
        return found
    }

    /// How tall a view is, 420 points wide.
    func height(of view: some View) -> CGFloat {
        return NSHostingView(rootView: view.frame(width: 420, alignment: .leading).fixedSize(horizontal: false, vertical: true)).fittingSize.height
    }

    /// "Unit Plans Can’t Be Shown" and "The Map Can’t Be Shown" (ruling
    /// 288.5): the red circle is drawn above the title, in red.
    func testAPartThatCannotBeShownIsDrawnWithTheRedMark() throws {
        let panels: [CannotBeShownView] = [
            CannotBeShownView(
                title: PlanningWording.cannotShowTitle,
                description: MachineWord.filling(PlanningWording.cannotShowDescription)
            ),
            CannotBeShownView(
                title: CoverageTabWording.cannotShowTitle,
                description: CoverageTabWording.sentence("cannotShowDescription")
            ),
        ]
        for panel in panels {
            XCTAssertGreaterThan(try colouredPixels(in: AnyView(panel)), 200, panel.title)
        }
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

    /// Add Section's one line: a number refused has no sign, because its box
    /// wears the mark; a press of Add that failed has the circle (ruling
    /// 282.2); and with nothing to say it has neither.
    func testAddSectionsRefusedNumberHasNoSignAndItsFailureHasTheCircle() throws {
        let words: String = "Section 2 of ICS3U could not be added."
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let pressed: AddSectionSheet = AddSectionSheet(
            course: made.course, onAdd: { (_: Int) in }, entry: "77", addProblem: words
        )
        XCTAssertEqual(pressed.entryProblemKind, .blocking)
        XCTAssertNil(pressed.refusedNumber, "the box is marked for an Add that failed")
        XCTAssertGreaterThan(width(of: pressed.lineUnderTheBox), width(of: Text(words)) + 8, "no circle before a failure")
        let refused: AddSectionSheet = AddSectionSheet(course: made.course, onAdd: { (_: Int) in }, entry: "0")
        XCTAssertEqual(refused.entryProblemKind, .blocking)
        let why: String = try XCTUnwrap(refused.refusedNumber)
        XCTAssertEqual(width(of: refused.lineUnderTheBox), width(of: Text(why)), accuracy: 0.5, "a sign before a refused number")
        let addable: AddSectionSheet = AddSectionSheet(course: made.course, onAdd: { (_: Int) in }, entry: "77")
        XCTAssertNil(addable.entryProblemKind)
        XCTAssertEqual(width(of: addable.lineUnderTheBox), width(of: Text(" ")), accuracy: 0.5)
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
        var places: [String] = []
        for line in lines {
            let place: String = line.components(separatedBy: ": ")[0]
            if !places.contains(place) {
                places.append(place)
            }
        }
        XCTAssertEqual(places, [
            "Add Section", "Copy a Page", "Rename Folder", "Import Courses for Reference", "Schedule a Deploy",
            "New Course",
        ])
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

    /// A folder rename that stopped part way is said in the warning's orange,
    /// after its triangle, above the box it filled in (#1204).
    func testAnInterruptedFolderRenameIsSaidAsAWarning() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        CourseActivity.reset()
        defer {
            CourseActivity.reset()
            try? FileManager.default.removeItem(at: made.root)
        }
        let page: CourseSettingsView = CourseSettingsView(course: made.course, session: CourseSettingsSession())
        let ordinary: AnyView = renameFolderSheet(on: page, newName: "Ideas")
        XCTAssertEqual(try colouredPixels(in: ordinary), 0, "a warning with nothing interrupted")
        let interrupted: AnyView = renameFolderSheet(on: page, newName: "Ideas", interruptedTarget: "Ideas")
        XCTAssertGreaterThan(try colouredPixels(in: interrupted), 200, "the interrupted rename is not said in a colour")

        let source: String = try AccessibilityNamesTests.source("Views/CourseSettings/StringListEditorView.swift")
        XCTAssertTrue(source.contains(
            "StatusColour.warning.sentence(SpecialNames.renameFolderInterrupted(from: item, to: interruptedTarget))"
        ), "it is not the warning's orange and triangle")
    }

    /// What a scheduled deploy replaces is said in the warning's orange, after
    /// its triangle; the rest of the plan stays plain, and so does a plan that
    /// replaces nothing (#1204).
    func testWhatAScheduledDeployReplacesIsSaidAsAWarning() throws {
        func plan(replacing: Date?) -> ScheduledDeployPlan {
            return ScheduledDeployPlan(
                courseCode: "ICS3U", sectionNumber: 1, when: Date(timeIntervalSince1970: 1_800_000_000),
                destinations: ["Netlify"], problem: nil, refusedOver: nil, replacing: replacing, noun: .class
            )
        }
        let nothing: ScheduledDeployPlan = plan(replacing: nil)
        XCTAssertNil(nothing.whatItReplaces)
        XCTAssertEqual(try colouredPixels(in: AnyView(ScheduleDeploySheet.line(for: nothing))), 0, "a plain plan has a colour")

        let another: ScheduledDeployPlan = plan(replacing: Date(timeIntervalSince1970: 1_799_900_000))
        let words: String = try XCTUnwrap(another.whatItReplaces)
        // The assistant and the sheet still say the same words, in one order.
        XCTAssertEqual(
            another.forTheTeacher, another.opening + "\n" + words + "\n\n" + another.whatItNeeds(noun: another.noun)
        )
        // Every coloured point is the warning's own line: as many in the whole
        // plan as in that line drawn alone.
        let orange: Int = try colouredPixels(in: AnyView(
            MarkedLine(kind: .warning, words: words).frame(maxWidth: .infinity, alignment: .leading)
        ))
        XCTAssertGreaterThan(orange, 200)
        let whole: AnyView = AnyView(ScheduleDeploySheet.line(for: another).frame(maxWidth: .infinity, alignment: .leading))
        XCTAssertEqual(try colouredPixels(in: whole), orange, "the plan's warning")
        let red: Int = try colouredPixels(in: AnyView(
            FailedLine(words: words).frame(maxWidth: .infinity, alignment: .leading)
        ))
        XCTAssertNotEqual(orange, red, "the count cannot tell the triangle from the circle")
    }

    /// The Rename Folder sheet, asking `page` what Course Settings has its
    /// own list ask.
    func renameFolderSheet(
        on page: CourseSettingsView, newName: String, failure: String? = nil, interruptedTarget: String? = nil
    ) -> AnyView {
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
        return AnyView(editor.renameSheet(for: "Concepts", interruptedTarget: interruptedTarget))
    }

    /// The line that says a task ended badly is bold, in the ordinary colour,
    /// after the red mark (`problemMarks.resultLine`, ruling 278.4).
    func testAnOutcomeThatWentWrongWearsTheMark() throws {
        let panel: String = try AccessibilityNamesTests.source("Views/Console/TaskProgressView.swift")
        XCTAssertTrue(panel.contains("EndedBadlyLine(words: DeployWithNoSheetWording.title)"))
        XCTAssertEqual(DeployWithNoSheetWording.title, "Something went wrong")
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
    func testTheContractSaysALineThatFailedHasTheMark() throws {
        let url: URL = ActivityTrailWiringTests.productSourceFolderURL()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let savingSettings: [String: Any] = try XCTUnwrap(rules["savingSettings"] as? [String: Any])
        let refusedEntry: [String: Any] = try XCTUnwrap(savingSettings["refusedEntry"] as? [String: Any])
        let notMarked: String = try XCTUnwrap(refusedEntry["notMarked"] as? String)
        XCTAssertTrue(notMarked.contains("a line that says something FAILED has the filled red circle with an exclamation mark before it, on both computers (ruling 282.2"), notMarked)
        XCTAssertTrue(notMarked.contains("With no sign, as before: the sentence of a refused entry"), notMarked)
        XCTAssertTrue(notMarked.contains("so has its line that says the time picked has already passed (ruling 286.2)"), notMarked)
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
