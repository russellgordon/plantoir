import Foundation
import Observation

/// One course (or club) folder inside the working folder's `courses/`
/// directory, together with its loaded configuration.
@Observable
class Course: Identifiable {

    // MARK: - Stored properties

    /// The course code, e.g. "ICS3U" — also the folder name.
    let code: String

    /// The course folder, e.g. `<workspace>/courses/ICS3U`.
    let directoryURL: URL

    /// The loaded `course_config.json` for this course.
    let configuration: CourseConfiguration

    // MARK: - Computed properties

    /// The working folder this course sits in (`<workspace>/courses/<code>`).
    var workingFolderPath: String {
        return directoryURL.deletingLastPathComponent().deletingLastPathComponent().path
    }

    /// The working folder this course sits in, as a URL: whose Undo list a
    /// step in the course is on (#899 M1).
    var workingFolderURL: URL {
        return directoryURL.deletingLastPathComponent().deletingLastPathComponent()
    }

    /// Whether a Rename folder is under way for this course, in ANY window
    /// (#899 U4b): read from `CourseActivity`, because each window holds its
    /// own copy of the course. Its plan, check and swap run off the main
    /// actor, so the window stays live while every file in the moved folders
    /// is read. While it is true, a second rename
    /// is disabled, visibly, in every window; the rename sheet's Cancel is
    /// disabled once the swap begins.
    var isRenamingAFolder: Bool {
        return CourseActivity.courseIsRenamingAFolder(folderPath: workingFolderPath, courseCode: code)
    }

    /// Whether this course is being restored from a backup, in any window
    /// (#899 u7-23): what a rename greys is greyed meanwhile.
    var isBeingRestored: Bool {
        return CourseActivity.courseIsBeingRestored(folderPath: workingFolderPath, courseCode: code)
    }

    /// Whether this course's Unit word is being renamed, in any window
    /// (#899 u7-19c, Round 19 number 1): what a Rename folder greys is
    /// greyed meanwhile.
    var isRenamingItsUnitWord: Bool {
        return CourseActivity.courseIsRenamingItsUnitWord(folderPath: workingFolderPath, courseCode: code)
    }

    /// Whether an Undo or Redo is moving this course, or a section of it, in
    /// any window (#899 u7-12b): a change in Course Settings waits for it.
    var isBeingUndone: Bool {
        return CourseActivity.courseIsBeingUndone(folderPath: workingFolderPath, courseCode: code)
    }

    /// Whether a finished change in Course Settings waits (#986): a rename,
    /// a restore or an Undo is changing the same course.
    var settingsWaitForAnotherAction: Bool {
        return isRenamingAFolder || isBeingRestored || isRenamingItsUnitWord || isBeingUndone
    }

    var id: String {
        return code
    }

    /// The code a TEACHER reads.
    ///
    /// Equal to `code` for every course they teach — `CourseRenamer` is the
    /// only writer of `course_code` and it moves the folder in the same
    /// breath — and different only for a reference course, whose folder
    /// carries a year suffix (`ICS3U-2025`) so two ICS3Us can sit side by
    /// side while the code on screen stays the one the teacher recognises.
    ///
    /// A second copy of a code in one group carries a number, and is read as
    /// "ICS3U 2" (#1002). So this is a NAME, never a code to look something
    /// up by: a rule about codes reads `realCode`.
    ///
    /// `code` is IDENTITY and keeps its meaning everywhere: the folder, the
    /// launcher argument, the built-site folder, the preview lease, the
    /// backup zip's name, the launchd label. This is the other half, and it
    /// is used only where a teacher reads a name.
    ///
    /// Falls back to `code` when the config's own `course_code` is empty,
    /// because a row labelled with nothing at all is worse than a row
    /// labelled with the folder.
    var displayCode: String {
        if !isKeptForReference || recordedCode.isEmpty {
            return code
        }
        return ReferenceCourseRule.shownName(
            ofCode: recordedCode, copyNumber: configuration.referenceCopyNumber
        )
    }

    /// The real course code: what a rule about codes compares, and what an
    /// assistant is told the code is.
    ///
    /// For a reference course, its `course_code` without the copy number, so
    /// "ICS3U 2" is ICS3U here; its folder when none is recorded. For a
    /// course being taught, its folder, as everywhere else.
    var realCode: String {
        if !isKeptForReference || recordedCode.isEmpty {
            return code
        }
        return recordedCode
    }

    /// `course_code` as the settings file holds it, trimmed.
    private var recordedCode: String {
        return configuration.courseCode.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// Whether this is a reference course: kept to be read, never deployed.
    var isKeptForReference: Bool {
        return configuration.keptForReference
    }

    /// Which school year this reference course is filed under on `day`, or
    /// nil for "Other" — and always nil for a course a teacher teaches, which
    /// sits in no year group at all.
    func schoolYear(on day: CalendarDay) -> Int? {
        if !isKeptForReference {
            return nil
        }
        return SchoolYear.offeredYear(storedYear: configuration.referenceSchoolYear, on: day)
    }

    /// The timetable section numbers for this course, from the configuration.
    var sectionNumbers: [Int] {
        return configuration.sectionNumbers
    }

    var configFileURL: URL {
        return directoryURL.appendingPathComponent("course_config.json")
    }

    // MARK: - Functions

    /// Whether both are read from one settings file: the same course, read
    /// again, and not another working folder's course with the same code.
    func hasTheSameSettingsFile(as other: Course) -> Bool {
        if self === other {
            return true
        }
        return FolderIdentity.canonicalPath(configFileURL.standardizedFileURL.path)
            == FolderIdentity.canonicalPath(other.configFileURL.standardizedFileURL.path)
    }

    /// This course as its settings file says it is RIGHT NOW (#335) — a new
    /// `Course` with the same code and folder, read from `course_config.json`.
    ///
    /// **For acts, not for display.** Deploying, and setting a deploy, read
    /// the saved file, because the launcher, the build, the approval card and
    /// a scheduled run all do: a window's copy may hold Course Settings edits
    /// nobody has saved, and an act that followed those would publish half
    /// from memory and half from disk. Never assign the result back into a
    /// window's model — that copy holds the teacher's unsaved edits and must
    /// keep them. The same idea as #322's `readCoursesAsSavedNow`, for one
    /// course. Throws when the file cannot be read: there is no safe default
    /// for where a site goes, so the caller refuses rather than guessing.
    func asSavedNow() throws -> Course {
        let saved: CourseConfiguration = try CourseConfiguration(contentsOf: configFileURL)
        return Course(code: code, directoryURL: directoryURL, configuration: saved)
    }

    /// The folder holding one section's content, e.g.
    /// `<workspace>/courses/ICS3U/section3`.
    func sectionDirectoryURL(forSection sectionNumber: Int) -> URL {
        return directoryURL.appendingPathComponent("section\(sectionNumber)")
    }

    // MARK: - Initializer

    init(code: String, directoryURL: URL, configuration: CourseConfiguration) {
        self.code = code
        self.directoryURL = directoryURL
        self.configuration = configuration
    }
}
