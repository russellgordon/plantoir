import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Course Settings draws one small preview for each section, from that
/// section's settings as they are now, and the chosen one is marked (#986).
///
/// The window tests draw the real page (`CourseDetailContent`) in a real
/// window beyond every display, click with real mouse events, and read the
/// window's accessibility tree and its pixels.
@MainActor
final class SectionPreviewTests: XCTestCase {

    // MARK: - Stored properties

    private var rootURL: URL!

    /// This class's own Undo list and trail, never the account's.
    private var listFolder: URL!
    private var previousStore: ProblemReportStore?

    /// What writes each hosted page's changes, waited for before the folders go.
    private var autosaves: [SettingsAutosave] = []

    private var hostedWindow: NSWindow?
    private let uniqueTitle: String = "section-previews-\(UUID().uuidString)"

    // MARK: - Computed properties

    /// The page names its window after the course, so the title the window is
    /// found by is put back each time.
    private var windowTitle: String {
        hostedWindow?.title = uniqueTitle
        hostedWindow?.subtitle = ""
        return uniqueTitle
    }

    // MARK: - Functions

    override func setUp() async throws {
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("section-previews-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("section-previews-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail", isDirectory: true))
    }

    override func tearDown() async throws {
        for autosave in autosaves {
            await autosave.untilEverythingIsWritten()
        }
        autosaves = []
        UndoJournalLocation.folderOverride = nil
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: rootURL)
    }

