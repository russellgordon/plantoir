import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The facts sheet's shape (#834, #1000), measured on the laid-out sheet: one
/// width, two columns that meet, a long fact wrapping in its own, and the
/// message before the facts. And the Reference Courses heading's button opens
/// exactly the heading's menu.
@MainActor
final class FactsQuestionTests: XCTestCase {

    // MARK: - Functions

    func allViews(in view: NSView) -> [NSView] {
        var found: [NSView] = [view]
        for child in view.subviews {
            found.append(contentsOf: allViews(in: child))
        }
        return found
    }

    private func runUntil(timeout: TimeInterval, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    /// The question about a name that is taken, with a backup name as long as a
    /// real one gets.
    static func replaceQuestion(folder: String, date: String?) -> FactsQuestion {
        return FactsQuestion(
            title: ReferenceReplaceWording.title(course: "ICS3U", group: "2025–26"),
            message: ReferenceReplaceWording.message,
            rows: ReferenceReplaceWording.rows(
                sections: "3 sections", pages: "140 pages", date: date, folder: folder, keepBothAdds: "ICS3U 2"
            ),
            action: ReferenceReplaceWording.confirmButton,
            cancel: ReferenceReplaceWording.stopButton,
            otherAction: ReferenceReplaceWording.keepBothButton,
            otherActionLeads: true
        )
    }

    /// Every question the app shows in this sheet, with long facts too.
    static func everyQuestion() throws -> [(String, FactsQuestion)] {
        return try QuestionRowsContractTests.fiveQuestions() + [
            ("The name is taken", replaceQuestion(folder: "ICS3U-2025", date: "12 November 2026")),
            ("The name is taken, no date", replaceQuestion(folder: "ICS3U-2025", date: nil)),
            ("The name is taken, a long folder", replaceQuestion(folder: "SPH4U-Physics-Section-Two-2025-26", date: "12 November 2026")),
            ("Share without a password", PlanSharing.warningQuestion(shared: 3, heldBack: 1, keysInShared: 2)),
            ("After Change Password", PlanSharing.newPasswordQuestion(earlierYearShared: true)),
        ]
    }

    /// A folder path, the longest kind of fact, with no space to break at in
    /// its longest part.
    static let longPath: String = "/Volumes/School-Drive/Websites/Computer-Science/2026-27/ICS3U-website-for-all-sections/section1"

    /// The height a view takes at the width it is given.
    func height(of view: some View, width: CGFloat) -> CGFloat {
        let host: NSHostingView = NSHostingView(rootView: view.frame(width: width))
        return host.fittingSize.height
    }

    func sheet(for question: FactsQuestion) -> FactsQuestionSheet {
        return FactsQuestionSheet(question: question, identifier: "test", goAhead: {}, cancel: {})
    }

    /// Where the ink of the facts falls, in points: for each line of text,
    /// how far its label reaches and where its value starts, on either side
    /// of the empty strip between the two columns.
    struct Columns {

        // MARK: - Stored properties

        let gutterStart: CGFloat
        let gutterEnd: CGFloat
        let labelEnds: [CGFloat]
        let valueStarts: [CGFloat]
        let lastInk: CGFloat
        let width: CGFloat
    }

    /// Draws the facts in Light, at two pixels a point, and measures them.
    func columns(of rows: [FactsQuestionRow], width: CGFloat) throws -> Columns {
        let scale: Int = 2
        let view: some View = FactsQuestionFacts(rows: rows, identifier: "test")
            .frame(width: width)
            .background(Color.white)
            .environment(\.colorScheme, .light)
        let host: NSHostingView = NSHostingView(rootView: view)
        host.appearance = NSAppearance(named: .aqua)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: width, height: 600),
            styleMask: [.borderless], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = host
        window.setContentSize(host.fittingSize)
        defer {
            window.contentView = nil
            window.close()
        }
        _ = runUntil(timeout: 0.3) { false }
        host.layoutSubtreeIfNeeded()
        let size: NSSize = host.bounds.size
        let picture: NSBitmapImageRep = try XCTUnwrap(NSBitmapImageRep(
            bitmapDataPlanes: nil, pixelsWide: Int(size.width) * scale, pixelsHigh: Int(size.height) * scale,
            bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
            colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0
        ))
        picture.size = size
        host.cacheDisplay(in: host.bounds, to: picture)

        // Ink is anything much darker than a tint: a letter.
        var ink: [[Bool]] = []
        for y in 0..<picture.pixelsHigh {
            var line: [Bool] = []
            for x in 0..<picture.pixelsWide {
                let brightness: CGFloat = picture.colorAt(x: x, y: y)?.brightnessComponent ?? 1.0
                line.append(brightness < 0.5)
            }
            ink.append(line)
        }
        // The widest strip no letter touches, between the first and last ink.
        var inkedColumns: [Int] = []
        for x in 0..<picture.pixelsWide {
            for y in 0..<picture.pixelsHigh where ink[y][x] {
                inkedColumns.append(x)
                break
            }
        }
        XCTAssertFalse(inkedColumns.isEmpty, "nothing was drawn")
        var gutterStart: Int = 0
        var gutterEnd: Int = 0
        var index: Int = 1
        while index < inkedColumns.count {
            if inkedColumns[index] - inkedColumns[index - 1] > gutterEnd - gutterStart {
                gutterStart = inkedColumns[index - 1]
                gutterEnd = inkedColumns[index]
            }
            index += 1
        }
        // Each line of text: a run of rows with ink in it.
        var labelEnds: [CGFloat] = []
        var valueStarts: [CGFloat] = []
        var labelEnd: Int?
        var valueStart: Int?
        for y in 0...picture.pixelsHigh {
            var hasInk: Bool = false
            if y < picture.pixelsHigh {
                for x in 0..<picture.pixelsWide where ink[y][x] {
                    hasInk = true
                    if x <= gutterStart {
                        labelEnd = max(labelEnd ?? x, x)
                    } else {
                        valueStart = min(valueStart ?? x, x)
                    }
                }
            }
            if !hasInk {
                if let labelEnd {
                    labelEnds.append(CGFloat(labelEnd) / CGFloat(scale))
                }
                if let valueStart {
                    valueStarts.append(CGFloat(valueStart) / CGFloat(scale))
                }
                labelEnd = nil
                valueStart = nil
            }
        }
        return Columns(
            gutterStart: CGFloat(gutterStart) / CGFloat(scale),
            gutterEnd: CGFloat(gutterEnd) / CGFloat(scale),
            labelEnds: labelEnds,
            valueStarts: valueStarts,
            lastInk: CGFloat(inkedColumns.last ?? 0) / CGFloat(scale),
            width: size.width
        )
    }

