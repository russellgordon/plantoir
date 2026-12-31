import Foundation

/// The rules for what a section's Netlify website may be called (#1019):
/// what Plantoir suggests, what the box makes of what is typed, and whether
/// that can be used. `deploy.py` has the same rules; the cases both answer to
/// are `contracts/shared-rules.json` → `websiteAddress`.
///
/// An address here is the name alone, without `.netlify.app`.
nonisolated enum WebsiteAddress {

    // MARK: - Types

    /// Whether what the box holds can be sent.
    enum State: String {
        case canBeUsed
        /// Empty, or it starts or ends with a hyphen: nothing is said.
        case unfinished
        /// It holds a character no address can have: said at once.
        case cannotBeUsed
    }

    // MARK: - Functions

    /// The address suggested for a section: the course code, the section,
    /// the year and the last name (`deploy.py`'s `suggest_site_base`).
    static func suggested(course: String, section: String, year: Int, lastName: String) -> String {
        let parts: [String] = [
            course.lowercased(), "s" + section, String(year), lettersKept(ofLastName: lastName),
        ]
        return madeFitForNetlify(parts.joined(separator: "-"))
    }

    /// The letters of a last name that go in an address: accents folded,
    /// small letters, a to z only (`deploy.py`'s `sanitize_last_name`).
    static func lettersKept(ofLastName lastName: String) -> String {
        // A letter and its accent come apart here, so dropping whatever is
        // not a to z folds the accent. Letters such as Ł do not come apart,
        // and go.
        let takenApart: String = lastName.lowercased().decomposedStringWithCompatibilityMapping
        var kept: String = ""
        for scalar in takenApart.unicodeScalars {
            if isASmallLetter(scalar) {
                kept.unicodeScalars.append(scalar)
            }
        }
        return kept
    }

    /// Whether a last name leaves a letter to put in an address
    /// (`websiteAddress.lastName.rule`).
    static func hasALetterLeft(inLastName lastName: String) -> Bool {
        return !lettersKept(ofLastName: lastName).isEmpty
    }

    /// What the box holds for what was typed or pasted: capitals become
    /// small letters and hyphens in a row become one. Nothing else changes.
    static func held(typed: String) -> String {
        var held: String = ""
        var endsWithAHyphen: Bool = false
        for scalar in typed.lowercased().unicodeScalars {
            let isAHyphen: Bool = scalar == "-"
            if isAHyphen && endsWithAHyphen {
                continue
            }
            held.unicodeScalars.append(scalar)
            endsWithAHyphen = isAHyphen
        }
        return held
    }

    /// Whether what the box holds can be sent.
    static func state(of address: String) -> State {
        for scalar in address.unicodeScalars {
            if !canBeInAnAddress(scalar) {
                return .cannotBeUsed
            }
        }
        if address.isEmpty || address.hasPrefix("-") || address.hasSuffix("-") {
            return .unfinished
        }
        return .canBeUsed
    }

    /// `deploy.py`'s `sanitize_netlify_name`.
    private static func madeFitForNetlify(_ name: String) -> String {
        var hyphenated: String = ""
        for scalar in name.lowercased().unicodeScalars {
            if canBeInAnAddress(scalar) {
                hyphenated.unicodeScalars.append(scalar)
            } else {
                hyphenated.append("-")
            }
        }
        let fit: String = held(typed: hyphenated).trimmingCharacters(in: CharacterSet(charactersIn: "-"))
        return fit.isEmpty ? "site" : fit
    }

    private static func isASmallLetter(_ scalar: Unicode.Scalar) -> Bool {
        return scalar >= "a" && scalar <= "z"
    }

    private static func canBeInAnAddress(_ scalar: Unicode.Scalar) -> Bool {
        return isASmallLetter(scalar) || (scalar >= "0" && scalar <= "9") || scalar == "-"
    }
}
