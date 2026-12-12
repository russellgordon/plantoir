import Foundation

/// Creates a brand-new section for an existing course — the reverse of
/// removing one. The scaffolding mirrors what the setup wizard builds for
/// each section: a `sectionN/` folder with its `index.md`, plus whichever
/// per-section folders and files the course's settings call for. Shared
/// folders and files already exist at the course level and are left alone.
enum SectionAdder {

    // MARK: - Types

    /// What adding a section did to one course-level page.
    enum PageOutcome: Equatable {

        /// Nothing: no frontmatter, no per-section keys, or the new section's
        /// keys were already there.
        case untouched

        /// Given a date and the lowest section's published-or-hidden setting.
        case givenKeys

        /// Given a date and HELD BACK, because the lowest section's setting
        /// runs onto the lines below it and cannot be read as one value.
        /// The safe direction — a page wrongly hidden is one a teacher
        /// notices; a page wrongly published is one nobody does — and the
        /// trail counts these separately so it is not silent (review of #175).
        case givenKeysAndKeptHiddenBecauseUnreadable
    }

    /// Why a section could not be added, in words a teacher can act on.
    enum Problem: LocalizedError {
        case sectionAlreadyListed(String, Int)
        case folderInTheWay(String, Int)

        var errorDescription: String? {
            switch self {
            case .sectionAlreadyListed(let code, let number):
                return "Section \(number) of \(code) already exists."
            case .folderInTheWay(let code, let number):
                return "A folder for section \(number) of \(code) is already on disk. Move it aside first — it may hold work you want to keep."
            }
        }
    }

    // MARK: - Stored properties

    /// Called once every page the step is planned from has been read and
    /// before anything is handed to the step, so a test can change a page
    /// in that moment (#899 U4d-2). Nil in the app.
    nonisolated(unsafe) static var afterThePlanIsRead: (@Sendable () -> Void)?

    // MARK: - Functions

    /// Adds one section: scaffolds its folder and adds its number to the
    /// course's settings, keeping the numbers in order. Nothing is ever
    /// written over — a folder already at the destination stops the add,
    /// because whatever is in the way may be newer work.
    static func addSection(_ sectionNumber: Int, to course: Course, created: String = timestamp()) throws {
        // Adding a section re-runs the course setup, which rewrites the
        // course's folders. A course kept for reference does not gain one.
        if course.isKeptForReference {
            throw ReferenceCourseIsFrozen(displayCode: course.displayCode)
        }
        if course.sectionNumbers.contains(sectionNumber) {
            throw Problem.sectionAlreadyListed(course.code, sectionNumber)
        }

        let fileManager: FileManager = FileManager.default
        let sectionURL: URL = course.sectionDirectoryURL(forSection: sectionNumber)
        if fileManager.fileExists(atPath: sectionURL.path) {
            throw Problem.folderInTheWay(course.code, sectionNumber)
        }

        try fileManager.createDirectory(at: sectionURL, withIntermediateDirectories: true)

        // A new section should behave like the sections beside it — the same
        // pages published, the same pages held back, the same display flags,
        // and the same unit/day class files and notes. When an existing sibling
        // section is present, replicate its folder and file tree.
        if let siblingURL = lowestExistingSiblingSectionURL(in: course) {
            try replicateSiblingSection(
                from: siblingURL,
                to: sectionURL,
                course: course,
                sectionNumber: sectionNumber,
                created: created
            )
        }

        // Ensure the landing page and any configured per-section folders and
        // files exist, falling back to templates if there was no sibling or
        // if the sibling was missing them.
        let indexURL: URL = sectionURL.appendingPathComponent("index.md")
        if !fileManager.fileExists(atPath: indexURL.path) {
            let indexFrontmatter: String = scaffoldFrontmatter(
                sibling: siblingFile(named: "index.md", in: course),
                replacingTitleWith: sectionTitle(for: course, sectionNumber: sectionNumber),
                created: created
            )
            let indexBody: String = """
            ---
            \(indexFrontmatter)
            ---
            """
            try indexBody.write(to: indexURL, atomically: true, encoding: .utf8)
        }

        for folderName in course.configuration.perSectionFolders {
            let folderURL: URL = sectionURL.appendingPathComponent(folderName)
            try fileManager.createDirectory(at: folderURL, withIntermediateDirectories: true)
            let folderIndexURL: URL = folderURL.appendingPathComponent("index.md")
            if !fileManager.fileExists(atPath: folderIndexURL.path) {
                let folderFrontmatter: String = scaffoldFrontmatter(
                    sibling: siblingFile(named: "\(folderName)/index.md", in: course),
                    replacingTitleWith: nil,
                    fallbackTitle: folderName,
                    created: created
                )
                let folderIndex: String = """
                ---
                \(folderFrontmatter)
                ---
                This is the **\(folderName)** folder. Add Markdown files to this folder to build out your site.
                """
                try folderIndex.write(to: folderIndexURL, atomically: true, encoding: .utf8)
            }
        }

        for fileName in course.configuration.perSectionFiles {
            let fileURL: URL = sectionURL.appendingPathComponent(fileName)
            if !fileManager.fileExists(atPath: fileURL.path) {
                let isUnpublished: Bool = SectionAdder.unpublishedFileNames.contains(fileName)
                let fileFrontmatter: String = scaffoldFrontmatter(
                    sibling: siblingFile(named: fileName, in: course),
                    replacingTitleWith: nil,
                    fallbackTitle: fileName.replacingOccurrences(of: ".md", with: ""),
                    fallbackIsDraft: isUnpublished,
                    created: created
                )
                let bodyText: String = isUnpublished
                    ? "This is the per-section file **\(fileName)**. It is marked `publish: false`, so it stays out of the built site — a private place for your own notes."
                    : "This is the per-section file **\(fileName)**."
                let fileBody: String = """
                ---
                \(fileFrontmatter)
                ---
                \(bodyText)
                """
                try fileBody.write(to: fileURL, atomically: true, encoding: .utf8)
            }
        }

        // Course-level pages are shared by every section, but each section
        // decides for itself when a page appeared and whether it is
        // published — that is what `createdSectionN` / `publishForSectionN` are
        // for. A page that has those keys for the existing sections needs a
        // pair for this one too, or the new section builds it with no date
        // and no publishing state at all.
        let extended: (givenKeys: Int, keptHiddenUnreadable: Int) = extendCourseLevelPages(
            in: course, toInclude: sectionNumber, created: created
        )

        // Only once the folder is safely in place does the section join the
        // course's settings — the same order restore uses, so a failure
        // partway never leaves the settings pointing at nothing.
        var numbers: [Int] = course.sectionNumbers
        numbers.append(sectionNumber)
        numbers.sort()
        course.configuration.setSectionNumbers(numbers)
        try course.configuration.write(to: course.configFileURL)

        // Rule 5: this writes into pages the teacher never opened, so the
        // trail says it happened and how many — never which.
        ActivityTrail.note(
            .sectionAdded,
            SectionAdder.trailLine(
                sectionNumber: sectionNumber,
                pagesGivenKeys: extended.givenKeys,
                pagesKeptHiddenUnreadable: extended.keptHiddenUnreadable
            ),
            course: course.code,
            section: sectionNumber
        )
    }

