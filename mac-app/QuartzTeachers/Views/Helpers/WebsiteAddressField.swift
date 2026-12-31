import AppKit
import SwiftUI

/// The box a section's Netlify address is typed in, the fixed ending after
/// it, and the line under it (#1019). Capitals turn into small letters as they
/// are typed, so what the box shows is exactly what is sent.
struct WebsiteAddressField: View {

    // MARK: - Types

    /// What stands under the box (`websiteAddress.typedCases`, `under`).
    enum LineUnder: String {
        case nothing
        case addressNote
        case addressCannotBeUsed
    }

    // MARK: - Stored properties

    @Binding var address: String

    /// Return in the box.
    let onSubmit: () -> Void

    /// The window this box is in, so the text being typed is found in this
    /// window and no other.
    @State private var boxWindow: FinishesTheEditAsItsWindowCloses.FormWindow = .init()

    @FocusState private var hasTheKeyboard: Bool

    // MARK: - Computed properties

    /// Why what the box holds cannot be used, for its mark.
    var refusal: String? {
        if WebsiteAddressField.lineUnder(address) == .addressCannotBeUsed {
            return WebsiteAddressWording.addressCannotBeUsed
        }
        return nil
    }

    private var typedAddress: Binding<String> {
        return Binding(
            get: {
                return address
            },
            set: { (typed: String) in
                address = WebsiteAddress.held(typed: typed)
            }
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(WebsiteAddressWording.addressLabel)
                .font(.callout)
            HStack(alignment: .firstTextBaseline, spacing: 4) {
                TextField(WebsiteAddressWording.addressLabel, text: typedAddress)
                    .borderedTextField()
                    .refusedEntry(refusal)
                    .labelsHidden()
                    .accessibilityLabel(Text(WebsiteAddressWording.addressLabel))
                    .accessibilityIdentifier("websiteAddressField")
                    .focused($hasTheKeyboard)
                    .onSubmit {
                        onSubmit()
                    }
                    .onChange(of: hasTheKeyboard) { (_: Bool, hasItNow: Bool) in
                        if hasItNow {
                            tidyAsItIsTyped()
                        }
                    }
                    .background(WindowAccessor { (window: NSWindow) in
                        boxWindow.window = window
                    })
                Text(WebsiteAddressWording.addressSuffix)
                    .foregroundStyle(.secondary)
            }
            switch WebsiteAddressField.lineUnder(address) {
            case .nothing:
                EmptyView()
            case .addressNote:
                Text(WebsiteAddressWording.addressNote(address: address))
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("websiteAddressNote")
            case .addressCannotBeUsed:
                RefusedEntry.sentence(WebsiteAddressWording.addressCannotBeUsed)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("websiteAddressRefusal")
            }
        }
    }

    // MARK: - Functions

    static func lineUnder(_ address: String) -> LineUnder {
        if WebsiteAddress.state(of: address) == .cannotBeUsed {
            return .addressCannotBeUsed
        }
        return address.isEmpty ? .nothing : .addressNote
    }

    /// The box being typed into asks `WebsiteAddressFormatter` about each
    /// edit before it is made, so a capital typed in the middle leaves the
    /// insertion point where it was.
    private func tidyAsItIsTyped() {
        let editor: NSTextView? = boxWindow.window?.firstResponder as? NSTextView
        if let field = editor?.delegate as? NSTextField, !(field.formatter is WebsiteAddressFormatter) {
            field.formatter = WebsiteAddressFormatter()
        }
    }
}

/// Makes small letters of capitals, and one hyphen of several in a row, as an
/// address is typed or pasted. AppKit asks before the box's text changes.
nonisolated final class WebsiteAddressFormatter: Formatter {

    // MARK: - Functions

    override func string(for obj: Any?) -> String? {
        return obj as? String
    }

    override func getObjectValue(
        _ obj: AutoreleasingUnsafeMutablePointer<AnyObject?>?, for string: String,
        errorDescription error: AutoreleasingUnsafeMutablePointer<NSString?>?
    ) -> Bool {
        obj?.pointee = string as NSString
        return true
    }

    override func isPartialStringValid(
        _ partialStringPtr: AutoreleasingUnsafeMutablePointer<NSString>,
        proposedSelectedRange proposedSelRangePtr: NSRangePointer?,
        originalString origString: String,
        originalSelectedRange origSelRange: NSRange,
        errorDescription error: AutoreleasingUnsafeMutablePointer<NSString?>?
    ) -> Bool {
        let typed: NSString = partialStringPtr.pointee
        let held: String = WebsiteAddress.held(typed: typed as String)
        if held == typed as String {
            return true
        }
        if let proposedSelRangePtr {
            let beforeTheCaret: String = typed.substring(to: NSMaxRange(proposedSelRangePtr.pointee))
            let heldBeforeTheCaret: String = WebsiteAddress.held(typed: beforeTheCaret)
            proposedSelRangePtr.pointee = NSRange(location: (heldBeforeTheCaret as NSString).length, length: 0)
        }
        partialStringPtr.pointee = held as NSString
        return false
    }
}
