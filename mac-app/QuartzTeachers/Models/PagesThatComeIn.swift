import Foundation

/// A page that comes into a course takes the form that course's Curriculum
/// connections have now (#1070, ruling 234.1): a page copied from another
/// course, and one section restored from a backup or put back from Archived.
/// Nothing is said. The rule and the cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.pagesThatComeIn`.
///
/// The rewrite is Course Settings' own (`CurriculumConnectionForm.rewriting`),
/// class pages left. It is made on what is about to come in, before the act's
/// Undo step reads it, so the step holds the pages as they arrive; what they
/// come from is never written.
nonisolated struct PagesThatComeIn {

    // MARK: - Stored properties

    /// The form of the course the pages come into.
    private let form: CurriculumConnectionForm

    /// The folders of that course whose pages are class pages.
    private let classFolders: [String]

    // MARK: - Initializer

    /// Reads the course's settings from the disk, never a window's copy, which
    /// may be older. Throws when they cannot be read. The assistant's window
    /// restores off the main actor, where no `CourseConfiguration` can be made.
    init(toTheCourseAt courseURL: URL) throws {
        let settingsURL: URL = courseURL.appendingPathComponent("course_config.json")
        let decoded: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: settingsURL))
        guard let values = decoded as? [String: Any] else {
            throw CocoaError(.fileReadCorruptFile, userInfo: [NSFilePathErrorKey: settingsURL.path])
        }
        let recordedForm: String = values[CurriculumConnectionForm.settingKey] as? String ?? ""
        form = CurriculumConnectionForm(rawValue: recordedForm) ?? .listed
        classFolders = ClassFolder.names(
            inPerSectionFolders: values["per_section_folders"] as? [String] ?? [],
            configured: values["class_folder"] as? String
        )
    }

    /// The form and the class folders a window knew, for a copied page when the
    /// course's settings cannot be read.
    init(form: CurriculumConnectionForm, classFolders: [String]) {
        self.form = form
        self.classFolders = classFolders
    }

    // MARK: - Functions

    /// A copied page's text as the course has it. `place` is where the page
    /// goes, from the course's folder down.
    func copiedPage(_ text: String, goingTo place: String) -> String {
        if ClassFolder.isClassPage(relativePath: place, classFolders: classFolders) {
            return text
        }
        return form.rewriting(text)
    }

    /// Puts every page of a section's unpacked copy in the course's form. A
    /// page that is not UTF-8 is left as it is. Throws the system's own error
    /// for a page or a folder that cannot be read, so that none is passed over
    /// in the form it had.
    ///
    /// Answers whether any page was changed: the copy is then no longer what
    /// the backup or the archive holds, so Redo must be given a zip of it.
    func rewriteSection(_ sectionNumber: Int, unpackedAt sectionFolder: URL) throws -> Bool {
        var placeNotOpened: (any Error)? = nil
        let pages: [URL] = SpecialFolderRenamer.markdownPages(
            in: sectionFolder,
            whenAPlaceCannotBeOpened: { (_: URL, error: any Error) -> Bool in
                placeNotOpened = error
                return false
            }
        )
        if let placeNotOpened {
            throw placeNotOpened
        }
        var anyWasChanged: Bool = false
        for page in pages {
            guard let place = UndoFolderPlaces.relativePath(of: page, under: sectionFolder) else {
                throw CocoaError(.fileReadInvalidFileName, userInfo: [NSFilePathErrorKey: page.path])
            }
            if ClassFolder.isClassPage(relativePath: "section\(sectionNumber)/" + place, classFolders: classFolders) {
                continue
            }
            let read: Data = try Data(contentsOf: page)
            guard let rewritten = CurriculumConnectionChange.rewritten(read, to: form), rewritten != read else {
                continue
            }
            try rewritten.write(to: page, options: .atomic)
            anyWasChanged = true
        }
        return anyWasChanged
    }
}