    /// The trail's line for a section added: what a teacher would say they
    /// did, and how many shared pages it touched.
    ///
    /// Pages kept hidden because their setting could not be read are counted
    /// among the pages given keys, and named as a count of their own — never
    /// by title — so "why is this page hidden in section 2?" has a line.
    static func trailLine(sectionNumber: Int, pagesGivenKeys: Int, pagesKeptHiddenUnreadable: Int = 0) -> String {
        let pages: String = pagesGivenKeys == 1 ? "1 page" : "\(pagesGivenKeys) pages"
        var line: String = "added section \(sectionNumber); \(pages) shared by every section "
            + "given a date and a published-or-hidden setting for it"
        if pagesKeptHiddenUnreadable > 0 {
            let unread: String = pagesKeptHiddenUnreadable == 1
                ? "1 of them was" : "\(pagesKeptHiddenUnreadable) of them were"
            line += "; \(unread) kept hidden because its setting for the other sections "
                + "could not be read"
        }
        return line
    }

    /// Finds the directory of the lowest-numbered section in the course that exists on disk.
    static func lowestExistingSiblingSectionURL(in course: Course) -> URL? {
        var numbers: [Int] = course.sectionNumbers
        numbers.sort()
        let fileManager: FileManager = FileManager.default
        for number in numbers {
            let candidate: URL = course.sectionDirectoryURL(forSection: number)
            var isDirectory: ObjCBool = false
            if fileManager.fileExists(atPath: candidate.path, isDirectory: &isDirectory) && isDirectory.boolValue {
                return candidate
            }
        }
        return nil
    }

