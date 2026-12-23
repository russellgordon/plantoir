import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Pins #994 (HIG findings D37, D38 and inconsistency 10): the orange a
/// caution wears and the red a stopping problem wears are readable in every
/// appearance, and no sentence in the app goes back to the system orange or
/// red, which are not.
///
/// The numbers are WCAG contrast ratios, the measure the HIG's Accessibility
/// page uses: at least 4.5:1 for text up to 17 points. No system setting is
/// changed: each of the four values (Light, Dark, and each with Increase
/// Contrast) is read from the Color Set in the asset catalog, which is what
/// ships, and the contrast is computed from it.
@MainActor
final class StatusColourTests: XCTestCase {

    // MARK: - Stored properties

    /// The minimum for text up to 17 points (HIG, Accessibility).
    let minimumRatio: Double = 4.5

    /// With Increase Contrast on, the HIG asks for "a significantly higher
    /// amount of visual differentiation"; the Dark Mode page's 7:1 "for
    /// custom foreground and background colors" is the bar used, on the
    /// plainest background.
    let increasedContrastRatio: Double = 7.0

    /// The lightest and darkest backgrounds a sentence sits on in Light: a
    /// white sheet, the grey of a sheet on glass (the inventory measured the
    /// system orange at 1.98:1 on one, which puts it near #ECECEC), and a
    /// grouped Form row's grey with margin to spare.
    let lightBackgrounds: [String] = ["FFFFFF", "ECECEC", "E0E0E0"]

    /// The same in Dark: the window background, a grouped Form row, and
    /// #3C3C3C, the lightest dark grey the app draws a sentence on (the
    /// review's figure, 2026-11-19).
    let darkBackgrounds: [String] = ["1E1E1E", "2D2D2D", "3C3C3C"]

    // MARK: - Contrast of every value that ships

    /// The caution orange: 4.5:1 or more on every background in all four
    /// variants, and 7:1 with Increase Contrast. The system orange it
    /// replaces measures 2.31:1 on white.
    func testTheCautionOrangeIsReadableInEveryVariant() throws {
        try assertReadable(StatusColour.warning)
    }

    /// The stopping red, the same. The system red measures 3.57:1 on white,
    /// and 3.31:1 on a dark Form row.
    func testTheStoppingRedIsReadableInEveryVariant() throws {
        try assertReadable(StatusColour.blocking)
    }

    /// The green of "Done" and "Finished" (#1005), the same. The system green
    /// measures 2.22:1 on white.
    func testTheFinishedGreenIsReadableInEveryVariant() throws {
        try assertReadable(StatusColour.finished)
    }

    /// Dark already passed with the system green, so Dark is unchanged: the
    /// Color Set's Dark value is the system green's own (#1005).
    func testTheFinishedGreenIsTheSystemsOwnInDark() throws {
        let values: [String: String] = try StatusColourTests.assetValues(of: .finished)
        XCTAssertEqual(values["dark"], "30D158")
    }

    /// The tick on the scheduled-deploy band when the news is good: the band
    /// is the same green at 12% over the window (#1005).
    func testTheFinishedGreenIsReadableOnItsOwnBand() throws {
        let values: [String: String] = try StatusColourTests.assetValues(of: .finished)
        let windows: [(String, String)] = [
            ("light", "FFFFFF"), ("lightIncreasedContrast", "FFFFFF"),
            ("light", "ECECEC"), ("lightIncreasedContrast", "ECECEC"),
            ("dark", "1E1E1E"), ("darkIncreasedContrast", "1E1E1E"),
        ]
        for (variant, window) in windows {
            let green: String = try XCTUnwrap(values[variant], variant)
            let band: String = StatusColourTests.blend(green, at: 0.12, over: window)
            let ratio: Double = StatusColourTests.contrastRatio(green, band)
            XCTAssertGreaterThanOrEqual(ratio, minimumRatio, "\(variant): #\(green) on #\(band) is \(ratio)")
        }
    }

