import AppKit
import SwiftUI

/// Under Roll Over's "A new address" (#915): the short word that tells the new
/// website's address from the old one's, and the address it makes.
struct RollOverAddressWordField: View {

    // MARK: - Stored properties

    @Binding var question: RollOverAddressWord.Question

    // MARK: - Computed properties

    /// Said at once: nothing can go on until it is put right.
    var problem: String? {
        return question.isUsed ? AssistWording.menuRollOverWordUsed : nil
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(AssistWording.menuRollOverWordLabel)
                .fixedSize(horizontal: false, vertical: true)
            AddressWordBox(word: $question.word)
                .borderedTextField()
                .refusedEntry(problem)
                .frame(width: 200)
                .accessibilityLabel(Text(AssistWording.menuRollOverWordLabel))
                .accessibilityIdentifier("rollOverAddressWord")
            if let problem {
                RefusedEntry.sentence(problem)
                    .font(.caption)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("rollOverAddressWordUsed")
            } else {
                Text(AssistWording.menuRollOverStudentsWillOpen(address: question.address))
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("rollOverAddress")
            }
        }
        .padding(.leading, 20)
    }
}

/// The word's box: AppKit's own text field, because SwiftUI's goes on showing
/// what was typed when the settled text has not changed (#1147).
struct AddressWordBox: NSViewRepresentable {

    // MARK: - Stored properties

    @Binding var word: String

    // MARK: - Functions

    func makeCoordinator() -> AddressWordEntry {
        return AddressWordEntry(word: $word)
    }

    func makeNSView(context: Context) -> NSTextField {
        let field: NSTextField = FieldThatTakesTheKeyboard(string: word)
        field.placeholderString = AssistWording.menuRollOverWordExample
        field.usesSingleLineMode = true
        field.cell?.isScrollable = true
        field.delegate = context.coordinator
        return field
    }

    func updateNSView(_ field: NSTextField, context: Context) {
        field.isEnabled = context.environment.isEnabled
        context.coordinator.word = $word
        if field.stringValue != word && field.currentEditor() == nil {
            field.stringValue = word
        }
    }
}

/// Takes the keyboard when it appears, which is when its choice is chosen.
final class FieldThatTakesTheKeyboard: NSTextField {

    // MARK: - Functions

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        window?.makeFirstResponder(self)
    }
}

/// Settles the box on letters and digits inside the change itself, so the box
/// and the word are never apart.
@MainActor
final class AddressWordEntry: NSObject, NSTextFieldDelegate {

    // MARK: - Stored properties

    var word: Binding<String>

    // MARK: - Initializer

    init(word: Binding<String>) {
        self.word = word
    }

    // MARK: - Functions

    func controlTextDidChange(_ notification: Notification) {
        guard let field = notification.object as? NSTextField else {
            return
        }
        let editor: NSTextView? = field.currentEditor() as? NSTextView
        if let editor, editor.hasMarkedText() {
            // An accent being typed: settled once it is whole.
            return
        }
        let typed: NSString = field.stringValue as NSString
        var place: Int = typed.length
        if let editor {
            place = min(editor.selectedRange().location, typed.length)
        }
        let kept: (before: String, after: String) = RollOverAddressWord.settled(
            before: typed.substring(to: place), after: typed.substring(from: place)
        )
        let settled: String = kept.before + kept.after
        if settled != typed as String {
            field.stringValue = settled
            // The insertion point stays after the same letters.
            editor?.setSelectedRange(NSRange(location: kept.before.utf16.count, length: 0))
        }
        if word.wrappedValue != settled {
            word.wrappedValue = settled
        }
    }
}