    /// Recursively copies all directories and files from an existing sibling
    /// section into the new section's folder, adapting markdown frontmatter
    /// (title for index.md, refreshed created dates for top-level files) while
    /// preserving all body text, lesson notes, and frontmatter flags.
    static func replicateSiblingSection(
        from siblingURL: URL,
        to destinationURL: URL,
        course: Course,
        sectionNumber: Int,
        created: String
    ) throws {
        let fileManager: FileManager = FileManager.default
        guard let enumerator = fileManager.enumerator(
            at: siblingURL,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        ) else {
            return
        }

        let resolvedSiblingURL: URL = siblingURL.resolvingSymlinksInPath().standardizedFileURL
        let siblingPrefix: String = resolvedSiblingURL.path.hasSuffix("/")
            ? resolvedSiblingURL.path
            : resolvedSiblingURL.path + "/"

        while let itemURL = enumerator.nextObject() as? URL {
            let resolvedItemURL: URL = itemURL.resolvingSymlinksInPath().standardizedFileURL
            let itemPath: String = resolvedItemURL.path
            guard itemPath.hasPrefix(siblingPrefix) else {
                continue
            }
            let relativePath: String = String(itemPath.dropFirst(siblingPrefix.count))
            if relativePath.isEmpty {
                continue
            }

            let targetURL: URL = destinationURL.appendingPathComponent(relativePath)
            let resourceValues = try? itemURL.resourceValues(forKeys: [.isDirectoryKey])
            let isDirectory: Bool = resourceValues?.isDirectory ?? false

            if isDirectory {
                try fileManager.createDirectory(at: targetURL, withIntermediateDirectories: true)
            } else {
                try fileManager.createDirectory(at: targetURL.deletingLastPathComponent(), withIntermediateDirectories: true)
                if itemURL.pathExtension == "md" {
                    try replicateMarkdownFile(
                        from: itemURL,
                        to: targetURL,
                        relativePath: relativePath,
                        course: course,
                        sectionNumber: sectionNumber,
                        created: created
                    )
                } else {
                    try fileManager.copyItem(at: itemURL, to: targetURL)
                }
            }
        }
    }

    /// Replicates a single markdown file from a sibling section to the new section.
    /// Title is recomputed for the landing page (`index.md`), `created:` is freshened
    /// for top-level files (`index.md` and `perSectionFiles`), and all other metadata
    /// and body content are preserved verbatim.
    static func replicateMarkdownFile(
        from sourceURL: URL,
        to destinationURL: URL,
        relativePath: String,
        course: Course,
        sectionNumber: Int,
        created: String
    ) throws {
        guard let text = try? String(contentsOf: sourceURL, encoding: .utf8) else {
            try FileManager.default.copyItem(at: sourceURL, to: destinationURL)
            return
        }

        guard let block = PageFrontmatter.block(in: text) else {
            try text.write(to: destinationURL, atomically: true, encoding: .utf8)
            return
        }

        let isRootIndex: Bool = relativePath == "index.md"
        let isTopLevelPerSectionFile: Bool = course.configuration.perSectionFiles.contains(relativePath)

        // Edited in place, line by line, INSIDE the block: the fence the
        // teacher typed, anything before it and the whole body are never
        // rebuilt, so none of them can be rebuilt wrongly. See
        // `extendFrontmatter` for what rebuilding them cost.
        //
        // A replaced key takes the lines below it that were part of its old
        // value (GitHub #199) — `PageFrontmatter.replacingKeyLine`, which also
        // keeps the line's carriage return. Walked from the BOTTOM up, so the
        // lines one replacement takes away never move a key still to come.
        var allLines: [String] = text.components(separatedBy: "\n")
        var closeIndex: Int = block.closeIndex
        var position: Int = block.closeIndex - 1
        while position > block.openIndex {
            let line: String = allLines[position]
            if isRootIndex && line.hasPrefix("title:") {
                // Quoted when written plain it would not read back (#575):
                // a course name holding ": " gave a front page the build
                // could not read.
                let newTitle: String = sectionTitle(for: course, sectionNumber: sectionNumber)
                closeIndex -= PageFrontmatter.replacingKeyLine(
                    at: position, key: "title", with: "title: \(FolderScaffold.frontmatterTitle(newTitle))",
                    in: &allLines, closeIndex: closeIndex
                )
            } else if (isRootIndex || isTopLevelPerSectionFile) && line.hasPrefix("created:") {
                closeIndex -= PageFrontmatter.replacingKeyLine(
                    at: position, key: "created", with: "created: \(created)",
                    in: &allLines, closeIndex: closeIndex
                )
            }
            position -= 1
        }
        let rewritten: String = allLines.joined(separator: "\n")
        try rewritten.write(to: destinationURL, atomically: true, encoding: .utf8)
    }