    private func makeCourse(sections: [Int]) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: try XCTUnwrap(rootURL))
        course.configuration.setSectionNumbers(sections)
        _ = try course.configuration.write(to: course.configFileURL)
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        return Course(code: course.code, directoryURL: course.directoryURL, configuration: loaded)
    }

    /// The course's Settings tab in a window of this size.
    private func host(
        _ course: Course, _ session: CourseSettingsSession, height: CGFloat = 4200, appearance: NSAppearance.Name = .aqua
    ) throws -> TableHost {
        let page = CourseDetailContent(course: course, session: session, showsPlanning: false) {
            Color.white
        }
        let host: TableHost = TableHost(page, size: NSSize(width: 760, height: height))
        host.window.appearance = NSAppearance(named: appearance)
        hostedWindow = host.window
        autosaves.append(session.autosave(for: course))
        host.pump(0.3)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        return host
    }

    /// Runs the main run loop until `condition` holds or `timeout` passes.
    private func runUntil(timeout: TimeInterval = 5, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    private func allViews(under view: NSView) -> [NSView] {
        var found: [NSView] = [view]
        for child in view.subviews {
            found.append(contentsOf: allViews(under: child))
        }
        return found
    }

    /// The section the "Settings for" pop-up button names.
    private func sectionInTheButton(_ host: TableHost) -> String? {
        return settingsForButton(host)?.titleOfSelectedItem
    }

    private func settingsForButton(_ host: TableHost) -> NSPopUpButton? {
        guard let content = host.window.contentView else {
            return nil
        }
        for view in allViews(under: content) {
            if let button = view as? NSPopUpButton, let title = button.titleOfSelectedItem, title.hasPrefix("Section ") {
                return button
            }
        }
        return nil
    }

    private func chooseWithTheButton(_ section: Int, _ host: TableHost) throws {
        let button: NSPopUpButton = try XCTUnwrap(settingsForButton(host), "no Settings for button")
        try XCTUnwrap(button.menu).performActionForItem(at: button.indexOfItem(withTitle: "Section \(section)"))
    }

    private func identifier(_ section: Int) -> String {
        return "sectionPreview-section\(section)"
    }

    private func preview(_ section: Int) -> AccessibilityTree.Element? {
        return AccessibilityTree(ofWindowTitled: windowTitle).elements(identifiedAs: identifier(section)).first
    }

    /// The sections with a preview in the window, in the order they are drawn.
    private func sectionsWithPreviews() -> [Int] {
        var found: [Int] = []
        let prefix: String = "sectionPreview-section"
        for element in AccessibilityTree(ofWindowTitled: windowTitle).elements {
            if element.identifier.hasPrefix(prefix), let number = Int(element.identifier.dropFirst(prefix.count)) {
                found.append(number)
            }
        }
        return found
    }

    /// The sections whose preview VoiceOver says is selected.
    private func sectionsMarked(among sections: [Int]) -> [Int] {
        var marked: [Int] = []
        let application: AXUIElement = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
        for section in sections {
            var nodes: [AXUIElement] = []
            AccessibilityTree.collectElements(identifiedAs: identifier(section), under: application, into: &nodes, depth: 0)
            for node in nodes {
                var value: CFTypeRef? = nil
                AXUIElementCopyAttributeValue(node, kAXSelectedAttribute as CFString, &value)
                if let isSelected = value as? Bool, isSelected {
                    marked.append(section)
                }
            }
        }
        return marked
    }

    /// A preview's frame in the window's content, from the bottom left.
    private func frameInWindow(_ section: Int, _ host: TableHost) throws -> NSRect {
        let frame: CGRect = try XCTUnwrap(preview(section), "no preview for Section \(section)").frame
        let primaryHeight: CGFloat = try XCTUnwrap(NSScreen.screens.first).frame.height
        let onScreen: NSRect = NSRect(
            x: frame.minX, y: primaryHeight - frame.maxY, width: frame.width, height: frame.height
        )
        return host.window.convertFromScreen(onScreen)
    }

    /// Whether a preview shows whole in its row, with the 3-point frame that
    /// marks the chosen one.
    private func showsWhole(_ section: Int, _ host: TableHost) -> Bool {
        guard let content = host.window.contentView, let frame = try? frameInWindow(section, host) else {
            return false
        }
        for view in allViews(under: content) {
            if let scroll = view as? NSScrollView, let document = scroll.documentView, document.frame.width > scroll.frame.width + 400 {
                let row: NSRect = scroll.convert(scroll.bounds, to: nil)
                return frame.minX - 3 >= row.minX && frame.maxX + 3 <= row.maxX
            }
        }
        return false
    }

    /// Clicks the middle of a preview with the mouse's own two events.
    private func click(_ section: Int, _ host: TableHost) throws {
        let frame: NSRect = try frameInWindow(section, host)
        for type in [NSEvent.EventType.leftMouseDown, NSEvent.EventType.leftMouseUp] {
            let event: NSEvent = try XCTUnwrap(NSEvent.mouseEvent(
                with: type, location: NSPoint(x: frame.midX, y: frame.midY), modifierFlags: [],
                timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: host.window.windowNumber,
                context: nil, eventNumber: 0, clickCount: 1, pressure: 1
            ))
            host.window.sendEvent(event)
        }
    }

    /// What the window has drawn.
    private func pixels(_ host: TableHost) throws -> NSBitmapImageRep {
        let content: NSView = try XCTUnwrap(host.window.contentView)
        let bitmap: NSBitmapImageRep = try XCTUnwrap(content.bitmapImageRepForCachingDisplay(in: content.bounds))
        content.cacheDisplay(in: content.bounds, to: bitmap)
        return bitmap
    }

    /// The pixels of one preview's likeness, without its frame or label.
    private func likeness(_ section: Int, _ host: TableHost) throws -> NSBitmapImageRep {
        let frame: NSRect = try frameInWindow(section, host)
        let bitmap: NSBitmapImageRep = try pixels(host)
        let scale: CGFloat = CGFloat(bitmap.pixelsWide) / host.window.contentView!.bounds.width
        let height: CGFloat = host.window.contentView!.bounds.height
        let inPixels: CGRect = CGRect(
            x: (frame.minX + 12) * scale, y: (height - frame.maxY + 12) * scale,
            width: (frame.width - 24) * scale, height: 120 * scale
        )
        return NSBitmapImageRep(cgImage: try XCTUnwrap(bitmap.cgImage?.cropping(to: inPixels)))
    }

    /// The colour in a preview's empty top-left corner: its background.
    private func cornerColour(_ section: Int, _ host: TableHost) throws -> NSColor {
        let drawn: NSBitmapImageRep = try likeness(section, host)
        return try XCTUnwrap(drawn.colorAt(x: drawn.pixelsWide / 4, y: drawn.pixelsHigh - 2)?.usingColorSpace(.sRGB))
    }

    // MARK: - Tests: the value

    func testEveryCaseOfTheContract() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("sectionPreviewLook")
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 10)
        for one in cases {
            let name: String = try XCTUnwrap(one["name"] as? String)
            let expected: [String: String] = try XCTUnwrap(one["expect"] as? [String: String], name)
            let configuration: CourseConfiguration = CourseConfiguration(
                values: try XCTUnwrap(one["config"] as? [String: Any], name), lastSavedData: Data()
            )
            let look: SectionPreviewLook = SectionPreviewLook(
                configuration: configuration, sectionNumber: try XCTUnwrap(one["section"] as? Int, name)
            )
            let made: [String: String] = [
                "siteTitle": look.siteTitle, "pageTitle": look.pageTitle,
                "background": look.backgroundHex, "text": look.textHex, "link": look.linkHex,
                "headerFont": look.headerFont, "bodyFont": look.bodyFont,
            ]
            XCTAssertEqual(made, expected, name)
        }
    }

    /// Every look a teacher can choose shows the link colour its website wears
    /// (#1195, `contracts/scheme-colours.json`): as the app loads it, light and
    /// dark, and, for a light one, in the section's picture and the swatches.
    func testEveryLookShowsTheLinkColourItsWebsiteWears() throws {
        let looks: [[String: String]] = try contractLooks()
        XCTAssertEqual(looks.count, 86)
        var lightLooksThatDiffer: Int = 0
        for look in looks {
            let schemeID: String = try XCTUnwrap(look["scheme"])
            let link: String = try XCTUnwrap(look["link"], schemeID)
            let scheme: ColourScheme = try XCTUnwrap(ColourSchemeCatalog.scheme(withID: schemeID), schemeID)
            if look["look"] == "darkMode" {
                XCTAssertEqual(scheme.darkModeColors["secondary"], link, "\(schemeID), dark")
                continue
            }
            XCTAssertEqual(look["look"], "lightMode", schemeID)
            XCTAssertEqual(scheme.lightModeColors["secondary"], link, "\(schemeID), light")
            XCTAssertEqual(scheme.swatchHexValues.first, link, "\(schemeID), the first swatch")
            let course: CourseConfiguration = CourseConfiguration(
                values: [
                    "course_code": "ICS3U", "section_numbers": [1], "color_schemes": ["section1": schemeID],
                ],
                lastSavedData: Data()
            )
            let picture: SectionPreviewLook = SectionPreviewLook(configuration: course, sectionNumber: 1)
            XCTAssertEqual(picture.linkHex, link, "\(schemeID), the picture")
            if link != look["written"] {
                lightLooksThatDiffer += 1
            }
        }
        XCTAssertEqual(lightLooksThatDiffer, 11, "the light looks whose own colour is too faint")
    }

    /// Only the link colour is not the scheme's own, and a scheme kept
    /// unlisted has the colours of the one it is the same as.
    func testEveryOtherColourIsTheSchemesOwn() throws {
        let file: URL = repositoryRoot().appendingPathComponent("support/colour_schemes.json")
        let written: [[String: Any]] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [[String: Any]]
        )
        XCTAssertEqual(ColourSchemeCatalog.schemes.count, written.count)
        for entry in written {
            let schemeID: String = try XCTUnwrap(entry["id"] as? String)
            let colours: [String: [String: String]] = try XCTUnwrap(entry["colors"] as? [String: [String: String]], schemeID)
            let scheme: ColourScheme = try XCTUnwrap(ColourSchemeCatalog.scheme(withID: schemeID), schemeID)
            var light: [String: String] = try XCTUnwrap(colours["lightMode"], schemeID)
            var dark: [String: String] = try XCTUnwrap(colours["darkMode"], schemeID)
            light["secondary"] = scheme.lightModeColors["secondary"]
            dark["secondary"] = scheme.darkModeColors["secondary"]
            XCTAssertEqual(scheme.lightModeColors, light, schemeID)
            XCTAssertEqual(scheme.darkModeColors, dark, schemeID)
            if let namedID = scheme.sameAs {
                let named: ColourScheme = try XCTUnwrap(ColourSchemeCatalog.scheme(withID: namedID), schemeID)
                XCTAssertEqual(scheme.lightModeColors, named.lightModeColors, schemeID)
                XCTAssertEqual(scheme.darkModeColors, named.darkModeColors, schemeID)
            }
        }
    }

    private func repositoryRoot() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    private func contractLooks() throws -> [[String: String]] {
        let file: URL = repositoryRoot().appendingPathComponent("contracts/scheme-colours.json")
        let contract: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        return try XCTUnwrap(contract["looks"] as? [[String: String]])
    }

    func testTheSampleWordsAreTheContracts() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        let pairs: [(String, String)] = [
            ("sectionPreviewWelcome", CourseSettingsWording.sectionPreviewWelcome(noun: .class)),
            ("sectionPreviewWelcomeLink", CourseSettingsWording.sectionPreviewWelcomeLink(noun: .class)),
            ("sectionPreviewStart", CourseSettingsWording.sectionPreviewStart(unitWord: "{unitWord}")),
            ("sectionPreviewStartLink", CourseSettingsWording.sectionPreviewStartLink(unitWord: "{unitWord}")),
            ("sectionPreviewSearch", CourseSettingsWording.sectionPreviewSearch),
        ]
        for (key, said) in pairs {
            XCTAssertEqual(said, block[key] as? String, key)
        }
        XCTAssertEqual(CourseSettingsWording.sectionPreviewSidebar(noun: .class), block["sectionPreviewSidebar"] as? [String])
        XCTAssertTrue(CourseSettingsWording.sectionPreviewWelcome(noun: .class).contains(CourseSettingsWording.sectionPreviewWelcomeLink(noun: .class)))
    }

    /// The sample line uses the course's own word for a unit (Round 43 ruling 76).
    func testTheStartLineUsesTheCoursesOwnUnitWord() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("sectionPreviewLook")
        let cases: [[String: Any]] = try XCTUnwrap(block["startLineCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 2)
        for one in cases {
            let name: String = try XCTUnwrap(one["name"] as? String)
            let look: SectionPreviewLook = SectionPreviewLook(
                configuration: CourseConfiguration(
                    values: try XCTUnwrap(one["config"] as? [String: Any], name), lastSavedData: Data()
                ),
                sectionNumber: 1
            )
            XCTAssertEqual(look.startLine, one["line"] as? String, name)
            XCTAssertEqual(look.startLink, one["link"] as? String, name)
            XCTAssertTrue(look.startLine.contains(look.startLink), name)
        }
    }

    // MARK: - Tests: the window

    func testEverySectionHasANamedPreviewAndTheChosenOneIsMarked() throws {
        let host: TableHost = try host(try makeCourse(sections: [1, 2]), CourseSettingsSession())
        defer {
            host.close()
        }
        XCTAssertEqual(sectionsWithPreviews(), [1, 2])
        for section in [1, 2] {
            let element: AccessibilityTree.Element = try XCTUnwrap(preview(section), "no preview for Section \(section)")
            XCTAssertEqual(element.role, "AXButton")
            XCTAssertEqual(element.names, ["Section \(section)"])
            XCTAssertGreaterThan(element.frame.width, 200, "it is drawn")
        }
        XCTAssertEqual(sectionsMarked(among: [1, 2]), [1])
        let row: NSRect = try frameInWindow(1, host)
        let button: NSPopUpButton = try XCTUnwrap(settingsForButton(host))
        XCTAssertLessThan(row.maxY, button.convert(button.bounds, to: nil).minY + 1, "the previews are under the button")
    }

    func testAClickAndTheButtonChooseTheSameSectionAndWriteNothing() throws {
        let course: Course = try makeCourse(sections: [1, 2])
        let before: Data = try Data(contentsOf: course.configFileURL)
        let host: TableHost = try host(course, CourseSettingsSession())
        defer {
            host.close()
        }
        try click(2, host)
        XCTAssertTrue(runUntil { sectionInTheButton(host) == "Section 2" }, "the button says \(sectionInTheButton(host) ?? "nothing")")
        XCTAssertTrue(runUntil { sectionsMarked(among: [1, 2]) == [2] })
        XCTAssertNotNil(
            AccessibilityTree(ofWindowTitled: windowTitle).elements(identifiedAs: "gradeInTitleToggle-section2").first,
            "Section 2's settings are shown"
        )

        try chooseWithTheButton(1, host)
        XCTAssertTrue(runUntil { sectionsMarked(among: [1, 2]) == [1] }, "the button's choice is marked")
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
    }

    func testAChangeRedrawsThatSectionsPreviewOnly() throws {
        let course: Course = try makeCourse(sections: [1, 2])
        let host: TableHost = try host(course, CourseSettingsSession())
        defer {
            host.close()
        }
        let first: Data? = try likeness(1, host).tiffRepresentation
        let second: Data? = try likeness(2, host).tiffRepresentation
        XCTAssertEqual(try likeness(1, host).tiffRepresentation, first, "two pictures of an unchanged preview are the same")
        try chooseWithTheButton(2, host)
        XCTAssertTrue(runUntil { sectionsMarked(among: [1, 2]) == [2] })
        XCTAssertEqual(try likeness(2, host).tiffRepresentation, second, "choosing it changes its frame, not its likeness")

        _ = AccessibilityTree.press(identifiedAs: "gradeInTitleToggle-section2", inWindowTitled: windowTitle)
        XCTAssertTrue(runUntil { !course.configuration.showsGradeInTitle(forSection: 2) })
        host.pump(0.2)
        XCTAssertNotEqual(try likeness(2, host).tiffRepresentation, second, "Section 2's preview follows its switch")
        XCTAssertEqual(try likeness(1, host).tiffRepresentation, first, "Section 1's does not change")
    }

    /// The word is in the picture as it is drawn, not only in the value.
    func testTheDrawnPreviewFollowsTheUnitWord() throws {
        let course: Course = try makeCourse(sections: [1])
        let host: TableHost = try host(course, CourseSettingsSession())
        defer {
            host.close()
        }
        let withUnit: Data? = try likeness(1, host).tiffRepresentation
        course.configuration.unitWord = "Module"
        host.pump(0.3)
        XCTAssertNotEqual(try likeness(1, host).tiffRepresentation, withUnit, "the drawn line still says Unit")
    }

    /// The preview is a picture of a website, so it keeps the scheme's light
    /// colours whatever the Mac's appearance.
    func testThePreviewKeepsTheSchemesLightColoursInDark() throws {
        for appearance in [NSAppearance.Name.aqua, NSAppearance.Name.darkAqua] {
            let course: Course = try makeCourse(sections: [1])
            course.configuration.setColourSchemeID("coastal-breeze", forSection: 1)
            let host: TableHost = try host(course, CourseSettingsSession(), appearance: appearance)
            defer {
                host.close()
            }
            let drawn: NSColor = try cornerColour(1, host)
            XCTAssertEqual(drawn.redComponent, 247.0 / 255.0, accuracy: 0.03, appearance.rawValue)
            XCTAssertEqual(drawn.greenComponent, 251.0 / 255.0, accuracy: 0.03, appearance.rawValue)
            XCTAssertEqual(drawn.blueComponent, 253.0 / 255.0, accuracy: 0.03, appearance.rawValue)
        }
    }

    func testEightSectionsScrollSidewaysAndTheChosenOneIsBroughtIntoView() throws {
        let sections: [Int] = [1, 2, 3, 4, 5, 6, 7, 8]
        let session: CourseSettingsSession = CourseSettingsSession()
        let host: TableHost = try host(try makeCourse(sections: sections), session)
        defer {
            host.close()
        }
        XCTAssertEqual(sectionsWithPreviews(), sections)
        let width: CGFloat = try XCTUnwrap(host.window.contentView).bounds.width
        XCTAssertGreaterThan(try frameInWindow(8, host).minX, width, "the last one starts out of view")
        let button: NSRect = try XCTUnwrap(settingsForButton(host)).convert(NSRect(x: 0, y: 0, width: 1, height: 1), to: nil)
        XCTAssertTrue(button.minX > 0 && button.minX < width, "the button stays in the window")

        try chooseWithTheButton(8, host)
        XCTAssertTrue(runUntil { showsWhole(8, host) }, "Section 8's preview is brought into view")
        XCTAssertLessThan(try frameInWindow(1, host).maxX, 0, "the row moved")
        let after: NSRect = try XCTUnwrap(settingsForButton(host)).convert(NSRect(x: 0, y: 0, width: 1, height: 1), to: nil)
        XCTAssertEqual(after.minX, button.minX, accuracy: 0.5, "nothing else moved")
    }

    /// Coming back to the form with a later section chosen.
    func testTheFormOpensWithTheChosenPreviewInView() throws {
        let session: CourseSettingsSession = CourseSettingsSession()
        session.chosenSection = 7
        let host: TableHost = try host(try makeCourse(sections: [1, 2, 3, 4, 5, 6, 7, 8]), session)
        defer {
            host.close()
        }
        XCTAssertTrue(runUntil { showsWhole(7, host) }, "Section 7's preview is in view")
    }
}