    /// The Assistant's Deploy button (#1005): its white title on its tint,
    /// 4.5:1 in Light and Dark and 7:1 with Increase Contrast. White on the
    /// system orange measures 2.31:1.
    func testTheDeployButtonsTitleIsReadableOnItsTint() throws {
        let values: [String: String] = try StatusColourTests.assetValues(named: DeployButtonTint.assetName)
        let bars: [(String, Double)] = [
            ("light", minimumRatio), ("lightIncreasedContrast", increasedContrastRatio),
            ("dark", minimumRatio), ("darkIncreasedContrast", increasedContrastRatio),
        ]
        for (variant, bar) in bars {
            let tint: String = try XCTUnwrap(values[variant], variant)
            let ratio: Double = StatusColourTests.contrastRatio("FFFFFF", tint)
            XCTAssertGreaterThanOrEqual(ratio, bar, "\(variant): white on #\(tint) is \(ratio)")
        }
        XCTAssertNotNil(NSColor(named: DeployButtonTint.assetName), "it is in the asset catalog")
    }

    /// The Assistant's Go button (#1122): its white title on its tint, the
    /// bars the Deploy tint meets. White on the system blue is 4.02:1.
    func testTheGoButtonsTitleIsReadableOnItsTint() throws {
        let values: [String: String] = try StatusColourTests.assetValues(named: GoButtonTint.assetName)
        let bars: [(String, Double)] = [
            ("light", minimumRatio), ("lightIncreasedContrast", increasedContrastRatio),
            ("dark", minimumRatio), ("darkIncreasedContrast", increasedContrastRatio),
        ]
        for (variant, bar) in bars {
            let tint: String = try XCTUnwrap(values[variant], variant)
            let ratio: Double = StatusColourTests.contrastRatio("FFFFFF", tint)
            XCTAssertGreaterThanOrEqual(ratio, bar, "\(variant): white on #\(tint) is \(ratio)")
        }
        XCTAssertNotNil(NSColor(named: GoButtonTint.assetName), "it is in the asset catalog")
        let view: String = "Views/Assist/AssistWindowView.swift"
        try assertSource(view, wears: "GoButtonTint.color(accentIsBlue: accentIsBlue)", never: ".accentColor)")
        try assertSource(view, wears: "NSColor.systemColorsDidChangeNotification", never: "Timer")
    }

    /// The Go button follows the teacher's accent colour (#1122; HIG,
    /// Color): the readable blue stands in for Multicolor and Blue only.
    func testTheGoButtonFollowsAnAccentColourTheTeacherChose() throws {
        let choices: [(name: String, hue: CGFloat, saturation: CGFloat, isBlue: Bool)] = [
            ("Multicolor and Blue", 211, 1.00, true), ("the system blue", 208, 1.00, true),
            ("Graphite", 0, 0.00, false), ("Red", 358, 0.75, false), ("Orange", 28, 0.89, false),
            ("Yellow", 45, 0.85, false), ("Green", 106, 0.62, false), ("Purple", 299, 0.52, false),
            ("Pink", 332, 0.68, false),
        ]
        for choice in choices {
            let accent: NSColor = NSColor(
                colorSpace: .sRGB, hue: choice.hue / 360, saturation: choice.saturation, brightness: 0.9, alpha: 1
            )
            XCTAssertEqual(GoButtonTint.isBlue(accent), choice.isBlue, choice.name)
        }
        XCTAssertEqual(GoButtonTint.color(accentIsBlue: true), Color(GoButtonTint.assetName))
        XCTAssertEqual(GoButtonTint.color(accentIsBlue: false), Color.accentColor)
        try assertSource(
            "Views/Helpers/StatusColour.swift", wears: "isBlue(NSColor.controlAccentColor)", never: "AppleAccentColor"
        )
    }

