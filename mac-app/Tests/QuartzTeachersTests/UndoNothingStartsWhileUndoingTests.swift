import XCTest
@testable import QuartzTeachers

/// #899 u7-12b: while an Undo or Redo is moving a section (or a whole
/// course), this copy of Plantoir starts nothing in it that another
/// program's lease check would refuse: deploy, preview, the assistant's site
/// work, a backup, another change.
@MainActor
final class UndoNothingStartsWhileUndoingTests: XCTestCase {

    // MARK: - Stored properties

    var scratch: URL!

    // MARK: - Set up

    override func setUp() async throws {
        scratch = FileManager.default.temporaryDirectory
            .appendingPathComponent("UndoNothingStartsWhileUndoingTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions

    func lease(section: Int?) -> UndoStepLease {
        return UndoStepLease(folderPath: FolderIdentity.canonicalPath(scratch.path), courseCode: "TST1O", section: section)
    }

    /// The source of one function, from its `func` line to the next one.
    func body(of function: String, in relativePath: String) throws -> String {
        let testsFolder: URL = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
        let appFolder: URL = testsFolder.deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers", isDirectory: true)
        let text: String = try String(contentsOf: appFolder.appendingPathComponent(relativePath), encoding: .utf8)
        // The definition, not a protocol's line: the first whose line opens a body.
        var searchFrom: String.Index = text.startIndex
        while let start = text.range(of: "func " + function + "(", range: searchFrom..<text.endIndex) {
            let rest: Substring = text[start.upperBound...]
            let lineEnd: String.Index = rest.firstIndex(of: "\n") ?? rest.endIndex
            if rest[..<lineEnd].contains("{") {
                if let next = rest.range(of: "\n    func ") {
                    return String(rest[..<next.lowerBound])
                }
                return String(rest)
            }
            searchFrom = start.upperBound
        }
        XCTFail(relativePath + " has no " + function)
        return ""
    }

    /// A section's Undo holds that section and leaves its siblings free.
    func testASectionBeingUndoneHoldsThatSectionOnly() {
        CourseActivity.beginUndoMove(lease(section: 1))
        XCTAssertTrue(CourseActivity.sectionIsBeingUndone(folderPath: scratch.path, courseCode: "TST1O", section: 1))
        XCTAssertFalse(CourseActivity.sectionIsBeingUndone(folderPath: scratch.path, courseCode: "TST1O", section: 2))
        XCTAssertTrue(CourseActivity.courseIsBeingUndone(folderPath: scratch.path, courseCode: "TST1O"))
        XCTAssertFalse(CourseActivity.courseIsBeingUndone(folderPath: scratch.path, courseCode: "TST2O"))
        CourseActivity.endUndoMove(lease(section: 1))
        XCTAssertFalse(CourseActivity.sectionIsBeingUndone(folderPath: scratch.path, courseCode: "TST1O", section: 1))
    }

    /// A course step's Undo holds every section of the course.
    func testACourseBeingUndoneHoldsEverySection() {
        CourseActivity.beginUndoMove(lease(section: nil))
        XCTAssertTrue(CourseActivity.sectionIsBeingUndone(folderPath: scratch.path, courseCode: "TST1O", section: 1))
        XCTAssertTrue(CourseActivity.sectionIsBeingUndone(folderPath: scratch.path, courseCode: "TST1O", section: 7))
        XCTAssertTrue(CourseActivity.sectionIsBeingUndone(folderPath: scratch.path, courseCode: "tst1o", section: nil))
    }

    /// A course being copied into a backup holds the whole course, so its
    /// Undos wait for the copy (B LOW 1).
    func testACourseBeingCopiedHoldsTheWholeCourse() {
        CourseActivity.beginCopy(folderPath: scratch.path, courseCode: "TST1O")
        let held: UndoHoldsInThisCopy = UndoHoldsInThisCopy.now()
        XCTAssertEqual(held.held, [lease(section: nil)])
    }

    /// Work asked for while the section is being undone goes on only once the
    /// Undo has let its lease go; work in a sibling section goes straight on.
    func testWorkInASectionBeingUndoneWaitsForTheUndoToEnd() async {
        CourseActivity.beginUndoMove(lease(section: 1))
        await CourseActivity.untilNoUndoMoveMeets(folderPath: scratch.path, courseCode: "TST1O", section: 2)
        var order: [String] = []
        let waiting: Task<Void, Never> = Task { @MainActor in
            await CourseActivity.untilNoUndoMoveMeets(folderPath: self.scratch.path, courseCode: "TST1O", section: 1)
            order.append("went on")
        }
        await Task.yield()
        XCTAssertEqual(order, [])
        order.append("undo ended")
        CourseActivity.endUndoMove(lease(section: 1))
        await waiting.value
        XCTAssertEqual(order, ["undo ended", "went on"])
    }

    /// Every way into a deploy, a preview, the assistant's site work and a
    /// backup waits for an Undo of its section before it starts.
    func testEveryStartWaitsForAnUndoOfItsSection() throws {
        let starts: [(function: String, file: String)] = [
            ("deployAndWait", "Views/Section/SectionDetailView.swift"),
            ("rebuildPreview", "Models/Assist/AssistSiteWork.swift"),
            ("deploy", "Models/Assist/AssistSiteWork.swift"),
            ("backUp", "Models/WorkspaceModel.swift"),
        ]
        var missing: [String] = []
        for start in starts {
            let text: String = try body(of: start.function, in: start.file)
            if !text.contains("untilNoUndoMoveMeets") {
                missing.append(start.function)
            }
        }
        XCTAssertEqual(missing, [])
    }

    /// Nothing is awaited between the deploy's wait for the Undo and its
    /// claim of the section: an Undo could begin in that gap, and the deploy
    /// would then build beside it.
    func testTheDeployAwaitsNothingBetweenTheUndoAndItsClaim() throws {
        let text: String = try body(of: "deploy", in: "Models/Assist/AssistSiteWork.swift")
        let waited: Range<String.Index> = try XCTUnwrap(text.range(of: "await CourseActivity.untilNoUndoMoveMeets("))
        let claimed: Range<String.Index> = try XCTUnwrap(text.range(of: "CourseActivity.beginPublish("))
        XCTAssertLessThan(waited.lowerBound, claimed.lowerBound)
        XCTAssertFalse(text[waited.upperBound..<claimed.lowerBound].contains("await "))
        XCTAssertTrue(text[..<waited.lowerBound].contains("waitUntilReady("), "the folder's tools are waited for first")
    }

    /// Course Settings' Save (its buttons, Command-S and the Planning tab's)
    /// and a reference course's Back Up Now grey while the course is undone.
    func testSaveAndAReferenceCoursesBackUpGreyWhileUndoing() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let settings: String = try String(
            contentsOf: views.appendingPathComponent("CourseSettings/CourseSettingsView.swift"), encoding: .utf8
        )
        XCTAssertTrue(settings.contains("if course.isBeingUndone {\n            return false"), "Save")
        let detail: String = try String(
            contentsOf: views.appendingPathComponent("CourseSettings/CourseDetailView.swift"), encoding: .utf8
        )
        XCTAssertEqual(detail.components(separatedBy: "|| course.isBeingUndone)").count - 1, 2, "the Planning tab's Save")
        let sidebar: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        XCTAssertEqual(
            sidebar.components(
                separatedBy: ".disabled(workspace.isBeingCopied(course.code) || workspace.isBeingUndone(course.code))"
            ).count - 1, 2, "a reference course's Back Up Now, beside the one already greyed"
        )
    }

    /// The buttons and menus that start work grey while the section, or the
    /// course, is being undone (observed, so they redraw as the move begins
    /// and ends).
    func testTheButtonsAndMenusGreyWhileUndoing() throws {
        let greyed: [(function: String, file: String)] = [
            ("verbMayRunNow", "Views/Section/SectionDetailVerbs.swift"),
            ("courseRowMenu", "Views/SidebarView.swift"),
            ("restoreOfABackupWaits", "Models/WorkspaceModel.swift"),
        ]
        var missing: [String] = []
        for place in greyed {
            let text: String = try body(of: place.function, in: place.file)
            // The row's menu is handed what its row read (`undoing`).
            if !text.contains("BeingUndone") && !text.contains("|| undoing") {
                missing.append(place.function)
            }
        }
        let preview: String = try body(of: "startPreview", in: "Views/Section/SectionDetailView.swift")
        if !preview.contains("isBeingUndone") {
            missing.append("startPreview")
        }
        XCTAssertEqual(missing, [])
    }

    /// Launch recovery has Open Recent's list before it looks for a moved
    /// folder (u7-18's LOW).
    func testLaunchRecoveryLoadsOpenRecentFirst() throws {
        let text: String = try body(of: "startAtLaunch", in: "Models/Undo/UndoLaunchRecovery.swift")
        let loaded: Range<String.Index> = try XCTUnwrap(text.range(of: "\n        _ = RecentWorkingFolders.shared\n"))
        let started: Range<String.Index> = try XCTUnwrap(text.range(of: "UndoLaunchRecovery.start("))
        XCTAssertLessThan(loaded.lowerBound, started.lowerBound)
    }
}