    /// Every markdown page at the course level — the shared folders and
    /// files, everything outside the `sectionN` folders — gains a
    /// `createdSectionN` / `publishForSectionN` pair for the section being added.
    ///
    /// The new section takes the LOWEST existing section's publishing state,
    /// for the same reason the scaffolded files copy a sibling's: a section
    /// added later should behave like the sections beside it. The date is
    /// fresh, because the page did not appear in this section until now.
    /// Pages with no per-section keys are left alone — a plain `created:`
    /// already applies to every section, including this one.
    ///
    /// Returns how many pages were given keys, and how many of those were
    /// kept hidden because their setting could not be read, for the trail.
    @discardableResult
    static func extendCourseLevelPages(
        in course: Course, toInclude sectionNumber: Int, created: String
    ) -> (givenKeys: Int, keptHiddenUnreadable: Int) {
        var sectionFolderNames: Set<String> = Set<String>()
        for number in course.sectionNumbers {
            sectionFolderNames.insert("section\(number)")
        }
        let fileManager: FileManager = FileManager.default
        guard let enumerator = fileManager.enumerator(
            at: course.directoryURL, includingPropertiesForKeys: nil
        ) else {
            return (0, 0)
        }
        var pagesGivenKeys: Int = 0
        var pagesKeptHiddenUnreadable: Int = 0
        while let entry = enumerator.nextObject() as? URL {
            if sectionFolderNames.contains(entry.lastPathComponent) {
                enumerator.skipDescendants()
                continue
            }
            if entry.pathExtension != "md" {
                continue
            }
            switch extendFrontmatter(ofPageAt: entry, toInclude: sectionNumber, created: created) {
            case .untouched:
                break
            case .givenKeys:
                pagesGivenKeys += 1
            case .givenKeysAndKeptHiddenBecauseUnreadable:
                pagesGivenKeys += 1
                pagesKeptHiddenUnreadable += 1
            }
        }
        return (pagesGivenKeys, pagesKeptHiddenUnreadable)
    }

    /// One page's frontmatter, given a pair for the new section. Only the
    /// frontmatter block is read: a `publish: false` shown inside a fenced code
    /// block further down the page is documentation, not metadata.
    ///
    /// Says what it did, for the trail.
    @discardableResult
    static func extendFrontmatter(ofPageAt url: URL, toInclude sectionNumber: Int, created: String) -> PageOutcome {
        guard let text = try? String(contentsOf: url, encoding: .utf8),
              let block = PageFrontmatter.block(in: text) else {
            return .untouched
        }
        let lines: [String] = block.lines
        if alreadyHasKeys(for: sectionNumber, in: lines) {
            return .untouched
        }

        var lowestSection: Int? = nil
        for line in lines {
            guard let number = perSectionKeyNumber(in: line) else {
                continue
            }
            if lowestSection == nil || number < lowestSection! {
                lowestSection = number
            }
        }
        guard let source = lowestSection else {
            return .untouched
        }

        var addition: [String] = ["createdSection\(sectionNumber): \(created)"]
        let reading: (value: String?, couldBeRead: Bool) = publishReading(forSection: source, in: lines)
        if let publish = reading.value {
            // An empty value is a null, and `key:` is how YAML spells one —
            // `key: ` with a trailing space would say the same thing and look
            // like a typo in the teacher's file.
            let pair: String = publish.isEmpty
                ? "publishForSection\(sectionNumber):"
                : "publishForSection\(sectionNumber): \(publish)"
            addition.append(pair)
        }

        // The pair goes after the last per-section key, so each section's
        // lines stay together and in order.
        var lastKeyIndex: Int = -1
        for (index, line) in lines.enumerated() where perSectionKeyNumber(in: line) != nil {
            lastKeyIndex = index
        }
        if lastKeyIndex < 0 {
            return .untouched
        }

        // Spliced in by LINE, at the position the shared finder reported —
        // never by rebuilding "---" plus the block and cutting the old text
        // after it by a character count. That arithmetic assumed a fence of
        // exactly three dashes on the first line, and the finder accepts what
        // the build accepts (three dashes or more, blank lines before them,
        // spaces after). MEASURED with the build's own reader on each shape
        // (GitHub #175): with a `----` fence, a blank line before it or a
        // trailing space, the old cut left one character of the old text
        // behind, so the new date read `…-0400e`, the `e` of `true`; with
        // Windows line endings the build read NO keys at all and printed the
        // whole block to students as the page's first lines.
        //
        // The new lines take the line ending of the line they follow, so a
        // page saved with Windows line endings stays one.
        //
        // And AFTER the last key's value, not merely its line. A value can
        // run onto the lines below the key (`publishForSection1:` with
        // `  false` under it); a pair put between the two split them, so
        // section 1 lost its setting — PUBLISHED — and the new section read
        // the two joined (measured by the review of #175; this was #181's
        // report for the `---` fence, and #175 made it reachable on four more
        // fences). The same rule every other writer uses to find where a value
        // ends, asked on the whole file's lines, bounded by the block.
        var allLines: [String] = text.components(separatedBy: "\n")
        let lastKeyPosition: Int = block.openIndex + 1 + lastKeyIndex
        let lineEnding: String = SectionAdder.carriageReturn(endingLine: allLines[lastKeyPosition])
        let lastKeysValue: [Int] = PageVisibilityReader.continuationLineIndices(
            belowKeyAt: lastKeyPosition,
            in: allLines,
            closeIndex: block.closeIndex,
            keyValueWasEmpty: SectionAdder.valueIsEmpty(onKeyLine: allLines[lastKeyPosition])
        )
        var insertAt: Int = lastKeyPosition + 1 + lastKeysValue.count
        for newLine in addition {
            allLines.insert(newLine + lineEnding, at: insertAt)
            insertAt += 1
        }
        let rewritten: String = allLines.joined(separator: "\n")
        do {
            try rewritten.write(to: url, atomically: true, encoding: .utf8)
        } catch {
            return .untouched
        }
        if reading.couldBeRead {
            return .givenKeys
        }
        return .givenKeysAndKeptHiddenBecauseUnreadable
    }

