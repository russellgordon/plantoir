import Foundation

/// "Did you mean ICS2O, with the letter O?": a course code typed with a zero
/// for the letter O, or a one for the letter I or L, or the reverse (#1019,
/// ruling 127). The rule, its words and its cases are
/// `contracts/course-management.json` → `courseCode.didYouMean`.
///
/// It only offers. Nothing changes a code but the teacher.
struct CourseCodeSlip: Equatable {

    // MARK: - Stored properties

    /// The characters taken for one another, each pair read both ways.
    static let swaps: [[Character]] = [["0", "O"], ["1", "I"], ["1", "L"]]

    /// Real Ontario codes the course list no longer holds.
    static let formerCodes: [String] = ["ICS2O", "MPM1D"]

    /// The code offered, as it would be typed right.
    let code: String

    /// The character that was meant, wherever another was typed for it.
    let character: Character

    // MARK: - Computed properties

    /// What New Course says under the code box.
    var sentence: String {
        if character.isNumber {
            return "Did you mean \(code), with the number \(character)?"
        }
        return "Did you mean \(code), with the letter \(character)?"
    }

    /// The same sentence as it is drawn, the code standing out.
    var sentenceWithTheCodeInBold: AttributedString {
        var result: AttributedString = AttributedString(sentence)
        if let codeInSentence = result.range(of: code) {
            result[codeInSentence].inlinePresentationIntent = .stronglyEmphasized
        }
        return result
    }

    var buttonTitle: String {
        return "Use \(code)"
    }

    // MARK: - Functions

    /// The code to offer for what was typed, or nil: when no course of the
    /// province fits, when more than one does, since nothing is guessed, and
    /// when it is typed right (it fits itself, with no character to change).
    static func found(in typed: String, province: String) -> CourseCodeSlip? {
        let typedCode: String = CourseCodeRule.normalized(typed)
        var realCodes: [String] = []
        for entry in CourseCatalog.entries(forProvince: province) {
            realCodes.append(entry.code)
        }
        if province == "ON" {
            realCodes.append(contentsOf: formerCodes)
        }

        var codesThatFit: [String] = []
        for realCode in realCodes {
            if differsOnlyBySwaps(typedCode, from: realCode) {
                codesThatFit.append(realCode)
            }
        }
        guard codesThatFit.count == 1 else {
            return nil
        }
        guard let character = theOneCharacterMeant(typed: typedCode, meant: codesThatFit[0]) else {
            return nil
        }
        return CourseCodeSlip(code: codesThatFit[0], character: character)
    }

    /// Whether every character is the same, or one easily typed for the other.
    static func differsOnlyBySwaps(_ typedCode: String, from realCode: String) -> Bool {
        if typedCode.count != realCode.count {
            return false
        }
        for (typedCharacter, realCharacter) in zip(typedCode, realCode) {
            if typedCharacter != realCharacter && !isASwap(typedCharacter, realCharacter) {
                return false
            }
        }
        return true
    }

    static func isASwap(_ first: Character, _ second: Character) -> Bool {
        for pair in swaps {
            if pair == [first, second] || pair == [second, first] {
                return true
            }
        }
        return false
    }

    /// The character meant wherever the two codes differ, or nil when that is
    /// not one and the same character: the sentence names only one.
    static func theOneCharacterMeant(typed typedCode: String, meant realCode: String) -> Character? {
        var meant: Character?
        for (typedCharacter, realCharacter) in zip(typedCode, realCode) {
            if typedCharacter == realCharacter {
                continue
            }
            if let meant, meant != realCharacter {
                return nil
            }
            meant = realCharacter
        }
        return meant
    }
}