    /// Labels end on one line and values start on another, whatever wraps.
    func checkTheColumns(of rows: [FactsQuestionRow], what: String) throws {
        let found: Columns = try columns(of: rows, width: 440)
        XCTAssertGreaterThanOrEqual(found.gutterEnd - found.gutterStart, 10, "\(what): no clear strip between labels and facts")
        XCTAssertGreaterThanOrEqual(found.labelEnds.count, rows.count, what)
        XCTAssertGreaterThanOrEqual(found.valueStarts.count, rows.count, what)
        for end in found.labelEnds {
            XCTAssertEqual(end, found.gutterStart, accuracy: 3, "\(what): a label does not end where the others do")
        }
        for start in found.valueStarts {
            XCTAssertEqual(start, found.gutterEnd, accuracy: 3, "\(what): a fact does not start where the others do")
        }
        XCTAssertLessThanOrEqual(found.lastInk, found.width - 10, "\(what): a fact runs to the edge")
    }

    // MARK: - Tests

    /// One width for every question, whatever it holds (#1000).
    func testEveryQuestionHasTheOneWidth() throws {
        for (what, question) in try FactsQuestionTests.everyQuestion() {
            let host: NSHostingView<FactsQuestionSheet> = NSHostingView(rootView: sheet(for: question))
            XCTAssertEqual(host.fittingSize.width, 480, what)
        }
    }

    /// Labels right-aligned against left-aligned facts, on every question
    /// (#1000), measured on what is drawn.
    func testLabelsAndFactsMeetInTwoColumns() throws {
        for (what, question) in try FactsQuestionTests.everyQuestion() {
            try checkTheColumns(of: question.rows, what: what)
        }
    }