    /// Whether a per-section key's line has nothing after its colon — the one
    /// shape whose value can continue at column 0. Asked with the reader's own
    /// matcher, for whichever of the three per-section names the line has.
    static func valueIsEmpty(onKeyLine line: String) -> Bool {
        let bare: String = PageFrontmatter.trimmingCarriageReturn(line)
        guard let colon = bare.firstIndex(of: ":") else {
            return false
        }
        let key: String = String(bare[bare.startIndex..<colon])
        return AssistPageVisibility.valueIsEmpty(ofKey: key, inLine: line)
    }

    /// Does this page already carry the new section's keys?
    static func alreadyHasKeys(for sectionNumber: Int, in lines: [String]) -> Bool {
        // The same matcher as every other per-section question (#408), so a
        // page already carrying a QUOTED key for this section is not given a
        // second, unquoted copy of it.
        for line in lines {
            if perSectionKeyNumber(in: line) == sectionNumber {
                return true
            }
        }
        return false
    }

    /// Whether a section publishes this page, as the string to write back.
    ///
    /// The current key's value is COPIED, character for character, comment and
    /// quotes and all. That is what makes the copy safe: whatever the build
    /// makes of `publishForSection1: oN`, it makes the same thing of
    /// `publishForSection2: oN`, so no reader standing between the two can
    /// invert it by misreading it. The one value that cannot be copied is one
    /// that runs onto the NEXT line — a block scalar, or a key with the value
    /// indented beneath it — because the copy would be a key with nothing
    /// after it. Those are written as held back, for the reason below.
    ///
    /// `draftSectionN` is the older spelling with the OPPOSITE polarity, so a
    /// course written before the rename is read and inverted — carrying it
    /// across unchanged would publish a page the teacher had held back. That
    /// inversion is the build's own rule, read by `PageVisibilityReader`:
    /// until 2026-09-18 it was `value == "true"`, which quietly PUBLISHED a
    /// `draftSection1: yes` or `draftSection1: On` page into the new section
    /// while the build went on hiding the original.
    ///
    /// A draft value this app cannot read is written as held back. A page
    /// wrongly held back is one a teacher notices and fixes; a page wrongly
    /// published is one nobody notices at all.
    ///
    /// **Two legacy values started being carried the other way on 2026-09-19**
    /// (issue #176), because this asks the one reader and the reader was
    /// corrected: a `draftSectionN` line that LOOKS complete with a value
    /// indented under it now reads `cannotTell` rather than being read off the
    /// key's own line. So `draftSection1: false` / `  x` and
    /// `draftSection1: no` / `  x` are carried as HELD BACK where they used to
    /// be carried as published. Measured: the site PUBLISHES both of those
    /// source pages — YAML folds the two lines into the plain scalar
    /// `"false x"`, which `_as_bool` cannot make a boolean of — so neither
    /// answer matches the site, and this one errs the safe way, which is also
    /// the way Windows and `setup_course.per_section_frontmatter` err.
    static func publishValue(forSection sectionNumber: Int, in lines: [String]) -> String? {
        return publishReading(forSection: sectionNumber, in: lines).value
    }

