import Foundation

/// Why a course's curriculum connections were not changed, when it is not
/// the door's own answer (#1070). What a teacher reads of it is
/// `SaveThatStopped`'s.
nonisolated enum CurriculumConnectionChangeProblem: Error, Equatable {

    /// A page is there and cannot be read, so whether it has a connection is
    /// not known (ruling 234.6). The words are `courseChange.message.wording`,
    /// pageCouldNotBeRead.
    case pageCannotBeRead(URL)

    /// A folder the change reads cannot be opened, so its pages are not known
    /// (ruling 238). The words are `courseChange.message.wording`,
    /// folderCouldNotBeOpened.
    case folderCouldNotBeOpened(URL)
}

/// Changing the form of a whole course's Curriculum connections from Course
/// Settings (#1070, rulings 93, 107 and 231).
///
/// **The promise:** every page with a connection, and the setting, are in the
/// chosen form afterwards, or nothing has changed. Class pages and pages that
/// are not UTF-8 are left as they are and do not count. The rule and the
/// cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.courseChange`.
///
/// Every page is read before anything is planned, and the pages and the
/// setting are one change made by `ChangeOutsideUndo`: it is not on Edit >
/// Undo, because the other button takes it back, and a crash cannot leave the
/// course in two forms.
enum CurriculumConnectionChange {

    // MARK: - Types

    /// A page the change writes, with the bytes it was planned from.
    private nonisolated struct PlannedPage: Sendable {

        // MARK: - Stored properties

        let url: URL
        let read: Data
        let written: Data
    }

    // MARK: - Stored properties

    /// The change's name on its own list, which no menu ever shows.
    nonisolated static let actionKey: String = "changeCurriculumConnections"

    // MARK: - Functions

    /// Puts the course in `form`. A change that is refused for a page that
    /// may be let go in a moment is made again from the start for a few
    /// seconds, every page read again, before it is thrown
    /// (`undo.savesOfSeveralPages.retry`); a try that finds the one before
    /// it part way puts that back first. One that left another program's
    /// version of a page beside it is thrown at once, never passed over.
    /// Answers how many pages were written.
    ///
    /// Throws the door's errors, `NoRoomToRecordTheStep`,
    /// `ChangeOutsideUndoProblem` and `CurriculumConnectionChangeProblem`.
    static func make(_ form: CurriculumConnectionForm, in course: Course) async throws -> Int {
        if course.isKeptForReference {
            throw ReferenceCourseIsFrozen(displayCode: course.displayCode)
        }
        let clock: ContinuousClock = ContinuousClock()
        let patience: JournaledStep.Patience = JournaledStep.patience
        let giveUpAt: ContinuousClock.Instant = clock.now.advanced(by: patience.tryFor)
        // Set while a try of this change is left part way, as far as is known.
        var leftPartWay: Error? = nil
        while true {
            let leftBefore: String? = lastLeftPartWay(in: course)?.key
            do {
                return try await makeOnce(form, in: course)
            } catch {
                let thereIsTime: Bool = clock.now < giveUpAt && !Task.isCancelled
                if let leftPartWay, isAnotherChange(error) {
                    // Something began between two tries. The course is half
                    // changed, so it is that which is told.
                    if !thereIsTime {
                        throw leftPartWay
                    }
                } else if case JournaledStepError.leftPartWay = error {
                    // Tried once more at least.
                    guard let left = lastLeftPartWay(in: course), left.key != leftBefore, left.mayBePutBackSilently,
                          leftPartWay == nil || thereIsTime else {
                        throw error
                    }
                    leftPartWay = error
                } else {
                    guard mayPassByItself(error), thereIsTime else {
                        if let leftPartWay, error is ChangeOutsideUndoProblem {
                            // A try of this very change is what cannot be put
                            // back: the course is half changed by it.
                            throw leftPartWay
                        }
                        throw error
                    }
                    if !(error is ChangeOutsideUndoProblem) {
                        // This try put the one before it back.
                        leftPartWay = nil
                    }
                }
            }
            // The pause is the point, not a wait for something to settle:
            // another program lets go of a page when it is done with it.
            try? await Task.sleep(for: patience.between)
        }
    }

    /// Whether the same change may go in a moment later.
    private static func mayPassByItself(_ error: Error) -> Bool {
        if error is CurriculumConnectionChangeProblem || error is ChangeOutsideUndoProblem {
            return true
        }
        if case JournaledStepError.refused(let refusal, _) = error {
            return JournaledStep.mayPassByItself(refusal)
        }
        return false
    }

    private static func isAnotherChange(_ error: Error) -> Bool {
        switch error as? JournaledStepError {
        case .anotherChangeIsUnderWay, .theListIsBusy:
            return true
        default:
            return false
        }
    }

    /// The last change of the whole course left part way in this copy.
    private static func lastLeftPartWay(in course: Course) -> UndoLeftPartWay? {
        return UndoLeftPartWay.newest(course: course.code, section: nil, inWorkingFolderAt: course.workingFolderURL)
    }