    /// The blue symbol of a destination being deployed (#1122): 4.5:1 on
    /// every background. The system blue is 3.52:1 on a grey sheet.
    func testTheDeployingSymbolIsReadableInEveryVariant() throws {
        let values: [String: String] = try StatusColourTests.assetValues(named: DeployingSymbolColour.assetName)
        let grounds: [(String, [String])] = [
            ("light", lightBackgrounds), ("lightIncreasedContrast", lightBackgrounds),
            ("dark", darkBackgrounds), ("darkIncreasedContrast", darkBackgrounds),
        ]
        for (variant, backgrounds) in grounds {
            let blue: String = try XCTUnwrap(values[variant], variant)
            for background in backgrounds {
                let ratio: Double = StatusColourTests.contrastRatio(blue, background)
                XCTAssertGreaterThanOrEqual(ratio, minimumRatio, "\(variant): #\(blue) on #\(background) is \(ratio)")
            }
        }
        XCTAssertNotNil(NSColor(named: DeployingSymbolColour.assetName), "it is in the asset catalog")
        try assertSource(
            "Views/Section/DeployDestinationChecklist.swift", wears: "DeployingSymbolColour.color", never: "Color.blue"
        )
    }

    /// A view draws with one colour and no longer with another.
    func assertSource(_ path: String, wears wanted: String, never unwanted: String) throws {
        let source: String = try String(
            contentsOf: ActivityTrailWiringTests.productSourceFolderURL().appendingPathComponent(path), encoding: .utf8
        )
        XCTAssertTrue(source.contains(wanted), path)
        XCTAssertFalse(source.contains(unwanted), path)
    }

    /// "Cancelled", "Waiting for your answer…" and "Cancelling…" wear the
    /// primary label colour (#1005), readable in Light and Dark.
    func testTheStatesWearTheReadableLabelColour() throws {
        let light: NSAppearance = NSAppearance(named: .aqua)!
        let dark: NSAppearance = NSAppearance(named: .darkAqua)!
        for background in lightBackgrounds {
            let drawn: String = StatusColourTests.hex(of: NSColor.labelColor, in: light, over: background)
            let ratio: Double = StatusColourTests.contrastRatio(drawn, background)
            XCTAssertGreaterThanOrEqual(ratio, minimumRatio, "Light, on #\(background): \(ratio)")
        }
        for background in darkBackgrounds {
            let drawn: String = StatusColourTests.hex(of: NSColor.labelColor, in: dark, over: background)
            let ratio: Double = StatusColourTests.contrastRatio(drawn, background)
            XCTAssertGreaterThanOrEqual(ratio, minimumRatio, "Dark, on #\(background): \(ratio)")
        }
        let source: String = try String(
            contentsOf: ActivityTrailWiringTests.productSourceFolderURL()
                .appendingPathComponent("Views/Console/TaskProgressView.swift"),
            encoding: .utf8
        )
        let lines: [String] = source.components(separatedBy: "\n")
        for words in ["Label(\"Cancelled\"", "Label(\"Waiting for your answer…\"", "Label(\"Cancelling…\""] {
            var found: Bool = false
            var index: Int = 0
            while index < lines.count - 1 {
                if lines[index].contains(words) {
                    found = true
                    XCTAssertTrue(lines[index + 1].contains(".foregroundStyle(.primary)"), words)
                }
                index += 1
            }
            XCTAssertTrue(found, words)
        }
    }

    /// The system colours fail the same check, so the tests above are not
    /// passing for a reason that has nothing to do with the values chosen.
    func testTheSystemColoursFailTheSameCheckInLight() {
        let light: NSAppearance = NSAppearance(named: .aqua)!
        let orange: String = StatusColourTests.hex(of: NSColor.systemOrange, in: light)
        let red: String = StatusColourTests.hex(of: NSColor.systemRed, in: light)
        let minimum: Double = minimumRatio
        let orangeRatio: Double = StatusColourTests.contrastRatio(orange, "FFFFFF")
        let redRatio: Double = StatusColourTests.contrastRatio(red, "FFFFFF")
        XCTAssertLessThan(orangeRatio, minimum, orange)
        XCTAssertLessThan(redRatio, minimum, red)
    }

