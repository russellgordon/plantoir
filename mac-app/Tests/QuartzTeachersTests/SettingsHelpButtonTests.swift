import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Every pane of Settings whose Help page is written has one round Help
/// button at its lower right, and it opens the page about that pane (#886,
/// rulings 274.2 and 271). Which page is `help/outline.json`'s
/// (`opensFrom`), the list the Windows app reads too.
@MainActor
final class SettingsHelpButtonTests: XCTestCase {

    // MARK: - Types

    /// The pages a pressed button asked for. Nothing is opened.
    @MainActor
    final class AskedFor {

        // MARK: - Stored properties

        var pages: [String] = []
    }

    /// A pane shown in a window of its own, and what was read there.
    struct ShownPane {

        // MARK: - Stored properties

        let buttons: [AccessibilityTree.Element]
        let faults: [String]
        let paneFrame: CGRect
        let formScrolls: Bool
        let pagesAskedFor: [String]
    }

    // MARK: - Stored properties

    /// The pane each of the outline's "settings:" lines is about.
    static let paneOfLine: [String: SettingsPane] = [
        "settings: the tips switch (#851)": .general,
        "settings: Settings > Assistant pane": .assistant,
        "settings: Settings > Preview pane": .preview,
        "settings: Settings > Obsidian pane": .obsidian,
        "settings: Settings > Deploying pane (after #696)": .deploying,
        "settings: Settings > Backups pane": .backups,
        "settings: the assistants pane (#855)": .otherAssistants,
    ]

    // MARK: - Functions

    static func repositoryRoot() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    /// The page the outline gives each pane.
    static func pagesInTheOutline() throws -> [SettingsPane: String] {
        let data: Data = try Data(contentsOf: repositoryRoot().appendingPathComponent("help/outline.json"))
        let outline: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        var found: [SettingsPane: String] = [:]
        for section in try XCTUnwrap(outline["sections"] as? [[String: Any]]) {
            for page in try XCTUnwrap(section["pages"] as? [[String: Any]]) {
                let lines: [String] = page["opensFrom"] as? [String] ?? []
                for line in lines {
                    if !line.hasPrefix("settings: ") {
                        continue
                    }
                    let pane: SettingsPane = try XCTUnwrap(paneOfLine[line], "no pane is known for the outline's line \(line)")
                    XCTAssertNil(found[pane], "the outline gives \(pane) two pages")
                    found[pane] = try XCTUnwrap(page["id"] as? String)
                }
            }
        }
        return found
    }

    static func isWritten(_ page: String) -> Bool {
        return FileManager.default.fileExists(
            atPath: repositoryRoot().appendingPathComponent("help/pages/\(page).md").path
        )
    }

    static func view(of pane: SettingsPane) -> AnyView {
        switch pane {
        case .general:
            return AnyView(GeneralSettingsView())
        case .assistant:
            return AnyView(AssistantSettingsView())
        case .preview:
            return AnyView(PreviewSettingsView())
        case .obsidian:
            return AnyView(ObsidianSettingsView())
        case .deploying:
            return AnyView(DeployingSettingsView())
        case .backups:
            return AnyView(BackupsSettingsView())
        case .otherAssistants:
            return AnyView(OtherAssistantsSettingsView())
        }
    }

    /// Shows `pane` as Settings does, off screen in a window with room to
    /// spare, so the pane is the size it asks for even if what it holds
    /// grows as it appears; reads its Help buttons, and presses them.
    func show(_ pane: SettingsPane, tallest: CGFloat = 4000) throws -> ShownPane {
        let askedFor: AskedFor = AskedFor()
        let shown: some View = SettingsHelpButtonTests.view(of: pane)
            .settingsPane(pane, tallest: tallest, openPage: { (page: String) in
                askedFor.pages.append(page)
            })
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("shownPane")
        let host: TableHost = TableHost(shown, size: NSSize(width: pane.width, height: 1200))
        defer {
            host.close()
        }
        let title: String = "settings-help-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let read: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(read.foundTheWindow, "the hosted window is not in the accessibility tree")

        let form: NSScrollView = try XCTUnwrap(
            LayoutAndSmallBehaviourTests.formScrollView(in: try XCTUnwrap(host.window.contentView)), "\(pane) has no form"
        )
        let held: CGFloat = form.documentView?.frame.height ?? 0
        let formScrolls: Bool = held > form.contentView.bounds.height + 1

        _ = AccessibilityTree.press(identifiedAs: SettingsHelpButton.identifier, inWindowTitled: title)
        host.pump(0.2)
        let paneFrame: CGRect = try XCTUnwrap(read.element(identifiedAs: "shownPane")).frame
        let buttons: [AccessibilityTree.Element] = read.elements(identifiedAs: SettingsHelpButton.identifier)
        for button in buttons {
            print("SettingsHelpButtonTests: \(pane), the button at \(button.frame) in \(paneFrame), named \(button.names)")
        }
        return ShownPane(
            buttons: buttons, faults: read.controlsNotNamedOnce(), paneFrame: paneFrame,
            formScrolls: formScrolls, pagesAskedFor: askedFor.pages
        )
    }