    /// A folder path wraps inside its own column, all of it shown (#1000):
    /// twice the path takes more lines, so none of it is cut short.
    func testALongFactWrapsInItsOwnColumn() throws {
        let short: [FactsQuestionRow] = [
            FactsQuestionRow(label: "Kept on", value: "12 November 2026"),
            FactsQuestionRow(label: "Backed up first as", value: "ICS3U"),
        ]
        let long: [FactsQuestionRow] = [
            short[0],
            FactsQuestionRow(label: "Backed up first as", value: FactsQuestionTests.longPath),
        ]
        let twice: [FactsQuestionRow] = [
            short[0],
            FactsQuestionRow(label: "Backed up first as", value: FactsQuestionTests.longPath + FactsQuestionTests.longPath),
        ]
        try checkTheColumns(of: long, what: "a long path")
        try checkTheColumns(of: twice, what: "a path twice as long")
        let shortHeight: CGFloat = height(of: FactsQuestionFacts(rows: short, identifier: "test"), width: 440)
        let longHeight: CGFloat = height(of: FactsQuestionFacts(rows: long, identifier: "test"), width: 440)
        let twiceHeight: CGFloat = height(of: FactsQuestionFacts(rows: twice, identifier: "test"), width: 440)
        XCTAssertGreaterThan(longHeight, shortHeight + 12, "the path did not wrap")
        XCTAssertGreaterThan(twiceHeight, longHeight + 24, "the longer path was cut short")
    }

    /// The sheet grows with its facts, so nothing in it is squeezed or
    /// clipped: whatever the facts need, the sheet adds to.
    func testTheSheetIsAsTallAsWhatItHolds() {
        var extras: [CGFloat] = []
        for folder in ["ICS3U", FactsQuestionTests.longPath] {
            let question: FactsQuestion = FactsQuestionTests.replaceQuestion(folder: folder, date: nil)
            let facts: CGFloat = height(of: FactsQuestionFacts(rows: question.rows, identifier: "test"), width: 440)
            let host: NSHostingView<FactsQuestionSheet> = NSHostingView(rootView: sheet(for: question))
            extras.append(host.fittingSize.height - facts)
        }
        XCTAssertEqual(extras[0], extras[1], accuracy: 1, "a long fact was squeezed")
        // Margins (20 and 20), the picture (52), the space under the question
        // (18), the space above the buttons (26) and a button (20 or more).
        XCTAssertGreaterThanOrEqual(extras[0], 156, "there is no clear space above the buttons")
    }

    /// The title is the 17-point style, the sentence 13 and the facts 12
    /// (#1000), through the system's text styles.
    func testTheThreeSizesAreTheSystemsTextStyles() throws {
        XCTAssertEqual(NSFont.preferredFont(forTextStyle: .title2).pointSize, 17)
        XCTAssertEqual(NSFont.preferredFont(forTextStyle: .body).pointSize, 13)
        XCTAssertEqual(NSFont.preferredFont(forTextStyle: .callout).pointSize, 12)
        let code: String = TextFieldStyleScanTests.codeWithoutComments(try FactsQuestionTests.source())
        XCTAssertTrue(code.contains(".font(.title2.bold())"))
        XCTAssertTrue(code.contains(".font(.body)"))
        XCTAssertTrue(code.contains(".font(.callout)"))
        XCTAssertFalse(code.contains(".secondary)"), "nothing in the sheet is pale grey")
    }

    /// The words on the tinted block: 4.5:1 or more in Light and Dark, on
    /// every background a sheet has. Increase Contrast is not tested: both
    /// colours are the system's own and follow it, but an appearance made by
    /// name for it reports itself as the plain one in a test.
    func testTheFactsAreReadableOnTheirTint() {
        let cases: [(NSAppearance.Name, [String])] = [
            (.aqua, ["FFFFFF", "ECECEC", "E0E0E0"]),
            (.darkAqua, ["1E1E1E", "2D2D2D", "3C3C3C"]),
        ]
        for (name, backgrounds) in cases {
            let appearance: NSAppearance = NSAppearance(named: name)!
            for background in backgrounds {
                let tinted: String = drawn(FactsQuestionFacts.tint, over: background, in: appearance)
                let words: String = drawn(NSColor.labelColor, over: tinted, in: appearance)
                let ratio: Double = StatusColourTests.contrastRatio(words, tinted)
                XCTAssertGreaterThanOrEqual(ratio, 4.5, "\(name.rawValue): #\(words) on #\(tinted) is \(ratio)")
                XCTAssertNotEqual(tinted, background, "the block is not tinted")
            }
        }
    }

