import Foundation

/// A teacher's own page, read line by line so that its Curriculum
/// connections can be put in the other form (#1070, rulings 231.2 and 234.3
/// to 234.5).
///
/// The rule is `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.rewrite`, step for step as `in_a_box` and
/// `in_full` of `scripts/test_folded_curriculum_connection.py` write it out.
/// A box needs an empty line in two places a heading does not: under its
/// title, and between it and a quote or a box above it. A line folding puts
/// in there is marked with one space, so listing in full can take out that
/// line and no line of the teacher's. A line of one space also goes in below
/// the box, where the mark was, when the box would take in the teacher's line.
///
/// A connection may have the teacher's own words in its heading or on its box
/// (`CurriculumConnectionForm.namesAConnection`), and they are kept as typed.
/// The teacher's words under a box stay outside the connection: listing in
/// full writes the end marker between them, and folding takes that one out.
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

    /// Whether the website shows anything of each line: a character that is
    /// no space and in no comment. A line of code is shown.
    private let isShown: [Bool]

    private static let lineFeed: UInt16 = 0x0A
    private static let carriageReturn: UInt16 = 0x0D
    private static let space: UInt16 = 0x20
    private static let tab: UInt16 = 0x09
    private static let hash: UInt16 = 0x23
    private static let greaterThan: UInt16 = 0x3E
    private static let backtick: UInt16 = 0x60
    private static let tilde: UInt16 = 0x7E

    /// What begins a list, a number in one, and a rule across the page.
    private static let bullets: [UInt16] = Array("-*+".utf16)
    private static let digits: [UInt16] = Array("0123456789".utf16)
    private static let numberEndings: [UInt16] = Array(".)".utf16)
    private static let ruleMarks: [UInt16] = Array("-*_".utf16)

    /// What stands before the words of a heading, and of a box as folding
    /// writes it.
    private static let headingOpening: [UInt16] = Array("## ".utf16)
    private static let boxOpening: [UInt16] = Array("> [!INFO]- ".utf16)

    /// The openings a box of the teacher's may have, in any capitals: closed,
    /// or set to start open.
    private static let boxOpenings: [String] = ["> [!info]- ", "> [!info]+ ", "> [!info] "]

    /// How the heading of a page's list of things to do begins, in small
    /// letters: a new connection goes in front of it.
    private static let thingsToDo: String = "## things to do"

    /// The line under the start marker of a list of expectations that Plantoir
    /// for Windows wrote up to v1.9.3.
    private static let olderListOpening: [UInt16] = Array("Today's work points here:".utf16)

    private static let startMarker: [UInt16] = Array(FolderScaffold.curriculumBlockStart.utf16)
    private static let endMarker: [UInt16] = Array(FolderScaffold.curriculumBlockEnd.utf16)

    // MARK: - Computed properties

    /// Whether the page has a connection already, in either form, with
    /// markers or without, in Plantoir's words or the teacher's.
    var hasAConnection: Bool {
        return firstConnection() != nil
    }

    /// Whether the page has the list an older Plantoir for Windows wrote. It
    /// is no connection by the contract's rule; `adding` still adds inside it.
    var hasAnOlderList: Bool {
        return endMarkerOfTheOlderList() != nil
    }

    /// Whether any line ends as Windows ends one. The page's last line has no
    /// line end of its own.
    private var holdsWindowsLineEnds: Bool {
        for line in lines.dropLast() {
            if line.last == CurriculumConnectionPage.carriageReturn {
                return true
            }
        }
        return false
    }

    // MARK: - Initializer

    init(_ text: String) {
        let code: [NSRange] = MarkdownCode.ranges(in: text)
        let codeAndComments: [NSRange] = MarkdownCode.notALinkRanges(in: text)
        let comments: [NSRange] = MarkdownCode.commentRanges(in: text)
        var found: [[UInt16]] = []
        var foundInCode: [Bool] = []
        var foundHidden: [Bool] = []
        var foundShown: [Bool] = []
        var line: [UInt16] = []
        var lineIsShown: Bool = false
        var lineStart: Int = 0
        var position: Int = 0
        for unit in text.utf16 {
            position += 1
            if unit != CurriculumConnectionPage.lineFeed {
                line.append(unit)
                if !lineIsShown && !CurriculumConnectionPage.isWhitespace(unit) {
                    lineIsShown = !MarkdownCode.contains(position - 1, in: comments)
                }
                continue
            }
            found.append(line)
            foundInCode.append(MarkdownCode.contains(lineStart, in: code))
            foundHidden.append(MarkdownCode.contains(lineStart, in: codeAndComments))
            foundShown.append(lineIsShown)
            line = []
            lineIsShown = false
            lineStart = position
        }
        found.append(line)
        foundInCode.append(MarkdownCode.contains(lineStart, in: code))
        foundHidden.append(MarkdownCode.contains(lineStart, in: codeAndComments))
        foundShown.append(lineIsShown)
        lines = found
        isInCode = foundInCode
        isHidden = foundHidden
        isShown = foundShown
    }

    // MARK: - Functions: the two forms

    /// The page with every connection that is listed in full folded into a
    /// box. What stands under the heading goes inside, in its place; the
    /// empty lines at the end of it stay outside. The mark that listing in
    /// full put at the end of it is taken out, and a line of one space goes in
    /// its place when the box would take in the line below.
    ///
    /// With `hiddenNotesStayOut`, a `%%` note at the end of what stands under
    /// the heading is left below the box, where a page that came folded may
    /// have had it. That is only for knowing such a page again
    /// (`pagesAsTheyCame.eitherForm`), never for writing one.
    func foldedIntoABox(hiddenNotesStayOut: Bool = false) -> String {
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
            result.append(CurriculumConnectionPage.boxOpening + wordsOfTheHeading(line))
            let end: Int = hiddenNotesStayOut
                ? endOfWhatIsShownUnderTheHeading(at: index)
                : endOfWhatStandsUnderTheHeading(at: index)
            let after: Int = holdsTheMark(at: end, ofTheHeadingAt: index) ? end + 1 : end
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
            if after > end && wouldJoinTheBox(at: after) {
                result.append([CurriculumConnectionPage.space] + lineEnd)
            }
            index = after
        }
        return text(of: result)
    }

    /// The page with every connection that is folded into a box listed in
    /// full: folding's own steps, taken back. Where the teacher's own words
    /// stand under the box, the end marker is written between them and the
    /// connection.
    func listedInFull() -> String {
        var result: [[UInt16]] = []
        var index: Int = 0
        while index < lines.count {
            let line: [UInt16] = lines[index]
            guard let opening = openingOfTheBox(at: index) else {
                result.append(line)
                index += 1
                continue
            }
            var lineEnd: [UInt16] = []
            if line.last == CurriculumConnectionPage.carriageReturn {
                lineEnd = [CurriculumConnectionPage.carriageReturn]
            }
            // The line of one space that folding put above the box.
            let above: [[UInt16]] = Array(lines[0..<index])
            if let lineAbove = above.last, isOneSpace(lineAbove), standsUnderAQuote(above) {
                result.removeLast()
            }
            result.append(CurriculumConnectionPage.headingOpening + line.dropFirst(opening))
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
            if needsTheMark(from: end) {
                result.append(CurriculumConnectionPage.endMarker + lineEnd)
                // The line of one space that folding put in the mark's place.
                if isOneSpace(lines[end]) && wouldJoinTheBox(at: end) {
                    index += 1
                }
            }
        }
        return text(of: result)
    }

    // MARK: - Functions: what the assistant adds (`connectionForms.assistant`)

    /// The page with these expectations at the end of its connection, in that
    /// connection's own form. A page with none gets one in `form`, the
    /// course's, between markers: `with_expectations` of
    /// `scripts/test_folded_curriculum_connection.py`, step for step. The
    /// caller leaves out what the page points at already, and class pages.
    func adding(_ codes: [String], inACourseOf form: CurriculumConnectionForm) -> String {
        if codes.isEmpty {
            return text(of: lines)
        }
        guard let connection = firstConnection() else {
            if let endMarkerIndex = endMarkerOfTheOlderList() {
                return addingToTheOlderList(codes, endingAt: endMarkerIndex)
            }
            return withANewConnection(codes, in: form)
        }
        let lineEnd: [UInt16] = holdsWindowsLineEnds ? [CurriculumConnectionPage.carriageReturn] : []
        var added: [[UInt16]] = []
        for code in codes {
            let embedded: [UInt16] = Array(CurriculumConnectionPage.embedded(code).utf16)
            if connection.isABox {
                added.append([CurriculumConnectionPage.greaterThan] + lineEnd)
                added.append([CurriculumConnectionPage.greaterThan, CurriculumConnectionPage.space] + embedded + lineEnd)
            } else {
                added.append(lineEnd)
                added.append(embedded + lineEnd)
            }
        }
        var before: [[UInt16]] = Array(lines[0..<connection.end])
        let after: [[UInt16]] = Array(lines[connection.end...])
        if after.isEmpty {
            // The page's last line has no line end, and the new last line gets none.
            before[before.count - 1] += lineEnd
            added[added.count - 1] = withoutCarriageReturn(added[added.count - 1])
        }
        return text(of: before + added + after)
    }

    /// The first connection on the page: just past its last line that is not
    /// empty, and whether it is a box. Nil when there is none.
    private func firstConnection() -> (end: Int, isABox: Bool)? {
        for index in 0..<lines.count {
            if isAHeadingOfAConnection(index) {
                return (end: endOfWhatStandsUnderTheHeading(at: index), isABox: false)
            }
            if isTheTitleOfABox(index) {
                return (end: endOfTheBox(at: index), isABox: true)
            }
        }
        return nil
    }

    /// Where the older list's end marker is, or nil when the page has none.
    private func endMarkerOfTheOlderList() -> Int? {
        for index in 0..<lines.count {
            let below: Int = index + 1
            if !isMarker(CurriculumConnectionPage.startMarker, at: index) || below == lines.count
                || withoutSpacesAround(lines[below]) != CurriculumConnectionPage.olderListOpening {
                continue
            }
            for end in below..<lines.count {
                if isMarker(CurriculumConnectionPage.endMarker, at: end) {
                    return end
                }
            }
        }
        return nil
    }

    /// At the end of the older list, above its end marker, with an empty line
    /// before each.
    private func addingToTheOlderList(_ codes: [String], endingAt endMarkerIndex: Int) -> String {
        let lineEnd: [UInt16] = holdsWindowsLineEnds ? [CurriculumConnectionPage.carriageReturn] : []
        var before: [[UInt16]] = Array(lines[0..<endMarkerIndex])
        while let last = before.last, isEmpty(last) {
            before.removeLast()
        }
        for code in codes {
            before.append(lineEnd)
            before.append(Array(CurriculumConnectionPage.embedded(code).utf16) + lineEnd)
        }
        return text(of: before + Array(lines[endMarkerIndex...]))
    }

    /// In front of the list of things to do, which closes a page, or at the
    /// end of a page that has none.
    private func withANewConnection(_ codes: [String], in form: CurriculumConnectionForm) -> String {
        let lineEnd: String = holdsWindowsLineEnds ? "\r\n" : "\n"
        var listed: String = FolderScaffold.curriculumBlockStart + "\n" + CurriculumConnectionForm.heading + "\n"
        for code in codes {
            listed += "\n" + CurriculumConnectionPage.embedded(code) + "\n"
        }
        listed += FolderScaffold.curriculumBlockEnd + "\n"
        let made: String = form.rewriting(listed).replacingOccurrences(of: "\n", with: lineEnd)

        for (index, line) in lines.enumerated() {
            if String(decoding: line, as: UTF16.self).lowercased().hasPrefix(CurriculumConnectionPage.thingsToDo) {
                var above: String = text(of: Array(lines[0..<index]))
                if index > 0 {
                    above += "\n"
                }
                return above + made + lineEnd + text(of: Array(lines[index...]))
            }
        }
        var wholePage: String = text(of: lines)
        while let last = wholePage.last, last.isWhitespace {
            wholePage.removeLast()
        }
        return wholePage + lineEnd + lineEnd + made
    }

    private static func embedded(_ code: String) -> String {
        return "![[\(code)]]"
    }

    // MARK: - Functions: where a connection begins and ends

    private func isAHeadingOfAConnection(_ index: Int) -> Bool {
        let line: [UInt16] = lines[index]
        return !isHidden[index] && line.starts(with: CurriculumConnectionPage.headingOpening)
            && CurriculumConnectionForm.namesAConnection(String(decoding: wordsOfTheHeading(line), as: UTF16.self))
    }

    /// Everything after `## `, as typed.
    private func wordsOfTheHeading(_ line: [UInt16]) -> [UInt16] {
        return Array(line.dropFirst(CurriculumConnectionPage.headingOpening.count))
    }

    /// How much of the line stands before the words of the box whose title
    /// it is, or nil when it is the title of no connection's box.
    private func openingOfTheBox(at index: Int) -> Int? {
        if isHidden[index] {
            return nil
        }
        let line: [UInt16] = lines[index]
        for opening in CurriculumConnectionPage.boxOpenings {
            let length: Int = opening.utf16.count
            let opensTheLine: String = String(decoding: line.prefix(length), as: UTF16.self)
            if opensTheLine.lowercased() == opening {
                let words: String = String(decoding: line.dropFirst(length), as: UTF16.self)
                return CurriculumConnectionForm.namesAConnection(words) ? length : nil
            }
        }
        return nil
    }

    private func isTheTitleOfABox(_ index: Int) -> Bool {
        return openingOfTheBox(at: index) != nil
    }

    /// Whether the line is this marker alone. A marker is itself a comment,
    /// so only code hides one.
    private func isMarker(_ marker: [UInt16], at index: Int) -> Bool {
        return !isInCode[index] && withoutSpacesAround(lines[index]) == marker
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

    /// Just past the last line under the heading that the website shows
    /// anything of.
    private func endOfWhatIsShownUnderTheHeading(at index: Int) -> Int {
        var end: Int = endOfWhatStandsUnderTheHeading(at: index)
        while end > index + 1 && !isShown[end - 1] {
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
    /// one: it goes into the box with what is under it (ruling 234.5).
    private func endsAConnection(_ index: Int) -> Bool {
        if isMarker(CurriculumConnectionPage.startMarker, at: index)
            || isMarker(CurriculumConnectionPage.endMarker, at: index) {
            return true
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

    // MARK: - Functions: the mark at a connection's end (`rewrite.theMark`)

    /// Whether the teacher's own words follow a connection that ends at
    /// `place`: something the website shows, straight under it or lower down,
    /// with no end marker where that ends.
    private func needsTheMark(from place: Int) -> Bool {
        var index: Int = place
        var showsSomething: Bool = false
        while index < lines.count && !endsAConnection(index) {
            if isShown[index] {
                showsSomething = true
            }
            index += 1
        }
        if index < lines.count && isMarker(CurriculumConnectionPage.endMarker, at: index) {
            return false
        }
        return showsSomething
    }

    /// Whether a box straight above `place` would take in the teacher's line
    /// there, passing over every line of one space (`rewrite.theLinePutIn`).
    private func wouldJoinTheBox(at place: Int) -> Bool {
        var index: Int = place
        while index < lines.count && isOneSpace(lines[index]) {
            index += 1
        }
        return index < lines.count && isShown[index] && !startsItsOwn(lines[index])
    }

    /// Whether the line at `place` is the mark listing in full writes there,
    /// and would write again: no other end marker is ever taken out. With a
    /// quote straight under it the mark stays, or the quote would join the box.
    private func holdsTheMark(at place: Int, ofTheHeadingAt headingIndex: Int) -> Bool {
        if place >= lines.count {
            return false
        }
        let below: Int = place + 1
        if below < lines.count && lines[below].first == CurriculumConnectionPage.greaterThan {
            return false
        }
        var mark: [UInt16] = CurriculumConnectionPage.endMarker
        if lines[headingIndex].last == CurriculumConnectionPage.carriageReturn {
            mark.append(CurriculumConnectionPage.carriageReturn)
        }
        return lines[place] == mark && isMarker(CurriculumConnectionPage.endMarker, at: place)
            && !isBetweenMarkers(headingIndex) && needsTheMark(from: place + 1)
    }

    /// Whether a start marker above the line is still open.
    private func isBetweenMarkers(_ index: Int) -> Bool {
        var above: Int = index - 1
        while above >= 0 {
            if isMarker(CurriculumConnectionPage.endMarker, at: above) {
                return false
            }
            if isMarker(CurriculumConnectionPage.startMarker, at: above) {
                return true
            }
            above -= 1
        }
        return false
    }

    // MARK: - Functions: one line

    /// Whether the line begins something of its own under a box, with no
    /// empty line between: a heading, a list, a rule, code or a quote. A
    /// table and a tag do not.
    private func startsItsOwn(_ line: [UInt16]) -> Bool {
        var words: [UInt16] = withoutCarriageReturn(line)
        var spaces: Int = 0
        while spaces < 3 && words.first == CurriculumConnectionPage.space {
            words.removeFirst()
            spaces += 1
        }
        return words.first == CurriculumConnectionPage.greaterThan || opensAHeading(words)
            || opensAList(words) || isARule(words) || opensCode(words)
    }

    /// One to six `#`, then a space, a tab or the end of the line.
    private func opensAHeading(_ words: [UInt16]) -> Bool {
        let level: Int = count(of: CurriculumConnectionPage.hash, atTheStartOf: words)
        return level >= 1 && level <= 6 && isSpaceOrEnd(at: level, in: words)
    }

    /// `-`, `*` or `+`, or up to nine digits and `.` or `)`, then a space, a
    /// tab or the end of the line.
    private func opensAList(_ words: [UInt16]) -> Bool {
        guard let first = words.first else {
            return false
        }
        if CurriculumConnectionPage.bullets.contains(first) {
            return isSpaceOrEnd(at: 1, in: words)
        }
        var digits: Int = 0
        while digits < words.count && CurriculumConnectionPage.digits.contains(words[digits]) {
            digits += 1
        }
        if digits < 1 || digits > 9 || digits == words.count {
            return false
        }
        return CurriculumConnectionPage.numberEndings.contains(words[digits]) && isSpaceOrEnd(at: digits + 1, in: words)
    }

    /// Three or more of one of `-`, `*` and `_`, with nothing else on the
    /// line but spaces and tabs.
    private func isARule(_ words: [UInt16]) -> Bool {
        guard let mark = words.first, CurriculumConnectionPage.ruleMarks.contains(mark) else {
            return false
        }
        var marks: Int = 0
        for unit in words {
            if unit == mark {
                marks += 1
            } else if unit != CurriculumConnectionPage.space && unit != CurriculumConnectionPage.tab {
                return false
            }
        }
        return marks >= 3
    }

    /// Three or more backticks with none after them, or `~~~`.
    private func opensCode(_ words: [UInt16]) -> Bool {
        if count(of: CurriculumConnectionPage.tilde, atTheStartOf: words) >= 3 {
            return true
        }
        let backticks: Int = count(of: CurriculumConnectionPage.backtick, atTheStartOf: words)
        return backticks >= 3 && !words.dropFirst(backticks).contains(CurriculumConnectionPage.backtick)
    }

    private func count(of unit: UInt16, atTheStartOf words: [UInt16]) -> Int {
        var found: Int = 0
        while found < words.count && words[found] == unit {
            found += 1
        }
        return found
    }

    /// Whether a space, a tab or the end of the line stands at `position`.
    private func isSpaceOrEnd(at position: Int, in words: [UInt16]) -> Bool {
        if position >= words.count {
            return true
        }
        return words[position] == CurriculumConnectionPage.space || words[position] == CurriculumConnectionPage.tab
    }

    /// Whether the line holds nothing but spaces.
    private func isEmpty(_ line: [UInt16]) -> Bool {
        for unit in line {
            if !CurriculumConnectionPage.isWhitespace(unit) {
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
        while let last = bare.last, CurriculumConnectionPage.isWhitespace(last) {
            bare.removeLast()
        }
        while let first = bare.first, CurriculumConnectionPage.isWhitespace(first) {
            bare.removeFirst()
        }
        return bare
    }

    /// Unicode's own white space, all of which is one code unit.
    private static func isWhitespace(_ unit: UInt16) -> Bool {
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
