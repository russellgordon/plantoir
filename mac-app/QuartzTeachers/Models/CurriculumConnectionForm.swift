import Foundation

/// The two ways a course's pages write their Curriculum connection (#1070):
/// listed in full under a heading, or folded into a box. Both are read for
/// good. A course has one form for all of its pages, kept in
/// `course_config.json` as `curriculum_connections`
/// (`CourseConfiguration.curriculumConnections`).
///
/// The texts, the rule and the cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms`; setup's `fold_curriculum_connections`
/// is the same rule for the pages a new course starts with.
nonisolated enum CurriculumConnectionForm: String, CaseIterable {

    /// Listed in full. Also what a course that has recorded nothing uses.
    case listed

    /// Folded into a box, which a new course starts with (ruling 138).
    case folded

    // MARK: - Stored properties

    /// The heading that opens a connection listed in full.
    static let heading: String = "## Curriculum connection"

    /// Where a course's settings record its form.
    static let settingKey: String = "curriculum_connections"

    /// The line that opens a connection folded into a box.
    static let boxTitle: String = "> [!INFO]- Curriculum connection"

    /// The words that name a connection, singular or plural
    /// (`printablePages.curriculumConnection.headingWords`).
    static let headingWords: [String] = ["curriculum connection"]

    // MARK: - Functions

    /// Whether these words, of a heading or on a box, are a Curriculum
    /// connection's: the handout's own test (`isCurriculumHeading` in
    /// `printRules.ts`, `printablePages.curriculumConnection`). Any capitals,
    /// hyphens and underscores read as spaces, and a closing colon or full
    /// stop allowed. Words that only hold them are the teacher's own.
    static func namesAConnection(_ words: String) -> Bool {
        var title: String = plain(words)
        while let last = title.unicodeScalars.last, last == ":" || last == "." {
            title.unicodeScalars.removeLast()
        }
        title = plain(title)
        for name in headingWords {
            if title == name || title == name + "s" {
                return true
            }
        }
        return false
    }

    /// In small letters, each run of spaces, hyphens and underscores one
    /// space, and none at the ends.
    private static func plain(_ words: String) -> String {
        var result: String.UnicodeScalarView = String.UnicodeScalarView()
        var spaceIsWaiting: Bool = false
        for scalar in words.lowercased().unicodeScalars {
            if scalar.properties.isWhitespace || scalar == "-" || scalar == "_" {
                spaceIsWaiting = true
                continue
            }
            if spaceIsWaiting && !result.isEmpty {
                result.append(" ")
            }
            spaceIsWaiting = false
            result.append(scalar)
        }
        return String(result)
    }

    /// A page Plantoir ships, with each marked Curriculum connection in this
    /// form. Shipped pages are kept listed in full, so listed is the page as
    /// it is.
    ///
    /// Only for text that still has its markers, which say where a
    /// connection ends. A teacher's own page has none.
    func applied(toShippedPage text: String) -> String {
        switch self {
        case .listed:
            return text
        case .folded:
            return CurriculumConnectionForm.foldingMarkedConnections(in: text)
        }
    }

    /// Setup's `fold_curriculum_connections`, line for line: each marked
    /// block that opens with the connection's heading becomes the box, inside
    /// the same markers. A marked block that opens with anything else has one
    /// form only and stays as it is, and so does one with no end marker.
    static func foldingMarkedConnections(in text: String) -> String {
        let lines: [String] = text.components(separatedBy: "\n")
        var result: [String] = []
        var index: Int = 0
        while index < lines.count {
            let line: String = lines[index]
            result.append(line)
            index += 1
            if trimmed(line) != FolderScaffold.curriculumBlockStart {
                continue
            }
            var end: Int = index
            while end < lines.count && trimmed(lines[end]) != FolderScaffold.curriculumBlockEnd {
                end += 1
            }
            if end == lines.count || trimmed(lines[index]) != heading {
                continue
            }
            var held: [String] = Array(lines[(index + 1)..<end])
            while let first = held.first, trimmed(first).isEmpty {
                held.removeFirst()
            }
            while let last = held.last, trimmed(last).isEmpty {
                held.removeLast()
            }
            result.append(boxTitle)
            result.append(">")
            for heldLine in held {
                result.append(trimmedAtEnd("> " + heldLine))
            }
            index = end
        }
        return result.joined(separator: "\n")
    }

    /// A teacher's own page, with every connection on it in this form: the
    /// Course Settings rewrite (`connectionForms.rewrite`). The page's own
    /// words, those in a connection's heading among them, line ends and
    /// byte-order mark are kept, so folding a page and
    /// then listing it in full gives back the same bytes. A page already in
    /// this form comes back as it is.
    ///
    /// Class pages are not for this: whoever changes a course leaves them out.
    func rewriting(_ page: String) -> String {
        let read: CurriculumConnectionPage = CurriculumConnectionPage(page)
        switch self {
        case .listed:
            return read.listedInFull()
        case .folded:
            return read.foldedIntoABox()
        }
    }

    /// The line without the spaces around it.
    private static func trimmed(_ line: String) -> String {
        return line.trimmingCharacters(in: .whitespaces)
    }

    /// The line without the spaces at its end; those in front stay.
    private static func trimmedAtEnd(_ line: String) -> String {
        var result: String = line
        while let last = result.last, last.isWhitespace {
            result.removeLast()
        }
        return result
    }
}
