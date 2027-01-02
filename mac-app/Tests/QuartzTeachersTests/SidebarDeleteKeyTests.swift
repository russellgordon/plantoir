import XCTest
@testable import QuartzTeachers

/// The Delete key on a sidebar row (#457 item 4, the HIG sweep): it runs the
/// menu item `contracts/shared-rules.json` → `sidebarDeleteKey` names, under
/// that item's own enablement, so it asks the same question and can never do
/// what the greyed item would not.
@MainActor
final class SidebarDeleteKeyTests: XCTestCase {

    // MARK: - Tests

    func testEveryRowAsksForTheItemTheContractNames() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("sidebarDeleteKey")
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, SubjectMenuRules.Row.allCases.count, "one case per kind of row")
        for testCase in cases {
            let rowName: String = try XCTUnwrap(testCase["row"] as? String)
            let row: SubjectMenuRules.Row = try XCTUnwrap(SubjectMenuRules.Row(rawValue: rowName), "Unknown row \(rowName)")
            let expected: String? = testCase["item"] as? String
            XCTAssertEqual(SubjectMenuRules.deleteKeyItem(for: row)?.rawValue, expected, "row \(rowName)")
        }
    }

    /// A section of a course kept for reference: the key asks for Remove
    /// Section…, and that item is GREYED (`interface.whatIsWithheld`), so
    /// nothing is asked. Until the HIG sweep the item was live there.
    func testRemoveSectionIsWithheldOnAReferenceSection() {
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.hasFolder = true
        situation.obsidianInstalled = true
        situation.row = .section
        situation.keptForReference = true
        let enabled: Set<SubjectMenuRules.Item> = SubjectMenuRules.enabledItems(situation)
        XCTAssertFalse(enabled.contains(.removeSection), "Remove Section N is withheld on a reference course")
        situation.row = .course
        XCTAssertTrue(SubjectMenuRules.enabledItems(situation).contains(.removeCourse), "removing the whole course stays")
    }

    /// Under a sheet the key does nothing either: every item greys.
    func testNothingIsAskedUnderASheet() {
        for row in SubjectMenuRules.Row.allCases {
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            situation.hasFolder = true
            situation.row = row
            situation.sheetIsUp = true
            if let item = SubjectMenuRules.deleteKeyItem(for: row) {
                XCTAssertFalse(SubjectMenuRules.enabledItems(situation).contains(item), "row \(row.rawValue)")
            }
        }
    }

    /// The sidebar wires the key to the menu item's own runner.
    func testTheSidebarRunsTheMenuItem() throws {
        let sidebar: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("SidebarView.swift"), encoding: .utf8
        )
        XCTAssertTrue(sidebar.contains(".onDeleteCommand(perform: deleteCommand)"))
        XCTAssertTrue(
            FolderRenameGreysRowMenuTests.withSpacesCollapsed(sidebar).contains(
                "var deleteCommand: (() -> Void)? { if !workspace.selectedRowIsInTheList { return nil } return deleteKeyPressed }"
            ),
            "nil while the row is not in the list, which dims Edit ▸ Delete (#1164)"
        )
        let body: String = SheetConventionScanTests.functionBody(named: "deleteKeyPressed", in: sidebar)
        XCTAssertTrue(body.contains("if !workspace.selectedRowIsInTheList {"), "never on a row that is not in the list (#1164)")
        XCTAssertTrue(body.contains("SubjectMenuRules.deleteKeyItem(for: menuCommands.situation.row)"))
        XCTAssertTrue(body.contains("performFromTheKeyboardOrAButton(item)"), "through the item's own enablement check and closure")
    }
}

/// The sidebar's − button runs the same Remove item as the Delete key and
/// the menu bar, and is never enabled when that item is not (#457, the HIG
/// sweep's implementation review: it still removed a reference section). It
/// removes a selected group too (ruling 213.9), and only a row that is in the
/// list (ruling 213.10, `SidebarRowInTheListTests`).
@MainActor
final class SidebarMinusButtonTests: XCTestCase {

    // MARK: - Tests