    /// `publishValue`, and whether the value could be READ — false when it
    /// is written as held back only because it runs onto the next line, is
    /// not complete on its own line, or is a legacy value the reader cannot
    /// tell. Those pages are counted on the trail.
    static func publishReading(
        forSection sectionNumber: Int, in lines: [String]
    ) -> (value: String?, couldBeRead: Bool) {
        // The reader's own matcher and the reader's own LAST-wins rule, so the
        // value carried across is the value the build reads. A prefix test
        // missed `"publishForSection1": false` entirely, and stopping at the
        // first of two copies carried the one PyYAML throws away.
        if let entry = PageVisibilityReader.lastTopLevelEntry(
            forKey: "publishForSection\(sectionNumber)", in: lines
        ) {
            let value: String = PageVisibilityReader.trimmingYAMLSpaces(entry.value)
            let continues: Bool = entry.nextLine?.hasPrefix(" ") == true
                || entry.nextLine?.hasPrefix("\t") == true
            if continues {
                return ("false", false)
            }
            if value.isEmpty {
                // A key with nothing after it is a null, which PUBLISHES the
                // page. Copying the emptiness keeps the new section saying
                // what the old one says; writing "false" would hide it.
                return ("", true)
            }
            if !PageVisibilityReader.isCompleteOnItsOwnLine(entry.value) {
                return ("false", false)
            }
            return (value, true)
        }

        if let entry = PageVisibilityReader.lastTopLevelEntry(
            forKey: "draftSection\(sectionNumber)", in: lines
        ) {
            let scalar: PageVisibilityReader.ScalarReading = PageVisibilityReader.reading(
                ofValue: entry.value, followedBy: entry.nextLine
            )
            switch PageVisibilityReader.answerFromDraftFamily(scalar) {
            case .visible:
                return ("true", true)
            case .hidden, .saysNothing:
                return ("false", true)
            case .cannotTell:
                return ("false", false)
            }
        }
        return (nil, true)
    }

    /// The section number in a per-section key.
    ///
    /// Asked of the READER's matcher (`AssistPageVisibility.perSectionKey`),
    /// so a QUOTED key — `"publishForSection1": false` — counts as the key it
    /// is to YAML and to the build (GitHub #408). This used to be a bare
    /// prefix test, which missed that spelling: a page carrying only quoted
    /// keys was skipped when a section was added, the new section had no key,
    /// and a page with no key is SHOWN — so a page the teacher hid in section
    /// 1 was published in section 2. The section adder, the restore and the
    /// "already has keys" check all ask this one function, so they cannot
    /// disagree about which lines are per-section keys.
    static func perSectionKeyNumber(in line: String) -> Int? {
        // A carriage return is trimmed first: the reader's matcher wants a
        // space or the end of the line after the colon, and `publishForSection1:`
        // on a page saved with Windows line endings ends in "\r".
        let bare: String = PageFrontmatter.trimmingCarriageReturn(line)
        guard let key = AssistPageVisibility.perSectionKey(namedIn: bare) else {
            return nil
        }
        for family in ["createdSection", "publishForSection", "draftSection"] {
            guard key.hasPrefix(family) else {
                continue
            }
            return Int(key.dropFirst(family.count))
        }
        return nil
    }

    /// The same file in an existing section, if any section has it — the
    /// lowest-numbered one wins, so the choice is predictable.
    static func siblingFile(named relativePath: String, in course: Course) -> URL? {
        var numbers: [Int] = course.sectionNumbers
        numbers.sort()
        for number in numbers {
            let candidate: URL = course.sectionDirectoryURL(forSection: number).appendingPathComponent(relativePath)
            if FileManager.default.fileExists(atPath: candidate.path) {
                return candidate
            }
        }
        return nil
    }

    /// Pages that exist for the teacher's own eyes — the wizard creates
    /// them held back so they are never published, and a section added
    /// with no sibling to imitate must do the same.
    static let unpublishedFileNames: Set<String> = ["Private Notes.md", "Scratch Page.md"]

