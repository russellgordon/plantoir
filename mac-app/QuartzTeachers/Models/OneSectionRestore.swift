import Foundation

/// Restore from Backup… for a backup made for ONE section (#897, piece C):
/// when it is offered, what comes back besides the section's folder, and the
/// sentences the alert and its finished line say.
///
/// The rules are `contracts/course-management.json` →
/// `backups.restoreOneSection`, run by `OneSectionRestoreContractTests` here
/// and by Windows' own readers there. The restore itself is
/// `CourseRestorer.restoreSectionFromTheMenu`; the order of work around it
/// (archive first, the busy checks) is `WorkspaceModel.restoreOneSection`.
///
/// Everything here is reached only from the alert. The built-in assistant's
/// window keeps its own "Restore Section N…" (`CourseRestorer.restoreSection`):
/// its surface and its sentences on success are unchanged, because its
/// surface is frozen (Russell, #897, 2026-11-13). It shares only the staged
/// swap, by his ruling the same night.
enum OneSectionRestore {

    // MARK: - Types

    /// What a one-section restore does with each of a section's files that
    /// live OUTSIDE `section<N>/`.
    nonisolated enum Treatment: String {
        /// Put back as the backup has it, and removed when the backup has none.
        case fromTheBackup
        /// Removed, because the build writes it again from the pages.
        case discarded
        /// Left exactly as it is, because it describes the live website.
        case leftAsItIs
    }

    /// One of a section's files outside its folder, by its path inside the
    /// course folder with `{N}` for the section number.
    nonisolated struct OutsideFile: Equatable {

        // MARK: - Stored properties

        let pathTemplate: String
        let isFolder: Bool
        let treatment: Treatment

        // MARK: - Functions

        /// The path inside the course folder for one section.
        func path(forSection sectionNumber: Int) -> String {
            return pathTemplate.replacingOccurrences(of: "{N}", with: String(sectionNumber))
        }
    }

    /// The facts about naming that decide whether a backup's class pages
    /// still mean anything in the course as it is now.
    struct Naming: Equatable {

        // MARK: - Stored properties

        /// "Unit", "Module", "Week".
        let word: String

        /// `unit_day` or `numbered`.
        let scheme: String

        /// The per-section folder the class pages live in.
        let classFolder: String

        /// The folders every section shares. A rename (`SpecialFolderRenamer`)
        /// moves the folder AND rewrites the links into it in every page, so
        /// a section's pages from before it link to a name the course no
        /// longer has (the #897 C implementation review, INCOMPLETE 1). Only
        /// a folder the BACKUP lists that is gone now counts: every build adds
        /// a new folder to this list (`build_site.preflight_update_course_config`),
        /// so an added one must never withdraw the offer (the fix review,
        /// WRONG 1). See `difference(fromBackup:)`.
        let sharedFolders: [String]

        /// The folders each section has, in the course's order, for the same
        /// reason: a section from before a rename comes back with a folder
        /// the course no longer lists, and links to the old name.
        let perSectionFolders: [String]

        // MARK: - Initializer

        init(word: String, scheme: String, classFolder: String, sharedFolders: [String], perSectionFolders: [String]) {
            self.word = word
            self.scheme = scheme
            self.classFolder = classFolder
            self.sharedFolders = sharedFolders
            self.perSectionFolders = perSectionFolders
        }

        /// The naming a course's settings record.
        init(configuration: CourseConfiguration) {
            self.word = configuration.unitWord
            self.scheme = configuration.classPageScheme.rawValue
            self.classFolder = ClassFolder.name(
                inPerSectionFolders: configuration.perSectionFolders,
                configured: configuration.classFolder
            )
            self.sharedFolders = configuration.sharedFolders
            self.perSectionFolders = configuration.perSectionFolders
        }

        // MARK: - Functions

