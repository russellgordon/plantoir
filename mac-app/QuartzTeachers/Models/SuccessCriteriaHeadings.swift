import Foundation

/// The list "Success criteria headings" in Course Settings (#595): how it is
/// ordered, and what adding, renaming and removing leave in it.
/// `contracts/shared-rules.json` → `myProgress.settings`.
enum SuccessCriteriaHeadings {

    // MARK: - Stored properties

    /// The headings the build counts when the teacher has none of their own
    /// (`myProgress.headings.defaults`), shown in grey and never written.
    static let defaults: [String] = ["Test of success", "Tests of success", "Success criteria"]

    // MARK: - Functions

    /// A heading's words as the build compares them
    /// (`myProgress.headings.rule`, `my_progress.normalised_heading`).
    static func normalised(_ heading: String) -> String {
        var words: String = heading.precomposedStringWithCanonicalMapping
        words = words.replacingOccurrences(of: "\u{2018}", with: "'")
        words = words.replacingOccurrences(of: "\u{2019}", with: "'")
        words = words.replacingOccurrences(of: "\u{201C}", with: "\"")
        words = words.replacingOccurrences(of: "\u{201D}", with: "\"")
        var pieces: [String] = []
        for piece in words.components(separatedBy: .whitespacesAndNewlines) {
            if !piece.isEmpty {
                pieces.append(piece)
            }
        }
        words = pieces.joined(separator: " ")
        while let last = words.unicodeScalars.last, isPunctuationOrSpace(last) {
            words.unicodeScalars.removeLast()
        }
        return words.lowercased()
    }

    /// As the Finder orders names.
    static func inOrder(_ headings: [String]) -> [String] {
        return headings.sorted { (first: String, second: String) -> Bool in
            return first.localizedStandardCompare(second) == .orderedAscending
        }
    }

    /// The teacher's headings once `typed` is added: unchanged when it has no
    /// words, or repeats one that is there.
    static func adding(_ typed: String, to headings: [String]) -> [String] {
        let heading: String = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        if normalised(heading).isEmpty || headingThatRepeats(heading, in: headings) != nil {
            return headings
        }
        return inOrder(headings + [heading])
    }

    /// The teacher's headings once `old` is called `typed`: unchanged when
    /// that has no words, or repeats another row.
    static func renaming(_ old: String, to typed: String, in headings: [String]) -> [String] {
        let heading: String = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        let others: [String] = removing([old], from: headings)
        if heading == old || normalised(heading).isEmpty || headingThatRepeats(heading, in: others) != nil {
            return headings
        }
        return inOrder(others + [heading])
    }

    /// The teacher's headings without those named.
    static func removing(_ removed: Set<String>, from headings: [String]) -> [String] {
        var kept: [String] = []
        for heading in headings {
            if !removed.contains(heading) {
                kept.append(heading)
            }
        }
        return kept
    }

    /// The row that is the same heading as `heading`, or nil.
    static func headingThatRepeats(_ heading: String, in headings: [String]) -> String? {
        for other in headings {
            if normalised(other) == normalised(heading) {
                return other
            }
        }
        return nil
    }

    /// The other row that has the heading typed, or nil. `old` is the row
    /// being renamed, nil for a new one; its own name is not a repeat.
    static func otherRow(repeatedBy typed: String, renaming old: String?, in headings: [String]) -> String? {
        let heading: String = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        if normalised(heading).isEmpty || heading == old {
            return nil
        }
        var others: [String] = headings
        if let old {
            others = removing([old], from: headings)
        }
        return headingThatRepeats(heading, in: others)
    }

    /// Unicode's punctuation categories, or white space.
    private static func isPunctuationOrSpace(_ scalar: Unicode.Scalar) -> Bool {
        if scalar.properties.isWhitespace {
            return true
        }
        switch scalar.properties.generalCategory {
        case .connectorPunctuation, .dashPunctuation, .openPunctuation, .closePunctuation,
             .initialPunctuation, .finalPunctuation, .otherPunctuation:
            return true
        default:
            return false
        }
    }
}