    /// The frontmatter for one scaffolded file. A sibling's frontmatter is
    /// carried over whole — publish status, table-of-contents and backlink
    /// flags, anything else the teacher set — with only `created:` freshened
    /// and, when a new title is given, the title swapped. Without a sibling,
    /// the wizard's plain template stands in.
    static func scaffoldFrontmatter(
        sibling: URL?,
        replacingTitleWith newTitle: String?,
        fallbackTitle: String? = nil,
        fallbackIsDraft: Bool = false,
        created: String
    ) -> String {
        if let sibling, let siblingLines = frontmatterLines(ofFileAt: sibling) {
            // The same replacement as a copied page gets, bottom up, taking a
            // replaced key's continuation lines with it (GitHub #199). The
            // lines here are the block's inside, so its end is their count.
            var result: [String] = siblingLines
            var position: Int = result.count - 1
            while position >= 0 {
                let line: String = result[position]
                if line.hasPrefix("created:") {
                    PageFrontmatter.replacingKeyLine(
                        at: position, key: "created", with: "created: \(created)",
                        in: &result, closeIndex: result.count
                    )
                } else if line.hasPrefix("title:"), let newTitle {
                    // Quoted by the same rule as the fallback below (#575).
                    PageFrontmatter.replacingKeyLine(
                        at: position, key: "title", with: "title: \(FolderScaffold.frontmatterTitle(newTitle))",
                        in: &result, closeIndex: result.count
                    )
                }
                position -= 1
            }
            return result.joined(separator: "\n")
        }
        let title: String = newTitle ?? fallbackTitle ?? ""
        let publish: String = fallbackIsDraft ? "false" : "true"
        // Quoted when written plain it would not read back as the title
        // (#506's review: `Unit: One` gave a page the build could not read).
        return "title: \(FolderScaffold.frontmatterTitle(title))\ncreated: \(created)\npublish: \(publish)"
    }

    /// The lines between a file's opening and closing fences, or nil when the
    /// file has no frontmatter to speak of.
    ///
    /// Found by `PageFrontmatter.block(in:)` — the one idea of where a page's
    /// frontmatter is that every other reader and writer uses (#140), and the
    /// build's own: a fence of three dashes or more, blank lines allowed
    /// before it. This was the last copy of the old rule, exactly `---` on the
    /// first line, and a page fenced any other way was silently skipped when
    /// a section was added — so the new section got no `publishForSection`
    /// key, and a page the teacher had HIDDEN in section 1 was published in
    /// the new one, because a page with no key is shown (GitHub #175).
    /// Lines keep any carriage return a Windows-saved file has on them.
    static func frontmatterLines(ofFileAt url: URL) -> [String]? {
        guard let text = try? String(contentsOf: url, encoding: .utf8),
              let block = PageFrontmatter.block(in: text) else {
            return nil
        }
        return block.lines
    }

    /// The carriage return a line of a Windows-saved file ends with, or
    /// nothing — so a line written in its place, or beside it, ends the same
    /// way and the file keeps one kind of line ending.
    static func carriageReturn(endingLine line: String) -> String {
        if line.hasSuffix("\r") {
            return "\r"
        }
        return ""
    }

    /// The new section's landing-page title, as PLAIN text — its writers
    /// quote it when it needs quoting (#575). A sibling section's title with
    /// the section number swapped is the most faithful source — it keeps
    /// whatever wording the teacher chose. Failing that, the wizard's form,
    /// without doubling the grade when the course name already leads with it
    /// ("Grade 9 Science" must not become "Grade 9 Grade 9 Science").
    static func sectionTitle(for course: Course, sectionNumber: Int) -> String {
        if let siblingIndex = siblingFile(named: "index.md", in: course),
           let siblingLines = frontmatterLines(ofFileAt: siblingIndex) {
            for line in siblingLines {
                if line.hasPrefix("title:") {
                    // `.whitespacesAndNewlines`, so the carriage return at the
                    // end of a Windows-saved line is not carried into the title.
                    let siblingValue: String = String(line.dropFirst("title:".count)).trimmingCharacters(in: .whitespacesAndNewlines)
                    // A quoted sibling — which is what setup and this file
                    // write since #575 for a name holding ": " — is unwrapped
                    // first, or the trailing quote hides "Section 1" from the
                    // swap below and the form's wording silently replaces the
                    // teacher's.
                    guard let siblingTitle = plainTitle(fromValue: siblingValue) else {
                        break
                    }
                    if let range = siblingTitle.range(of: #"Section \d+$"#, options: .regularExpression) {
                        return siblingTitle.replacingCharacters(in: range, with: "Section \(sectionNumber)")
                    }
                }
            }
        }
        let gradeLabel: String = SectionAdder.gradeLabel(forCourseCode: course.code)
        let courseName: String = course.configuration.courseName
        // Deliberately literal, matching the build: the switch alone
        // decides. The settings warn when the name already carries the
        // grade; resolving that is the teacher's call, never guessed.
        var titlePrefix: String = ""
        if course.configuration.showsGradeInTitle(forSection: sectionNumber) && !gradeLabel.isEmpty {
            titlePrefix = "\(gradeLabel) "
        }
        return "\(titlePrefix)\(courseName), Section \(sectionNumber)"
    }

