import Foundation
import Observation

/// An in-memory copy of one course's `course_config.json`.
///
/// This type deliberately stores the decoded JSON as a dictionary and exposes
/// typed accessors over it, rather than using `Codable`. The command-line
/// scripts own this file format; keeping unknown keys intact means a config
/// written by a newer script version survives a round trip through this app.
@Observable
class CourseConfiguration {

    // MARK: - Stored properties

    /// The decoded contents of `course_config.json`.
    var values: [String: Any]

    /// The bytes most recently read from or written to disk: what a
    /// write merges against.
    private(set) var lastSavedData: Data

    /// `lastSavedData` as last decoded for `savedCopy`, so a section's screen
    /// asks for it at every redraw and it is decoded once per change (#1129).
    @ObservationIgnored private var decodedCopy: (data: Data, copy: CourseConfiguration?)?

    // MARK: - Computed properties

    var courseCode: String {
        return stringValue(forKey: "course_code")
    }

    /// The course's name, cleaned where it is read and where it is set
    /// (#780): a control character becomes a space and a bidirectional
    /// control is removed, so a name holding a NUL, a line break or an
    /// override that a script or a hand edit put in the file never reaches a
    /// label, the assistant's course list or an outside door's greeting.
    /// Nothing is trimmed, so the Course Settings field keeps the space a
    /// teacher types. The file itself is left as it is until the next Save
    /// of any setting, which writes the cleaned name (`write(to:)`).
    /// `contracts/shared-rules.json` →
    /// `courseNameCharacters`.
    var courseName: String {
        get { return CourseName.cleaned(stringValue(forKey: "course_name")) }
        set { values["course_name"] = CourseName.cleaned(newValue) }
    }