    /// Every kind of row, by the contract, and the button's words.
    func testEveryRowRunsTheItemTheContractNames() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("sidebarDeleteKey")
        let rule: [String: Any] = try XCTUnwrap(section["minusButton"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, SubjectMenuRules.Row.allCases.count, "one case per kind of row")
        for testCase in cases {
            let rowName: String = try XCTUnwrap(testCase["row"] as? String)
            let row: SubjectMenuRules.Row = try XCTUnwrap(SubjectMenuRules.Row(rawValue: rowName), "Unknown row \(rowName)")
            XCTAssertEqual(SubjectMenuRules.minusButtonItem(for: row)?.rawValue, testCase["item"] as? String, "row \(rowName)")
        }
        let help: String = try XCTUnwrap(rule["help"] as? String)
        let sidebar: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("SidebarView.swift"), encoding: .utf8
        )
        // The button's own words, but for a course whose materials cannot be
        // copied (#1257, `MaterialsHoldTests`).
        XCTAssertTrue(sidebar.contains(".help(workspace.removeButtonHelp)"))
        XCTAssertEqual(WorkspaceModel(defaults: TestDefaults.make()).removeButtonHelp, help)
    }

    /// Return, by the contract: a course is renamed, a group opens Rename
    /// Group…, and a school year's own group answers nothing (ruling 213.8).
    func testReturnRunsTheItemTheContractNames() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("sidebarDeleteKey")
        let rule: [String: Any] = try XCTUnwrap(section["renameKey"] as? [String: Any])
        for testCase in try XCTUnwrap(rule["cases"] as? [[String: Any]]) {
            let why: String = try XCTUnwrap(testCase["why"] as? String)
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            situation.row = try XCTUnwrap(SubjectMenuRules.Row(rawValue: try XCTUnwrap(testCase["row"] as? String)), why)
            situation.keptForReference = testCase["keptForReference"] as? Bool ?? false
            if let kind = testCase["groupKind"] as? String {
                situation.groupKind = try XCTUnwrap(SubjectMenuRules.GroupKind(rawValue: kind), why)
            }
            let item: SubjectMenuRules.Item? = SubjectMenuRules.returnKeyItem(for: situation)
            XCTAssertEqual(item?.rawValue, testCase["item"] as? String, why)
            if let item {
                XCTAssertTrue(SubjectMenuRules.enabledItems(situation).contains(item), "the menu greys it: " + why)
            }
        }
    }

    func testTheMinusButtonIsGreyOnAReferenceSection() {
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.hasFolder = true
        situation.row = .section
        situation.keptForReference = true
        XCTAssertFalse(SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true), "Remove Section N is withheld on a reference course")
        situation.row = .course
        XCTAssertTrue(SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true), "removing the whole course stays")
        situation.keptForReference = false
        situation.row = .section
        XCTAssertTrue(SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true))
        situation.copying = true
        XCTAssertFalse(SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true), "not while the course is being copied")
        situation.copying = false
        situation.sheetIsUp = true
        XCTAssertFalse(SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true), "not under a sheet")
        for row in [SubjectMenuRules.Row.backup, .archived, .allBackups, .none] {
            situation.sheetIsUp = false
            situation.row = row
            XCTAssertNil(SubjectMenuRules.minusButtonItem(for: row))
            XCTAssertFalse(SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true), "row \(row.rawValue)")
        }
    }

    /// A group is removed only where Remove Group is live: one the teacher
    /// made, that nothing holds.
    func testTheMinusButtonFollowsRemoveGroup() {
        for kind in SubjectMenuRules.GroupKind.allCases {
            for isHeld in [false, true] {
                var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
                situation.row = .referenceGroup
                situation.groupKind = kind
                situation.groupHeld = isHeld
                XCTAssertEqual(
                    SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: true), kind == .made && !isHeld, kind.rawValue
                )
            }
        }
    }

    /// The button asks the rule and runs the item; it does not call
    /// `prepareRemoval` itself.
    func testTheButtonGoesThroughTheRule() throws {
        let sidebar: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("SidebarView.swift"), encoding: .utf8
        )
        let collapsed: String = FolderRenameGreysRowMenuTests.withSpacesCollapsed(sidebar)
        XCTAssertTrue(collapsed.contains(
            ".disabled(!SubjectMenuRules.minusButtonIsEnabled( menuCommands.situation, rowIsInTheList: workspace.selectedRowIsInTheList ))"
        ))
        XCTAssertTrue(collapsed.contains(
            "if workspace.selectedRowIsInTheList, let item = SubjectMenuRules.minusButtonItem(for: menuCommands.situation.row) {"
        ))
    }
}
