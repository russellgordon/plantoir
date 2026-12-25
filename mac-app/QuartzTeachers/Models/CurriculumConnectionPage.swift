import Foundation

/// A teacher's own page, read line by line so that its Curriculum
/// connections can be put in the other form (#1070, ruling 231.2).
///
/// The rule is `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.rewrite`, step for step as `in_a_box` and
/// `in_full` of `scripts/test_folded_curriculum_connection.py` write it out.
/// A box needs an empty line in two places a heading does not: under its
/// title, and between it and a quote or a box above it. A line folding puts
/// in there is marked with one space, so listing in full can take out that
/// line and no line of the teacher's.
///
/// Lines are held as UTF-16 code units, the unit `MarkdownCode` answers in:
/// `"\r\n"` is ONE `Character` in Swift, so a page written on Windows has no
/// line ends to a reader of characters.
nonisolated struct CurriculumConnectionPage {

    // MARK: - Stored properties

    /// The page's lines without their line feeds. A carriage return stays.
    private let lines: [[UInt16]]

    /// Whether each line starts in code.
    private let isInCode: [Bool]

    /// Whether each line starts in code or in a `%%` comment.
    private let isHidden: [Bool]

    private static let lineFeed: UInt16 = 0x0A
    private static let carriageReturn: UInt16 = 0x0D
    private static let space: UInt16 = 0x20
    private static let tab: UInt16 = 0x09
    private static let hash: UInt16 = 0x23
    private static let greaterThan: UInt16 = 0x3E

    private static let heading: [UInt16] = Array(CurriculumConnectionForm.heading.utf16)
    private static let boxTitle: [UInt16] = Array(CurriculumConnectionForm.boxTitle.utf16)
    private static let startMarker: [UInt16] = Array(FolderScaffold.curriculumBlockStart.utf16)
    private static let endMarker: [UInt16] = Array(FolderScaffold.curriculumBlockEnd.utf16)

    // MARK: - Initializer

    init(_ text: String) {
        let code: [NSRange] = MarkdownCode.ranges(in: text)
        let codeAndComments: [NSRange] = MarkdownCode.notALinkRanges(in: text)
        var found: [[UInt16]] = []
        var foundInCode: [Bool] = []
        var foundHidden: [Bool] = []
        var line: [UInt16] = []
        var lineStart: Int = 0
        var position: Int = 0
        for unit in text.utf16 {
            position += 1
            if unit != CurriculumConnectionPage.lineFeed {
                line.append(unit)
                continue
            }
            found.append(line)
            foundInCode.append(MarkdownCode.contains(lineStart, in: code))
            foundHidden.append(MarkdownCode.contains(lineStart, in: codeAndComments))
            line = []
            lineStart = position
        }
        found.append(line)
        foundInCode.append(MarkdownCode.contains(lineStart, in: code))
        foundHidden.append(MarkdownCode.contains(lineStart, in: codeAndComments))
        lines = found
        isInCode = foundInCode
        isHidden = foundHidden
    }

    // MARK: - Functions: the two forms

    /// The page with every connection that is listed in full folded into a
    /// box. What stands under the heading goes inside, in its place; the
    /// empty lines at the end of it stay outside.
    func foldedIntoABox() -> String {
        var result: [[UInt16]] = []
        var index: Int = 0
        while index < lines.count {
            let line: [UInt16] = lines[index]
            if !isAHeadingOfAConnection(index) {
                result.append(line)
                index += 1
                continue
            }
            var lineEnd: [UInt16] = []
            if line.last == CurriculumConnectionPage.carriageReturn {
                lineEnd = [CurriculumConnectionPage.carriageReturn]
            }
            if standsUnderAQuote(result) {
                result.append([CurriculumConnectionPage.space] + lineEnd)
            }
            result.append(CurriculumConnectionPage.boxTitle + line.dropFirst(CurriculumConnectionPage.heading.count))
            let end: Int = endOfWhatStandsUnderTheHeading(at: index)
            index += 1
            if index < end && !isEmpty(lines[index]) {
                result.append([CurriculumConnectionPage.greaterThan, CurriculumConnectionPage.space] + lineEnd)
            }
            while index < end {
                let held: [UInt16] = lines[index]
                if withoutCarriageReturn(held).isEmpty {
                    result.append([CurriculumConnectionPage.greaterThan] + held)
                } else {
                    result.append([CurriculumConnectionPage.greaterThan, CurriculumConnectionPage.space] + held)
                }
                index += 1
            }
        }
        return text(of: result)
    }

    /// The page with every connection that is folded into a box listed in
    /// full: folding's own steps, taken back.
    func listedInFull() -> String {
        var result: [[UInt16]] = []
        var index: Int = 0
        while index < lines.count {
            let line: [UInt16] = lines[index]
            if !isTheTitleOfABox(index) {
                result.append(line)
                index += 1
                continue
            }
            // The line of one space that folding put above the box.
            let above: [[UInt16]] = Array(lines[0..<index])
            if let lineAbove = above.last, isOneSpace(lineAbove), standsUnderAQuote(above) {
                result.removeLast()
            }
            result.append(CurriculumConnectionPage.heading + line.dropFirst(CurriculumConnectionPage.boxTitle.count))
            let end: Int = endOfTheBox(at: index)
            index += 1
            // The line that folding put under the title.
            let putIn: [UInt16] = [CurriculumConnectionPage.greaterThan, CurriculumConnectionPage.space]
            if index < end && withoutCarriageReturn(lines[index]) == putIn {
                index += 1
            }
            while index < end {
                let held: [UInt16] = lines[index]
                if held.starts(with: putIn) {
                    result.append(Array(held.dropFirst(2)))
                } else {
                    result.append(Array(held.dropFirst()))
                }
                index += 1
            }
        }
        return text(of: result)
    }

    // MARK: - Functions: where a connection begins and ends

    private func isAHeadingOfAConnection(_ index: Int) -> Bool {
        return !isHidden[index] && opens(lines[index], with: CurriculumConnectionPage.heading)
    }

    private func isTheTitleOfABox(_ index: Int) -> Bool {
        return !isHidden[index] && opens(lines[index], with: CurriculumConnectionPage.boxTitle)
    }

    /// Just past the last line under the heading that is not empty.
    private func endOfWhatStandsUnderTheHeading(at index: Int) -> Int {
        var end: Int = index + 1
        while end < lines.count && !endsAConnection(end) {
            end += 1
        }
        while end > index + 1 && isEmpty(lines[end - 1]) {
            end -= 1
        }
        return end
    }

    /// Just past the last line of the box: those after its title that begin
    /// with `>`.
    private func endOfTheBox(at index: Int) -> Int {
        var end: Int = index + 1
        while end < lines.count && lines[end].first == CurriculumConnectionPage.greaterThan {
            end += 1
        }
        return end
    }

    /// A curriculum marker, a heading of the connection's own level or
    /// higher, or another connection's box. A smaller heading does not end
    /// one (`connectionForms.owed`, aSmallerHeading).
    private func endsAConnection(_ index: Int) -> Bool {
        let bare: [UInt16] = withoutSpacesAround(lines[index])
        if bare == CurriculumConnectionPage.startMarker || bare == CurriculumConnectionPage.endMarker {
            // A marker is itself a comment, so only code hides one.
            return !isInCode[index]
        }
        if isTheTitleOfABox(index) {
            return true
        }
        return !isHidden[index] && isAHeadingOfLevelOneOrTwo(lines[index])
    }

    /// At most three spaces, one or two `#`, then a space, a tab or the end
    /// of the line.
    private func isAHeadingOfLevelOneOrTwo(_ line: [UInt16]) -> Bool {
        var position: Int = 0
        while position < line.count && line[position] == CurriculumConnectionPage.space {
            position += 1
        }
        if position > 3 {
            return false
        }
        var level: Int = 0
        while position < line.count && line[position] == CurriculumConnectionPage.hash {
            level += 1
            position += 1
        }
        if level < 1 || level > 2 {
            return false
        }
        if position == line.count {
            return true
        }
        let next: UInt16 = line[position]
        return next == CurriculumConnectionPage.space || next == CurriculumConnectionPage.tab
            || next == CurriculumConnectionPage.carriageReturn
    }

    /// Whether the last of these lines, passing over every line of one
    /// space, is in a quote or a box.
    private func standsUnderAQuote(_ linesAbove: [[UInt16]]) -> Bool {
        var index: Int = linesAbove.count - 1
        while index >= 0 && isOneSpace(linesAbove[index]) {
            index -= 1
        }
        return index >= 0 && linesAbove[index].first == CurriculumConnectionPage.greaterThan
    }

    // MARK: - Functions: one line

    /// Whether the line is `opening`, whatever spaces and carriage return
    /// end it.
    private func opens(_ line: [UInt16], with opening: [UInt16]) -> Bool {
        return line.starts(with: opening) && isEmpty(Array(line.dropFirst(opening.count)))
    }

    /// Whether the line holds nothing but spaces.
    private func isEmpty(_ line: [UInt16]) -> Bool {
        for unit in line {
            if !isWhitespace(unit) {
                return false
            }
        }
        return true
    }

    private func isOneSpace(_ line: [UInt16]) -> Bool {
        return withoutCarriageReturn(line) == [CurriculumConnectionPage.space]
    }

    private func withoutCarriageReturn(_ line: [UInt16]) -> [UInt16] {
        if line.last == CurriculumConnectionPage.carriageReturn {
            return Array(line.dropLast())
        }
        return line
    }

    private func withoutSpacesAround(_ line: [UInt16]) -> [UInt16] {
        var bare: [UInt16] = line
        while let last = bare.last, isWhitespace(last) {
            bare.removeLast()
        }
        while let first = bare.first, isWhitespace(first) {
            bare.removeFirst()
        }
        return bare
    }

    /// Unicode's own white space, all of which is one code unit.
    private func isWhitespace(_ unit: UInt16) -> Bool {
        guard let scalar = Unicode.Scalar(unit) else {
            return false
        }
        return scalar.properties.isWhitespace
    }

    /// The lines as one page again.
    private func text(of someLines: [[UInt16]]) -> String {
        var units: [UInt16] = []
        for (index, line) in someLines.enumerated() {
            if index > 0 {
                units.append(CurriculumConnectionPage.lineFeed)
            }
            units.append(contentsOf: line)
        }
        return String(decoding: units, as: UTF16.self)
    }
}