        /// What stands between a backup made under `backup` and a course
        /// named as `self` now, or nil when one section can be put back.
        ///
        /// The word, the scheme and the class folder must be the same: they
        /// decide which pages count as classes. A folder in either list must
        /// still be there: a folder renamed or removed since leaves the
        /// section's pages linking to a name the course no longer has. A
        /// folder ADDED since, or the lists in another order, changes
        /// nothing a section from the backup relies on.
        func difference(fromBackup backup: Naming) -> NamingDifference? {
            if word != backup.word || scheme != backup.scheme || classFolder != backup.classFolder {
                return .classPages
            }
            for folder in backup.sharedFolders where !sharedFolders.contains(folder) {
                return .folders
            }
            for folder in backup.perSectionFolders where !perSectionFolders.contains(folder) {
                return .folders
            }
            return nil
        }
    }

    /// Why a backup's naming does not fit the course now.
    enum NamingDifference: Equatable {
        /// The word for a unit, the class page scheme or the class folder.
        case classPages
        /// A folder the backup lists has been renamed or removed since.
        case folders
    }

    /// What a backup zip holds that the offer needs, read from its listing
    /// and its `course_config.json` without unpacking the rest.
    struct BackupFacts: Equatable {

        // MARK: - Stored properties

        /// Every `section<N>/` folder the zip holds.
        let sectionsInside: Set<Int>

        /// The backup's naming, or nil when its settings could not be read.
        let naming: Naming?
    }

    /// What a one-section restore did, for the finished line and the trail.
    struct Outcome: Equatable {

        // MARK: - Stored properties

        /// Shared pages whose setting for this section could not be put back
        /// because the page has nowhere a new key can go (#186's shape).
        let pagesNotPutBack: Int

        /// Shared pages whose new text could not be saved, so they are left
        /// as they were. Counted apart from `pagesNotPutBack`, whose
        /// sentence blames the shape of the page's settings.
        let pagesNotSaved: Int

        /// Shared pages made after the backup that were visible to this
        /// section and are now hidden from it.
        let pagesMadeSinceHidden: Int

        /// The backup's record of this section's website differs from the
        /// live one, which is left as it is.
        let websiteRecordDiffers: Bool

        /// Where the folders backups leave out that were inside the section
        /// (`.git`, `build` and the rest) were kept, as a path inside the
        /// working folder, or nil when there were none (#909, Russell's
        /// ruling of 2026-11-25). Said at the end of the finished line
        /// (`OneSectionRestoreWording.leftOutKept`).
        var leftOutFoldersKeptAt: String? = nil

        /// Which of them were kept, each as its path inside the section
        /// (".git", "Unit 1/My App/.git"): the one is named, more are
        /// counted. Empty when none was kept.
        var leftOutFoldersKept: [String] = []
    }

    // MARK: - Stored properties

    /// Every file of one section that lives outside `section<N>/`, and what a
    /// one-section restore does with it: nine, measured by a grep of every
    /// `section\(…)` file name under `mac-app/QuartzTeachers` on 2026-11-13
    /// (the #897 plan review, amendment 17, counted the two website markers
    /// apart and said seven), so the list is the whole answer to "what about
    /// this file?".
    ///
    /// `OneSectionRestoreTests.testTheListNamesTheSameFilesTheirOwnersDo`
    /// holds each path against the function that owns the file, so a file
    /// that moves cannot leave this list pointing at nothing.
    nonisolated static let filesOutsideTheSection: [OutsideFile] = [
        OutsideFile(pathTemplate: ".internal/timetable/section{N}.json", isFolder: false, treatment: .fromTheBackup),
        OutsideFile(pathTemplate: ".publish_state/section{N}.published-pages", isFolder: true, treatment: .fromTheBackup),
        OutsideFile(pathTemplate: ".publish_state/section{N}.links-checklist-answered.json", isFolder: false, treatment: .fromTheBackup),
        OutsideFile(pathTemplate: ".publish_state/section{N}.later-classes-kept.json", isFolder: false, treatment: .fromTheBackup),
        OutsideFile(pathTemplate: ".publish_state/section{N}.front-page-not-today.json", isFolder: false, treatment: .fromTheBackup),
        OutsideFile(pathTemplate: ".publish_state/section{N}.front-page-left-behind.json", isFolder: false, treatment: .fromTheBackup),
        OutsideFile(pathTemplate: ".publish_state/section{N}.links-checklist.json", isFolder: false, treatment: .discarded),
        OutsideFile(pathTemplate: ".publish_state/section{N}.json", isFolder: false, treatment: .leftAsItIs),
        OutsideFile(pathTemplate: ".netlify_sites/section{N}.json", isFolder: false, treatment: .leftAsItIs),
        OutsideFile(pathTemplate: ".cloudflare_sites/section{N}.json", isFolder: false, treatment: .leftAsItIs),
        OutsideFile(pathTemplate: ".cloudflare_sites/section{N}.address.json", isFolder: false, treatment: .leftAsItIs),
        OutsideFile(pathTemplate: ".github_sites/section{N}.json", isFolder: false, treatment: .leftAsItIs),
        OutsideFile(pathTemplate: ".github_sites/section{N}.address.json", isFolder: false, treatment: .leftAsItIs),
    ]