    /// The course's name wherever it is SHOWN or searched. While the file
    /// holds no name it is the one its code gives (`courseNameWhenEmpty`);
    /// only the field a teacher types the name into reads `courseName`.
    var shownCourseName: String {
        if courseName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return CourseConfiguration.courseNameWhenEmpty(courseCode: courseCode)
        }
        return courseName
    }

    /// The settings a Put It Back alert can name one at a time, by their key
    /// in `course_config.json`, with the name the alert says (#899). Kept
    /// here, beside the course name's rule, so every read of the key goes
    /// through it (`CourseNameCharactersTests`). #986 adds each field as it
    /// comes to save as it changes; a Save that changed anything else, or
    /// several settings, offers the course settings back together.
    static let settingsNamedOneAtATime: [String: String] = [
        "course_name": "course name",
    ]

    /// A setting's old value as the alert says it, read from the file's
    /// bytes: the course name cleaned by its rule (`courseNameCharacters`),
    /// as the name is everywhere else, then trimmed.
    static func oldValueAsTheAlertSaysIt(key: String, _ text: String) -> String {
        var read: String = text
        if key == "course_name" {
            read = CourseName.cleaned(text)
        }
        return read.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// Where deploys go: "cloudflare_pages", "netlify", or "local_folder" —
    /// a folder on this computer, for teachers who upload to their own web
    /// host themselves (e.g. over SFTP). Course-level: every section of the
    /// course deploys the same way.
    ///
    /// A file with NO `deploy_target` reads as "netlify", and that is not
    /// the new-course default (`PublishingDestinations.newCourseDefault`,
    /// Cloudflare Pages since #668): every course written before the other
    /// destinations existed has no key and deploys to Netlify, so reading an
    /// absent key any other way would move a working class site to a host
    /// the teacher has no account with. The new-course window writes the key
    /// for every course it makes, so this fallback only reaches older files
    /// and courses made with setup.sh — `publishingDestinations.whyTheyDiffer`
    /// in contracts/app-rules.json.
    ///
    /// These spellings are shared with the Windows app, which reads and
    /// writes the same `course_config.json`, so they are not ours alone to
    /// change.
    var deployTarget: String {
        get {
            let stored: String = stringValue(forKey: "deploy_target")
            return stored.isEmpty ? PublishingDestinations.whenTheKeyIsAbsent : stored
        }
        set {
            values["deploy_target"] = newValue
            // A destination can never be both primary and additional at
            // once — deploying to the same place twice makes no sense.
            additionalDeployTargets = CourseConfiguration.pruningAdditionalTargets(
                additionalDeployTargets, ofType: newValue
            )
        }
    }

    /// The folder local-folder deploys publish into; each section lands
    /// in its own sectionN subfolder inside it.
    var deployFolderPath: String {
        get { return stringValue(forKey: "deploy_folder_path") }
        set { values["deploy_folder_path"] = newValue }
    }

    /// True when this course deploys to a folder rather than to a web host.
    var deploysToLocalFolder: Bool {
        return deployTarget == "local_folder" && !deployFolderPath.trimmingCharacters(in: .whitespaces).isEmpty
    }

    /// True when this course deploys to Cloudflare Pages.
    var deploysToCloudflare: Bool {
        return deployTarget == "cloudflare_pages"
    }

    /// One additional (non-primary) destination this course also
    /// publishes to, for redundancy — `deployTarget` remains the primary.
    /// `type` uses the same spellings as `deployTarget`; `path` is only
    /// meaningful when `type` is "local_folder".
    struct AdditionalDeployTarget: Equatable {
        var type: String
        var path: String
    }

    /// The four destinations Plantoir knows how to deploy to, in the
    /// order they are offered — shared by the primary picker and the
    /// additional-targets list, so "one of each type" has a single place
    /// that defines what a "type" even is. Cloudflare Pages first since
    /// #668, the recommended choice (`publishingDestinations.pickerOrder`);
    /// GitHub Pages third (#669, ruling 303.1).
    static let knownDeployTargetTypes: [String] = ["cloudflare_pages", "netlify", "github_pages", "local_folder"]

    /// The destination types a custom domain can belong to. GitHub Pages has
    /// an address and no custom domain (#669) (`customDomain(forSection:destinationType:)`,
    /// #904). The shared Python's `custom_domains.DESTINATION_TYPES_WITH_AN_ADDRESS`.
    static let destinationTypesWithAnAddress: [String] = ["netlify", "cloudflare_pages"]

    /// Extra places this course ALSO publishes to, beyond `deployTarget` —
    /// for redundancy against one host having a bad day, never a
    /// replacement for the primary choice: `deployTarget` still decides
    /// where the "Live URL" link on a finished deploy points.
    ///
    /// Empty for every course that has not opted in, which is the
    /// overwhelming majority: the key is OMITTED from `course_config.json`
    /// entirely rather than written as `[]`, so a course nobody has
    /// touched writes the exact same file this app has always written.
    /// At most one entry per known type, and never a type that already
    /// IS the primary — `deployTarget` already covers that one.
    var additionalDeployTargets: [AdditionalDeployTarget] {
        get {
            guard let rawList = values["additional_deploy_targets"] as? [[String: Any]] else {
                return []
            }
            var result: [AdditionalDeployTarget] = []
            for entry in rawList {
                guard let type = entry["type"] as? String, !type.isEmpty else {
                    continue
                }
                let path = entry["path"] as? String ?? ""
                result.append(AdditionalDeployTarget(type: type, path: path))
            }
            return result
        }
        set {
            if newValue.isEmpty {
                values.removeValue(forKey: "additional_deploy_targets")
                return
            }
            var encoded: [[String: Any]] = []
            for target in newValue {
                var entry: [String: Any] = ["type": target.type]
                if !target.path.isEmpty {
                    entry["path"] = target.path
                }
                encoded.append(entry)
            }
            values["additional_deploy_targets"] = encoded
        }
    }

    /// How late a deploy set to happen on its own may still go ahead, in
    /// days. Course-level, like every other deploying setting.
    ///
    /// The teacher chooses it in Course Settings; absent, or anything that is
    /// not one of the offered choices, means a week. The rule and the reasons
    /// live in `ScheduledDeployLateness`, which is also what reads this key at
    /// the scheduled moment, when no `CourseConfiguration` is loaded.
    ///
    /// Read through `intValue(forKey:fallback:)` with the key written out as a
    /// LITERAL rather than through `ScheduledDeployLateness.configurationKey`,
    /// for the reason spelled out beside `unitWord`:
    /// `FileFormatsContractTests` counts the keys this file reads by scanning
    /// the SOURCE for that labelled argument, so a key reached through a
    /// constant is invisible to the very check that exists to stop a config
    /// key being added without telling Windows. The two spellings are pinned
    /// to the same contract entry by tests on both sides of it.
    var scheduledDeployMayRunLateDays: Int {
        get {
            return ScheduledDeployLateness.days(
                fromStoredValue: intValue(
                    forKey: "scheduled_deploy_may_run_late_days",
                    fallback: ScheduledDeployLateness.defaultDays
                )
            )
        }
        set {
            values["scheduled_deploy_may_run_late_days"] =
                ScheduledDeployLateness.days(fromStoredValue: newValue)
        }
    }

    /// One place this course publishes to — either the primary
    /// (`deployTarget`) or one of `additionalDeployTargets`, both reduced
    /// to the same shape so a deploy can walk one plain list instead of
    /// treating the primary as a special case.
    struct DeployDestination: Equatable {
        var type: String
        var path: String
    }

    /// Every destination this course publishes to, in deploy order — the
    /// primary first, then each additional target in the order it was
    /// added. This is the one list a multi-destination deploy walks; the
    /// primary is not special beyond going first, which is only how the
    /// "Live URL" link on a finished deploy is chosen.
    var allDeployDestinations: [DeployDestination] {
        var result: [DeployDestination] = [
            DeployDestination(type: deployTarget, path: deployFolderPath),
        ]
        for target in additionalDeployTargets {
            result.append(DeployDestination(type: target.type, path: target.path))
        }
        return result
    }

    /// Removes `type` from `targets` if present — the one place that knows
    /// how to keep a primary choice and an additional-targets list from
    /// ever agreeing on the same destination twice. Used by this class's
    /// own `deployTarget` setter (so Course Settings, which binds straight
    /// to this model, can never reach the inconsistent state) and by
    /// `PublishingChoiceView`'s picker (so the wizard's plain `@State`,
    /// which is not backed by a `CourseConfiguration` until course
    /// creation, keeps the same guarantee live on screen). A plain
    /// function rather than a method on an instance, so it is testable
    /// without standing up either a model or a rendered view.
    static func pruningAdditionalTargets(
        _ targets: [AdditionalDeployTarget], ofType type: String
    ) -> [AdditionalDeployTarget] {
        var result: [AdditionalDeployTarget] = []
        for target in targets where target.type != type {
            result.append(target)
        }
        return result
    }

    /// Types available to add as an ADDITIONAL target: every known type
    /// except whichever one is already primary — a course cannot list the
    /// same destination twice.
    func availableAdditionalDeployTargetTypes() -> [String] {
        var result: [String] = []
        for type in CourseConfiguration.knownDeployTargetTypes where type != deployTarget {
            result.append(type)
        }
        return result
    }

    /// Whether `type` is currently configured as an additional target.
    func hasAdditionalDeployTarget(ofType type: String) -> Bool {
        for target in additionalDeployTargets where target.type == type {
            return true
        }
        return false
    }

    /// The stored path for an additional local-folder target, or "" when
    /// that type is not configured (or is not "local_folder", which never
    /// has one).
    func additionalDeployTargetPath(ofType type: String) -> String {
        for target in additionalDeployTargets where target.type == type {
            return target.path
        }
        return ""
    }

    /// Turns an additional target on or off. Turning one off drops it
    /// entirely, including any path it carried — re-enabling it later
    /// starts from a blank path rather than resurrecting the old one, so
    /// a stale folder from months ago can never come back silently.
    func setAdditionalDeployTarget(_ enabled: Bool, ofType type: String) {
        var targets: [AdditionalDeployTarget] = []
        for target in additionalDeployTargets where target.type != type {
            targets.append(target)
        }
        if enabled {
            targets.append(AdditionalDeployTarget(type: type, path: ""))
        }
        additionalDeployTargets = targets
    }

    /// Updates the folder path for an additional local-folder target. A
    /// no-op if that type is not currently enabled as an additional target.
    func setAdditionalDeployTargetPath(_ path: String, ofType type: String) {
        var targets: [AdditionalDeployTarget] = []
        for target in additionalDeployTargets {
            if target.type == type {
                targets.append(AdditionalDeployTarget(type: type, path: path))
            } else {
                targets.append(target)
            }
        }
        additionalDeployTargets = targets
    }

    /// What is wrong with the Cloudflare Account ID, or nil when it is
    /// usable.
    ///
    /// The ID is asked for in the app rather than discovered, because a
    /// token scoped only to Cloudflare Pages cannot list its own account:
    /// `/user/tokens/verify` reports it active while `/accounts` answers
    /// success with an empty list. Validity and account lookup are
    /// therefore separate questions, and this one has to be put to the
    /// teacher — a deploy driven from the app has no console to answer on.
    ///
    /// The ID belongs to the teacher rather than to any one course, so it
    /// lives in app settings (`AppSettings`), not in `course_config.json`.
    static func cloudflareAccountProblem(forID rawID: String) -> String? {
        let identifier: String = rawID.trimmingCharacters(in: .whitespacesAndNewlines)
        if identifier.isEmpty {
            return "Paste your Cloudflare Account ID."
        }
        if identifier.count != 32 {
            return "That doesn’t look like an Account ID — it’s 32 letters and digits."
        }
        for character in identifier {
            if !character.isHexDigit {
                return "That doesn’t look like an Account ID — it’s 32 letters and digits."
            }
        }
        return nil
    }

    /// What a teacher is told when the publishing folder they typed is not a
    /// full location — a name on its own, or a path that does not start at
    /// the top of the disk. Contract data: `app-rules.json` →
    /// `configurationRules.deployFolder`.
    nonisolated static let deployFolderIsNotAFullLocation: String =
        "That isn’t a full folder location — use Choose… to pick the folder."

    /// What is wrong with a folder chosen for local-folder publishing, or
    /// nil when the folder is usable. Both the settings form and the
    /// wizard check this live, so a deploy never discovers the problem
    /// after the fact.
    nonisolated static func deployFolderProblem(forPath rawPath: String) -> String? {
        if let problem = deployFolderLocationProblem(forPath: rawPath) {
            return problem
        }
        let path: String = rawPath.trimmingCharacters(in: .whitespaces)
        let fileManager: FileManager = FileManager.default
        var isDirectory: ObjCBool = false
        let exists: Bool = fileManager.fileExists(atPath: path, isDirectory: &isDirectory)
        if !exists {
            return "That folder doesn’t exist — use Choose… to pick or create one."
        }
        if !isDirectory.boolValue {
            return "That’s a file — deploying needs a folder."
        }
        if !fileManager.isWritableFile(atPath: path) {
            return "That folder can’t be written to — choose a different one."
        }
        return nil
    }

    /// The part of `deployFolderProblem` that the location's text answers by
    /// itself, without asking the disk: nothing chosen, or a partial path.
    nonisolated static func deployFolderLocationProblem(forPath rawPath: String) -> String? {
        let path: String = rawPath.trimmingCharacters(in: .whitespaces)
        if path.isEmpty {
            return "Choose the folder this course deploys into."
        }
        // Asked BEFORE the folder is looked for, because a partial path is
        // looked for in the wrong place: the app's own current folder is
        // "/", so "Users/Shared" exists here, while `deploy.sh` would publish
        // into "<working folder>/Users/Shared". A path that is validated in
        // one folder and published into another is the hole GitHub issue
        // #227 is about; the other half of it — a colon read as a remote
        // host — is closed in the launcher, and is documented in
        // documentation/07-deployment.md. `Choose…` always hands back a full
        // path, so only a typed one can reach this.
        if !path.hasPrefix("/") {
            return deployFolderIsNotAFullLocation
        }
        return nil
    }

    /// Whether this course is kept for reference: last year's course, or a
    /// course full of example content, sitting in this year's sidebar so the
    /// teacher can read it — and which Plantoir never deploys.
    ///
    /// **Absent means false**, which is what every course written before this
    /// key existed says, and it is the only safe direction: a course that
    /// forgot to say it is ordinary is a course a teacher can still deploy,
    /// while the reverse would make a live course silently undeployable.
    ///
    /// The marker is NOT the defence on its own. A reference course is also
    /// left with nowhere to deploy to (`neutraliseForReference`), so an OLDER
    /// Plantoir sharing the same folder — one that has never heard of this key
    /// — refuses it too, in sentences it already ships.
    /// **Read STRICTLY: a real JSON `true` and nothing else.**
    ///
    /// Not `boolValue`, and that is measured rather than fastidious.
    /// `JSONSerialization` hands back an `NSNumber` for `1`, and `NSNumber`
    /// conditionally bridges to `Bool` for 0 and 1 — so `as? Bool` reads
    /// `"kept_for_reference": 1` (and `1.0`) as TRUE, while all three
    /// launchers read the same file as an ordinary course and DEPLOY it.
    /// Both directions of the fault at once: the app freezes and locks a
    /// course, with no way back to live, that the launchers then publish.
    ///
    /// `CFBooleanGetTypeID` is the only reading that tells a JSON boolean
    /// from a number, and it keeps this key strict without widening
    /// `boolValue`, which every other boolean setting uses. The four readers
    /// — this app, `deploy.sh`, `deploy.ps1` and `reference_course.py` — then
    /// agree on every row of
    /// `contracts/shared-rules.json` → `referenceCourses.markerAgreement`,
    /// which is where the spellings a person plainly MEANT are dealt with:
    /// the launchers refuse those with "cannot tell", which deploys nothing
    /// and freezes nothing, and this app treats them as an ordinary course.
    var keptForReference: Bool {
        get { return strictBoolValue(forKey: "kept_for_reference") }
        set { values["kept_for_reference"] = newValue }
    }

    /// Which school year a reference course was taught in, as the calendar
    /// year it STARTED in: `2025` for 2025–26.
    ///
    /// Absent, null, or anything that is not a year reads as "Other" — the
    /// rule is `SchoolYear.offeredYear(storedYear:on:)`, and the label
    /// ("2025–26", with an en dash) is derived rather than stored so the dash
    /// never reaches the file format.
    ///
    /// Nil clears the key rather than writing `null`: a course nobody has
    /// filed under a year writes the same file it always did.
    var referenceSchoolYear: Int? {
        get { return optionalIntValue(forKey: "reference_school_year") }
        set {
            guard let newValue else {
                values.removeValue(forKey: "reference_school_year")
                return
            }
            values["reference_school_year"] = newValue
        }
    }

    /// Which copy of its code a reference course is within its group
    /// (#1002): nil for the first, 2 for "ICS3U 2".
    ///
    /// Given once, when the course arrives on the shelf, by
    /// `ReferenceCourseRule.copyNumberForAnArrival`. `course_code` stays the
    /// real code, so the website never says the number. Nil clears the key.
    var referenceCopyNumber: Int? {
        get { return ReferenceCourseRule.copyNumber(readFrom: values["reference_copy_number"]) }
        set {
            guard let newValue else {
                values.removeValue(forKey: "reference_copy_number")
                return
            }
            values["reference_copy_number"] = newValue
        }
    }

    /// Leaves this course with NOWHERE TO DEPLOY TO, as the second half of
    /// making it a reference course.
    ///
    /// The marker above is what this version of Plantoir reads. This is what
    /// every OTHER version reads: a teacher may keep their working folder in
    /// iCloud Drive and open it on a second Mac still running an older
    /// Plantoir, which has never heard of `kept_for_reference` and would show
    /// a working Deploy button aimed at last year's real class site.
    ///
    /// Measured on a real previous-generation working folder: those configs
    /// carry no `deploy_target` at all, and an absent `deploy_target` reads as
    /// `"netlify"` — so a plain copy really would arrive ready to deploy.
    /// Written as a folder deploy with no folder, every shipped version
    /// refuses it with a sentence it already has
    /// (`MultiDestinationDeployRunner.refusalReason` and
    /// `ScheduledDeploy.problem`).
    ///
    /// The site markers are dealt with separately, by whatever COPIES the
    /// course: they are files rather than settings.
    func neutraliseForReference() {
        values["deploy_target"] = "local_folder"
        values["deploy_folder_path"] = ""
        values.removeValue(forKey: "additional_deploy_targets")
        // A reference course must never claim last year's domain — the live
        // course that replaces it may be using it.
        values.removeValue(forKey: "custom_domains")
    }

    /// A club's short label beside the emoji, cleaned where it is read and
    /// where it is set by the course name's rule (#822, `OneLineText.cleaned`,
    /// `contracts/shared-rules.json` → `courseNameCharacters`): the build
    /// writes it into the site's title line, where a line feed breaks the
    /// line. Nothing is trimmed, so the field keeps the space a teacher types.
    var customShortName: String {
        get { return OneLineText.cleaned(stringValue(forKey: "custom_short_name")) }
        set { values["custom_short_name"] = OneLineText.cleaned(newValue) }
    }

    var locale: String {
        get {
            let stored: String = stringValue(forKey: "locale")
            if stored.isEmpty {
                return "en-US"
            }
            return stored
        }
        set { values["locale"] = newValue }
    }

    /// Whether this is a club (`ClubShortLabel`). Only "This is a club" writes
    /// a numbered scheme, so that records one.
    var isAClub: Bool {
        return ClubShortLabel.isAClub(code: courseCode, isRecordedAsAClub: classPageNaming.isNumbered)
    }

    /// Whether Course Settings has the box for the short label. Until #1185 the fourth character of the code
    /// decided, so every British Columbia course had the box.
    var hasAShortLabelBox: Bool {
        return ClubShortLabel.hasABox(
            code: courseCode, isRecordedAsAClub: classPageNaming.isNumbered, savedLabel: customShortName
        )
    }

    var sectionNumbers: [Int] {
        if let numbers = values["section_numbers"] as? [Int] {
            var sortedNumbers: [Int] = numbers
            sortedNumbers.sort()
            return sortedNumbers
        }
        // Older configs may store numbers as NSNumber via JSONSerialization.
        if let rawNumbers = values["section_numbers"] as? [Any] {
            var result: [Int] = []
            for rawNumber in rawNumbers {
                if let number = rawNumber as? NSNumber {
                    result.append(number.intValue)
                }
            }
            if !result.isEmpty {
                result.sort()
                return result
            }
        }
        let count: Int = intValue(forKey: "num_sections", fallback: 1)
        var result: [Int] = []
        for sectionNumber in 1...max(count, 1) {
            result.append(sectionNumber)
        }
        return result
    }

    /// What this course calls a unit — "Unit 2, Day 3", or "Module 2, Day 3".
    /// Absent means "Unit"; see `ClassPageTerm`.
    var unitWord: String {
        // Read through `stringValue(forKey:)` like every other string here,
        // rather than by subscript. Not decoration: `FileFormatsContractTests`
        // counts the keys this file reads by scanning the SOURCE for that
        // labelled argument, and compares the count against the contract — so
        // a key reached only by subscript is invisible to the very check that
        // exists to stop a config key being added without telling Windows.
        // Caught by the suite on 2026-09-04, after the key HAD been
        // documented: the intent was met and the mechanism could not see it.
        // (Which is also why this comment describes the literal rather than
        // spelling it out — the scan would count the comment as a key.)
        get { return ClassPageTerm.cleaned(stringValue(forKey: "unit_word")) }
        set { values["unit_word"] = ClassPageTerm.cleaned(newValue) }
    }

    /// The shape of this course's class-page names (#267). Absent and unknown
    /// read as "Unit 2, Day 3"; see `ClassPageScheme`.
    var classPageScheme: ClassPageScheme {
        get { return ClassPageScheme.reading(stringValue(forKey: "class_page_scheme")) }
        set { values["class_page_scheme"] = newValue.rawValue }
    }

    /// The heading this course's front pages were created with, as
    /// `front_page_heading` records it — nil when the course has none, which
    /// is every course made before #267 (CODING included).
    ///
    /// **No default is filled in, on purpose.** The first version answered
    /// "Most Recent Class" for a course without the key, and Course Settings'
    /// locked row then showed that for CODING, whose front page reads "Most
    /// Recent Meeting" — a locked row stating something the page does not
    /// say. Nothing rewrites a heading after creation, so the only honest
    /// answer for a course without the key is that none was recorded.
    var recordedFrontPageHeading: String? {
        let stored: String = stringValue(forKey: "front_page_heading").trimmingCharacters(in: .whitespaces)
        if stored.isEmpty {
            return nil
        }
        return stored
    }

    /// The `class_page_scheme` this course RECORDED, trimmed, or nil when the
    /// key is absent or blank (#376). Only the wizard writes it, and only
    /// for a club made since #267, so nil is every other course.
    var recordedClassPageScheme: String? {
        let stored: String = stringValue(forKey: "class_page_scheme").trimmingCharacters(in: .whitespaces)
        if stored.isEmpty {
            return nil
        }
        return stored
    }

    /// The `class_noun` this course RECORDED, trimmed, or nil (#376).
    var recordedClassNoun: String? {
        let stored: String = stringValue(forKey: "class_noun").trimmingCharacters(in: .whitespaces)
        if stored.isEmpty {
            return nil
        }
        return stored
    }

    /// What the assistant calls one class page to the teacher (#267).
    var classNoun: ClassNoun {
        get { return ClassNoun.reading(stringValue(forKey: "class_noun")) }
        set { values["class_noun"] = newValue.rawValue }
    }

    /// The word and the scheme together — what every planner names pages by.
    var classPageNaming: ClassPageNaming {
        return ClassPageNaming(word: unitWord, scheme: classPageScheme)
    }

    var sharedFolders: [String] {
        get { return stringListValue(forKey: "shared_folders") }
        set { values["shared_folders"] = newValue }
    }

    var sharedFiles: [String] {
        get { return stringListValue(forKey: "shared_files") }
        set { values["shared_files"] = newValue }
    }

    var perSectionFolders: [String] {
        get { return stringListValue(forKey: "per_section_folders") }
        set { values["per_section_folders"] = newValue }
    }

    var perSectionFiles: [String] {
        get { return stringListValue(forKey: "per_section_files") }
        set { values["per_section_files"] = newValue }
    }

    /// What this course calls the folder holding one page per curriculum
    /// expectation.
    ///
    /// Declared by every payload and skeleton manifest and carried into the
    /// config at creation. The build tries it FIRST and only then falls back to
    /// scanning for a top-level folder whose name contains "curriculum" — which
    /// is still the real path for a course made from scratch, but would never
    /// have found a folder called something else entirely.
    /// What this course calls the folder holding its class pages. Absent means
    /// the old guess — the first per-section folder whose name mentions
    /// "class" — which is what every course made before this key existed
    /// relies on. See `ClassFolder`.
    var classFolder: String? {
        get { return values["class_folder"] as? String }
        set {
            if let newValue, !newValue.trimmingCharacters(in: .whitespaces).isEmpty {
                values["class_folder"] = newValue
            } else {
                values.removeValue(forKey: "class_folder")
            }
        }
    }

    /// The curriculum folders this course DECLARES, in its own order (#128):
    /// `curriculum_folders`, then the legacy `curriculum_folder` when it is not
    /// already there — read and unioned forever, so a folder written down by an
    /// older Plantoir still counts. The first is the primary folder, whose map
    /// keeps the title "Curriculum Coverage".
    ///
    /// Setting it writes `curriculum_folders` (an empty list removes the key)
    /// AND the legacy `curriculum_folder`, naming the list's first (primary)
    /// folder — so an older Plantoir on another Mac, which reads only that key,
    /// keeps its map (Russell's ruling on the #128 review). With an empty list
    /// the legacy key is removed too, or the union would keep a folder the
    /// teacher has just unticked. `contracts/file-formats.json` → `courseConfigKeys`.
    var curriculumFolders: [String] {
        get {
            return CurriculumFolderRule.declaredFolders(
                list: values["curriculum_folders"], legacy: values["curriculum_folder"]
            )
        }
        set {
            if newValue.isEmpty {
                values.removeValue(forKey: "curriculum_folders")
            } else {
                values["curriculum_folders"] = newValue
            }
            if let primary = newValue.first {
                values["curriculum_folder"] = primary
            } else {
                values.removeValue(forKey: "curriculum_folder")
            }
        }
    }

    /// The legacy one-folder key, as written. Kept for the renamer, which
    /// rewrites it when it names the renamed folder; nothing new writes it.
    var curriculumFolder: String? {
        get { return values["curriculum_folder"] as? String }
        set {
            if let newValue {
                values["curriculum_folder"] = newValue
            } else {
                values.removeValue(forKey: "curriculum_folder")
            }
        }
    }

    /// The folders whose contents count for marks — what makes an expectation
    /// "assessed" on the Curriculum Coverage map.
    ///
    /// **Nil is not empty**, and that distinction is the whole migration.
    /// Nil means the teacher has never been asked, so the build applies the
    /// historical rule (any folder whose name contains "task") and every course
    /// made before this existed keeps exactly the marks it had. `[]` means they
    /// were asked and cleared it, which is a real answer.
    ///
    /// Seeding an existing course with ["Tasks"] would NOT have been safe: the
    /// exact-name rule is narrower than the substring one, and the skeletons
    /// ship a family whose folder is "Thinking Tasks" — counted by the old rule,
    /// not by that pool. See `contracts/shared-rules.json` → `gradedFolders`.
    var gradedFolders: [String]? {
        get {
            guard values["graded_folders"] != nil else {
                return nil
            }
            return stringListValue(forKey: "graded_folders")
        }
        set {
            if let newValue {
                values["graded_folders"] = newValue
            } else {
                values.removeValue(forKey: "graded_folders")
            }
        }
    }

    /// Folders or files excluded from previews and deploys, separated by scope.
    ///
    /// Keyed by scope ("shared" and/or "per_section") to match the config's
    /// structure. ABSENT (not `{}`) when nothing is excluded.
    var excludedItems: [String: [String]]? {
        get {
            guard let dict = values["excluded_items"] as? [String: Any] else {
                return nil
            }
            var result: [String: [String]] = [:]
            for (scope, items) in dict {
                if let list = items as? [String], !list.isEmpty {
                    result[scope] = list
                }
            }
            if result.isEmpty {
                return nil
            }
            return result
        }
        set {
            if let newValue {
                var cleaned: [String: [String]] = [:]
                for (scope, items) in newValue {
                    if !items.isEmpty {
                        cleaned[scope] = items
                    }
                }
                if cleaned.isEmpty {
                    values.removeValue(forKey: "excluded_items")
                } else {
                    values["excluded_items"] = cleaned
                }
            } else {
                values.removeValue(forKey: "excluded_items")
            }
        }
    }

    /// Excluded items for a specific scope ("shared" or "per_section").
    func excludedItems(forScope scope: String) -> [String] {
        if let dict = values["excluded_items"] as? [String: Any] {
            if let list = dict[scope] as? [String] {
                return list
            }
        }
        return []
    }

    /// Checks whether an item name is excluded in a given scope.
    func isExcluded(_ name: String, inScope scope: String) -> Bool {
        let items: [String] = excludedItems(forScope: scope)
        for item in items {
            if item == name {
                return true
            }
        }
        return false
    }

    /// Marks an item name as excluded in a given scope.
    func exclude(_ name: String, inScope scope: String) {
        var dict: [String: [String]] = [:]
        if let existing = excludedItems {
            dict = existing
        }
        var list: [String] = []
        if let existingList = dict[scope] {
            list = existingList
        }
        var alreadyPresent: Bool = false
        for item in list {
            if item == name {
                alreadyPresent = true
                break
            }
        }
        if !alreadyPresent {
            list.append(name)
        }
        dict[scope] = list
        excludedItems = dict
    }

    /// Removes an item name from exclusions in a given scope (re-including it).
    ///
    /// Returns true only if the name WAS excluded, so a caller can tell a
    /// genuine re-inclusion from an ordinary add and record only the former
    /// on the trail — a line saying a folder was re-included when it never
    /// was excluded would be believed.
    @discardableResult
    func reinclude(_ name: String, inScope scope: String) -> Bool {
        guard isExcluded(name, inScope: scope) else {
            return false
        }
        guard var dict = excludedItems else {
            return false
        }
        guard let list = dict[scope] else {
            return false
        }
        var updated: [String] = []
        for item in list {
            if item != name {
                updated.append(item)
            }
        }
        if updated.isEmpty {
            dict.removeValue(forKey: scope)
        } else {
            dict[scope] = updated
        }
        if dict.isEmpty {
            excludedItems = nil
        } else {
            excludedItems = dict
        }
        return true
    }

    var hiddenItems: [String] {
        get { return stringListValue(forKey: "hidden") }
        set { values["hidden"] = newValue }
    }

    var expandableItems: [String] {
        get { return stringListValue(forKey: "expandable") }
        set { values["expandable"] = newValue }
    }

    var expandOnFolderClick: Bool {
        get { return boolValue(forKey: "expandOnFolderClick", fallback: false) }
        set { values["expandOnFolderClick"] = newValue }
    }

    var footerHTML: String {
        get { return stringValue(forKey: "footer_html") }
        set { values["footer_html"] = newValue }
    }

    // MARK: Printing (#454)
    //
    // Course-wide, read by the build on every build (scripts/print_settings.py)
    // for the corners of a printed page: contracts/file-formats.json →
    // courseConfigKeys (print_*) and shared-rules.json → printablePages.corners.
    // The getters NEVER write: an unknown blank or place reads as nothing or
    // the default, and stays in the file until the teacher changes the setting
    // (mac-app/Tests/Goldens/course-settings-shapes.json).

    /// The places a school name or course code can print.
    nonisolated static let printPlaces: [String] = ["header_left", "footer_left", "none"]

    /// The blanks a student can be asked to fill in, in the order they print.
    nonisolated static let printBlankOrder: [String] = ["name", "date", "class_number"]

    /// The school's name; "" when none. An empty name removes the key, so a
    /// course that never set one writes the file it always did.
    var printSchoolName: String {
        get { return stringValue(forKey: "print_school_name") }
        set {
            if newValue.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                values.removeValue(forKey: "print_school_name")
            } else {
                values["print_school_name"] = newValue
            }
        }
    }

    /// The blanks, in print order. Absent OR null means Name and Date;
    /// unknown values are ignored; an empty list means none.
    ///
    /// Null is the default because that is what the BUILD prints
    /// (`scripts/print_settings.py` → `_blanks` reads `None` as absent), and
    /// the sketch must not show an empty corner over paper that carries Name
    /// and Date (#537; the corners case "blanks of null are the default").
    /// Read only: the null stays in the file, so opening the course does not
    /// mark it changed.
    var printBlanks: [String] {
        get {
            let stored: Any? = values["print_blanks"]
            if stored == nil || stored is NSNull {
                return ["name", "date"]
            }
            let chosen: [String] = stringListValue(forKey: "print_blanks")
            var ordered: [String] = []
            for blank in CourseConfiguration.printBlankOrder {
                if chosen.contains(blank) {
                    ordered.append(blank)
                }
            }
            return ordered
        }
        set {
            var ordered: [String] = []
            for blank in CourseConfiguration.printBlankOrder {
                if newValue.contains(blank) {
                    ordered.append(blank)
                }
            }
            values["print_blanks"] = ordered
        }
    }

    /// Where the school name prints: header_left (the default), footer_left
    /// or none.
    var printSchoolNameAt: String {
        get { return printPlace(forKey: "print_school_name_at", fallback: "header_left") }
        set { values["print_school_name_at"] = newValue }
    }

    /// Where the course code prints: footer_left (the default), header_left
    /// or none.
    var printCourseCodeAt: String {
        get { return printPlace(forKey: "print_course_code_at", fallback: "footer_left") }
        set { values["print_course_code_at"] = newValue }
    }

    /// Whether a section's site title leads with the grade ("Grade 12
    /// Computer Science…") — per section, like the section marker. On by
    /// default; the build recomputes the landing title on every build.
    /// An older config that stored one course-wide Bool is honoured.
    func showsGradeInTitle(forSection sectionNumber: Int) -> Bool {
        if let legacy = values["show_grade_in_title"] as? Bool {
            return legacy
        }
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "show_grade_in_title", childKey: "sections")
        if let stored = sectionsMap["section\(sectionNumber)"] as? Bool {
            return stored
        }
        return true
    }

    /// What to save about the grade for a section about to be added: false
    /// when every section the course has is saved as off, as a new club's are,
    /// and otherwise nil, for nothing (`shared-rules.json` →
    /// `wizard.clubToggle.gradeInTitle.addingASection`).
    func gradeSwitch(forAddedSection sectionNumber: Int) -> Bool? {
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "show_grade_in_title", childKey: "sections")
        if sectionNumbers.isEmpty || sectionNumbers.contains(sectionNumber) {
            return nil
        }
        if sectionsMap["section\(sectionNumber)"] != nil {
            return nil
        }
        for number in sectionNumbers {
            guard let stored = sectionsMap["section\(number)"] as? Bool, !stored else {
                return nil
            }
        }
        return false
    }

    func setShowsGradeInTitle(_ shows: Bool, forSection sectionNumber: Int) {
        // A legacy course-wide Bool would shadow the per-section map, so
        // it is replaced by the map the first time a section is set — and
        // the map is SEEDED with the Bool for every section first. It used
        // to be replaced by an empty map, so on a course that stored `false`
        // toggling section 2 silently turned section 1's grade back on (the
        // default), a change nobody made (#373's plan review, finding 10).
        if let legacy = values["show_grade_in_title"] as? Bool {
            var seeded: [String: Any] = [:]
            for number in sectionNumbers {
                seeded["section\(number)"] = legacy
            }
            values["show_grade_in_title"] = ["sections": seeded]
        }
        setNestedValue(shows, forKey: "show_grade_in_title", childKey: "sections", entryKey: "section\(sectionNumber)")
    }

    /// The landing page's title as the build will compute it — the same
    /// literal rule as `computed_landing_title` in `scripts/course_names.py`:
    /// the grade prefix when its switch is on and the code carries a grade
    /// digit, the course name, and ", Section N" when the marker switch is
    /// on. Used wherever the app previews the site's own headline.
    static func landingTitle(
        courseName: String,
        courseCode: String,
        showsGrade: Bool,
        showsSectionMarker: Bool,
        sectionNumber: Int
    ) -> String {
        let name: String = courseName.trimmingCharacters(in: .whitespaces)
        var prefix: String = ""
        let gradeLabel: String = SectionAdder.gradeLabel(forCourseCode: courseCode)
        if showsGrade && !gradeLabel.isEmpty {
            prefix = "\(gradeLabel) "
        }
        var title: String = "\(prefix)\(name)"
        if showsSectionMarker {
            title = "\(title), Section \(sectionNumber)"
        }
        return title
    }

    /// A quiet warning when turning the grade on would repeat a grade the
    /// course name already carries — "Computer Science, Grade 12, U" would
    /// become "Grade 12 Computer Science, Grade 12, U". The behaviour
    /// stays exactly what the switch says; this only points the problem
    /// out, and the teacher decides: edit the name, or turn the switch off.
    static func gradeInTitleWarning(courseName: String, courseCode: String, showsGrade: Bool) -> String? {
        guard showsGrade else {
            return nil
        }
        let label: String = SectionAdder.gradeLabel(forCourseCode: courseCode)
        guard !label.isEmpty, courseName.contains(label) else {
            return nil
        }
        return "The course name already includes “\(label)”, so the site title would repeat it. Edit the name, or turn this off."
    }

    var showReadingTime: Bool {
        get { return boolValue(forKey: "show_reading_time", fallback: false) }
        set { values["show_reading_time"] = newValue }
    }

    /// Whether this course publishes the Curriculum Coverage page.
    var includesCurriculumCoverage: Bool {
        get { return boolValue(forKey: "include_curriculum_coverage", fallback: true) }
        set {
            values["include_curriculum_coverage"] = newValue
            // The sections cannot outlive the page they sit on.
            if !newValue {
                values["include_coverage_notes"] = false
            }
        }
    }

    /// Whether this course gets the My Progress page (#545), read for the
    /// first section the way the build reads it for each one: a boolean, or
    /// a per-section map (`sections`, then `section<N>`, then `default`);
    /// absent, or a map that says nothing, is on. Course Settings' switch
    /// (#595) writes one boolean, which replaces a map.
    /// `contracts/shared-rules.json` → `myProgress.config`.
    var includesMyProgress: Bool {
        get { return includesMyProgress(inSection: 1) }
        set { values["include_my_progress"] = newValue }
    }

    /// The same, for one section (`build_site.resolve_include_my_progress`,
    /// which reads `include_curriculum_coverage` the same way).
    func includesMyProgress(inSection section: Int) -> Bool {
        guard let stored = storedValue(forKey: "include_my_progress") else {
            return true
        }
        guard stored is [String: Any] else {
            return CourseConfiguration.truthValue(of: stored)
        }
        let map: [String: Any] = flatDictionary(forKey: "include_my_progress")
        let sectionKey: String = "section\(section)"
        if let sections = map["sections"] as? [String: Any], let entry = sections[sectionKey] {
            return CourseConfiguration.truthValue(of: entry)
        }
        if let entry = map[sectionKey] {
            return CourseConfiguration.truthValue(of: entry)
        }
        if let entry = map["default"] {
            return CourseConfiguration.truthValue(of: entry)
        }
        return true
    }

    /// Which form this course's Curriculum connections take (#1070), so what
    /// Plantoir writes into the course is in the same form as its pages. A
    /// new course has it recorded by setup; absent, or a value this app does
    /// not know, is listed in full. `contracts/shared-rules.json` →
    /// `curriculumRules.connectionForms.setting`.
    var curriculumConnections: CurriculumConnectionForm {
        let stored: String = stringValue(forKey: "curriculum_connections")
        return CurriculumConnectionForm(rawValue: stored) ?? .listed
    }

    /// A stored value read as the build's Python reads one with `bool(...)`:
    /// false, zero, an empty string or list, and null are false; anything
    /// else is true.
    static func truthValue(of value: Any) -> Bool {
        if value is NSNull {
            return false
        }
        if let number = value as? NSNumber {
            return number.doubleValue != 0
        }
        if let text = value as? String {
            return !text.isEmpty
        }
        if let list = value as? [Any] {
            return !list.isEmpty
        }
        if let map = value as? [String: Any] {
            return !map.isEmpty
        }
        return true
    }

    /// The headings whose task items My Progress counts (#545): the
    /// teacher's own list when it holds at least one heading that is not
    /// blank — it replaces the defaults — and an empty list otherwise, which
    /// means the build's three defaults
    /// (`contracts/shared-rules.json` → `myProgress.headings.defaults`).
    /// Course Settings' list writes the teacher's own rows (#595).
    var successCriteriaHeadings: [String] {
        get {
            guard let stored = storedValue(forKey: "success_criteria_headings") as? [Any] else {
                return []
            }
            var headings: [String] = []
            for entry in stored {
                guard let heading = entry as? String else {
                    continue
                }
                if !heading.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                    headings.append(heading)
                }
            }
            return headings
        }
        set { values["success_criteria_headings"] = newValue }
    }

    /// Whether the coverage page carries its two explanatory sections.
    var includesCoverageNotes: Bool {
        get {
            return CourseConfiguration.coverageNotesEnabled(
                curriculumCoverageEnabled: includesCurriculumCoverage,
                includesCoverageNotes: boolValue(forKey: "include_coverage_notes", fallback: true)
            )
        }
        set { values["include_coverage_notes"] = newValue }
    }

    /// Every item that can be hidden or made expandable in the sidebar.
    var allSidebarItems: [String] {
        var result: [String] = []
        for folder in sharedFolders {
            result.append(folder)
        }
        for file in sharedFiles {
            result.append(file)
        }
        for folder in perSectionFolders {
            result.append(folder)
        }
        for file in perSectionFiles {
            result.append(file)
        }
        return result
    }

    // MARK: - Initializer

    init(values: [String: Any], lastSavedData: Data) {
        self.values = values
        self.lastSavedData = lastSavedData
    }

    /// Whether `init(contentsOf:)` would load this file. For a check made away
    /// from the main actor, where no configuration can be made.
    nonisolated static func canBeRead(at url: URL) -> Bool {
        guard let data = try? Data(contentsOf: url) else {
            return false
        }
        return (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] != nil
    }

    /// Loads a configuration from `course_config.json` on disk.
    convenience init(contentsOf url: URL) throws {
        let data: Data = try Data(contentsOf: url)
        let decoded: Any = try JSONSerialization.jsonObject(with: data)
        guard let dictionary = decoded as? [String: Any] else {
            throw CourseConfigurationError.notADictionary
        }
        self.init(values: dictionary, lastSavedData: data)
    }

    // MARK: - Functions

    /// Changes the course code recorded in the settings, so it matches the
    /// folder the course lives in after a rename.
    ///
    /// Both have to move together **for a course a teacher teaches**. The app
    /// reads a course's code from its FOLDER name, while the site builder and
    /// the social-card maker read it from here — so a pair that disagree
    /// produce a sidebar saying one thing and a deployed page saying another,
    /// with no error anywhere.
    ///
    /// **A reference course is the one exception, and it disagrees on
    /// purpose.** Its folder carries a year suffix so two ICS3Us can sit side
    /// by side, while `course_code` stays the real code the teacher
    /// recognises — which is also what keeps its preview's site title, grade
    /// label and social card right. The second half of the warning above
    /// cannot happen there, because a reference course is never deployed;
    /// what a teacher READS comes from `Course.displayCode`. So
    /// `CourseRenamer` must not rewrite `course_code` on one.
    func setCourseCode(_ courseCode: String) {
        values["course_code"] = courseCode
    }

    /// Replaces the course's timetable section numbers (used when a
    /// section is archived and removed).
    func setSectionNumbers(_ sectionNumbers: [Int]) {
        var sortedNumbers: [Int] = sectionNumbers
        sortedNumbers.sort()
        values["section_numbers"] = sortedNumbers
        values["num_sections"] = sortedNumbers.count
    }

    /// The emoji shown beside the site title for a given section: the
    /// section's own label, cleaned by the course name's rule before it is
    /// read as one emoji (#822).
    func emoji(forSection sectionNumber: Int) -> String {
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "emojis", childKey: "sections")
        if let raw = sectionsMap["section\(sectionNumber)"] as? String {
            let stored: String = OneLineText.cleaned(raw)
            if !stored.isEmpty {
                return CourseConfiguration.oneEmoji(from: stored)
            }
        }
        return "📚"
    }

    /// A stored emoji as the field shows it: exactly one emoji.
    ///
    /// Normalised on READ, never written: a value holding two ("📚🔬", from
    /// a hand edit or another app) used to reach the emoji field as it was,
    /// and the field — which always settles on one — wrote the one it kept
    /// back into the settings the moment Course Settings appeared, so a
    /// course nobody had touched reported unsaved changes (#364/#373 plan
    /// review, finding 11). Reading it as the field would settle it means
    /// the field has nothing to write. A value with no emoji at all ("CS")
    /// is returned as it is; the field leaves that alone too.
    static func oneEmoji(from stored: String) -> String {
        if let first = EmojiChoiceField.newestEmoji(in: stored, previous: "") {
            return first
        }
        return stored
    }

    func setEmoji(_ emoji: String, forSection sectionNumber: Int) {
        setNestedValue(
            OneLineText.cleaned(emoji), forKey: "emojis", childKey: "sections", entryKey: "section\(sectionNumber)"
        )
    }

    /// The teacher's own domain for ONE DESTINATION of a section's
    /// published site — shown in links to that destination's live site in
    /// place of the address it would otherwise be assigned (a
    /// `.netlify.app` or `.pages.dev` subdomain). Empty when that
    /// destination's own address is used as-is.
    ///
    /// Keyed by destination TYPE, not just by section: a course publishing
    /// to both Netlify and Cloudflare Pages for redundancy may want a
    /// domain on one and not the other. A single section-wide domain (the
    /// shape this replaces) had to guess which destination it was for and
    /// got applied to every destination regardless — the reported bug this
    /// shape exists to fix ("only Cloudflare, the second deploy target, is
    /// visible" had a sibling: a Netlify-only domain silently overriding
    /// the Cloudflare link too).
    ///
    /// Reads an OLDER shape too: `custom_domains.sections.sectionN` used
    /// to be a bare string, written before a course could have more than
    /// one destination. That value is treated as belonging to the
    /// section's PRIMARY destination (`deployTarget`) — the only
    /// destination that existed when it could have been set — and is
    /// invisible to every other destination type, which is exactly
    /// correct for a course that has never touched additional
    /// destinations at all.
    ///
    /// A folder on this computer has no site address, so `local_folder`
    /// never has a domain, whatever the setting says (#904; the rule and
    /// its cases are `contracts/file-formats.json` → `customDomainReading`,
    /// which the shared Python's `custom_domains.for_destination` runs too).
    /// Before #904 a folder-primary course's bare string was handed to its
    /// folder leg.
    func customDomain(forSection sectionNumber: Int, destinationType: String) -> String {
        if !CourseConfiguration.destinationTypesWithAnAddress.contains(destinationType) {
            return ""
        }
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "custom_domains", childKey: "sections")
        guard let stored = sectionsMap["section\(sectionNumber)"] else {
            return ""
        }
        if let perDestination = stored as? [String: Any] {
            return perDestination[destinationType] as? String ?? ""
        }
        // Old shape: a bare string, meant for whichever destination was
        // primary when it was set — never for any other type.
        if let legacyDomain = stored as? String, destinationType == deployTarget {
            return legacyDomain
        }
        return ""
    }

    func setCustomDomain(_ domain: String, forSection sectionNumber: Int, destinationType: String) {
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "custom_domains", childKey: "sections")
        let sectionKey: String = "section\(sectionNumber)"
        var perDestination: [String: Any] = [:]
        if let existing = sectionsMap[sectionKey] as? [String: Any] {
            perDestination = existing
        } else if let legacyDomain = sectionsMap[sectionKey] as? String, !legacyDomain.isEmpty {
            // A stray old-shape string, meant for the primary destination,
            // is carried forward into the new shape rather than silently
            // dropped the first time ANY destination's domain is set here.
            perDestination[deployTarget] = legacyDomain
        }
        perDestination[destinationType] = domain
        setNestedValue(perDestination, forKey: "custom_domains", childKey: "sections", entryKey: sectionKey)
    }

    /// A typed or pasted domain, reduced to just the domain: whitespace
    /// trimmed, any scheme stripped, and anything from the first slash on
    /// dropped — so a pasted "https://ics3u.school.ca/" stores as
    /// "ics3u.school.ca".
    /// Whether this course may be offered the curriculum pages written for
    /// its code.
    ///
    /// Two starting points reach them, and it took until GitHub issue #251
    /// for the second to be noticed. A teacher TAKING the ready-made pages
    /// gets the payload's curriculum folder with them. A teacher who
    /// DECLINES the pages still gets the subject's skeleton (#248) — and
    /// the expectations written for their code still exist, so they come
    /// along too rather than leaving the skeleton's placeholder folder and
    /// a coverage map with one fake cell to colour.
    ///
    /// For the ~1,900 codes with no payload there is nothing to offer,
    /// whatever the skeleton toggle says: the skeleton ships an empty
    /// Curriculum folder, ready for expectations the teacher adds by hand.
    ///
    /// ONE rule, read by the three toggles, the config keys and the
    /// coverage rule below, so that the surfaces cannot drift apart — the
    /// same reason `SkeletonCatalog.hasSkeleton(forCode:takingExampleContent:numbered:)`
    /// exists, and `skeletonIsOffered` is that function's own answer rather
    /// than a second copy of its rule.
    static func curriculumPagesOffered(
        codeHasExampleContent: Bool,
        payloadIncludesCurriculum: Bool,
        prepopulatesExampleContent: Bool,
        skeletonIsOffered: Bool,
        startsFromSkeleton: Bool
    ) -> Bool {
        guard codeHasExampleContent, payloadIncludesCurriculum else {
            return false
        }
        if prepopulatesExampleContent {
            return true
        }
        return skeletonIsOffered && startsFromSkeleton
    }

    /// Whether the curriculum coverage map should be switched on for a new
    /// course.
    ///
    /// The map is drawn from the site's own links to the curriculum pages,
    /// so it cannot exist without them: declining the curriculum forces the
    /// map off, whatever the toggle was last left at. The reverse is not
    /// true — keeping the curriculum pages and declining the map is a
    /// reasonable choice, and this returns exactly what the teacher asked
    /// for in that case.
    ///
    /// The rule lives here rather than inside the wizard view so that it
    /// can be tested: a SwiftUI `@State` property has no backing store
    /// until the view is on screen, so a test that sets one and reads a
    /// computed result gets the default back every time.
    /// `curriculumPagesOffered` is asked for rather than re-derived here:
    /// the three guards this used to carry said "the teacher is taking the
    /// payload", which stopped being the only way a course gets curriculum
    /// pages when #251 landed.
    static func curriculumCoverageEnabled(
        curriculumPagesOffered: Bool,
        includesCurriculumPages: Bool,
        includesCurriculumCoverage: Bool
    ) -> Bool {
        guard curriculumPagesOffered,
              includesCurriculumPages else {
            return false
        }
        return includesCurriculumCoverage
    }

    /// Whether the coverage page's two explanatory sections should be
    /// switched on for a new course.
    ///
    /// The sections live on the coverage page, so they cannot exist without
    /// it: declining the map forces them off whatever the toggle was last
    /// left at. Keeping the map and declining the sections is a reasonable
    /// choice — a page published to students is often better as the map
    /// alone — and this returns exactly that.
    static func coverageNotesEnabled(
        curriculumCoverageEnabled: Bool,
        includesCoverageNotes: Bool
    ) -> Bool {
        guard curriculumCoverageEnabled else {
            return false
        }
        return includesCoverageNotes
    }

    static func normalizedCustomDomain(_ raw: String) -> String {
        var domain: String = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        for scheme in ["https://", "http://"] {
            if domain.prefix(scheme.count).lowercased() == scheme {
                domain = String(domain.dropFirst(scheme.count))
            }
        }
        if let slashIndex = domain.firstIndex(of: "/") {
            domain = String(domain[..<slashIndex])
        }
        return domain
    }

    /// Whether a custom domain, already reduced to its domain, can be an
    /// address: no space and at least one dot. Empty is good: it means the
    /// host's own address
    /// (`contracts/shared-rules.json` →
    /// `savingSettings.customDomainAtTheEndOfAnEdit.canBeAnAddress`).
    static func canBeAnAddress(_ domain: String) -> Bool {
        if domain.isEmpty {
            return true
        }
        return !domain.contains(" ") && domain.contains(".")
    }

    /// Whether a custom domain this section has for a website the course
    /// deploys to cannot be an address (ruling 209.4).
    func hasACustomDomainThatCannotBeAnAddress(forSection sectionNumber: Int) -> Bool {
        return firstDestinationWithAnImpossibleDomain(forSection: sectionNumber) != nil
    }

    /// The type of the first website whose custom domain cannot be an address.
    func firstDestinationWithAnImpossibleDomain(forSection sectionNumber: Int) -> String? {
        for destination in allDeployDestinations where destination.type != "local_folder" {
            let domain: String = customDomain(forSection: sectionNumber, destinationType: destination.type)
            if CourseConfiguration.customDomainIsMarked(typed: domain, editHasEnded: true) {
                return destination.type
            }
        }
        return nil
    }

    /// Whether the custom domain box is marked with this in it: once the edit
    /// has ended, whatever cannot be an address; while typing, only a space,
    /// which no address has (`customDomainAtTheEndOfAnEdit.markedCases`).
    static func customDomainIsMarked(typed: String, editHasEnded: Bool) -> Bool {
        let domain: String = normalizedCustomDomain(typed)
        if canBeAnAddress(domain) {
            return false
        }
        return editHasEnded || domain.contains(" ")
    }

    /// What the file holds once an edit of the course name has ended with
    /// `typed` in the field: exactly that, or nothing when it is empty or
    /// only spaces (`contracts/course-management.json` →
    /// `defaultCourseName.whenEmptied`).
    static func courseNameAtTheEndOfAnEdit(typed: String) -> String {
        if typed.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return ""
        }
        return typed
    }

    /// What a course with no name is called wherever a name is shown: the
    /// short title looked up for a known code, else the code itself. An
    /// empty Course name box shows it as its placeholder.
    static func courseNameWhenEmpty(courseCode: String) -> String {
        return CourseNameCatalog.defaultName(forCode: courseCode) ?? courseCode
    }

    /// Puts a typed setting right as its edit ends, saying nothing (#986).
    /// `lastGood` is every setting as the last finished edit left it. A
    /// setting that takes whatever is typed is left alone.
    func putRightAtTheEndOfAnEdit(_ key: String, lastGood: [String: Any]) {
        if key == "course_name" {
            let name: String = CourseConfiguration.courseNameAtTheEndOfAnEdit(typed: courseName)
            if name != courseName {
                courseName = name
            }
        } else if key == "custom_domains" {
            putCustomDomainsRight(lastGood: CourseConfiguration(values: lastGood, lastSavedData: Data()))
        }
    }

    /// Puts what was typed into one setting of another copy into this one.
    /// The custom domains are one setting for every section, so only those
    /// typed in are taken; the rest stay as this copy has them (#986).
    func takeWhatWasTyped(_ key: String, from onScreen: [String: Any], before: [String: Any]) {
        if key != "custom_domains" {
            values[key] = onScreen[key]
            return
        }
        let typedCopy: CourseConfiguration = CourseConfiguration(values: onScreen, lastSavedData: Data())
        let earlierCopy: CourseConfiguration = CourseConfiguration(values: before, lastSavedData: Data())
        let sectionsMap: [String: Any] = typedCopy.nestedDictionary(forKey: "custom_domains", childKey: "sections")
        for sectionKey in sectionsMap.keys {
            guard sectionKey.hasPrefix("section"), let sectionNumber = Int(sectionKey.dropFirst("section".count)) else {
                continue
            }
            for destinationType in CourseConfiguration.destinationTypesWithAnAddress {
                let typed: String = typedCopy.customDomain(forSection: sectionNumber, destinationType: destinationType)
                let earlier: String = earlierCopy.customDomain(forSection: sectionNumber, destinationType: destinationType)
                if typed != earlier {
                    setCustomDomain(typed, forSection: sectionNumber, destinationType: destinationType)
                }
            }
        }
    }

    /// Every custom domain that cannot be an address goes back to the last
    /// good one, or is emptied when the one before it cannot be an address
    /// either (released versions saved one with only a warning). One that was
    /// not changed is left as it was stored. When that leaves each domain as it was, the setting is given
    /// back exactly as it was stored, so nothing is written.
    private func putCustomDomainsRight(lastGood: CourseConfiguration) {
        var isAsItWas: Bool = true
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "custom_domains", childKey: "sections")
        for sectionKey in sectionsMap.keys {
            guard sectionKey.hasPrefix("section"), let sectionNumber = Int(sectionKey.dropFirst("section".count)) else {
                continue
            }
            for destinationType in CourseConfiguration.destinationTypesWithAnAddress {
                let typed: String = customDomain(forSection: sectionNumber, destinationType: destinationType)
                let earlier: String = lastGood.customDomain(forSection: sectionNumber, destinationType: destinationType)
                if typed == earlier {
                    continue
                }
                if CourseConfiguration.canBeAnAddress(typed) {
                    isAsItWas = false
                } else if !CourseConfiguration.canBeAnAddress(earlier) {
                    setCustomDomain("", forSection: sectionNumber, destinationType: destinationType)
                    isAsItWas = false
                } else {
                    setCustomDomain(earlier, forSection: sectionNumber, destinationType: destinationType)
                }
            }
        }
        if isAsItWas && !CourseConfiguration.sameValue(values["custom_domains"], lastGood.values["custom_domains"]) {
            values["custom_domains"] = lastGood.values["custom_domains"]
        }
    }

    /// Whether the site title shows the "S1"-style marker for a given section.
    func showsSectionMarker(forSection sectionNumber: Int) -> Bool {
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "show_section_marker", childKey: "sections")
        if let stored = sectionsMap["section\(sectionNumber)"] as? Bool {
            return stored
        }
        return true
    }

    func setShowsSectionMarker(_ shows: Bool, forSection sectionNumber: Int) {
        setNestedValue(shows, forKey: "show_section_marker", childKey: "sections", entryKey: "section\(sectionNumber)")
    }

    /// The colour scheme id chosen for a given section, or "" when unset.
    func colourSchemeID(forSection sectionNumber: Int) -> String {
        let map: [String: Any] = flatDictionary(forKey: "color_schemes")
        if let stored = map["section\(sectionNumber)"] as? String {
            return stored
        }
        return ""
    }

    func setColourSchemeID(_ schemeID: String, forSection sectionNumber: Int) {
        var map: [String: Any] = [:]
        if let existing = values["color_schemes"] as? [String: Any] {
            map = existing
        }
        map["section\(sectionNumber)"] = schemeID
        values["color_schemes"] = map
    }

    /// The font choices for a section, falling back to the course default.
    func fontChoice(forSection sectionNumber: Int) -> FontChoice {
        let sectionsMap: [String: Any] = nestedDictionary(forKey: "fonts", childKey: "sections")
        if let stored = sectionsMap["section\(sectionNumber)"] as? [String: Any] {
            return FontChoice(dictionary: stored)
        }
        if let fonts = values["fonts"] as? [String: Any] {
            if let defaultChoice = fonts["default"] as? [String: Any] {
                return FontChoice(dictionary: defaultChoice)
            }
        }
        return FontChoice.systemDefault
    }

    func setFontChoice(_ choice: FontChoice, forSection sectionNumber: Int) {
        setNestedValue(choice.dictionaryRepresentation, forKey: "fonts", childKey: "sections", entryKey: "section\(sectionNumber)")
    }

    var defaultFontChoice: FontChoice {
        get {
            if let fonts = values["fonts"] as? [String: Any] {
                if let stored = fonts["default"] as? [String: Any] {
                    return FontChoice(dictionary: stored)
                }
            }
            return FontChoice.systemDefault
        }
        set {
            var fonts: [String: Any] = [:]
            if let existing = values["fonts"] as? [String: Any] {
                fonts = existing
            }
            fonts["default"] = newValue.dictionaryRepresentation
            values["fonts"] = fonts
        }
    }

    /// Writes the configuration to disk in the same shape the setup wizard
    /// uses: pretty-printed JSON with a trailing newline.
    ///
    /// **Only the settings THIS copy changed are written over the file**
    /// (issue #265). Two windows on one working folder each hold their own
    /// copy of a course's settings, and this used to be a blind whole-file
    /// write — so a Save in the window that had not seen the other's Save put
    /// back every setting as that window last read it. Measured with this
    /// file compiled standalone and a copy of a real course: window A saved
    /// three sidebar hides, window B then saved an unrelated setting, and the
    /// file went back to B's ten hides while both windows said "nothing
    /// unsaved". Every Save — Course Settings, Add Section, archive, restore,
    /// rename, school year — comes through here, so all six are covered.
    ///
    /// The rule, per top-level key, with `lastSavedData` as what this copy
    /// last read or wrote:
    /// - the file has not changed since then → write this copy, as before;
    /// - otherwise, a key this copy did NOT change keeps the file's value
    ///   (somebody else's Save, or a build adding a folder it discovered);
    /// - a key this copy DID change is written, and when the file had also
    ///   changed it, that is reported so the trail can say so.
    ///
    /// Per KEY rather than per list element, deliberately: merging inside a
    /// list would need rules for order and for an item removed on one side and
    /// added on the other, and nothing a teacher reported needs them. A
    /// read-then-check-then-write loop guards against a build writing
    /// between the read and the write.
    ///
    /// Afterwards the in-memory copy IS the file, so a form that is open
    /// shows what was really saved, and every other window's copy of this
    /// course is brought up to date (`WorkspaceModel.followWrite`).
    /// `custom_short_name` and every `emojis.sections.section<N>` in
    /// `dictionary`, cleaned by `OneLineText.cleaned` (#822). Keys that are
    /// absent, or not strings, are left as they are.
    static func cleanLabels(in dictionary: inout [String: Any]) {
        if let shortName = dictionary["custom_short_name"] as? String {
            dictionary["custom_short_name"] = OneLineText.cleaned(shortName)
        }
        guard var emojis = dictionary["emojis"] as? [String: Any],
              var sections = emojis["sections"] as? [String: Any] else {
            return
        }
        var keys: [String] = []
        for key in sections.keys {
            keys.append(key)
        }
        for key in keys {
            if let label = sections[key] as? String {
                sections[key] = OneLineText.cleaned(label)
            }
        }
        emojis["sections"] = sections
        dictionary["emojis"] = emojis
    }

    @discardableResult
    func write(to url: URL) throws -> WriteResult {
        let options: JSONSerialization.WritingOptions = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        var attempts: Int = 0
        while true {
            let before: Data? = try? Data(contentsOf: url)
            let merge: (toWrite: [String: Any], result: WriteResult) = mergedForWriting(over: before)
            let toWrite: [String: Any] = merge.toWrite
            var data: Data = try JSONSerialization.data(withJSONObject: toWrite, options: options)
            data.append(contentsOf: [0x0A])

            // Something wrote the file between the read and here (a build's
            // preflight, most likely): read it again and redo the merge. After
            // three tries this Save goes ahead with the last merge, which is
            // still right for every key except one written in that instant.
            let nowOnDisk: Data? = try? Data(contentsOf: url)
            if nowOnDisk != before && attempts < 3 {
                attempts += 1
                continue
            }
            try data.write(to: url, options: [.atomic])
            lastSavedData = data
            values = toWrite
            WorkspaceModel.followWrite(of: self, at: url)
            return merge.result
        }
    }

    /// What a write puts in the file over `before` (the file as it is now,
    /// nil when it could not be read): this copy merged per key with what
    /// changed in the file since this copy read it (#265), the course name
    /// and labels cleaned. `write(to:)` and `planWrite(to:into:)` both.
    ///
    /// `mine` is what this copy asks to be written: all of its values, or
    /// the file's with one change made in them (#986).
    func mergedForWriting(
        over before: Data?, mine: [String: Any]? = nil
    ) -> (toWrite: [String: Any], result: WriteResult) {
        let asked: [String: Any] = mine ?? values
        var result: WriteResult = WriteResult()
        var toWrite: [String: Any] = asked
        if let before, before != lastSavedData {
            let base: [String: Any]? = CourseConfiguration.decodedDictionary(lastSavedData)
            let onDisk: [String: Any]? = CourseConfiguration.decodedDictionary(before)
            if let base, let onDisk {
                toWrite = CourseConfiguration.merged(mine: asked, base: base, onDisk: onDisk, result: &result)
            }
        }
        // Every Save writes the course's name cleaned (#780), whichever
        // setting the teacher changed, so a name a script or a hand edit
        // put a control character in is healed by the next Save of
        // anything. Done here and not when the file is read: a read that
        // wrote would surprise Obsidian and the other app, and Save is
        // already writing the file.
        if let storedName = toWrite["course_name"] as? String {
            toWrite["course_name"] = CourseName.cleaned(storedName)
        }
        // The short label and each section's label too (#822), by the
        // same rule and for the same reason.
        CourseConfiguration.cleanLabels(in: &toWrite)
        return (toWrite: toWrite, result: result)
    }

    /// A write planned into a caller's step (#899 U4a), and what this copy
    /// holds once the step is made (`finishWrite`).
    struct PlannedWrite {

        // MARK: - Stored properties

        let url: URL

        let result: WriteResult

        /// The settings the file holds once the step is made.
        let values: [String: Any]

        /// The bytes the file holds once the step is made, as planned.
        let bytes: Data

        /// The `editJSON` members the step changes, by top-level key, in
        /// order; empty when the file is written whole (`writeFile`).
        let memberKeys: [String]
    }

    /// `write(to:)` PLANNED into `step` instead of written (#899 U4a): the
    /// same per-key merge (#265) and the same cleaning, and the same
    /// read-again loop, which is now the step's plan: the file is read,
    /// merged, and read again, up to three times, until the read the plan
    /// was built from is still the file. That read is the step's `before`.
    ///
    /// Each top-level member whose value the write changes is one
    /// `editJSON` (a member that was absent has no `before`, so Undo makes
    /// it absent again, never an empty list; one taken out has no `after`),
    /// and only those members' bytes change. A file that is missing, is not
    /// one JSON object, or whose bytes the member rule cannot move (a key
    /// written twice, a number a double cannot hold) is planned WHOLE, the
    /// bytes `write(to:)` writes, as a `writeFile`. Nothing is written
    /// until the caller makes the step; then `finishWrite` makes this copy
    /// the file, as `write(to:)` does.
    ///
    /// With `onlyIfItIsThere`, a missing file throws instead (#986): the
    /// course may have been removed or renamed, and a whole new file would
    /// bring its folder back.
    func planWrite(
        to url: URL, into step: JournaledStep, mine: [String: Any]? = nil, onlyIfItIsThere: Bool = false
    ) throws -> PlannedWrite {
        let options: JSONSerialization.WritingOptions = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        // A settings file that is a link is written where the link leads,
        // the link left a link (the U4a sweep, LOW 2): the door never writes
        // over a link, so a plan made at the link's own place was refused as
        // changed since, and the Save could no longer be made.
        let place: URL = CourseConfiguration.fileALinkLeadsTo(url)
        var attempts: Int = 0
        var before: Data? = nil
        var merge: (toWrite: [String: Any], result: WriteResult) = (toWrite: values, result: WriteResult())
        while true {
            before = try? Data(contentsOf: place)
            merge = mergedForWriting(over: before, mine: mine)
            let nowOnDisk: Data? = try? Data(contentsOf: place)
            if nowOnDisk != before && attempts < 3 {
                attempts += 1
                continue
            }
            break
        }
        if onlyIfItIsThere && before == nil {
            throw CocoaError(.fileNoSuchFile)
        }
        var whole: Data = try JSONSerialization.data(withJSONObject: merge.toWrite, options: options)
        whole.append(contentsOf: [0x0A])
        guard let read = before,
              let members = CourseConfiguration.memberChanges(from: read, to: merge.toWrite) else {
            if let read = before {
                step.editJSON(at: place, read: read, members: [], leaving: whole)
            } else {
                step.write(whole, to: place)
            }
            return PlannedWrite(url: url, result: merge.result, values: merge.toWrite, bytes: whole, memberKeys: [])
        }
        var keys: [String] = []
        for member in members.changes {
            keys.append(member.keyPath[0])
        }
        merge.result.settingsWritten = keys
        step.editJSON(at: place, read: read, members: members.changes, leaving: members.bytes)
        return PlannedWrite(url: url, result: merge.result, values: merge.toWrite, bytes: members.bytes, memberKeys: keys)
    }

    /// The file a settings file that is a link leads to, followed link by
    /// link (as many as the system follows, `MAXSYMLINKS`), or `url` itself
    /// when it is not a link. The last component only: the folders above
    /// it are named as the caller named them, so the place stays inside
    /// the working folder when the link's target is. Every daily action's
    /// write follows a link the same way (`JournaledStep.placeALinkLeadsTo`,
    /// U4b2-1), so this reads no state and runs off the main actor too.
    nonisolated static func fileALinkLeadsTo(_ url: URL) -> URL {
        var place: URL = url
        var hops: Int = 0
        while hops < Int(MAXSYMLINKS) {
            guard let destination = try? FileManager.default.destinationOfSymbolicLink(atPath: place.path) else {
                return place
            }
            if destination.hasPrefix("/") {
                place = URL(fileURLWithPath: destination)
            } else {
                place = place.deletingLastPathComponent().appendingPathComponent(destination).standardizedFileURL
            }
            hops += 1
        }
        return place
    }

    /// Once the caller's step is made: this copy IS the file, and every
    /// other window's copy of the course follows it, as after `write(to:)`.
    ///
    /// The file as it IS once the step is made, read again, not the plan's
    /// read (U4a review 1, LOW 2): the door moves each member on the file as
    /// it is at the make, so a setting another program changed between the
    /// plan and the make is on disk, and in this copy too. Only when the
    /// file cannot be read back as one object does this copy take what the
    /// plan said it would hold.
    func finishWrite(_ planned: PlannedWrite) {
        if let data = try? Data(contentsOf: planned.url),
           let dictionary = CourseConfiguration.decodedDictionary(data) {
            lastSavedData = data
            values = dictionary
        } else {
            lastSavedData = planned.bytes
            values = planned.values
        }
        WorkspaceModel.followWrite(of: self, at: planned.url)
    }

    /// `write(to:)` as ONE step on the list (#899 U4a): planned, made
    /// through the door, then finished. A step refused because a member it
    /// changes was changed by something else between the plan and the make
    /// (a build's preflight, another window) is planned again from the file
    /// as it is then, up to three times, as the read-again loop always did;
    /// any other refusal throws, having written nothing.
    @discardableResult
    func writeAsOneStep(to url: URL, madeBy maker: UndoStepMaker) throws -> WriteResult {
        var attempts: Int = 0
        while true {
            let courseFolder: URL = url.deletingLastPathComponent()
            let step: JournaledStep = JournaledStep(
                courseCode: courseFolder.lastPathComponent, courseDirectory: courseFolder,
                section: nil, maker: maker, holds: "course"
            )
            let planned: PlannedWrite = try planWrite(to: url, into: step)
            do {
                try step.make()
            } catch JournaledStepError.refused(.changedSince, _) where attempts < 3 {
                attempts += 1
                continue
            }
            finishWrite(planned)
            return planned.result
        }
    }

    /// `writeAsOneStep` from a button (#899 u7-11b-2, Round 19 number 2):
    /// the same plan, the same read-again loop and the same finish, but
    /// each step is made off the main actor (`makeOffTheMainActor()`), so
    /// while another change holds the list the window keeps answering and
    /// Save stays greyed with a spinner beside it until the change is made.
    ///
    /// The form is not greyed meanwhile (every Command-S would take the
    /// cursor out of the text box), so a teacher can type while it waits
    /// (#899 u7-11b-3, the review's LOW 1). What was typed since the Save
    /// was handed over is KEPT: once the file is read back, this copy is
    /// the file merged per key with the edit (`merged(mine:base:onDisk:)`,
    /// the handed-over values the base), and `lastSavedData` stays the
    /// file, so the edit shows as unsaved and Save can be pressed again.
    /// `whileTheFileIsShown` runs while this copy is still exactly the file
    /// as saved, so the Save's report names what was saved, never the edit.
    ///
    /// With `only`, that one change is written and nothing else this copy
    /// holds (#986): a setting being typed, or a change made later, stays
    /// in the copy, not written yet. `planningAlso` plans what else belongs
    /// in the same step (a folder added with its name), before the settings
    /// and afresh for each attempt.
    @discardableResult
    func writeAsOneStepOffTheMainActor(
        to url: URL, madeBy maker: UndoStepMaker, only change: SettingsAutosave.Change? = nil,
        planningAlso planMore: @MainActor (JournaledStep) -> Void = { (_: JournaledStep) in },
        whileTheFileIsShown reportTheSave: @MainActor () -> Void = {}
    ) async throws -> WriteResult {
        var attempts: Int = 0
        while true {
            let courseFolder: URL = url.deletingLastPathComponent()
            let step: JournaledStep = JournaledStep(
                courseCode: courseFolder.lastPathComponent, courseDirectory: courseFolder,
                section: nil, maker: maker, holds: "course"
            )
            var handedOver: [String: Any] = values
            if let change {
                handedOver = change.applied(to: savedValues)
            }
            planMore(step)
            let planned: PlannedWrite = try planWrite(
                to: url, into: step, mine: handedOver, onlyIfItIsThere: change != nil
            )
            do {
                try await step.makeOffTheMainActor()
            } catch JournaledStepError.refused(.changedSince, _) where attempts < 3 {
                attempts += 1
                continue
            }
            let typedSince: [String: Any] = values
            finishWrite(planned)
            reportTheSave()
            if !NSDictionary(dictionary: typedSince).isEqual(to: handedOver) {
                var unused: WriteResult = WriteResult()
                values = CourseConfiguration.merged(
                    mine: typedSince, base: handedOver, onDisk: values, result: &unused
                )
            }
            return planned.result
        }
    }

    /// The top-level members whose values differ between the file's bytes
    /// and `wanted`, each as an `editJSON` change, and the bytes the file
    /// holds once each is moved in turn by the member rule
    /// (`UndoJSONMember.moved`); nil when the file is not one JSON object,
    /// a value cannot be held as JSON, or a member cannot be moved exactly.
    static func memberChanges(
        from read: Data, to wanted: [String: Any]
    ) -> (changes: [(keyPath: [String], before: UndoJSON?, after: UndoJSON?)], bytes: Data)? {
        guard let onDisk = UndoJSONMember.topLevel(of: read),
              let wantedTree = UndoJSON.from(foundation: wanted) else {
            return nil
        }
        var keys: Set<String> = []
        for key in onDisk.keys {
            keys.insert(key)
        }
        for key in wanted.keys {
            keys.insert(key)
        }
        var sortedKeys: [String] = []
        for key in keys {
            sortedKeys.append(key)
        }
        sortedKeys.sort()
        var changes: [(keyPath: [String], before: UndoJSON?, after: UndoJSON?)] = []
        var bytes: Data = read
        for key in sortedKeys {
            var beforeValue: UndoJSON? = nil
            if let value = onDisk[key] {
                guard let converted = UndoJSON.from(foundation: value) else {
                    return nil
                }
                beforeValue = converted
            }
            var afterValue: UndoJSON? = nil
            if let value = wanted[key] {
                guard let converted = UndoJSON.from(foundation: value) else {
                    return nil
                }
                afterValue = converted
            }
            if beforeValue == afterValue {
                continue
            }
            let op: UndoOp = UndoOp.editJSON(path: "course_config.json", keyPath: [key], before: beforeValue, after: afterValue)
            guard case .file(let moved)? = UndoJSONMember.moved(op, from: .file(bytes), direction: .forward) else {
                return nil
            }
            bytes = moved
            changes.append((keyPath: [key], before: beforeValue, after: afterValue))
        }
        guard let readBack = UndoJSONMember.topLevel(of: bytes), UndoJSON.from(foundation: readBack) == wantedTree else {
            return nil
        }
        return (changes: changes, bytes: bytes)
    }

    /// What a write found in the file that this copy had not read.
    struct WriteResult {

        // MARK: - Stored properties

        /// Settings changed in the file since this copy read it, which this
        /// copy had not touched — kept as the file had them.
        var keptFromElsewhere: [String] = []

        /// Settings changed BOTH in the file and in this copy. This copy's
        /// value was written, because it is the Save the teacher just made.
        var replacedChangesFromElsewhere: [String] = []

        /// The settings the write changed in the file, by top-level key.
        /// Filled by a write made as a step.
        var settingsWritten: [String] = []

        // MARK: - Computed properties

        /// True when the file had been changed by something else since this
        /// copy read it.
        var fileHadChangedElsewhere: Bool {
            return !keptFromElsewhere.isEmpty || !replacedChangesFromElsewhere.isEmpty
        }
    }

    /// The per-key merge `write(to:)` describes. `base` is what this copy last
    /// read or wrote, `mine` is this copy now, `onDisk` is the file now.
    static func merged(
        mine: [String: Any],
        base: [String: Any],
        onDisk: [String: Any],
        result: inout WriteResult
    ) -> [String: Any] {
        var allKeys: Set<String> = []
        for key in mine.keys {
            allKeys.insert(key)
        }
        for key in base.keys {
            allKeys.insert(key)
        }
        for key in onDisk.keys {
            allKeys.insert(key)
        }

        var output: [String: Any] = [:]
        for key in allKeys.sorted() {
            let changedHere: Bool = !sameValue(mine[key], base[key])
            let changedThere: Bool = !sameValue(onDisk[key], base[key])
            if changedHere {
                if let value = mine[key] {
                    output[key] = value
                }
                if changedThere && !sameValue(mine[key], onDisk[key]) {
                    result.replacedChangesFromElsewhere.append(key)
                }
            } else {
                if let value = onDisk[key] {
                    output[key] = value
                }
                if changedThere {
                    result.keptFromElsewhere.append(key)
                }
            }
        }
        return output
    }

    /// Reads the file again when this copy has nothing unsaved — what Course
    /// Settings does each time it is opened (issue #265), so a folder the
    /// build discovered, or a Save made in another window, is on screen
    /// without relaunching. Unsaved edits are never replaced. Returns whether
    /// the file was read.
    @discardableResult
    func reloadIfNothingUnsaved(url: URL) -> Bool {
        if hasUnsavedChanges {
            return false
        }
        do {
            try reloadFromDisk(url: url)
            return true
        } catch {
            return false
        }
    }

    /// Replaces this copy with what is in the file now — for a copy with
    /// nothing unsaved, after something else wrote the file. Callers check
    /// `hasUnsavedChanges` first: this discards unsaved edits.
    func reloadFromDisk(url: URL) throws {
        let data: Data = try Data(contentsOf: url)
        if data == lastSavedData {
            return
        }
        guard let dictionary = CourseConfiguration.decodedDictionary(data) else {
            throw CourseConfigurationError.notADictionary
        }
        lastSavedData = data
        values = dictionary
    }

    /// Re-bases a copy holding unsaved edits on the file as it is now
    /// (#899 M4, Round 26: an Undo chosen in another window): each key the
    /// teacher changed here stays hers, every other key (the section list
    /// among them) takes the file, by the per-key rule a Save writes with
    /// (#265). The custom domains are one key for every section, so only the
    /// addresses changed here stay (#986). The file then counts as what this
    /// copy last read.
    func rebaseOnTheFile(url: URL) throws {
        let data: Data = try Data(contentsOf: url)
        if data == lastSavedData {
            return
        }
        guard let onDisk = CourseConfiguration.decodedDictionary(data) else {
            throw CourseConfigurationError.notADictionary
        }
        guard let base = CourseConfiguration.decodedDictionary(lastSavedData) else {
            lastSavedData = data
            values = onDisk
            return
        }
        let mine: [String: Any] = values
        var result: WriteResult = WriteResult()
        var rebased: [String: Any] = CourseConfiguration.merged(mine: mine, base: base, onDisk: onDisk, result: &result)
        let domainsChangedInBoth: Bool = result.replacedChangesFromElsewhere.contains("custom_domains")
        if domainsChangedInBoth {
            rebased["custom_domains"] = onDisk["custom_domains"]
        }
        lastSavedData = data
        values = rebased
        if domainsChangedInBoth {
            takeWhatWasTyped("custom_domains", from: mine, before: base)
        }
    }

    /// Replaces this copy with what is in the file now even when the file's
    /// bytes are the ones last saved: after Put It Back wrote a Save's old
    /// values back (#899), the copy still holds the values that Save tried
    /// to write, and they are what was put back.
    func replaceWithTheFile(url: URL) throws {
        let data: Data = try Data(contentsOf: url)
        guard let dictionary = CourseConfiguration.decodedDictionary(data) else {
            throw CourseConfigurationError.notADictionary
        }
        lastSavedData = data
        values = dictionary
    }

    /// A change that has ALREADY happened on disk (#899 U4b, the folder
    /// rename) recorded in the file, PLANNED into `step`: `change` applied to ONE read of the file, the read the
    /// plan is built from and the step's `before`, and each top-level member
    /// it changes one `editJSON` (U4a review 1, LOW 1: a `writeFile` below a
    /// Save's `editJSON` steps is refused by the Save's Undo, by design, so no
    /// writer of this file plans one but the fallback). A file whose bytes
    /// the member rule cannot move is planned whole, as `planWrite` plans it.
    /// Nothing is written until the caller makes the step; then
    /// `finishRecord` records the change in this copy. Throws, planning
    /// nothing, when the file cannot be read as one JSON object.
    func planRecordOnDisk(
        _ change: ([String: Any]) -> [String: Any], at url: URL, into step: JournaledStep
    ) throws -> PlannedWrite {
        let place: URL = CourseConfiguration.fileALinkLeadsTo(url)
        let read: Data = try Data(contentsOf: place)
        return try planRecordOnDisk(change, at: url, read: read, into: step)
    }

    /// As above, planned from bytes the caller has already read and judged
    /// (#899 U4d-5: a preview's found folders, compared with the build's
    /// `readSha` on these very bytes), so the file is never read twice.
    func planRecordOnDisk(
        _ change: ([String: Any]) -> [String: Any], at url: URL, read: Data, into step: JournaledStep
    ) throws -> PlannedWrite {
        let options: JSONSerialization.WritingOptions = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        let place: URL = CourseConfiguration.fileALinkLeadsTo(url)
        guard let onDisk = try JSONSerialization.jsonObject(with: read) as? [String: Any] else {
            throw CourseConfigurationError.notADictionary
        }
        let changed: [String: Any] = change(onDisk)
        guard let members = CourseConfiguration.memberChanges(from: read, to: changed) else {
            var whole: Data = try JSONSerialization.data(withJSONObject: changed, options: options)
            whole.append(contentsOf: [0x0A])
            step.editJSON(at: place, read: read, members: [], leaving: whole)
            return PlannedWrite(url: url, result: WriteResult(), values: changed, bytes: whole, memberKeys: [])
        }
        var keys: [String] = []
        for member in members.changes {
            keys.append(member.keyPath[0])
        }
        if !members.changes.isEmpty {
            step.editJSON(at: place, read: read, members: members.changes, leaving: members.bytes)
        }
        return PlannedWrite(url: url, result: WriteResult(), values: changed, bytes: members.bytes, memberKeys: keys)
    }

    /// Once the caller's step is made: the file is what this copy last
    /// read (read again, as `finishWrite` reads it), and `change` is
    /// applied to this copy's values, so every other unsaved edit stays
    /// unsaved.
    func finishRecord(_ planned: PlannedWrite, _ change: ([String: Any]) -> [String: Any]) {
        if let data = try? Data(contentsOf: planned.url), CourseConfiguration.decodedDictionary(data) != nil {
            lastSavedData = data
        } else {
            lastSavedData = planned.bytes
        }
        values = change(values)
        WorkspaceModel.followWrite(of: self, at: planned.url)
    }

    /// Reverts all in-memory edits back to the last data read from or
    /// written to disk. Only tests call it: there is no Revert (#986).
    func discardChanges() throws {
        let decoded: Any = try JSONSerialization.jsonObject(with: lastSavedData)
        guard let dictionary = decoded as? [String: Any] else {
            throw CourseConfigurationError.notADictionary
        }
        values = dictionary
    }

    /// The settings as this copy last read or wrote the file; its own values
    /// when there is no such file content (a copy made in memory).
    var savedValues: [String: Any] {
        return CourseConfiguration.decodedDictionary(lastSavedData) ?? values
    }

    /// Where the course publishes as this copy last read or wrote the file,
    /// or nil when there is no such file content (a copy made in memory).
    var savedDeployDestinations: [DeployDestination]? {
        return savedCopy?.allDeployDestinations
    }

    /// The settings file as this copy last read or wrote it, to be read and
    /// never changed; nil when there is no such file content. The same object
    /// until `lastSavedData` changes.
    var savedCopy: CourseConfiguration? {
        let data: Data = lastSavedData
        if let decodedCopy, decodedCopy.data == data {
            return decodedCopy.copy
        }
        var copy: CourseConfiguration? = nil
        if let saved = CourseConfiguration.decodedDictionary(data) {
            copy = CourseConfiguration(values: saved, lastSavedData: data)
        }
        decodedCopy = (data: data, copy: copy)
        return copy
    }

    /// True when the in-memory values differ from what was last saved.
    ///
    /// Compared over EVERY top-level key, course-wide and per-section alike,
    /// and measured right in both directions (#364, #373); `SaveEnablesTests`
    /// pins it.
    var hasUnsavedChanges: Bool {
        guard let savedDecoded = try? JSONSerialization.jsonObject(with: lastSavedData) else {
            return true
        }
        guard let savedDictionary = savedDecoded as? [String: Any] else {
            return true
        }
        let current = values as NSDictionary
        let saved = savedDictionary as NSDictionary
        return !current.isEqual(to: saved as! [AnyHashable: Any])
    }

    // MARK: - Private helpers

    /// The JSON object in `data`, when it is a dictionary.
    static func decodedDictionary(_ data: Data) -> [String: Any]? {
        guard let decoded = try? JSONSerialization.jsonObject(with: data) else {
            return nil
        }
        return decoded as? [String: Any]
    }

    /// Whether two values from a decoded (or edited) configuration are the
    /// same JSON value — a missing key is only the same as a missing key.
    static func sameValue(_ first: Any?, _ second: Any?) -> Bool {
        guard let first else {
            return second == nil
        }
        guard let second else {
            return false
        }
        let firstWrapped: NSArray = [first]
        return firstWrapped.isEqual(to: [second])
    }

    /// One of `printPlaces`, or the fallback for anything else.
    private func printPlace(forKey key: String, fallback: String) -> String {
        let stored: String = stringValue(forKey: key)
        if CourseConfiguration.printPlaces.contains(stored) {
            return stored
        }
        return fallback
    }

    private func stringValue(forKey key: String) -> String {
        if let stored = values[key] as? String {
            return stored
        }
        return ""
    }

    /// A whole number, or nil when the key is absent or holds something that
    /// is not one. Unlike `intValue(forKey:fallback:)` this keeps the
    /// difference between "no answer" and a number, which is what a key
    /// whose absence MEANS something needs.
    private func optionalIntValue(forKey key: String) -> Int? {
        guard let stored = values[key] as? NSNumber else {
            return nil
        }
        let whole: Int = stored.intValue
        if Double(whole) != stored.doubleValue {
            return nil
        }
        return whole
    }

    private func intValue(forKey key: String, fallback: Int) -> Int {
        if let stored = values[key] as? NSNumber {
            return stored.intValue
        }
        return fallback
    }

    /// A real JSON boolean `true`, and nothing else — not `1`, not `1.0`,
    /// not `"true"`, not `TRUE`.
    ///
    /// `CFGetTypeID` is the discriminator, because Swift's own `is Bool` is
    /// not one: measured, an `NSNumber` holding 1 satisfies `is Bool` exactly
    /// as `kCFBooleanTrue` does.
    private func strictBoolValue(forKey key: String) -> Bool {
        guard let stored = values[key] else {
            return false
        }
        guard CFGetTypeID(stored as CFTypeRef) == CFBooleanGetTypeID() else {
            return false
        }
        return (stored as? NSNumber)?.boolValue == true
    }

    /// Whatever the file holds under `key`, or nil when it holds nothing.
    /// Read through `forKey:` so the file-formats contract's key count sees
    /// the key.
    private func storedValue(forKey key: String) -> Any? {
        return values[key]
    }

    private func boolValue(forKey key: String, fallback: Bool) -> Bool {
        if let stored = values[key] as? Bool {
            return stored
        }
        return fallback
    }

    private func stringListValue(forKey key: String) -> [String] {
        if let stored = values[key] as? [String] {
            return stored
        }
        return []
    }

    /// A top-level map, or an empty one when the key is absent or is not a
    /// map. Read through `forKey:` so the file-formats contract's key count
    /// sees the key (`color_schemes` was invisible to it until #373's plan).
    private func flatDictionary(forKey key: String) -> [String: Any] {
        if let stored = values[key] as? [String: Any] {
            return stored
        }
        return [:]
    }

    private func nestedDictionary(forKey key: String, childKey: String) -> [String: Any] {
        if let outer = values[key] as? [String: Any] {
            if let inner = outer[childKey] as? [String: Any] {
                return inner
            }
        }
        return [:]
    }

    private func setNestedValue(_ value: Any, forKey key: String, childKey: String, entryKey: String) {
        var outer: [String: Any] = [:]
        if let existing = values[key] as? [String: Any] {
            outer = existing
        }
        var inner: [String: Any] = [:]
        if let existingInner = outer[childKey] as? [String: Any] {
            inner = existingInner
        }
        inner[entryKey] = value
        outer[childKey] = inner
        values[key] = outer
    }
}

enum CourseConfigurationError: Error {
    case notADictionary
}