    /// Increase Contrast has a value of its own in Light and in Dark, and in
    /// Light it is the stronger of the two.
    func testIncreaseContrastHasItsOwnStrongerValues() throws {
        for kind in [StatusColour.warning, StatusColour.blocking, StatusColour.finished] {
            let values: [String: String] = try StatusColourTests.assetValues(of: kind)
            let kindName: String = "\(kind)"
            let light: String = try XCTUnwrap(values["light"], kindName)
            let lightIncreased: String = try XCTUnwrap(values["lightIncreasedContrast"], kindName)
            let dark: String = try XCTUnwrap(values["dark"], kindName)
            let darkIncreased: String = try XCTUnwrap(values["darkIncreasedContrast"], kindName)
            XCTAssertNotEqual(light, lightIncreased, kindName)
            XCTAssertNotEqual(dark, darkIncreased, kindName)
            let normalRatio: Double = StatusColourTests.contrastRatio(light, "FFFFFF")
            let increasedRatio: Double = StatusColourTests.contrastRatio(lightIncreased, "FFFFFF")
            XCTAssertGreaterThan(increasedRatio, normalRatio, kindName)
        }
    }

    /// The colour the app draws is the Color Set's: resolved in Light and
    /// in Dark it gives the catalog's Light and Dark values. (Increase
    /// Contrast is the system's to apply to an asset colour; on current
    /// macOS an appearance made as `.accessibilityHighContrastAqua` reports
    /// itself as plain Aqua, so the high-contrast values are checked from
    /// the catalog above, not by resolving here.)
    func testTheAppDrawsTheColorSetsValues() throws {
        for kind in [StatusColour.warning, StatusColour.blocking, StatusColour.finished] {
            let values: [String: String] = try StatusColourTests.assetValues(of: kind)
            let kindName: String = "\(kind)"
            let colour: NSColor = try XCTUnwrap(NSColor(named: kind.assetName), "\(kindName) is in the asset catalog")
            let drawnLight: String = StatusColourTests.hex(of: colour, in: NSAppearance(named: .aqua)!)
            let drawnDark: String = StatusColourTests.hex(of: colour, in: NSAppearance(named: .darkAqua)!)
            XCTAssertEqual(drawnLight, values["light"], kindName)
            XCTAssertEqual(drawnDark, values["dark"], kindName)
        }
    }

    /// The caution stays orange in every variant, and the stop stays red:
    /// their hues are far apart, so the two read as two kinds. (The darkest
    /// orange, Light with Increase Contrast, is #983C00: the brightest
    /// orange that reaches 7:1 on white. It is dark, so its symbol carries
    /// the kind as much as its hue.)
    func testTheCautionStaysOrangeAndTheStopStaysRed() throws {
        let orange: [String: String] = try StatusColourTests.assetValues(of: .warning)
        let red: [String: String] = try StatusColourTests.assetValues(of: .blocking)
        for (variant, value) in orange {
            let hue: Double = StatusColourTests.hue(of: value)
            XCTAssertTrue(hue >= 18 && hue <= 40, "orange \(variant) #\(value) has hue \(hue)")
        }
        for (variant, value) in red {
            let hue: Double = StatusColourTests.hue(of: value)
            XCTAssertTrue(hue >= 340 || hue <= 4, "red \(variant) #\(value) has hue \(hue)")
        }
        let green: [String: String] = try StatusColourTests.assetValues(of: .finished)
        for (variant, value) in green {
            let hue: Double = StatusColourTests.hue(of: value)
            XCTAssertTrue(hue >= 120 && hue <= 150, "green \(variant) #\(value) has hue \(hue)")
        }
    }

    // MARK: - Colour is never the only sign

    /// A caution and a stopping problem carry different symbols, so a
    /// teacher who cannot tell the two colours apart can still tell the two
    /// kinds apart (HIG, Color, "Inclusive color").
    func testTheTwoKindsCarryDifferentSymbols() {
        let cautionSymbol: String = StatusColour.warning.symbolName
        let stopSymbol: String = StatusColour.blocking.symbolName
        XCTAssertNotEqual(cautionSymbol, stopSymbol)
        for name in [cautionSymbol, stopSymbol, StatusColour.warning.filledSymbolName, StatusColour.blocking.filledSymbolName] {
            let image: NSImage? = NSImage(systemSymbolName: name, accessibilityDescription: nil)
            XCTAssertNotNil(image, name)
        }
    }