    /// The folders at the TOP of a course that Quartz never publishes
    /// (`contracts/shared-rules.json` → `geogebraFences.files.notPublished.
    /// folders`, measured with Quartz's own ignore patterns). A page in one
    /// is never given a key by the restore: a template made since the backup
    /// and hidden here would hide every page later made from it.
    ///
    /// A copy, because the app reads no contract at run time;
    /// `OneSectionRestoreContractTests.testTheFoldersNeverPublishedAreTheContractsList`
    /// holds the two together.
    nonisolated static let foldersNeverPublished: [String] = ["private", "templates", ".obsidian"]

    // MARK: - Functions

    /// Whether a page, by its path inside the course folder, is one Quartz
    /// publishes: not under a top folder `foldersNeverPublished` names, and
    /// no part of its path starting with a dot (`geogebra.is_published`).
    nonisolated static func isPublishable(relativePath: String) -> Bool {
        let parts: [Substring] = relativePath.split(separator: "/")
        if let first = parts.first, foldersNeverPublished.contains(String(first)) {
            return false
        }
        for part in parts where part.hasPrefix(".") {
            return false
        }
        return true
    }

    /// The section a backup offers to put back on its own, or nil for
    /// today's whole-course alert.
    ///
    /// Offered only when every one of these holds, and each is a fault that
    /// would report success otherwise: the backup was made for ONE section
    /// (a teacher's own backup is a copy of the whole course); that section
    /// is in the course now (a section removed since has nowhere to go); the
    /// course is one the teacher teaches (a reference course is restored
    /// whole or not at all); no rename of the course's unit word or folders
    /// is half done; the zip holds that section's folder; and the course
    /// names its class pages the way the backup did (amendment 19: pages
    /// named "Unit 3, Day 2" in a course that now says "Module" no longer
    /// count as classes, so Add Next Class and Re-date pass them over).
    static func offeredSection(
        maker: BackupMaker,
        sectionExistsNow: Bool,
        keptForReference: Bool,
        renameUnfinished: Bool,
        backupHasTheSection: Bool,
        namingSameAsNow: Bool
    ) -> Int? {
        var madeFor: Int?
        switch maker {
        case .teacher:
            madeFor = nil
        case .assistant(let sectionNumber):
            madeFor = sectionNumber
        case .menu(let sectionNumber, _):
            madeFor = sectionNumber
        }
        guard let sectionNumber = madeFor else {
            return nil
        }
        if !sectionExistsNow || keptForReference || renameUnfinished {
            return nil
        }
        if !backupHasTheSection || !namingSameAsNow {
            return nil
        }
        return sectionNumber
    }

    /// Whether Restore Section N is withdrawn and refused for the course
    /// (#897, #899 u7-19b): a rename of its unit word or a folder did not
    /// finish (`renameIsUnfinished`), or a Rename Unit Word of it is under
    /// way in any window (its `CourseActivity` claim).
    @MainActor
    static func renameHoldsTheSections(of course: Course) -> Bool {
        if CourseActivity.anotherChangeHoldsTheCourse(folderPath: course.workingFolderPath, courseCode: course.code) {
            return true
        }
        return renameIsUnfinished(courseDirectory: course.directoryURL)
    }

