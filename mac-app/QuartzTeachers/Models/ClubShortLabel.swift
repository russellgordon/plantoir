import Foundation

/// How much the box for a club's short label takes: 12 characters, counted as
/// `scripts/setup_course.py` counts them when it asks for the label.
/// The rule and its cases: `contracts/shared-rules.json` → `clubShortLabel`.
nonisolated enum ClubShortLabel {

    // MARK: - Stored properties

    static let limit: Int = 12

    // MARK: - Functions

    /// Whether a course is a club (`clubShortLabel.shownWhen.isAClub`): one
    /// recorded as a club, whatever its code, or one whose code is a club's.
    @MainActor
    static func isAClub(code: String, isRecordedAsAClub: Bool) -> Bool {
        return isRecordedAsAClub || ClubCodeRule.isClub(code)
    }

    /// The words beside the emoji on the website, as `resolve_header_label` in
    /// `scripts/build_site.py` makes them (`clubShortLabel.onTheWebsite`): the
    /// label, for a course recorded as a club whatever its code and for any
    /// other whose code has no grade in it; else the code in capitals. A code
    /// with a grade in it is not taken for a club's: MFR--10 is a course.
    @MainActor
    static func shownOnTheWebsite(code: String, isRecordedAsAClub: Bool, savedLabel: String) -> String {
        let trimmedLabel: String = OneLineText.cleaned(savedLabel).trimmingCharacters(in: .whitespaces)
        if trimmedLabel.isEmpty {
            return code.uppercased()
        }
        if websiteShowsALabel(code: code, isRecordedAsAClub: isRecordedAsAClub) {
            return trimmedLabel
        }
        return code.uppercased()
    }

    /// Whether the website shows a label at all, once there is one: for a
    /// course recorded as a club, and for any other whose code has no grade in it.
    @MainActor
    private static func websiteShowsALabel(code: String, isRecordedAsAClub: Bool) -> Bool {
        return isRecordedAsAClub || SectionAdder.gradeLabel(forCourseCode: code).isEmpty
    }

    /// Whether Course Settings has the box (`clubShortLabel.shownWhen`,
    /// rulings 233.6, 237.6 and 239.9): never where the website shows the code
    /// whatever is typed, as for ROBOT12 made before a club was recorded as
    /// one. Otherwise for a club, and for any other course with a saved label,
    /// which its teacher must be able to change or clear.
    @MainActor
    static func hasABox(code: String, isRecordedAsAClub: Bool, savedLabel: String) -> Bool {
        if !websiteShowsALabel(code: code, isRecordedAsAClub: isRecordedAsAClub) {
            return false
        }
        if isAClub(code: code, isRecordedAsAClub: isRecordedAsAClub) {
            return true
        }
        let trimmedLabel: String = OneLineText.cleaned(savedLabel).trimmingCharacters(in: .whitespaces)
        return !trimmedLabel.isEmpty
    }

    /// What Course Settings calls the box (`clubShortLabel.shownWhen.names`).
    static func boxName(onAClub: Bool) -> String {
        if onAClub {
            return "Short label beside emoji (clubs, ≤ 12 characters)"
        }
        return "Short label beside emoji (≤ 12 characters)"
    }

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
        // A longer label from the course's file can still be shortened, or
        // have one letter typed over another.
        if wantedLength <= length(of: earlier) {
            return wanted
        }
        var tail: String = endingInCommon(wanted, earlier)
        if let afterTheCaret, wanted.hasSuffix(afterTheCaret), earlier.hasSuffix(afterTheCaret) {
            tail = afterTheCaret
        }
        let head: Substring = wanted.dropLast(tail.count)
        let headBefore: Substring = earlier.dropLast(tail.count)
        if length(of: tail) >= limit {
            // Nothing fits before what follows the caret, so nothing goes.
            return earlier
        }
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

    /// Where the caret goes in `kept`: before what followed it.
    static func caret(in kept: String, before afterTheCaret: String) -> NSRange {
        let location: Int = (kept as NSString).length - (afterTheCaret as NSString).length
        return NSRange(location: max(0, location), length: 0)
    }

    /// Counted as Python's `len` counts: code points.
    private static func length(of text: String) -> Int {
        return text.unicodeScalars.count
    }

    private static func endingInCommon(_ first: String, _ second: String) -> String {
        return String(String(first.reversed()).commonPrefix(with: String(second.reversed())).reversed())
    }
}