    /// Fails unless the button is whole, in the lower-right corner.
    func assertIsAtTheLowerRight(_ button: AccessibilityTree.Element, of paneFrame: CGRect, _ pane: SettingsPane) {
        XCTAssertTrue(paneFrame.contains(button.frame), "\(pane): the button at \(button.frame) is not all in \(paneFrame)")
        XCTAssertLessThan(paneFrame.maxX - button.frame.maxX, 40, "\(pane): the button is not at the right")
        XCTAssertLessThan(paneFrame.maxY - button.frame.maxY, 40, "\(pane): the button is not at the foot")
    }

    // MARK: - Tests

    /// The panes and the outline's "settings:" lines agree, both ways. A
    /// pane goes without only while its page is not written: the day General's
    /// page (`tips`) lands this fails until `SettingsPane.helpPage` names it.
    func testEachPaneOpensThePageTheOutlineGivesIt() throws {
        let owed: [SettingsPane: String] = try SettingsHelpButtonTests.pagesInTheOutline()
        for pane in SettingsPane.allCases {
            let page: String = try XCTUnwrap(owed[pane], "the outline has no page for \(pane)")
            if SettingsHelpButtonTests.isWritten(page) {
                XCTAssertEqual(pane.helpPage, page, "\(pane)'s page is written: its button must open it")
            } else {
                XCTAssertNil(pane.helpPage, "\(pane)'s page \(page) is not written, so there is nothing to open")
            }
        }
    }

    /// The Settings window makes each pane through `settingsPane`, with its
    /// own name, and hands in nothing in place of Help.
    func testTheSettingsWindowGivesEveryPaneItsOwnButton() throws {
        let source: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Settings/PlantoirSettingsView.swift"),
            encoding: .utf8
        )
        for pane in SettingsPane.allCases {
            let name: String = pane.rawValue.prefix(1).uppercased() + pane.rawValue.dropFirst()
            let made: String = "\(name)SettingsView()\n                .settingsPane(.\(pane.rawValue), tallest: placement.tallest)\n"
            XCTAssertTrue(source.contains(made), "\(pane) is not shown with its own Help button")
        }
        let button: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Settings/SettingsHelpButton.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(button.contains("openPage: @escaping @MainActor (String) -> Void = PlantoirHelpPage.open(anchor:)"))
    }

    /// One button in every pane that has a page, at the lower right, with a
    /// name VoiceOver reads once, pressed as VoiceOver and Full Keyboard
    /// Access press it; and none in a pane that has no page.
    func testEachPaneHasOneButtonAtItsLowerRightThatOpensItsPage() throws {
        for pane in SettingsPane.allCases {
            let shown: ShownPane = try show(pane)
            guard let page = pane.helpPage else {
                XCTAssertEqual(shown.buttons.count, 0, "\(pane) has no page and has a Help button")
                continue
            }
            XCTAssertEqual(shown.buttons.count, 1, "\(pane) does not have one Help button")
            guard let button = shown.buttons.first else {
                continue
            }
            XCTAssertEqual(button.role, "AXButton", "\(pane)")
            XCTAssertTrue(button.actions.contains("AXPress"), "\(pane): the button cannot be pressed without a pointer")
            for fault in shown.faults {
                XCTAssertFalse(fault.contains("id=[\(SettingsHelpButton.identifier)]"), "\(pane): \(fault)")
            }
            assertIsAtTheLowerRight(button, of: shown.paneFrame, pane)
            XCTAssertFalse(shown.formScrolls, "\(pane) scrolls at its own size: the button took room from it")
            XCTAssertEqual(shown.pagesAskedFor, [page], "\(pane)")
        }
    }

    /// On a short screen a tall pane's form scrolls above the button, which
    /// stays in sight, and the pane is still no taller than the screen allows.
    func testTheButtonStaysInSightWhileATallPaneScrolls() throws {
        let shown: ShownPane = try show(.assistant, tallest: 400)
        XCTAssertEqual(shown.pagesAskedFor, ["local-assistant"])
        XCTAssertTrue(shown.formScrolls, "nothing scrolls, so nothing was tested")
        XCTAssertLessThanOrEqual(shown.paneFrame.height, 401, "the pane is taller than the screen allows")
        let button: AccessibilityTree.Element = try XCTUnwrap(shown.buttons.first)
        assertIsAtTheLowerRight(button, of: shown.paneFrame, .assistant)
    }
}
