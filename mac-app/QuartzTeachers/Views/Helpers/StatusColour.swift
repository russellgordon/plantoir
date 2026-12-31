import AppKit
import SwiftUI

/// The two colours a sentence about a problem wears (#994, HIG findings D37,
/// D38 and inconsistency 10), the green of a task that finished (#1005), and
/// the symbol that goes with each.
///
/// Russell's ruling, 2026-11-18: **red for a problem that stops the teacher
/// going ahead** (a name already taken, a form that will not submit, an act
/// that failed), **orange for a caution they can go past** (dates before
/// today). A caution always carries its symbol; a problem that stops carries
/// the red mark, beside a row of a list, on a status line and, when something
/// failed, in a sheet still being filled in (ruling 282.2). What a box refuses
/// has the mark in the box and none before its sentence (`RefusedEntry`), so
/// colour is never the only sign (HIG, Color: "Avoid relying solely on color to
/// differentiate between objects, indicate interactivity, or communicate
/// essential information").
///
/// The values live in the asset catalog (`StatusColours.xcassets`,
/// `StatusWarning`, `StatusBlocking` and `StatusFinished`), each with Any, Dark, and High
/// Contrast variants of both, so the system picks the variant and redraws
/// when the teacher switches appearance or Increase Contrast (HIG, Dark
/// Mode: "When you need a custom color, add a Color Set asset to your app's
/// asset catalog"). A first version read the setting by hand and observed
/// nothing, so a change while the app ran was never shown.
///
/// Why not `.orange` and `.red`: the system orange measures 2.31:1 on a white
/// sheet in Light (1.98:1 measured on a real sheet), and the system red 3.57:1;
/// the minimum for text up to 17 points is 4.5:1 (HIG, Accessibility). The
/// system's Increase Contrast orange (R197 G83 B0) still measures only 3.74:1
/// on a sheet. So Light gets darker values of the same hues, with a darker
/// still variant for Increase Contrast ("If you define a custom color, make
/// sure to supply light and dark variants, and an increased contrast option
/// for each variant", HIG, Color). In Dark the orange is the system orange's
/// own published values (R255 G146 B48, and R255 G160 B86 with Increase
/// Contrast, from the HIG's Color page), which pass; the system red measures
/// 4.29:1 on a grouped Form row, so Dark gets a lighter red.
///
/// The green (#1005): the system green measures 2.22:1 on white in Light, so
/// Light gets a darker green; Dark keeps the system green's own published
/// values (R48 G209 B88, and R74 G217 B104 with Increase Contrast).
///
/// A state that is neither a problem nor a finish ("Cancelled", "Waiting for
/// your answer…", "Cancelling…") has no case here: it wears the system's
/// primary label colour (#1005), and its symbol says which state it is.
///
/// Every value is checked by `StatusColourTests` against the lightest and
/// darkest backgrounds a sentence sits on, in all four variants.
enum StatusColour {

    // MARK: - Stored properties

    /// Orange for a caution the teacher can go past.
    case warning

    /// Red for a problem that stops the teacher going ahead.
    case blocking

    /// Green for a task that finished (#1005).
    case finished

    // MARK: - Computed properties

    /// The Color Set's name in `StatusColours.xcassets`.
    nonisolated var assetName: String {
        switch self {
        case .warning:
            return "StatusWarning"
        case .blocking:
            return "StatusBlocking"
        case .finished:
            return "StatusFinished"
        }
    }

    /// The colour as AppKit draws it; the asset catalog resolves it for the
    /// appearance and for Increase Contrast.
    var nsColor: NSColor {
        return NSColor(named: assetName) ?? NSColor.labelColor
    }

    /// The same colour for SwiftUI, for a place whose background never
    /// changes (a tint behind a band, say). Text and symbols use `style`.
    var color: Color {
        return Color(assetName)
    }

    /// The style a sentence or symbol wears: this colour, except on a
    /// selected row, where it takes the selected row's text colour as the
    /// row's words do (#994, D38: no orange or red reaches 3:1 on the blue
    /// selection).
    var style: StatusStyle {
        return StatusStyle(kind: self)
    }

    /// The symbol that says the same thing as the colour: a triangle for a
    /// caution (the one the sidebar and every caution label already wear), the
    /// red circle with an exclamation mark for a problem that stops (ruling
    /// 221.16: the same mark a box wears that refuses what was typed), a tick
    /// for a finish. One symbol per meaning, app-wide.
    var symbolName: String {
        switch self {
        case .warning:
            return "exclamationmark.triangle"
        case .blocking:
            return RefusedEntry.symbolName
        case .finished:
            return "checkmark.circle"
        }
    }

    /// The filled form, for a symbol that stands on its own (a badge, a
    /// console outcome). The red mark is always the filled one.
    var filledSymbolName: String {
        switch self {
        case .blocking:
            return symbolName
        case .warning, .finished:
            return symbolName + ".fill"
        }
    }

    // MARK: - Functions