    /// The text a `title:` line's value stands for, or nil when this reader
    /// does not take its form.
    ///
    /// Wrapped in double quotes: decoded as a JSON string, which is exactly
    /// what `FolderScaffold.frontmatterTitle` writes; YAML's double-quoted
    /// escapes are a superset of JSON's (`\x41`, `\e`), so a value only YAML
    /// can decode is nil, and nil sends `sectionTitle` to the wizard's form —
    /// what an unreadable sibling has always given. Wrapped in single quotes:
    /// the quotes stripped and `''` read as `'`. Anything else, including a
    /// quote that never closes (`'Tis the Season, Section 1`, which the build
    /// cannot read either), is taken as written, so the teacher's wording is
    /// kept and the new title is quoted readably; a comment after a closing
    /// quote then hides "Section 1" from the swap, which gives the form too.
    static func plainTitle(fromValue value: String) -> String? {
        if value.count >= 2 && value.hasPrefix("\"") && value.hasSuffix("\"") {
            let wrapped: String = "[" + value + "]"
            guard let data = wrapped.data(using: .utf8),
                  let decoded = try? JSONSerialization.jsonObject(with: data) as? [String],
                  decoded.count == 1 else {
                return nil
            }
            return decoded[0]
        }
        if value.count >= 2 && value.hasPrefix("'") && value.hasSuffix("'") {
            let inside: String = String(value.dropFirst().dropLast())
            return inside.replacingOccurrences(of: "''", with: "'")
        }
        return value
    }

    /// The grade named by the course code, matching the wizard:
    /// "ICS3U" → "Grade 11", "MCMPR11" → "Grade 11", "MMA--09" → "Grade 9".
    /// A club code like "CODING" has no grade, so no grade label at all.
    static func gradeLabel(forCourseCode code: String) -> String {
        let trimmed: String = code.trimmingCharacters(in: .whitespaces)
        if trimmed.isEmpty {
            return ""
        }

        // 1. Check for trailing 2-digit grade numbers common in BC (e.g. MCMPR11, MFMP-10, MMA--09)
        if trimmed.hasSuffix("09") || trimmed.hasSuffix("-09") {
            return "Grade 9"
        }
        if trimmed.hasSuffix("10") || trimmed.hasSuffix("-10") {
            return "Grade 10"
        }
        if trimmed.hasSuffix("11") || trimmed.hasSuffix("-11") {
            return "Grade 11"
        }
        if trimmed.hasSuffix("12") || trimmed.hasSuffix("-12") {
            return "Grade 12"
        }

        // 2. Check for Ontario course codes (4th character is digit 1–4)
        let characters: [Character] = Array(trimmed)
        if characters.count >= 4 {
            let gradeCharacter: Character = characters[3]
            if gradeCharacter.isNumber {
                switch gradeCharacter {
                case "1": return "Grade 9"
                case "2": return "Grade 10"
                case "3": return "Grade 11"
                case "4": return "Grade 12"
                default: return "Grade ?"
                }
            }
        }

        return ""
    }

    /// The `created:` timestamp, in the same form the wizard writes:
    /// `2026-08-10T14:30:00.000-0400`.
    static func timestamp(for date: Date = Date()) -> String {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd'T'HH:mm:ss.000Z"
        return formatter.string(from: date)
    }

    /// The number the sheet should offer first: the smallest section number
    /// not already in use, so "add section 1" and "add the next one" are
    /// each a single click.
    static func suggestedNumber(existing: [Int]) -> Int {
        var candidate: Int = 1
        while existing.contains(candidate) {
            candidate += 1
        }
        return candidate
    }

    /// What is wrong with the typed section number, or nil when nothing is —
    /// worded like the wizard's own warnings. An empty field is quietly
    /// invalid: nothing has been said yet, so there is nothing to warn about.
    static func entryProblem(_ entry: String, existing: [Int], courseCode: String) -> String? {
        let trimmed: String = entry.trimmingCharacters(in: .whitespaces)
        if trimmed.isEmpty {
            return nil
        }
        guard let number = Int(trimmed) else {
            return "“\(trimmed)” isn’t a section number — sections are 1 or higher."
        }
        if number < 1 {
            return "“\(trimmed)” isn’t a section number — sections are 1 or higher."
        }
        if existing.contains(number) {
            return "Section \(number) of \(courseCode) already exists."
        }
        return nil
    }

    /// True when the typed entry names a section that can be added right now.
    static func entryIsAddable(_ entry: String, existing: [Int]) -> Bool {
        let trimmed: String = entry.trimmingCharacters(in: .whitespaces)
        guard let number = Int(trimmed) else {
            return false
        }
        return number >= 1 && !existing.contains(number)
    }
}
