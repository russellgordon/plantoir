import Foundation

/// How much the box for a club's short label takes: 12 characters, counted as
/// `scripts/setup_course.py` counts them when it asks for the label.
/// The rule and its cases: `contracts/shared-rules.json` → `clubShortLabel`.
nonisolated enum ClubShortLabel {

    // MARK: - Stored properties

    static let limit: Int = 12

    // MARK: - Functions

    /// What the box holds after an edit that would turn `earlier` into `typed`.
    ///
    /// `afterTheCaret` is what follows the caret once the edit is made, which
    /// is the part of `earlier` the edit left alone after it; nil when it is
    /// not known, and then it is whatever both texts end in.
    static func held(typed: String, insteadOf earlier: String, afterTheCaret: String? = nil) -> String {
        let wanted: String = OneLineText.cleaned(typed)
        let wantedLength: Int = length(of: wanted)
        if wantedLength <= limit {
            return wanted
        }
        // A longer label from the course's file can still be shortened.
        if wantedLength < length(of: earlier) {
            return wanted
        }
        var tail: String = endingInCommon(wanted, earlier)
        if let afterTheCaret, wanted.hasSuffix(afterTheCaret), earlier.hasSuffix(afterTheCaret) {
            tail = afterTheCaret
        }
        let head: Substring = wanted.dropLast(tail.count)
        let headBefore: Substring = earlier.dropLast(tail.count)
        let isFull: Bool = length(of: earlier) >= limit
        if isFull && head.hasPrefix(headBefore) {
            // Something added to a full box.
            return earlier
        }
        var taken: String = ""
        for character in head {
            if length(of: taken) + length(of: String(character)) + length(of: tail) > limit {
                break
            }
            taken.append(character)
        }
        return taken + tail
    }

    /// Counted as Python's `len` counts: code points.
    private static func length(of text: String) -> Int {
        return text.unicodeScalars.count
    }

    private static func endingInCommon(_ first: String, _ second: String) -> String {
        return String(String(first.reversed()).commonPrefix(with: String(second.reversed())).reversed())
    }
}