    /// One try: every page read, then all of it written or none.
    private static func makeOnce(_ form: CurriculumConnectionForm, in course: Course) async throws -> Int {
        let courseDirectory: URL = course.directoryURL
        let configuration: CourseConfiguration = course.configuration
        let settingsFile: URL = course.configFileURL
        let recordTheForm: ([String: Any]) -> [String: Any] = { (values: [String: Any]) -> [String: Any] in
            var updated: [String: Any] = values
            updated[CurriculumConnectionForm.settingKey] = form.rawValue
            return updated
        }
        var stepBeingMade: JournaledStep? = nil
        var pagesWritten: Int = 0
        let plannedSettings: CourseConfiguration.PlannedWrite
        do {
            plannedSettings = try await ChangeOutsideUndo.make(
                courseCode: course.code, courseDirectory: courseDirectory,
                workingFolder: course.workingFolderURL, action: actionKey
            ) { (step: JournaledStep) in
                stepBeingMade = step
                // From the file, never this window's copy, which may hold an
                // edit nobody has saved.
                let saved: CourseConfiguration = try CourseConfiguration(contentsOf: settingsFile)
                let classFolders: [String] = ClassFolder.names(
                    inPerSectionFolders: saved.perSectionFolders, configured: saved.classFolder
                )
                pagesWritten = try await planThePages(form, in: courseDirectory, classFolders: classFolders, into: step)
                return try configuration.planRecordOnDisk(recordTheForm, at: settingsFile, into: step)
            }
        } catch JournaledStepError.couldNotRecordTheStep where stepBeingMade?.theListHadNoRoom == true {
            throw NoRoomToRecordTheStep()
        }
        configuration.finishRecord(plannedSettings, recordTheForm)
        return pagesWritten
    }

    /// The pages a folder's rename reads, but a folder that cannot be opened
    /// is thrown where a rename passes over it: its pages would keep the old
    /// form and nobody would be told.
    nonisolated static func everyPage(in courseDirectory: URL) throws -> [URL] {
        var folderNotOpened: URL? = nil
        let pages: [URL] = SpecialFolderRenamer.markdownPages(
            in: courseDirectory,
            whenAPlaceCannotBeOpened: { (place: URL, error: any Error) -> Bool in
                folderNotOpened = folderNotRead(at: place, error: error)
                return folderNotOpened == nil
            }
        )
        if let folderNotOpened {
            throw CurriculumConnectionChangeProblem.folderCouldNotBeOpened(folderNotOpened)
        }
        return pages
    }

    /// The folder whose pages are not known when the walk could not read
    /// `place`: that folder, or the one it is in when it is no folder or
    /// cannot be told. Nil when it is gone, which stops nothing.
    nonisolated static func folderNotRead(at place: URL, error: any Error) -> URL? {
        let code: CocoaError.Code? = (error as? CocoaError)?.code
        if code == .fileReadNoSuchFile || code == .fileNoSuchFile {
            return nil
        }
        var isDirectory: ObjCBool = false
        if FileManager.default.fileExists(atPath: place.path, isDirectory: &isDirectory), isDirectory.boolValue {
            return place
        }
        return place.deletingLastPathComponent()
    }

    /// Reads every page of the course, off the main actor, and plans each one
    /// the rewrite changes. Nothing is planned until all have been read. A
    /// class page is passed over before it is read, so one that cannot be
    /// read stops nothing. Answers how many pages were planned.
    @concurrent
    private nonisolated static func planThePages(
        _ form: CurriculumConnectionForm, in courseDirectory: URL, classFolders: [String], into step: JournaledStep
    ) async throws -> Int {
        var plannedPages: [PlannedPage] = []
        for page in try everyPage(in: courseDirectory) {
            // The place inside the course, never the whole path: a working
            // folder may itself be called All Classes.
            if let place = UndoFolderPlaces.relativePath(of: page, under: courseDirectory),
               ClassFolder.isClassPage(relativePath: place, classFolders: classFolders) {
                continue
            }
            guard let read = try? Data(contentsOf: page) else {
                throw CurriculumConnectionChangeProblem.pageCannotBeRead(page)
            }
            guard let written = rewritten(read, to: form), written != read else {
                continue
            }
            plannedPages.append(PlannedPage(url: page, read: read, written: written))
        }
        for page in plannedPages {
            step.write(page.written, to: page.url, plannedFrom: page.read)
        }
        return plannedPages.count
    }

    /// The page's bytes in `form`, or nil for a page that is not UTF-8.
    nonisolated static func rewritten(_ read: Data, to form: CurriculumConnectionForm) -> Data? {
        // Decoded this way a byte-order mark stays in the text; a page that
        // is not UTF-8 does not give its own bytes back.
        let text: String = String(decoding: read, as: UTF8.self)
        if Data(text.utf8) != read {
            return nil
        }
        return Data(form.rewriting(text).utf8)
    }

    // MARK: - Functions: the activity trail

    /// The line for a change made: the form and how many pages, never which.
    /// Windows writes the same.
    static func trailLine(courseCode: String, form: CurriculumConnectionForm, pagesWritten: Int) -> String {
        let pages: String = pagesWritten == 1 ? "page" : "pages"
        return "saved the settings for " + courseCode + "; changed: " + CurriculumConnectionForm.settingKey
            + " to " + form.rawValue + ", with \(pagesWritten) " + pages + " rewritten"
    }

    /// The line for one that could not be made.
    static func stoppedTrailLine(courseCode: String, form: CurriculumConnectionForm, error: Error) -> String {
        return "could not save the settings for " + courseCode + " (" + CurriculumConnectionForm.settingKey
            + " to " + form.rawValue + ") — " + reasonForTheTrail(error)
    }

    /// Never a page's name, and never its text.
    private static func reasonForTheTrail(_ error: Error) -> String {
        if case CurriculumConnectionChangeProblem.folderCouldNotBeOpened = error {
            return "a folder of the course could not be opened"
        }
        if error is CurriculumConnectionChangeProblem {
            return "a page could not be read"
        }
        if error is ChangeOutsideUndoProblem {
            return "an earlier change stopped part way and could not be put back"
        }
        if case JournaledStepError.refused = error {
            return "a file of the course could not be saved, and nothing was changed"
        }
        if case JournaledStepError.leftPartWay = error {
            return "stopped part way"
        }
        return error.localizedDescription
    }
}
