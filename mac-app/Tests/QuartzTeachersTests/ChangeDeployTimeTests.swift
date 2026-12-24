import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Change Deploy Time… (#525): the Section menu's item and the section row's,
/// and the Schedule Deploy sheet it opens, already holding the time that was
/// set. Which situations it can be used in is `subjectMenus.cases`'
/// (`SubjectMenuRulesTests`); its place is `subjectMenus.layout`'s
/// (`SubjectMenuLayoutTests`, `MenuBarTreeTests`).
@MainActor
final class ChangeDeployTimeTests: XCTestCase {

    // MARK: - Tests

    /// One title, the contract's, in the menu bar, with no time in it.
    func testTheTitleIsTheContracts() throws {
        let layout: [String: Any] = try SubjectMenuLayoutTests.layout()
        let block: [String: Any] = try XCTUnwrap(layout["changeDeployTime"] as? [String: Any])
        let item: SubjectMenuRules.Item = try XCTUnwrap(SubjectMenuRules.Item(rawValue: "changeDeployTime"))
        XCTAssertEqual(SectionMenu.title(for: item, noun: .class), block["title"] as? String)
        XCTAssertEqual(SectionMenu.title(for: item, noun: .meeting), block["title"] as? String)
    }

    /// Exactly one of Schedule and Change can be used on a live section, and
    /// neither on a course kept for reference.
    func testItIsLiveOnlyWhileADeployIsSetForLater() throws {
        let item: SubjectMenuRules.Item = try XCTUnwrap(SubjectMenuRules.Item(rawValue: "changeDeployTime"))
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.hasFolder = true
        situation.row = .section
        XCTAssertFalse(SubjectMenuRules.enabledItems(situation).contains(item), "live with nothing scheduled")
        situation.hasSchedule = true
        XCTAssertTrue(SubjectMenuRules.enabledItems(situation).contains(item), "greyed with a deploy scheduled")
        XCTAssertFalse(SubjectMenuRules.enabledItems(situation).contains(.scheduleDeploy))
        situation.keptForReference = true
        XCTAssertFalse(SubjectMenuRules.enabledItems(situation).contains(item), "live on a course kept for reference")
    }

    /// The sheet opens holding the time that was set, not tomorrow at 6:30.
    func testTheSheetHoldsTheTimeThatWasSet() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let calendar: Calendar = Calendar.current
        let inThreeDays: Date = try XCTUnwrap(calendar.date(byAdding: .day, value: 3, to: Date()))
        let wasSet: Date = try XCTUnwrap(calendar.date(bySettingHour: 7, minute: 45, second: 0, of: inThreeDays))
        let request: ScheduledDeployRequest = ScheduledDeployRequest(course: made.course, sectionNumber: 1, when: wasSet)
        let host: SheetHost = SheetHost(ScheduleDeploySheet(request: request, workspaceURL: made.root, onScheduled: {}))
        defer {
            host.close()
        }
        let content: NSView = try XCTUnwrap(host.sheet?.contentView, "no sheet was presented")
        let picker: NSDatePicker = try XCTUnwrap(ChangeDeployTimeTests.firstDatePicker(in: content), "no date picker")
        XCTAssertEqual(picker.dateValue.timeIntervalSince(wasSet), 0, accuracy: 1, "the sheet opened at \(picker.dateValue)")
        XCTAssertFalse(host.reachedAScreen, "the sheet reached a display")
    }

    /// Schedule Deploy… still opens at tomorrow, 6:30 AM.
    func testSchedulingAfreshStillStartsAtTomorrowMorning() throws {
        let course: Course = try AssistFixture.makeRunner(surface: .menu).course
        let request: ScheduledDeployRequest = ScheduledDeployRequest(course: course, sectionNumber: 1, when: nil)
        XCTAssertEqual(request.startingMoment, ScheduleDeploySheet.defaultMoment())
    }

    /// The section row's right-click menu offers it only beside Remove
    /// Scheduled Deploy, never on a course kept for reference, titled as the
    /// menu bar titles it. Read from the source: a context menu's items are
    /// not built until it opens on a screen.
    func testTheSectionRowOffersItAboveRemoveScheduledDeploy() throws {
        let source: String = TextFieldStyleScanTests.codeWithoutComments(try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("SidebarView.swift"), encoding: .utf8
        ))
        let menu: String = try XCTUnwrap(ObsidianNeverClosedUnaskedTests.body(of: "func sectionRowMenu(", in: source))
        let scheduled: String = try XCTUnwrap(ObsidianNeverClosedUnaskedTests.body(of: "if let scheduledFor {", in: menu))
        let change: Range<String.Index> = try XCTUnwrap(scheduled.range(of: "SectionMenu.title(for: .changeDeployTime"))
        let remove: Range<String.Index> = try XCTUnwrap(scheduled.range(of: "ScheduledDeployRemovalWording.menuItem"))
        XCTAssertLessThan(change.lowerBound, remove.lowerBound)
        let guarded: String = try XCTUnwrap(ObsidianNeverClosedUnaskedTests.body(of: "if !course.isKeptForReference {", in: scheduled))
        XCTAssertTrue(guarded.contains(".changeDeployTime"), "offered on a course kept for reference")
    }

    // MARK: - Undo

    /// Edit > Undo names the command that was chosen (ruling 143): the sheet
    /// opened by Change Deploy Time… makes a step of that name, and Schedule
    /// Deploy… one of its own.
    func testUndoNamesTheCommandThatOpenedTheSheet() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let afresh: ScheduledDeployRequest = ScheduledDeployRequest(course: made.course, sectionNumber: 1, when: nil)
        let changing: ScheduledDeployRequest = ScheduledDeployRequest(course: made.course, sectionNumber: 1, when: Date())
        for (request, name) in [(afresh, "Schedule Deploy"), (changing, "Change Deploy Time")] {
            let sheet: ScheduleDeploySheet = ScheduleDeploySheet(request: request, workspaceURL: made.root, onScheduled: {})
            let entry: UndoMenuTitles.Entry = try XCTUnwrap(UndoMenuTitles.entry(forActionKey: sheet.actionKey), sheet.actionKey)
            XCTAssertEqual(entry.name, name)
        }
    }

    /// Remove Scheduled Deploy has an icon of its own beside Change Deploy
    /// Time…'s clock (HIG, Menus: an icon helps people find an item).
    func testRemoveHasAnIconOfItsOwn() throws {
        XCTAssertNotEqual(ScheduledDeployRemovalWording.menuSymbol, "clock")
        XCTAssertNotNil(NSImage(systemSymbolName: ScheduledDeployRemovalWording.menuSymbol, accessibilityDescription: nil))
        let source: String = try String(
            contentsOf: UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("QuartzTeachers/Views/SidebarView.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(source.contains("Button(ScheduledDeployRemovalWording.menuItem, systemImage: ScheduledDeployRemovalWording.menuSymbol)"))
    }

    // MARK: - Helpers

    static func firstDatePicker(in view: NSView) -> NSDatePicker? {
        if let picker = view as? NSDatePicker {
            return picker
        }
        for subview in view.subviews {
            if let found = firstDatePicker(in: subview) {
                return found
            }
        }
        return nil
    }
}