    /// A sentence in this colour, led by this symbol, as ONE `Text`, so the
    /// modifiers each place already gives it (font, wrapping, identifier)
    /// keep working, and it wraps as a sentence does. VoiceOver hears the
    /// sentence alone, exactly as before. Not for text a teacher can select
    /// and copy, because the symbol would be copied with it (`MarkedLine`); nor
    /// for the sentence of a box that wears the mark (`RefusedEntry.sentence`).
    func sentence(_ words: String) -> Text {
        let symbol: Image = Image(systemName: symbolName)
        return Text("\(symbol) \(words)")
            .foregroundStyle(style)
            .accessibilityLabel(Text(words))
    }

    /// A sentence that is a caution or a stopping problem only some of the
    /// time: in that kind's colour and symbol when there is one, plain
    /// otherwise.
    static func sentence(_ words: String, wornAs kind: StatusColour?) -> Text {
        if let kind {
            return kind.sentence(words)
        }
        return Text(words)
    }

    /// Whether a status colour gives way to the row's own text colour: on a
    /// selected row (increased background prominence) it does.
    nonisolated static func followsTheRow(prominence: BackgroundProminence) -> Bool {
        return prominence == .increased
    }
}

/// The tint of the Assistant's Deploy button (#1005): a darker orange, so
/// its white title is readable. White on the system orange measured 2.31:1
/// in Light and 2.23:1 in Dark. A button's tint and not a status, so it is
/// not a `StatusColour`; the same shades serve Light and Dark, because the
/// title is white in both.
enum DeployButtonTint {

    // MARK: - Stored properties

    /// The Color Set's name in `StatusColours.xcassets`.
    nonisolated static let assetName: String = "DeployButtonTint"

    // MARK: - Computed properties

    static var color: Color {
        return Color(assetName)
    }
}

/// The tint of the Assistant's Go button (#1122): a blue its white title
/// reads on at 4.5:1 or more. White on the system blue is 4.02:1.
///
/// Only the blue is replaced. A teacher who has chosen another accent colour
/// in System Settings sees that colour here, as on every other default
/// button (HIG, Color).
enum GoButtonTint {

    // MARK: - Stored properties

    /// The Color Set's name in `StatusColours.xcassets`.
    nonisolated static let assetName: String = "GoButtonTint"

    // MARK: - Functions

    /// Whether the Mac's accent colour is a blue now.
    static func theAccentIsBlue() -> Bool {
        return isBlue(NSColor.controlAccentColor)
    }

    /// Whether an accent colour is a blue, which this tint stands in for:
    /// Multicolor (blue in Plantoir) and Blue. Every other choice is worn as
    /// it is.
    ///
    /// Asked of the hue, not by comparing with `NSColor.systemBlue`: on
    /// macOS 26 the two blues differ.
    static func isBlue(_ accent: NSColor) -> Bool {
        guard let colour: NSColor = accent.usingColorSpace(.sRGB) else {
            return false
        }
        let hueInDegrees: CGFloat = colour.hueComponent * 360
        return colour.saturationComponent >= 0.5 && hueInDegrees >= 190 && hueInDegrees <= 230
    }

    static func color(accentIsBlue: Bool) -> Color {
        if accentIsBlue {
            return Color(assetName)
        }
        return Color.accentColor
    }
}

/// The blue of a destination being deployed (#1122), at least 4.5:1 on
/// every background it is drawn on. The system blue measures 3.52:1.
enum DeployingSymbolColour {

    // MARK: - Stored properties

    /// The Color Set's name in `StatusColours.xcassets`.
    nonisolated static let assetName: String = "DeployingSymbol"

    // MARK: - Computed properties

    static var color: Color {
        return Color(assetName)
    }
}

/// `StatusColour`'s style, resolved where it is drawn: the status colour,
/// or on a selected row the selected row's text colour.
struct StatusStyle: ShapeStyle {

    // MARK: - Stored properties

    let kind: StatusColour

    // MARK: - Functions

    nonisolated func resolve(in environment: EnvironmentValues) -> Color {
        if StatusColour.followsTheRow(prominence: environment.backgroundProminence) {
            return Color(nsColor: NSColor.alternateSelectedControlTextColor)
        }
        return Color(kind.assetName)
    }
}

/// A line in a status colour whose words can be selected and copied: the mark
/// stands beside the words rather than inside them, so a copy carries the
/// words alone.
struct MarkedLine: View {

    // MARK: - Stored properties

    let kind: StatusColour
    let words: String

    // MARK: - Body

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 4) {
            Image(systemName: kind.symbolName)
                .foregroundStyle(kind.style)
                // Decorative: the words beside it say it all.
                .accessibilityHidden(true)
            Text(words)
                .foregroundStyle(kind.style)
        }
        .accessibilityElement(children: .combine)
    }
}

/// The `MarkedLine` that says something failed (ruling 282.2).
struct FailedLine: View {

    // MARK: - Stored properties

    let words: String

    // MARK: - Body

    var body: some View {
        MarkedLine(kind: .blocking, words: words)
    }
}
