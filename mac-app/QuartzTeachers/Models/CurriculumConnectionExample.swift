import Foundation

/// What the two pictures in Course Settings' Curriculum connections show
/// (#1070, rulings 92 and 234.2): the first three of the course's own
/// expectations, in the order and the words the site's coverage map gives
/// them, or three plain ones for a course that has none.
/// `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.courseSettings` (`preview`, `fixedSet`).
nonisolated enum CurriculumConnectionExample {

    // MARK: - Types

    /// One expectation in a picture.
    struct Expectation: Equatable, Sendable, Identifiable {

        // MARK: - Stored properties

        let code: String
        let text: String

        // MARK: - Computed properties

        var id: String {
            return code
        }
    }

    /// A page of an expectation as it is on the disk.
    struct PageRead: Sendable {

        // MARK: - Stored properties

        let code: String
        let page: String
    }

    /// Where a code stands on the coverage map: letters first, then skills
    /// (`1.A`), then learning objectives (`CRD-1.A`), and by number inside each
    /// (`curriculumRules.coverageMapOrder`).
    private struct PlaceOnTheMap {

        // MARK: - Stored properties

        var kind: Int = 0
        var column: String = ""
        var number: Int = 0
        var numberAfterTheDot: Int = 0
        var letterAfterTheDot: String = ""

        // MARK: - Functions

        func isBefore(_ other: PlaceOnTheMap) -> Bool {
            if kind != other.kind {
                return kind < other.kind
            }
            if column != other.column {
                return column < other.column
            }
            if number != other.number {
                return number < other.number
            }
            if numberAfterTheDot != other.numberAfterTheDot {
                return numberAfterTheDot < other.numberAfterTheDot
            }
            return letterAfterTheDot < other.letterAfterTheDot
        }
    }

    // MARK: - Stored properties

    static let mostShown: Int = 3

    /// Ruling 234.2, word for word (`courseSettings.fixedSet`).
    static let fixedSet: [Expectation] = [
        Expectation(code: "A1.1", text: "explain how a key idea in the course is used outside school"),
        Expectation(code: "A1.2", text: "ask questions, and plan ways to answer them"),
        Expectation(code: "B1.1", text: "share findings clearly, in words and in pictures"),
    ]

    // MARK: - Functions

    /// What the pictures of `course` show.
    @MainActor
    static func shown(for course: Course) async -> [Expectation] {
        let pages: [PageRead] = await firstPages(
            in: course.directoryURL,
            declared: CurriculumFolderRule.declaredFolders(of: course.configuration),
            sharedFolders: course.configuration.sharedFolders
        )
        var expectations: [Expectation] = []
        for page in pages {
            expectations.append(Expectation(
                code: page.code, text: AssistCurriculumMentions.wording(in: page.page)
            ))
        }
        return expectations.isEmpty ? fixedSet : expectations
    }

    /// The first pages of the course's coverage maps, the primary map's
    /// first. Read off the main actor: a curriculum folder may hold a hundred
    /// pages.
    @concurrent
    private static func firstPages(
        in courseDirectory: URL, declared: [String], sharedFolders: [String]
    ) async -> [PageRead] {
        let candidates: [String] = CurriculumFolderRule.candidateFolders(declared: declared, in: sharedFolders)
        let mapped: [String] = CurriculumFolderRule.mappedFolders(
            declared: declared, in: sharedFolders,
            withPages: CurriculumFolderRule.foldersHoldingExpectationPages(in: courseDirectory, among: candidates),
            withLetterFirstPages: CurriculumFolderRule.foldersHoldingExpectationPages(
                in: courseDirectory, among: candidates, letterFirstOnly: true
            )
        )
        var read: [PageRead] = []
        for folder in mapped {
            let pages: [String: URL] = expectationPages(in: courseDirectory.appendingPathComponent(folder, isDirectory: true))
            for code in inMapOrder(Array(pages.keys)) {
                if read.count == mostShown {
                    return read
                }
                if let page = pages[code], let text = try? String(contentsOf: page, encoding: .utf8) {
                    read.append(PageRead(code: code, page: text))
                }
            }
        }
        return read
    }

    /// Every expectation page of a curriculum folder, by its code. Of two
    /// pages with one code the map keeps the one in the fewest folders, then
    /// the first by path, and so does this.
    private static func expectationPages(in folder: URL) -> [String: URL] {
        var found: [URL] = []
        let walker: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(
            at: folder, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]
        )
        while let page = walker?.nextObject() as? URL {
            let code: String = page.deletingPathExtension().lastPathComponent
            if page.pathExtension.lowercased() == "md" && AssistCurriculumMentions.isExpectationCode(code) {
                found.append(page)
            }
        }
        found.sort { (first: URL, second: URL) -> Bool in
            if first.pathComponents.count != second.pathComponents.count {
                return first.pathComponents.count < second.pathComponents.count
            }
            return first.path < second.path
        }
        var pages: [String: URL] = [:]
        var codesSeen: Set<String> = []
        for page in found {
            let code: String = page.deletingPathExtension().lastPathComponent
            if codesSeen.insert(code.uppercased()).inserted {
                pages[code] = page
            }
        }
        return pages
    }

    /// The codes as the coverage map lays them out, column by column.
    static func inMapOrder(_ codes: [String]) -> [String] {
        return codes.sorted { (first: String, second: String) -> Bool in
            return placeOnTheMap(first).isBefore(placeOnTheMap(second))
        }
    }

    /// `code_sort_key` of `scripts/build_site.py`, for a code that
    /// `isExpectationCode` accepts.
    private static func placeOnTheMap(_ code: String) -> PlaceOnTheMap {
        var place: PlaceOnTheMap = PlaceOnTheMap()
        var rest: String = code
        if let hyphen = code.firstIndex(of: "-") {
            place.kind = 2
            place.column = String(code[code.startIndex..<hyphen])
            rest = String(code[code.index(after: hyphen)...])
        } else if CurriculumFolderRule.isLetterFirstCode(code) {
            place.column = code.prefix(1).uppercased()
            rest = String(code.dropFirst())
        } else {
            place.kind = 1
        }
        let parts: [String] = rest.components(separatedBy: ".")
        place.number = Int(parts[0]) ?? Int.max
        if parts.count > 1 {
            if place.kind == 0 {
                place.numberAfterTheDot = Int(parts[1]) ?? Int.max
            } else {
                place.letterAfterTheDot = parts[1].uppercased()
            }
        }
        return place
    }
}