    /// Whether a course's unit word or folder rename did not finish: its
    /// record is still on disk. The cheap fact (the file is there) rather
    /// than `UnitWordRenamer.interruptedRenameTarget`, which walks every
    /// class folder and can delete the record (the #897 plan review,
    /// amendment 4).
    static func renameIsUnfinished(courseDirectory: URL) -> Bool {
        let fileManager: FileManager = FileManager.default
        if fileManager.fileExists(atPath: UnitWordRenamer.renameMarkerURL(courseDirectory: courseDirectory).path) {
            return true
        }
        return fileManager.fileExists(atPath: SpecialFolderRenamer.renameMarkerURL(courseDirectory: courseDirectory).path)
    }

    /// Reads what the offer needs from a backup zip: which section folders it
    /// holds, from its listing, and its naming, from its settings file alone.
    /// A zip that cannot be listed reads as holding nothing, so it is never
    /// offered and the answer can be kept like any other.
    ///
    /// `zipinfo -1` reads the central directory only, so this costs a
    /// fraction of a second even for a backup that carries a large Media
    /// folder; nothing is unpacked.
    static func readFacts(ofBackupAt zipURL: URL) -> BackupFacts {
        guard let listingData = run("/usr/bin/zipinfo", ["-1", zipURL.path]) else {
            return BackupFacts(sectionsInside: [], naming: nil)
        }
        let listing: String = String(decoding: listingData, as: UTF8.self)
        var sectionsInside: Set<Int> = []
        var configEntry: String?
        for line in listing.split(separator: "\n", omittingEmptySubsequences: true) {
            let parts: [Substring] = line.split(separator: "/", omittingEmptySubsequences: true)
            if parts.count == 2 && parts[1] == "course_config.json" {
                configEntry = String(line)
            }
            // "ICS3U/section2/" (the folder's own entry) or anything inside
            // it; a FILE called "section2" at the course's root is not one.
            let isTheFolderItself: Bool = parts.count == 2 && line.hasSuffix("/")
            let isInsideIt: Bool = parts.count >= 3
            if isTheFolderItself || isInsideIt {
                let folder: String = String(parts[1])
                if CourseRestorer.namesASectionFolder(folder),
                   let number = Int(folder.dropFirst("section".count)) {
                    sectionsInside.insert(number)
                }
            }
        }
        var naming: Naming?
        if let configEntry,
           let configData = run("/usr/bin/unzip", ["-p", zipURL.path, configEntry]),
           let decoded = try? JSONSerialization.jsonObject(with: configData) as? [String: Any] {
            let configuration: CourseConfiguration = CourseConfiguration(values: decoded, lastSavedData: configData)
            naming = Naming(configuration: configuration)
        }
        return BackupFacts(sectionsInside: sectionsInside, naming: naming)
    }

    /// Runs a reader and returns what it printed, or nil when it failed.
    private static func run(_ executable: String, _ arguments: [String]) -> Data? {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: executable)
        process.arguments = arguments
        let output: Pipe = Pipe()
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return nil
        }
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        if process.terminationStatus != 0 {
            return nil
        }
        return data
    }
}