    // MARK: - On a selected row (D38)

    /// On a selected row a status colour gives way to the row's own text
    /// colour (white on the blue selection, 5.37:1), as the row's words do;
    /// the orange measured 1.45:1 there in the sidebar and 1.13:1 in the
    /// documents table.
    func testAStatusColourFollowsASelectedRow() {
        let followsWhenSelected: Bool = StatusColour.followsTheRow(prominence: .increased)
        let followsWhenNot: Bool = StatusColour.followsTheRow(prominence: .standard)
        XCTAssertTrue(followsWhenSelected)
        XCTAssertFalse(followsWhenNot)
    }

    /// The documents table is AppKit: its caution symbol follows the row
    /// through the cell's background style, which AppKit sets as the row's
    /// selection changes.
    func testTheTableCellsSymbolFollowsASelectedRow() {
        let cell: StatusTintedTableCellView = StatusTintedTableCellView()
        let image: NSImageView = NSImageView()
        cell.imageView = image
        cell.backgroundStyle = .emphasized
        let light: NSAppearance = NSAppearance(named: .aqua)!
        let selectedTint: NSColor = image.contentTintColor ?? NSColor.clear
        cell.backgroundStyle = .normal
        let plainTint: NSColor = image.contentTintColor ?? NSColor.clear
        let selectedHex: String = StatusColourTests.hex(of: selectedTint, in: light)
        let plainHex: String = StatusColourTests.hex(of: plainTint, in: light)
        let whiteHex: String = StatusColourTests.hex(of: NSColor.alternateSelectedControlTextColor, in: light)
        let orangeHex: String = StatusColourTests.hex(of: StatusColour.warning.nsColor, in: light)
        XCTAssertEqual(selectedHex, whiteHex)
        XCTAssertEqual(plainHex, orangeHex)
        XCTAssertNotEqual(selectedHex, plainHex)
    }

    // MARK: - Nothing goes back to the system orange, red or green

