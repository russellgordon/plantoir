import AppKit
import SwiftUI

/// One emoji, chosen any way the teacher likes: picked from the wizard's
/// presets, typed straight into the field, or taken from the macOS emoji
/// palette — the smiley button summons it, and whatever is chosen there
/// lands in the field. The field always holds exactly one emoji: the most
/// recently entered one wins, and anything that is not an emoji is ignored.
struct EmojiChoiceField: View {

    // MARK: - Stored properties

    let label: String

    @Binding var emoji: String

    /// What is typed in the box, settled as it is typed.
    @State var entry: EmojiEntry = EmojiEntry()

    // MARK: - Body

    var body: some View {
        LabeledContent(label) {
            HStack(spacing: 6) {
                Menu {
                    ForEach(EmojiCatalog.presets, id: \.self) { presetEmoji in
                        Button(presetEmoji) {
                            entry.isLeft()
                            emoji = presetEmoji
                        }
                    }
                } label: {
                    Text("Presets")
                }
                .fixedSize()

                EmojiEntryBox(emoji: $emoji, entry: entry)
                    .borderedTextField()
                    .frame(width: 44)
                    // Named by the row it sits in (#993, D40).
                    .accessibilityLabel(Text(label))
                    .accessibilityIdentifier("emojiChoiceField")

                Button {
                    // The palette types into whichever field has focus, so
                    // focus ours before summoning it — and empty it, so the
                    // choice arrives into a clean field rather than beside
                    // the old emoji.
                    entry.waitForANewEmoji()
                    NSApp.orderFrontCharacterPalette(nil)
                } label: {
                    Image(systemName: "face.smiling")
                        .contentShape(Rectangle())
                }
                .buttonStyle(.borderless)
                .help("Choose any emoji")
                // Named, not left to the symbol, which VoiceOver read as
                // "face.smiling" (#993, D18).
                .accessibilityLabel(Text(AccessibilityNames.chooseEmoji))
                .accessibilityIdentifier("emojiPaletteButton")
            }
        }
    }

    // MARK: - Functions

    /// The emoji the teacher just entered. When the text holds several —
    /// an insertion can land on either side of what was there — the one
    /// that DIFFERS from the previous choice is the new one; if they all
    /// match it, any of them will do. Nil when there is no emoji at all.
    static func newestEmoji(in text: String, previous: String) -> String? {
        var lastSeen: String?
        for character in text {
            if EmojiChoiceField.isEmoji(character) {
                let candidate: String = String(character)
                lastSeen = candidate
                if candidate != previous {
                    return candidate
                }
            }
        }
        return lastSeen
    }

    /// Whether one character (one grapheme cluster) reads as an emoji.
    /// Letters and digits report `isEmoji` in Unicode, so a lone scalar
    /// must also insist on emoji *presentation*; multi-scalar clusters
    /// (skin tones, ZWJ sequences like 🧑‍🚀, flags, keycaps) are trusted by
    /// their first scalar.
    static func isEmoji(_ character: Character) -> Bool {
        let scalars: [Unicode.Scalar] = Array(character.unicodeScalars)
        guard let firstScalar = scalars.first else {
            return false
        }
        if scalars.count > 1 {
            return firstScalar.properties.isEmoji
        }
        return firstScalar.properties.isEmojiPresentation && firstScalar.value > 0x238C
    }
}

/// The emoji box itself: AppKit's own text field, showing the one saved emoji.
///
/// Not SwiftUI's `TextField`, which cannot keep that promise (#1147). It shows
/// a text of its own; put back to one emoji through `onChange`, it stayed at
/// "🧪a" when two keys came quickly, because SwiftUI drops a change made
/// several times in one drawing. Given the saved emoji as its text instead, it
/// kept every letter typed, because the emoji had not changed.
struct EmojiEntryBox: NSViewRepresentable {

    // MARK: - Stored properties

    @Binding var emoji: String

    let entry: EmojiEntry

    // MARK: - Functions

    func makeNSView(context: Context) -> NSTextField {
        let field: NSTextField = NSTextField(string: emoji)
        field.alignment = .center
        field.usesSingleLineMode = true
        field.cell?.isScrollable = true
        field.delegate = entry
        entry.field = field
        entry.emoji = $emoji
        return field
    }

    func updateNSView(_ field: NSTextField, context: Context) {
        field.isEnabled = context.environment.isEnabled
        entry.emoji = $emoji
        entry.showTheSavedEmoji(emoji)
    }
}

/// Settles the emoji box on one emoji inside the very change that typing,
/// pasting, the palette or an Undo makes, before anything else can happen: the
/// box and the saved emoji are never left apart.
@MainActor
final class EmojiEntry: NSObject, NSTextFieldDelegate {

    // MARK: - Stored properties

    weak var field: NSTextField?

    /// The one saved emoji.
    var emoji: Binding<String>?

    /// The emoji that was saved when the teacher emptied the box, which stays
    /// empty while they decide. Nil when the box is not waiting for one.
    private var emojiWhenEmptied: String?

    // MARK: - Functions

    /// The box shows the saved emoji, unless it is being left empty. An emoji
    /// chosen elsewhere meanwhile shows at once.
    func showTheSavedEmoji(_ saved: String) {
        if emojiWhenEmptied == saved {
            return
        }
        emojiWhenEmptied = nil
        show(saved)
    }

    /// Gives the box the keyboard, and empties it for the next emoji.
    func waitForANewEmoji() {
        guard let field, let window = field.window else {
            return
        }
        window.makeFirstResponder(field)
        show("")
        emojiWhenEmptied = emoji?.wrappedValue
    }

    /// The box is no longer waiting for an emoji: one left empty goes back to
    /// showing the current choice.
    func isLeft() {
        emojiWhenEmptied = nil
        if let emoji {
            show(emoji.wrappedValue)
        }
    }

    /// One emoji the moment anything changes. An emptied box is left empty
    /// while the teacher decides; anything that is not an emoji is gone.
    func controlTextDidChange(_ notification: Notification) {
        guard let field, let emoji else {
            return
        }
        let typed: String = field.stringValue
        let saved: String = emoji.wrappedValue
        if typed.isEmpty {
            emojiWhenEmptied = saved
            return
        }
        emojiWhenEmptied = nil
        guard let newest = EmojiChoiceField.newestEmoji(in: typed, previous: saved) else {
            show(saved)
            return
        }
        show(newest)
        if newest != saved {
            emoji.wrappedValue = newest
        }
    }

    func controlTextDidEndEditing(_ notification: Notification) {
        isLeft()
    }

    /// Puts the text in the box, the insertion point after it.
    private func show(_ text: String) {
        guard let field, field.stringValue != text else {
            return
        }
        field.stringValue = text
        if let editor = field.currentEditor() {
            editor.selectedRange = NSRange(location: (text as NSString).length, length: 0)
        }
    }
}