    /// A partly transparent colour as it is drawn over an opaque one.
    func drawn(_ colour: NSColor, over background: String, in appearance: NSAppearance) -> String {
        var result: String = ""
        appearance.performAsCurrentDrawingAppearance {
            let top: NSColor = colour.usingColorSpace(.sRGB) ?? colour
            let opacity: Double = Double(top.alphaComponent)
            let below: [Character] = Array(background)
            var start: Int = 0
            for channel in [top.redComponent, top.greenComponent, top.blueComponent] {
                let under: Double = Double(Int(String(below[start...(start + 1)]), radix: 16) ?? 0)
                let mixed: Int = Int((Double(channel) * 255.0 * opacity + under * (1.0 - opacity)).rounded())
                result += String(format: "%02X", mixed)
                start += 2
            }
        }
        return result
    }

    static func source() throws -> String {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Helpers/FactsQuestionSheet.swift")
        return try String(contentsOf: url, encoding: .utf8)
    }

    /// VoiceOver order: the title, a heading, then the sentence, then the
    /// facts; each fact is one element, read as "label, value", and the
    /// picture is not read.
    func testTheMessageComesBeforeTheRowsAndEachRowIsOneElement() throws {
        let text: String = try FactsQuestionTests.source()
        let title: Range<String.Index> = try XCTUnwrap(text.range(of: "Text(question.title)"))
        let message: Range<String.Index> = try XCTUnwrap(text.range(of: "Text(question.message)"))
        let facts: Range<String.Index> = try XCTUnwrap(text.range(of: "FactsQuestionFacts(rows: question.rows"))
        XCTAssertLessThan(title.lowerBound, message.lowerBound)
        XCTAssertLessThan(message.lowerBound, facts.lowerBound)
        XCTAssertNotNil(text.range(of: ".accessibilityAddTraits(.isHeader)"))
        XCTAssertNotNil(text.range(of: "Text(\"\\(row.label):\")\n"), "the colon is drawn here (R43-92)")
        XCTAssertNotNil(text.range(of: ".accessibilityLabel(Text(\"\\(row.label), \\(row.value)\"))"))
        // The keys themselves are pressed in `QuestionKeysTests` (#973).
        XCTAssertNotNil(text.range(of: ".keyboardShortcut(.cancelAction)"), "Cancel carries Escape")
        XCTAssertNil(text.range(of: "Button(\"\")"), "no hidden button (#973)")
        XCTAssertNil(text.range(of: ".opacity(0)"), "no hidden button (#973)")
        XCTAssertNotNil(text.range(of: ".onExitCommand {\n            cancel()"), "Escape is Cancel")
    }

    /// The heading's button opens exactly what the right-click offers,
    /// because both draw `ReferenceShelfHeadingMenu`; measured on the button
    /// AppKit draws for it.
    func testTheHeadingButtonOpensTheHeadingsMenu() throws {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 280, height: 60),
            styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSHostingView<AnyView> = NSHostingView(rootView: AnyView(ReferenceShelfHeading().environment(workspace)))
        window.contentView = host
        defer {
            window.contentView = nil
            window.close()
        }
        _ = runUntil(timeout: 0.5) { false }
        host.layoutSubtreeIfNeeded()
        var button: NSPopUpButton?
        for view in allViews(in: host) {
            if let found = view as? NSPopUpButton {
                button = found
            }
        }
        let shown: NSPopUpButton = try XCTUnwrap(button, "no menu button on the heading")
        let frame: NSRect = shown.convert(shown.bounds, to: nil)
        XCTAssertTrue(host.convert(host.bounds, to: nil).contains(frame), "the button is outside the heading \(frame)")
        XCTAssertTrue(shown.isEnabled, "the button is never disabled")
        // Its items are filled in only as it opens, which a test cannot do
        // without the screen; what it holds is pinned by the source below.
        let source: String = try String(
            contentsOf: URL(fileURLWithPath: #filePath)
                .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
                .appendingPathComponent("QuartzTeachers/Views/ReferenceShelfHeading.swift"),
            encoding: .utf8
        )
        XCTAssertEqual(source.components(separatedBy: "ReferenceShelfHeadingMenu(isTheRightClickMenu:").count - 1, 2, "the button and the right-click draw one list")
        let heading: String = String(source[source.startIndex..<(source.range(of: "struct ReferenceShelfHeadingMenu")?.lowerBound ?? source.endIndex)])
        XCTAssertNil(heading.range(of: ".disabled("), "the button itself is never disabled")
        XCTAssertNotNil(heading.range(of: ".accessibilityLabel(ReferenceGroupWording.headingMenuLabel)"))
        XCTAssertNotNil(heading.range(of: ".menuStyle(.borderlessButton)"), "the sidebar's own borderless control")
    }
}
