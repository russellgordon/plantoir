import Foundation

/// The course's settings that a section's coverage map is made from, as a
/// `course_config.json` says them (#811, ruling 269.6).
/// `contracts/shared-rules.json` → `coverageTab.tab.settingsTheMapIsMadeFrom`
/// lists them and says how each is compared. Any other setting (a colour, a
/// place to deploy to) is not here, and neither are the lists of what the
/// website copies: a build adds a folder it finds to those after its map has
/// started, so a map just made would read as out of date.
nonisolated struct CoverageMapSettings: Equatable, Sendable {

    // MARK: - Stored properties

    /// The folders ticked under Marks, or nil when the course was never
    /// asked. An empty list is an answer.
    let marks: [String]?

    /// The curriculum folders the course declares, primary first, or nil
    /// when it declares none.
    let curriculum: [String]?

    /// The folder written down as holding class pages, or nil.
    let classPages: String?

    /// The folders and files taken out of the website, by where they are.
    let takenOutShared: Set<String>
    let takenOutPerSection: Set<String>

    // MARK: - Functions

    /// The settings in the bytes of a `course_config.json`, or nil when they
    /// cannot be read.
    static func parse(_ data: Data) -> CoverageMapSettings? {
        guard let values = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }
        var marks: [String]? = nil
        if let ticked = values["graded_folders"] {
            marks = names(in: ticked)
        }
        var curriculum: [String]? = nil
        let declared: [String] = CurriculumFolderRule.declaredFolders(
            list: values["curriculum_folders"], legacy: values["curriculum_folder"]
        )
        if !declared.isEmpty {
            curriculum = declared
        }
        var classPages: String? = nil
        if let written = values["class_folder"] as? String {
            let trimmed: String = written.trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmed.isEmpty {
                classPages = trimmed
            }
        }
        let takenOut: [String: Any] = (values["excluded_items"] as? [String: Any]) ?? [:]
        return CoverageMapSettings(
            marks: marks,
            curriculum: curriculum,
            classPages: classPages,
            takenOutShared: Set(names(in: takenOut["shared"])),
            takenOutPerSection: Set(names(in: takenOut["per_section"]))
        )
    }

    /// The names in a list of the settings, in its order; anything that is
    /// not a name is left out.
    static func names(in value: Any?) -> [String] {
        var found: [String] = []
        guard let entries = value as? [Any] else {
            return found
        }
        for entry in entries {
            if let name = entry as? String, !name.isEmpty {
                found.append(name)
            }
        }
        return found
    }
}

/// What a coverage map was made with, as its build wrote it in the map's
/// record: `madeWith` in `about.json` (`contracts/file-formats.json` →
/// `coverageTabMap`). The settings as they were, and, for a setting that
/// said nothing, the folders the build went by instead, so that a tick taken
/// back is not called a change.
nonisolated struct CoverageMapMadeWith: Equatable, Sendable {

    // MARK: - Stored properties

    let settings: CoverageMapSettings

    /// The folders with a page in them that counted for marks.
    let marksUsed: [String]

    /// The curriculum folders on the map, primary first.
    let curriculumUsed: [String]

    /// The folders the class pages were taken from.
    let classPagesUsed: [String]

    // MARK: - Functions

    /// `madeWith` from the map's record, or nil when it is not there or is
    /// not one.
    static func parse(_ value: Any?) -> CoverageMapMadeWith? {
        guard let object = value as? [String: Any],
              let marks = object["marks"] as? [String: Any],
              let curriculum = object["curriculum"] as? [String: Any],
              let classPages = object["classPages"] as? [String: Any],
              let takenOut = object["takenOut"] as? [String: Any] else {
            return nil
        }
        let settings: CoverageMapSettings = CoverageMapSettings(
            marks: marks["chosen"] as? [String],
            curriculum: curriculum["chosen"] as? [String],
            classPages: classPages["chosen"] as? String,
            takenOutShared: Set(CoverageMapSettings.names(in: takenOut["shared"])),
            takenOutPerSection: Set(CoverageMapSettings.names(in: takenOut["perSection"]))
        )
        return CoverageMapMadeWith(
            settings: settings,
            marksUsed: CoverageMapSettings.names(in: marks["used"]),
            curriculumUsed: CoverageMapSettings.names(in: curriculum["used"]),
            classPagesUsed: CoverageMapSettings.names(in: classPages["used"])
        )
    }

    /// Whether a setting the map is made from has changed since the map was
    /// made: the course's settings on disk now against these. Settings that
    /// cannot be read say nothing.
    func hasChanged(inCourseFolder courseFolder: URL) -> Bool {
        let place: URL = courseFolder.appendingPathComponent("course_config.json", isDirectory: false)
        guard let data = try? Data(contentsOf: place), let now = CoverageMapSettings.parse(data) else {
            return false
        }
        return isChanged(by: now)
    }

    /// `settingsTheMapIsMadeFrom.howEachIsCompared`, setting by setting.
    func isChanged(by now: CoverageMapSettings) -> Bool {
        if marksAreChanged(by: now.marks) {
            return true
        }
        if curriculumIsChanged(by: now.curriculum) {
            return true
        }
        if classPagesAreChanged(by: now.classPages) {
            return true
        }
        if now.takenOutShared != settings.takenOutShared {
            return true
        }
        return now.takenOutPerSection != settings.takenOutPerSection
    }

    private func marksAreChanged(by now: [String]?) -> Bool {
        guard let now else {
            return settings.marks != nil
        }
        let namesNow: Set<String> = Set(inSmallLetters(now))
        if let then = settings.marks {
            return namesNow != Set(inSmallLetters(then))
        }
        // Never asked when the map was made: every folder whose name
        // mentions tasks counted. An answer naming those and no other counts
        // the same pages.
        for name in namesNow {
            if !name.contains(GradedFolderRule.historicalSubstring) {
                return true
            }
        }
        for name in inSmallLetters(marksUsed) {
            if !namesNow.contains(name) {
                return true
            }
        }
        return false
    }

    private func curriculumIsChanged(by now: [String]?) -> Bool {
        guard let now else {
            return settings.curriculum != nil
        }
        // In order: the first folder's map has the plain title.
        let then: [String] = settings.curriculum ?? curriculumUsed
        return inSmallLetters(now) != inSmallLetters(then)
    }

    private func classPagesAreChanged(by now: String?) -> Bool {
        guard let now else {
            return settings.classPages != nil
        }
        if let then = settings.classPages {
            return now.lowercased() != then.lowercased()
        }
        return !inSmallLetters(classPagesUsed).contains(now.lowercased())
    }

    private func inSmallLetters(_ names: [String]) -> [String] {
        var result: [String] = []
        for name in names {
            result.append(name.lowercased())
        }
        return result
    }
}