/// The sentences of Restore from Backup… for a backup made for one section.
///
/// Kept out of `AssistWording` on purpose: they are the alert's, not the
/// assistant's, and `MenuVoiceTests` forbids "Restore Section" in every
/// assistant-wording key named for the menu (the #897 plan review, amendment
/// 20). `contracts/course-management.json` → `backups.restoreOneSection.wording`
/// carries every one as a template, so Windows reads them as data.
nonisolated enum OneSectionRestoreWording {

    // MARK: - Functions

    static func title(course: String) -> String {
        return "Restore \(course) from this backup?"
    }

    /// The question's one sentence (R43-86); its facts are `rows`.
    static func message(section: Int) -> String {
        return "Section \(section) can go back on its own, or the whole course can."
    }

    /// The question's facts, in the contract's order (`questionRows`).
    /// `madeBy` is the backup's own `BackupMaker.description`, `when` its
    /// `BackupItem.whenDescription`.
    static func rows(course: String, section: Int, madeBy: String, when: String, noun: ClassNoun) -> [FactsQuestionRow] {
        return [
            FactsQuestionRow(label: "Backed up", value: when),
            FactsQuestionRow(label: "Made", value: RestoreWholeCourseWording.startingWithACapital(madeBy)),
            FactsQuestionRow(
                label: "Section \(section)",
                value: "Its pages, settings, \(noun.singular) dates and record of what was published go back, and changes since then "
                     + "are undone, including work done in Obsidian"
            ),
            FactsQuestionRow(label: "Other sections", value: "Change only with Restore Whole Course"),
            FactsQuestionRow(
                label: RestoreWholeCourseWording.asItIsNowLabel(course: course), value: RestoreWholeCourseWording.movesToArchived
            ),
            FactsQuestionRow(label: "This backup", value: "Kept"),
        ]
    }

    static func restoreSectionButton(section: Int) -> String {
        return "Restore Section \(section)"
    }

    static let restoreWholeCourseButton: String = "Restore Whole Course"

    static func doneTitle(section: Int, course: String) -> String {
        return "Section \(section) of \(course) is back."
    }

    /// The finished line, with whichever of the extra sentences apply, in
    /// the contract's order (`doneJoin`), the kept folders last.
    static func done(section: Int, when: String, outcome: OneSectionRestore.Outcome) -> String {
        var text: String = "Section \(section) is back to how it was on \(when). Nothing in your other sections changed."
        if outcome.pagesMadeSinceHidden == 1 {
            text += "\n\nOne shared page that is not in the backup is now hidden from Section \(section), "
                  + "because the backup has no page at that place."
        } else if outcome.pagesMadeSinceHidden > 1 {
            text += "\n\n\(outcome.pagesMadeSinceHidden) shared pages that are not in the backup are now hidden "
                  + "from Section \(section), because the backup has no pages at those places."
        }
        if outcome.pagesNotPutBack == 1 {
            text += "\n\nOne shared page kept the setting it has now for Section \(section): the settings at the "
                  + "top of it are written in a way Plantoir cannot add to, so that page was left exactly as it is."
        } else if outcome.pagesNotPutBack > 1 {
            text += "\n\n\(outcome.pagesNotPutBack) shared pages kept the settings they have now for Section "
                  + "\(section): the settings at the top of them are written in a way Plantoir cannot add to, so "
                  + "those pages were left exactly as they are."
        }
        if outcome.pagesNotSaved == 1 {
            text += "\n\nOne shared page could not be saved, so it was left as it is. Its setting for Section "
                  + "\(section) may not be what the backup had."
        } else if outcome.pagesNotSaved > 1 {
            text += "\n\n\(outcome.pagesNotSaved) shared pages could not be saved, so they were left as they are. "
                  + "Their settings for Section \(section) may not be what the backup had."
        }
        if outcome.websiteRecordDiffers {
            text += "\n\nSection \(section) still goes to the website address it has now. A restore does not "
                  + "change where students read it."
        }
        if let keptAt = outcome.leftOutFoldersKeptAt,
           let kept = leftOutKept(inside: outcome.leftOutFoldersKept, keptAt: keptAt) {
            text += "\n\n" + kept
        }
        return text
    }

    /// Russell's sentence for the folders backups leave out that a
    /// one-section restore kept beside the backups (#909, ruled
    /// 2026-11-26): `inside` holds each kept folder's path inside the
    /// section, `keptAt` the kept folder's path inside the working folder,
    /// of which only its own name is said. Nil when none was kept.
    static func leftOutKept(inside: [String], keptAt: String) -> String? {
        let keptName: String = URL(fileURLWithPath: keptAt).lastPathComponent
        if inside.isEmpty {
            return nil
        }
        if inside.count == 1 {
            return "Backups leave out the folder \u{201C}\(inside[0])\u{201D}, so it was not put back. "
                 + "It is kept in \u{201C}\(keptName)\u{201D} beside your backups."
        }
        return "Backups leave out \(inside.count) folders in this section, so they were not put back. "
             + "They are kept in \u{201C}\(keptName)\u{201D} beside your backups."
    }

    /// The title of the alert after a section came back from Archived over one
    /// that held a folder Archived leaves out (#1162, ruling 217.2).
    static func fromArchivedTitle(section: Int, course: String) -> String {
        return "Section \(section) of \(course) is back."
    }

    /// That alert's message, its values as `leftOutKept`'s, whose words are a
    /// restore from a backup's. Nil when there was no such folder: nothing is
    /// shown then.
    static func fromArchivedLeftOutKept(section: Int, inside: [String], keptAt: String) -> String? {
        let keptName: String = URL(fileURLWithPath: keptAt).lastPathComponent
        if inside.isEmpty {
            return nil
        }
        if inside.count == 1 {
            return "The folder \u{201C}\(inside[0])\u{201D} that was in Section \(section) is kept in "
                 + "\u{201C}\(keptName)\u{201D} beside your backups. Copies in Archived leave it out."
        }
        return "\(inside.count) folders that were in Section \(section) are kept in "
             + "\u{201C}\(keptName)\u{201D} beside your backups. Copies in Archived leave them out."
    }

    /// Said when asked to put one section back from a backup that was not
    /// made for it (a teacher's own, or another section's). The alert never
    /// offers that, so only a caller that skips the alert meets it.
    static func notMadeForThisSection(section: Int) -> String {
        return "This backup was not made for Section \(section). Restore Whole Course puts every section back "
             + "together instead."
    }

    static func foldersChanged(section: Int, course: String) -> String {
        return "Section \(section) cannot be put back on its own, because a folder this backup's course had "
             + "has been renamed or removed in \(course) since. Restore Whole Course puts every section back "
             + "together instead."
    }

    static func namingChanged(section: Int, course: String, noun: ClassNoun) -> String {
        return "Section \(section) cannot be put back on its own, because the \(noun.singular) pages of \(course) are named "
             + "differently now than they were in this backup. Restore Whole Course puts every section back "
             + "together instead."
    }

    static func busy(section: Int, course: String) -> String {
        return "Section \(section) of \(course) is being changed right now. Wait for that to finish, then restore."
    }

    static func sectionNotInCourse(section: Int, course: String) -> String {
        return "\(course) has no Section \(section) now, so there is nowhere to put it back. Restore Whole Course "
             + "puts every section back together instead."
    }

    /// Said when the swap failed and every file was put back where it was.
    static func leftAsItWas(section: Int, reason: String) -> String {
        return "Section \(section) was left as it was, because the restore could not finish: \(reason)"
    }

    /// Said when the swap failed AND putting things back failed too, from
    /// either route. `keptAt` is where the set-aside files are, as a path
    /// inside the working folder, quoted because the folder's name has
    /// spaces in it.
    static func stoppedPartWay(section: Int, keptAt: String) -> String {
        return "The restore of Section \(section) stopped part way, so Section \(section) may now hold some files "
             + "from the backup and some as they were. Nothing was deleted: the files that were set aside are in "
             + "the folder \"\(keptAt)\" inside your working folder."
    }

    /// The same, when what is still set aside holds nothing a teacher would
    /// see in Finder (every page went back, and what is left is Plantoir's
    /// own hidden records): sending them to that folder would send them to
    /// what looks like an empty folder (the fix review, MINOR 2).
    static func stoppedPartWayNothingToOpen(section: Int) -> String {
        return "The restore of Section \(section) stopped part way, so Section \(section) may now hold some files "
             + "from the backup and some as they were. Nothing was deleted, and none of your pages are left "
             + "set aside."
    }

    /// Added after `stoppedPartWay` on the menu's route, which archives the
    /// whole course first.
    static let stoppedPartWayArchived: String =
        "The course as it was before you pressed Restore is in Archived, at the bottom of the sidebar."

    /// Why a section cannot be put back on its own while a rename of the
    /// course's word for a unit or of its folders has not finished.
    static func renameUnfinished(section: Int, course: String) -> String {
        return "Section \(section) cannot be put back on its own while a rename in \(course) has not finished. "
             + "Finish it in Course Settings, or Restore Whole Course instead."
    }
}