    /// Every orange, red or (#1005) green the app target draws comes from `StatusColour`.
    /// The scan covers every Swift file under `QuartzTeachers/` and every
    /// way one is written: `.orange`, `.red` and `.green` wherever they
    /// appear (`.foregroundStyle(.red)`, `.tint(.orange)`,
    /// `return … .red`, `.fill(.orange)`, `.foregroundColor(.red)`,
    /// `Color.orange`, `NSColor.red`), and `systemOrange`, `systemRed`
    /// and `systemGreen`.
    /// Comment lines are skipped. There are no exemptions since #1005;
    /// one added later is named with its reason, and fails if it matches nothing.
    func testNothingInTheAppUsesTheSystemOrangeRedOrGreen() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let files: [URL] = ActivityTrailWiringTests.swiftFiles(under: productFolder)
        XCTAssertGreaterThan(files.count, 100, "the scan found the app's sources")
        let systemColour: NSRegularExpression = try NSRegularExpression(
            pattern: "(^|[^A-Za-z0-9_])\\.(orange|red|green)\\b|system(Orange|Red|Green)\\b"
        )
        // File name, then a piece of the line, then why it is allowed.
        let exemptions: [(String, String, String)] = []
        var exemptionsUsed: Set<Int> = []
        var offences: [String] = []
        for file in files {
            let text: String = try String(contentsOf: file, encoding: .utf8)
            let lines: [String] = text.components(separatedBy: "\n")
            var lineNumber: Int = 0
            for line in lines {
                lineNumber += 1
                let trimmed: String = line.trimmingCharacters(in: .whitespaces)
                if trimmed.hasPrefix("//") {
                    continue
                }
                let range: NSRange = NSRange(line.startIndex..<line.endIndex, in: line)
                if systemColour.firstMatch(in: line, range: range) == nil {
                    continue
                }
                var exempted: Bool = false
                var index: Int = 0
                for (fileName, piece, _) in exemptions {
                    if file.lastPathComponent == fileName && StatusColourTests.line(lineNumber, of: lines, orTheTwoAboveContain: piece) {
                        exempted = true
                        exemptionsUsed.insert(index)
                    }
                    index += 1
                }
                if !exempted {
                    offences.append("\(file.lastPathComponent):\(lineNumber): \(trimmed)")
                }
            }
        }
        let report: String = offences.joined(separator: "\n")
        XCTAssertEqual(offences, [], report)
        var index: Int = 0
        for (fileName, piece, _) in exemptions {
            let used: Bool = exemptionsUsed.contains(index)
            XCTAssertTrue(used, "the exemption for \(fileName) (\(piece)) matches nothing now; remove it")
            index += 1
        }
    }

    // MARK: - Functions

    /// Fails for every background a value is below the minimum on, in every
    /// variant, naming the variant, the value and the ratio.
    func assertReadable(_ kind: StatusColour, file: StaticString = #filePath, line: UInt = #line) throws {
        let values: [String: String] = try StatusColourTests.assetValues(of: kind)
        let kindName: String = "\(kind)"
        let minimum: Double = minimumRatio
        let increasedMinimum: Double = increasedContrastRatio
        let cases: [(String, [String], Bool)] = [
            ("light", lightBackgrounds, false),
            ("lightIncreasedContrast", lightBackgrounds, true),
            ("dark", darkBackgrounds, false),
            ("darkIncreasedContrast", darkBackgrounds, true),
        ]
        for (variant, backgrounds, isIncreased) in cases {
            let foreground: String = try XCTUnwrap(values[variant], "\(kindName) has no \(variant) value")
            for background in backgrounds {
                let ratio: Double = StatusColourTests.contrastRatio(foreground, background)
                XCTAssertGreaterThanOrEqual(
                    ratio, minimum,
                    "\(kindName) \(variant): #\(foreground) on #\(background) is \(ratio)",
                    file: file, line: line
                )
            }
            if isIncreased {
                let plainest: String = backgrounds[0]
                let ratio: Double = StatusColourTests.contrastRatio(foreground, plainest)
                XCTAssertGreaterThanOrEqual(
                    ratio, increasedMinimum,
                    "\(kindName) \(variant): #\(foreground) on #\(plainest) is \(ratio)",
                    file: file, line: line
                )
            }
        }
    }

    /// Whether a line, or one of the two above it, contains a piece of text
    /// (a modifier usually sits a line or two under the view it colours).
    static func line(_ number: Int, of lines: [String], orTheTwoAboveContain piece: String) -> Bool {
        var index: Int = number - 1
        let lowest: Int = max(0, number - 3)
        while index >= lowest {
            if lines[index].contains(piece) {
                return true
            }
            index -= 1
        }
        return false
    }

    /// The four values of a Color Set, as six hex digits keyed by variant
    /// ("light", "lightIncreasedContrast", "dark", "darkIncreasedContrast"),
    /// read from the asset catalog's source.
    static func assetValues(of kind: StatusColour) throws -> [String: String] {
        return try assetValues(named: kind.assetName)
    }

    /// The same, for any Color Set beside the status colours.
    static func assetValues(named assetName: String) throws -> [String: String] {
        let url: URL = ActivityTrailWiringTests.productSourceFolderURL()
            .appendingPathComponent("StatusColours.xcassets", isDirectory: true)
            .appendingPathComponent(assetName + ".colorset", isDirectory: true)
            .appendingPathComponent("Contents.json")
        let data: Data = try Data(contentsOf: url)
        let root: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        let colours: [[String: Any]] = try XCTUnwrap(root["colors"] as? [[String: Any]])
        var result: [String: String] = [:]
        for entry in colours {
            var isDark: Bool = false
            var isHigh: Bool = false
            for appearance in (entry["appearances"] as? [[String: String]]) ?? [] {
                if appearance["appearance"] == "luminosity" && appearance["value"] == "dark" {
                    isDark = true
                }
                if appearance["appearance"] == "contrast" && appearance["value"] == "high" {
                    isHigh = true
                }
            }
            let colour: [String: Any] = try XCTUnwrap(entry["color"] as? [String: Any])
            let components: [String: String] = try XCTUnwrap(colour["components"] as? [String: String])
            var hex: String = ""
            for channel in ["red", "green", "blue"] {
                let written: String = try XCTUnwrap(components[channel])
                hex += written.replacingOccurrences(of: "0x", with: "").uppercased()
            }
            var key: String = isDark ? "dark" : "light"
            if isHigh {
                key += "IncreasedContrast"
            }
            result[key] = hex
        }
        return result
    }

    /// The hue, in degrees, of six hex digits.
    static func hue(of hex: String) -> Double {
        let characters: [Character] = Array(hex)
        let red: Double = Double(Int(String(characters[0...1]), radix: 16) ?? 0) / 255.0
        let green: Double = Double(Int(String(characters[2...3]), radix: 16) ?? 0) / 255.0
        let blue: Double = Double(Int(String(characters[4...5]), radix: 16) ?? 0) / 255.0
        let colour: NSColor = NSColor(srgbRed: red, green: green, blue: blue, alpha: 1.0)
        return Double(colour.hueComponent) * 360.0
    }

    /// The colour as six hex digits, resolved in an appearance.
    static func hex(of colour: NSColor, in appearance: NSAppearance) -> String {
        var result: String = ""
        appearance.performAsCurrentDrawingAppearance {
            let resolved: NSColor = colour.usingColorSpace(.sRGB) ?? colour
            let red: Int = Int((resolved.redComponent * 255.0).rounded())
            let green: Int = Int((resolved.greenComponent * 255.0).rounded())
            let blue: Int = Int((resolved.blueComponent * 255.0).rounded())
            result = String(format: "%02X%02X%02X", red, green, blue)
        }
        return result
    }

    /// The colour as it is drawn over an opaque background: a label colour is
    /// partly transparent, so what is read is the blend.
    static func hex(of colour: NSColor, in appearance: NSAppearance, over background: String) -> String {
        var alpha: Double = 1.0
        appearance.performAsCurrentDrawingAppearance {
            alpha = Double((colour.usingColorSpace(.sRGB) ?? colour).alphaComponent)
        }
        return blend(hex(of: colour, in: appearance), at: alpha, over: background)
    }

    /// Six hex digits at an opacity over six more.
    static func blend(_ top: String, at opacity: Double, over bottom: String) -> String {
        let topCharacters: [Character] = Array(top)
        let bottomCharacters: [Character] = Array(bottom)
        var result: String = ""
        for start in [0, 2, 4] {
            let above: Double = Double(Int(String(topCharacters[start...(start + 1)]), radix: 16) ?? 0)
            let below: Double = Double(Int(String(bottomCharacters[start...(start + 1)]), radix: 16) ?? 0)
            let mixed: Int = Int((above * opacity + below * (1.0 - opacity)).rounded())
            result += String(format: "%02X", mixed)
        }
        return result
    }

    /// The WCAG contrast ratio between two colours given as hex digits.
    static func contrastRatio(_ first: String, _ second: String) -> Double {
        let firstLuminance: Double = relativeLuminance(first)
        let secondLuminance: Double = relativeLuminance(second)
        let lighter: Double = max(firstLuminance, secondLuminance)
        let darker: Double = min(firstLuminance, secondLuminance)
        return (lighter + 0.05) / (darker + 0.05)
    }

    /// WCAG relative luminance of six hex digits.
    static func relativeLuminance(_ hex: String) -> Double {
        let characters: [Character] = Array(hex)
        let red: Double = linear(String(characters[0...1]))
        let green: Double = linear(String(characters[2...3]))
        let blue: Double = linear(String(characters[4...5]))
        return 0.2126 * red + 0.7152 * green + 0.0722 * blue
    }

    /// One channel, from two hex digits to linear light.
    static func linear(_ channel: String) -> Double {
        let value: Double = Double(Int(channel, radix: 16) ?? 0) / 255.0
        if value <= 0.04045 {
            return value / 12.92
        }
        return pow((value + 0.055) / 1.055, 2.4)
    }
}
