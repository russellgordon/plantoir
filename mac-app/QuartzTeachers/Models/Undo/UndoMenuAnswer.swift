import Foundation

/// What Edit ▸ Undo or Edit ▸ Redo shows for the front window (#899 u7-13,
/// U7f): enabled or greyed, and its title. Computed OFF the main actor from
/// the list and the head step's own checks (`UndoMenuReading`), kept by
/// `UndoMenuState` and read by the menu without waiting (u7-14 wires the
/// menu). Apple's "Undo and redo": "If you provide undo and redo menu items,
/// you can modify the menu item labels to identify the result." Apple's
/// "Menus": "Show people when a menu item is unavailable. An unavailable menu
/// item often appears dimmed and doesn't respond to interactions."
///
/// The rules (`shared-rules.json` → `undo.menuAnswerCases`): nothing on the
/// list, a step this version cannot read, or a working folder that cannot be
/// reached is greyed plain "Undo" or "Redo" (ruling 10: "Do not name the step
/// or say why."); a step whose lease something else holds (u7-12), or whose
/// pages, settings or made folders were changed since (round 4 of
/// 2026-12-12: "Yes, greyed ... for every such Undo"), is greyed with its
/// title still naming the step; otherwise it is enabled and named
/// (`UndoMenuTitles`), with the course in brackets when the step is in
/// another course or window (ruling 11).
nonisolated struct UndoMenuAnswer: Equatable, Sendable {

    // MARK: - Stored properties

    let isEnabled: Bool

    let title: String

    /// The line under a greyed item saying why, set only when Plantoir
    /// knows beforehand that a deploy's web-host leg cannot be put back
    /// (#1071 D5); nil for every other answer.
    var reason: String? = nil

    // MARK: - Functions

    /// Greyed, and plain: "Undo" or "Redo", naming nothing.
    static func greyedPlain(_ direction: UndoDirection) -> UndoMenuAnswer {
        return UndoMenuAnswer(isEnabled: false, title: UndoMenuTitles.word(direction))
    }
}

/// Undo's and Redo's answers, judged together.
nonisolated struct UndoMenuAnswers: Equatable, Sendable {

    // MARK: - Stored properties

    let undo: UndoMenuAnswer

    let redo: UndoMenuAnswer

    // MARK: - Computed properties

    /// Both greyed and plain: what the menu shows before its first answer.
    static var nothingYet: UndoMenuAnswers {
        return UndoMenuAnswers(undo: UndoMenuAnswer.greyedPlain(.backward), redo: UndoMenuAnswer.greyedPlain(.forward))
    }
}

/// One direction's answer as judged off the main actor, before the course
/// is put in brackets (the review of u7-13, MEDIUM 1): the step's course and
/// working folder are kept, and whether to name the course is decided on the
/// main actor when the menu reads it, from the front window as it is then
/// (`shown(front:)`), so choosing another course, opening
/// another working folder or closing the last window is right at once. That
/// reads no files.
nonisolated struct UndoMenuJudgedAnswer: Equatable, Sendable {

    // MARK: - Stored properties

    let isEnabled: Bool

    /// "Undo " or "Redo " and the step's name, or plain.
    let title: String

    /// The step's course, when the title names the step; nil otherwise.
    let course: String?

    /// Whether the step names a working folder at all.
    let hasWorkingFolder: Bool

    /// The step's working folder's id.
    let workingFolderID: String?

    /// Where that folder is now (`UndoReach`), found off the main actor.
    let workingFolderPath: String?

    /// The number of the step judged, nil when there is none: the one step
    /// the move may act on (#899 u7-14c, MEDIUM 4).
    let seq: Int?

    /// The course as it is called once the step has moved (the review of
    /// u7-14, LOW 6): after Undo Rename Course its old code, after Undo New
    /// Course none (it is gone), otherwise `course`.
    let courseAfterTheMove: String?

    /// The step's section, when the title names the step and the step has
    /// one; nil otherwise (for its trail line, #899 M2).
    var section: Int? = nil

    /// The setting's key of a Settings change, for its trail line only
    /// (#899 M3, the review of M2, LOW); its title stays plain.
    var settingKey: String? = nil

    /// The step's action key, when the title names the step (#1071 D4a:
    /// a deploy's result is its section shown).
    var actionKey: String? = nil

    /// The line under the greyed item (#1071 D5), or nil.
    var reason: String? = nil

    /// Where the courses are that a Redo Remove Group would take out; empty
    /// for any other step. The menu greys it while one is open in Obsidian
    /// (`ReferenceGroupObsidianHold`).
    var groupCoursePaths: [String] = []

    /// Greyed because something could not be read or reached at that
    /// moment, which is not "nothing to undo" (#1240): the list is looked
    /// at once more (`UndoMenuReading.judgedAnswers(ofFolder:)`).
    var mayBeAFailedLook: Bool = false

    // MARK: - Computed properties

    /// This answer greyed, its title kept, with `reason` under it (#1071
    /// D7: a Redo Deploy whose website was changed after the Undo).
    func greyed(saying reason: String) -> UndoMenuJudgedAnswer {
        var greyed: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer(
            isEnabled: false, title: title, course: course,
            hasWorkingFolder: hasWorkingFolder, workingFolderID: workingFolderID, workingFolderPath: workingFolderPath,
            seq: seq, courseAfterTheMove: courseAfterTheMove
        )
        greyed.section = section
        greyed.settingKey = settingKey
        greyed.actionKey = actionKey
        greyed.reason = reason
        greyed.groupCoursePaths = groupCoursePaths
        return greyed
    }

    /// Greyed and plain; `mayBeAFailedLook` when something could not be read
    /// or reached just now (#1240).
    static func greyedPlain(_ direction: UndoDirection, mayBeAFailedLook: Bool = false) -> UndoMenuJudgedAnswer {
        return UndoMenuJudgedAnswer(
            isEnabled: false, title: UndoMenuTitles.word(direction), course: nil,
            hasWorkingFolder: false, workingFolderID: nil, workingFolderPath: nil, seq: nil,
            courseAfterTheMove: nil, mayBeAFailedLook: mayBeAFailedLook
        )
    }

    // MARK: - Functions

    /// Greyed or enabled, titled for `step`.
    static func titled(
        _ direction: UndoDirection,
        of step: UndoStep,
        isEnabled: Bool,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        classNoun: ClassNoun? = nil
    ) -> UndoMenuJudgedAnswer {
        // The course's own word, read only for a name that follows it.
        var noun: ClassNoun = ClassNoun.class
        if let classNoun {
            noun = classNoun
        } else if UndoMenuTitles.followsTheClassWord(step) {
            noun = UndoMenuTitles.classNoun(of: step, resolveRoot: resolveRoot)
        }
        guard let name = UndoMenuTitles.name(of: step, classNoun: noun) else {
            return UndoMenuJudgedAnswer(
                isEnabled: isEnabled, title: UndoMenuTitles.word(direction), course: nil,
                hasWorkingFolder: false, workingFolderID: nil, workingFolderPath: nil, seq: step.seq,
                courseAfterTheMove: nil, settingKey: settingKey(of: step)
            )
        }
        var path: String? = nil
        if let folder = step.workingFolder, let root = resolveRoot(folder) {
            path = FolderIdentity.canonicalPath(root.standardizedFileURL.path)
        }
        var titled: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer(
            isEnabled: isEnabled,
            title: UndoMenuTitles.word(direction) + " " + name,
            course: step.course,
            hasWorkingFolder: step.workingFolder != nil,
            workingFolderID: step.workingFolder?.id,
            workingFolderPath: path,
            seq: step.seq,
            courseAfterTheMove: courseAfter(direction, of: step),
            section: step.section,
            actionKey: step.action?.key
        )
        if direction == .forward && step.action?.key == "removeReferenceGroup",
           let folder = step.workingFolder, let root = resolveRoot(folder) {
            for op in step.ops where op.knownKind == .removeTree {
                if let coursePath = op.path {
                    titled.groupCoursePaths.append(root.appendingPathComponent(coursePath).path)
                }
            }
        }
        return titled
    }

    /// The key a Settings change sets (its `preference:<key>` op), or nil
    /// for any other step.
    static func settingKey(of step: UndoStep) -> String? {
        // `AppSettings.changeSettingAction`, read off the main actor.
        if step.action?.key != "changeSetting" {
            return nil
        }
        let prefix: String = "preference:"
        for op in step.ops where op.knownKind == .external {
            if let target = op.target, target.hasPrefix(prefix) {
                return String(target.dropFirst(prefix.count))
            }
        }
        return nil
    }

    /// The step's course as it is called after `direction`'s move: a course
    /// folder moved (Rename Course) is the folder's name at that end; a
    /// course folder made (New Course) is gone after Undo, one removed
    /// (Remove Course) is gone after Redo; any other step, its own course.
    static func courseAfter(_ direction: UndoDirection, of step: UndoStep) -> String? {
        guard let course = step.course else {
            return nil
        }
        let ownFolder: String = "courses/" + course
        for op in step.ops {
            if op.kind == UndoOpKind.move.rawValue, let from = op.from, let to = op.to {
                let fromCourse: String? = courseFolderName(from)
                let toCourse: String? = courseFolderName(to)
                if let fromCourse, let toCourse, toCourse.uppercased() == course.uppercased() {
                    if direction == .backward {
                        return fromCourse
                    }
                    return toCourse
                }
            }
            if op.path?.uppercased() == ownFolder.uppercased() {
                if op.kind == UndoOpKind.createTree.rawValue && direction == .backward {
                    return nil
                }
                if op.kind == UndoOpKind.removeTree.rawValue && direction == .forward {
                    return nil
                }
            }
        }
        return course
    }

    /// "ICS3U" for "courses/ICS3U"; nil for any other path.
    static func courseFolderName(_ path: String) -> String? {
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count == 2 && parts[0] == "courses" && !parts[1].isEmpty {
            return String(parts[1])
        }
        return nil
    }

    /// As the menu shows it with `front` in front, the one rule the app and
    /// the contract cases both run (the review of u7-10c, LOW 3): the front
    /// window's folder is the step's when the two paths are the same after
    /// `FolderIdentity.canonicalPath` (the step's when it was judged, off the
    /// main actor; the front's once per working folder, `UndoMenuFront.of`).
    func shown(front: UndoMenuFront) -> UndoMenuAnswer {
        var inFront: Bool = isTheCourse(front.courseCode)
        if inFront && hasWorkingFolder {
            if let frontPath = front.workingFolderPath, let workingFolderPath {
                inFront = frontPath == workingFolderPath
            } else {
                inFront = false
            }
        }
        return withTheCourse(namedWhen: !inFront)
    }

    func isTheCourse(_ frontCourse: String?) -> Bool {
        guard let course, let frontCourse else {
            return false
        }
        return course.uppercased() == frontCourse.uppercased()
    }

    /// " (ICS3U)" after the title when `named` and the title names a course.
    func withTheCourse(namedWhen named: Bool) -> UndoMenuAnswer {
        guard named, let course else {
            return UndoMenuAnswer(isEnabled: isEnabled, title: title, reason: reason)
        }
        return UndoMenuAnswer(isEnabled: isEnabled, title: title + " (" + course + ")", reason: reason)
    }
}

/// Undo's and Redo's judged answers.
nonisolated struct UndoMenuJudgedAnswers: Equatable, Sendable {

    // MARK: - Stored properties

    let undo: UndoMenuJudgedAnswer

    let redo: UndoMenuJudgedAnswer

    // MARK: - Computed properties

    static var nothingYet: UndoMenuJudgedAnswers {
        return UndoMenuJudgedAnswers(undo: UndoMenuJudgedAnswer.greyedPlain(.backward), redo: UndoMenuJudgedAnswer.greyedPlain(.forward))
    }

    // MARK: - Functions

    func shown(front: UndoMenuFront) -> UndoMenuAnswers {
        return UndoMenuAnswers(undo: undo.shown(front: front), redo: redo.shown(front: front))
    }
}

/// The answers judged for one front folder and the list they were judged
/// from, nil when the folder has none yet (#899 M2).
nonisolated struct UndoMenuFolderAnswer: Sendable {

    // MARK: - Stored properties

    let answers: UndoMenuJudgedAnswers

    let journal: UndoJournal?

    /// Something could not be read or reached at this look (#1240). A
    /// working folder with no list counts: an identifier that could not be
    /// read looks the same as none.
    let mayBeAFailedLook: Bool
}

/// What the front window shows, read on the main actor: its working folder's
/// id and the course selected in it (a section's course when a section is
/// selected). Both nil with no Plantoir window in front.
nonisolated struct UndoMenuFront: Equatable, Sendable {

    // MARK: - Stored properties

    /// The front window's working folder, as `FolderIdentity.canonicalPath`
    /// spells it.
    let workingFolderPath: String?

    let courseCode: String?

    // MARK: - Computed properties

    static var noWindow: UndoMenuFront {
        return UndoMenuFront(workingFolderPath: nil, courseCode: nil)
    }

    // MARK: - Functions

    /// The one way a front window's folder is spelled for the comparison:
    /// `WorkspaceModel` calls it once each time its working folder is set,
    /// so the menu reads no files when it opens, and the contract cases call
    /// it too.
    static func canonicalFolderPath(of folder: URL?) -> String? {
        guard let folder else {
            return nil
        }
        return FolderIdentity.canonicalPath(folder.standardizedFileURL.path)
    }
}

/// Every action key's title: the one table (`shared-rules.json` →
/// `undo.menuTitleCases`, each row's `words` saying which ruling gave it;
/// Round 20 named every step, so none is derived or parked). Russell's
/// standing rule (Q-T,
/// 2026-12-12): "Generally, the Undo command names the action the teacher
/// took."
nonisolated enum UndoMenuTitles {

    // MARK: - Stored properties

    /// One action key and the name after "Undo " or "Redo "; nil: plain.
    struct Entry: Equatable, Sendable {

        // MARK: - Stored properties

        let actionKey: String

        let name: String?
    }

    static let entries: [Entry] = [
        UndoMenuTitles.Entry(actionKey: "newCourse", name: "New Course"),
        UndoMenuTitles.Entry(actionKey: "installExampleCourse", name: "Install Example Course"),
        UndoMenuTitles.Entry(actionKey: "keepACopyForReference", name: "Keep a Copy for Reference"),
        UndoMenuTitles.Entry(actionKey: "importForReference", name: "Import for Reference"),
        UndoMenuTitles.Entry(actionKey: "replaceReferenceCourse", name: "Replace Reference Course"),
        UndoMenuTitles.Entry(actionKey: "newReferenceGroup", name: "New Group"),
        UndoMenuTitles.Entry(actionKey: "renameReferenceGroup", name: "Rename Group"),
        UndoMenuTitles.Entry(actionKey: "moveToReferenceGroup", name: "Move to Group"),
        UndoMenuTitles.Entry(actionKey: "removeReferenceGroup", name: "Remove Group"),
        UndoMenuTitles.Entry(actionKey: "startReferenceGroupsAgain", name: "Start the Groups Again"),
        UndoMenuTitles.Entry(actionKey: "addSection", name: "Add Section"),
        UndoMenuTitles.Entry(actionKey: "copyAPage", name: "Copy a Page"),
        UndoMenuTitles.Entry(actionKey: "renameUnitWord", name: "Rename Unit Word"),
        UndoMenuTitles.Entry(actionKey: "renameCourse", name: "Rename Course"),
        UndoMenuTitles.Entry(actionKey: "preview", name: "Preview"),
        UndoMenuTitles.Entry(actionKey: "changeSetting", name: nil),
        UndoMenuTitles.Entry(actionKey: "deleteBackup", name: "Delete Backup"),
        UndoMenuTitles.Entry(actionKey: "deleteArchive", name: "Delete Archive"),
        UndoMenuTitles.Entry(actionKey: "publishPages", name: "Publish Pages"),
        UndoMenuTitles.Entry(actionKey: "hidePages", name: "Hide Pages"),
        UndoMenuTitles.Entry(actionKey: "publishClassForADate", name: "Publish Class for a Date"),
        UndoMenuTitles.Entry(actionKey: "addNextClass", name: "Add Class"),
        UndoMenuTitles.Entry(actionKey: "addNextClassInANewUnit", name: "Add Class"),
        UndoMenuTitles.Entry(actionKey: "duplicateAsTheNextClass", name: "Add Class"),
        UndoMenuTitles.Entry(actionKey: "addClasses", name: "Add Classes"),
        UndoMenuTitles.Entry(actionKey: "duplicateClass", name: "Add Class"),
        UndoMenuTitles.Entry(actionKey: "reDateClasses", name: "Re-date Classes"),
        UndoMenuTitles.Entry(actionKey: "makeRoomForClasses", name: "Make Room for Classes"),
        UndoMenuTitles.Entry(actionKey: "rollOver", name: "Roll Over"),
        UndoMenuTitles.Entry(actionKey: "getReadyForTheStartOfTheYear", name: "Get Ready"),
        UndoMenuTitles.Entry(actionKey: "scheduleDeploy", name: "Schedule Deploy"),
        UndoMenuTitles.Entry(actionKey: "changeDeployTime", name: "Change Deploy Time"),
        UndoMenuTitles.Entry(actionKey: "cancelScheduledDeploy", name: "Remove Scheduled Deploy"),
        UndoMenuTitles.Entry(actionKey: "deploySection", name: "Deploy"),
        UndoMenuTitles.Entry(actionKey: "setSchoolYear", name: "Set School Year"),
        UndoMenuTitles.Entry(actionKey: "saveCourseSettings", name: "Save Course Settings"),
        UndoMenuTitles.Entry(actionKey: "restoreFromBackup", name: "Restore from Backup"),
        UndoMenuTitles.Entry(actionKey: "restoreSectionInTheAssistant", name: "Restore Section"),
        UndoMenuTitles.Entry(actionKey: "restoreFromArchive", name: "Restore from Archive"),
        UndoMenuTitles.Entry(actionKey: "removeCourse", name: "Remove Course"),
        UndoMenuTitles.Entry(actionKey: "removeSection", name: "Remove Section"),
        UndoMenuTitles.Entry(actionKey: "rememberTimetable", name: "Remember These Dates"),
        UndoMenuTitles.Entry(actionKey: "addCurriculumMentions", name: "Add Curriculum Connections"),
        UndoMenuTitles.Entry(actionKey: "writeHowITeach", name: "How I Teach Page"),
        UndoMenuTitles.Entry(actionKey: "startHowITeachPage", name: "How I Teach Page"),
        UndoMenuTitles.Entry(actionKey: "showTodaysClassOnTheFrontPage", name: "Show Today's Class"),
        UndoMenuTitles.Entry(actionKey: "notTodayOnTheFrontPage", name: "Keep Front Page"),
        UndoMenuTitles.Entry(actionKey: "answerTheLinksChecklist", name: "Publish Pages That Links Lead To"),
        UndoMenuTitles.Entry(actionKey: LinksChecklistAnswered.dismissActionKey, name: "Dismiss"),
        UndoMenuTitles.Entry(actionKey: "keepClassesDatedLater", name: "Keep Later Classes"),
        UndoMenuTitles.Entry(actionKey: "addFolder", name: "Add Folder"),
        UndoMenuTitles.Entry(actionKey: "renameFolder", name: "Rename Folder"),
        UndoMenuTitles.Entry(actionKey: "addFigureAddOns", name: "Add Figure Add-Ons"),
        UndoMenuTitles.Entry(actionKey: "repairSiteHealth", name: "Repair")
    ]

    // MARK: - Functions

    /// "Undo" or "Redo".
    static func word(_ direction: UndoDirection) -> String {
        if direction == .backward {
            return "Undo"
        }
        return "Redo"
    }

    /// The row for an action key; nil for a key the table does not hold.
    static func entry(forActionKey actionKey: String) -> Entry? {
        for entry in entries where entry.actionKey == actionKey {
            return entry
        }
        return nil
    }

    /// The name after "Undo " for a step; nil: plain. One section put back
    /// from a backup shares the whole restore's key and its name, with no
    /// count (Round 20, 2026-12-16). Every name with Class or Classes in it
    /// follows the course's own word (Round 20 number 3: "Undo Add
    /// Meeting"), as the command the teacher chose does.
    static func name(of step: UndoStep, classNoun: ClassNoun) -> String? {
        guard let actionKey = step.action?.key else {
            return nil
        }
        guard let name = entry(forActionKey: actionKey)?.name else {
            return nil
        }
        if classNoun == .meeting {
            let plural: String = name.replacingOccurrences(of: "Classes", with: "Meetings")
            return plural.replacingOccurrences(of: "Class", with: "Meeting")
        }
        return name
    }

    /// Whether the step's name follows the course's class word, so the
    /// course's settings are read for it.
    static func followsTheClassWord(_ step: UndoStep) -> Bool {
        guard let actionKey = step.action?.key, let name = entry(forActionKey: actionKey)?.name else {
            return false
        }
        return name.contains("Class")
    }

    /// The course's own class word, from its `course_config.json`
    /// (`class_noun`); class when the course or its settings cannot be read.
    static func classNoun(of step: UndoStep, resolveRoot: (UndoWorkingFolder) -> URL?) -> ClassNoun {
        guard let folder = step.workingFolder, let course = step.course, let root = resolveRoot(folder) else {
            return ClassNoun.class
        }
        let settings: URL = root
            .appendingPathComponent("courses", isDirectory: true)
            .appendingPathComponent(course, isDirectory: true)
            .appendingPathComponent("course_config.json", isDirectory: false)
        guard let data = try? Data(contentsOf: settings),
              let object = try? JSONSerialization.jsonObject(with: data),
              let dictionary = object as? [String: Any] else {
            return ClassNoun.class
        }
        return ClassNoun.reading(dictionary["class_noun"] as? String)
    }

    /// The step's title as the front window's menu shows it: "Undo " and its
    /// name, then " (ICS3U)" when the step is in another course or window
    /// (ruling 11); plain "Undo" for a step with no name. The one rule is
    /// `UndoMenuJudgedAnswer`'s.
    static func title(_ direction: UndoDirection, of step: UndoStep, front: UndoMenuFront, classNoun: ClassNoun = ClassNoun.class) -> String {
        let judged: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(
            direction, of: step, isEnabled: true, resolveRoot: { (_: UndoWorkingFolder) -> URL? in nil },
            classNoun: classNoun
        )
        return judged.shown(front: front).title
    }
}

/// The answer's computation: off the main actor, reading the list and the
/// head step's files, writing nothing (`UndoCheck.plan` with nothing taken
/// in, as an Undo judges at its step 2). The choose-time refusal of ruling 13
/// stays underneath, for an edit made between the last answer and the choice.
nonisolated enum UndoMenuReading {

    // MARK: - Stored properties

    /// What the move would find now, judged without moving.
    enum Judged: Equatable, Sendable {
        case goesAhead
        /// The move would answer "not available": greyed, plain.
        case notAvailable
        /// The working folder, or a zip or course the move needs, could not
        /// be reached or read just now: greyed, plain, and looked at once
        /// more (#1240).
        case cannotTellNow
        /// The move would refuse it as changed since: greyed, titled.
        case changedSince
    }

    /// Posted, from any thread, when a hold of the list's lock wrote a line:
    /// a refresh point of the Edit menu's answer (`UndoMenuState`).
    static let listChanged: Notification.Name = Notification.Name("PlantoirUndoListChanged")

    /// Posted when a window's working folder changes (another folder opened
    /// in it): a refresh point, since the menu reads the front folder's own
    /// list (#899 M2).
    static let frontFolderChanged: Notification.Name = Notification.Name("PlantoirUndoFrontFolderChanged")

    /// Posted when this Mac's connection to the internet changes: a refresh
    /// point, since a deploy's Undo is greyed while there is none (#1071 D5).
    static let networkChanged: Notification.Name = Notification.Name("PlantoirUndoNetworkChanged")

    /// Posted when a window's folder's drive is found gone, or back: a
    /// refresh point, since a folder that cannot be reached greys both items
    /// (#1068, ruling 225.5).
    static let folderDriveChanged: Notification.Name = Notification.Name("PlantoirUndoFolderDriveChanged")

    /// A test sees, at each computation, whether it ran on the main thread.
    static let computedHookSeam: UndoSeam<(@Sendable (_ onTheMainThread: Bool) -> Void)?> = UndoSeam(nil)

    // MARK: - Computed properties

    /// `computedHookSeam`'s value, read and written under its lock.
    static var computedHook: (@Sendable (_ onTheMainThread: Bool) -> Void)? {
        get {
            return computedHookSeam.value
        }
        set {
            computedHookSeam.value = newValue
        }
    }

    // MARK: - Functions

    /// Posts `frontFolderChanged`.
    static func postFrontFolderChanged() {
        NotificationCenter.default.post(name: UndoMenuReading.frontFolderChanged, object: nil)
    }

    /// Posts `folderDriveChanged`.
    static func postFolderDriveChanged() {
        NotificationCenter.default.post(name: UndoMenuReading.folderDriveChanged, object: nil)
    }

    /// Posts `listChanged`.
    static func postListChanged() {
        NotificationCenter.default.post(name: UndoMenuReading.listChanged, object: nil)
    }

    /// Both answers, computed on a thread of their own while the caller
    /// awaits them.
    @concurrent
    static func answers(
        journal: UndoJournal,
        inThisCopy: UndoHoldsInThisCopy,
        front: UndoMenuFront,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces(),
        deployFacts: UndoDeployFacts = UndoDeployFacts.live
    ) async -> UndoMenuAnswers {
        return judgeBoth(
            journal: journal, inThisCopy: inThisCopy, resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        ).shown(front: front)
    }

    /// Both answers judged, the course not yet put in brackets: the menu
    /// decides that when it reads them (`UndoMenuState.answers`).
    @concurrent
    static func judgedAnswers(
        journal: UndoJournal,
        inThisCopy: UndoHoldsInThisCopy,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces(),
        deployFacts: UndoDeployFacts = UndoDeployFacts.live
    ) async -> UndoMenuJudgedAnswers {
        return judgeBoth(
            journal: journal, inThisCopy: inThisCopy, resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        )
    }

    /// Both answers for the folder at `folderPath` (nil: no folder window),
    /// judged from that folder's own list (#899 M2), and the list judged;
    /// a folder with no list yet answers greyed and plain.
    ///
    /// A look that may have failed is not "nothing to undo" (#1240): the
    /// list is looked at once more, at once, and that answer stands, never a
    /// loop and never a wait. The Edit menu opening looks again.
    @concurrent
    static func judgedAnswers(
        ofFolder folderPath: String?,
        listOfFolder: @escaping @Sendable (_ folderPath: String?) -> UndoJournal?,
        inThisCopy: UndoHoldsInThisCopy,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces(),
        deployFacts: UndoDeployFacts = UndoDeployFacts.live
    ) async -> UndoMenuFolderAnswer {
        let firstLook: UndoMenuFolderAnswer = lookAtTheList(
            ofFolder: folderPath, listOfFolder: listOfFolder, inThisCopy: inThisCopy,
            resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        )
        if !firstLook.mayBeAFailedLook {
            return firstLook
        }
        return lookAtTheList(
            ofFolder: folderPath, listOfFolder: listOfFolder, inThisCopy: inThisCopy,
            resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        )
    }

    /// One look at the folder's list: the list found, and both answers.
    private static func lookAtTheList(
        ofFolder folderPath: String?,
        listOfFolder: (_ folderPath: String?) -> UndoJournal?,
        inThisCopy: UndoHoldsInThisCopy,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces,
        deployFacts: UndoDeployFacts
    ) -> UndoMenuFolderAnswer {
        guard let journal = listOfFolder(folderPath) else {
            return UndoMenuFolderAnswer(
                answers: UndoMenuJudgedAnswers.nothingYet, journal: nil, mayBeAFailedLook: folderPath != nil
            )
        }
        let answers: UndoMenuJudgedAnswers = judgeBoth(
            journal: journal, inThisCopy: inThisCopy, resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        )
        return UndoMenuFolderAnswer(
            answers: answers, journal: journal,
            mayBeAFailedLook: answers.undo.mayBeAFailedLook || answers.redo.mayBeAFailedLook
        )
    }

    private static func judgeBoth(
        journal: UndoJournal,
        inThisCopy: UndoHoldsInThisCopy,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces,
        deployFacts: UndoDeployFacts
    ) -> UndoMenuJudgedAnswers {
        computedHook?(Thread.isMainThread)
        let undo: UndoMenuJudgedAnswer = answer(
            .backward, journal: journal, inThisCopy: inThisCopy, resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        )
        let redo: UndoMenuJudgedAnswer = answer(
            .forward, journal: journal, inThisCopy: inThisCopy, resolveRoot: resolveRoot, places: places, deployFacts: deployFacts
        )
        return UndoMenuJudgedAnswers(undo: undo, redo: redo)
    }

    /// One direction's answer, the course not yet put in brackets.
    static func answer(
        _ direction: UndoDirection,
        journal: UndoJournal,
        inThisCopy: UndoHoldsInThisCopy,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces,
        deployFacts: UndoDeployFacts = UndoDeployFacts.live
    ) -> UndoMenuJudgedAnswer {
        let availability: UndoAvailability = journal.availability(direction, inThisCopy: inThisCopy, resolveRoot: resolveRoot)
        switch availability {
        case .nothing, .anotherChangeIsUnderWay:
            return UndoMenuJudgedAnswer.greyedPlain(direction)
        case .notReadable:
            // The list could not be read, or holds a step this version
            // cannot read: the two are not told apart here.
            return UndoMenuJudgedAnswer.greyedPlain(direction, mayBeAFailedLook: true)
        case .heldElsewhere(let record):
            return UndoMenuJudgedAnswer.titled(direction, of: record.step, isEnabled: false, resolveRoot: resolveRoot)
        case .step(let record):
            let judged: Judged = judge(record.step, direction: direction, journal: journal, resolveRoot: resolveRoot, places: places)
            switch judged {
            case .notAvailable:
                return UndoMenuJudgedAnswer.greyedPlain(direction)
            case .cannotTellNow:
                return UndoMenuJudgedAnswer.greyedPlain(direction, mayBeAFailedLook: true)
            case .changedSince:
                return UndoMenuJudgedAnswer.titled(direction, of: record.step, isEnabled: false, resolveRoot: resolveRoot)
            case .goesAhead:
                // Known beforehand (#1071 D5): a deploy's web-host leg that
                // cannot be put back greys it, titled, with its line.
                if let reason = UndoDeployGreying.reason(of: record.step, direction: direction, facts: deployFacts) {
                    var greyed: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(
                        direction, of: record.step, isEnabled: false, resolveRoot: resolveRoot
                    )
                    greyed.reason = reason
                    return greyed
                }
                return UndoMenuJudgedAnswer.titled(direction, of: record.step, isEnabled: true, resolveRoot: resolveRoot)
            }
        }
    }

    /// The move's own checks, in its order, writing nothing
    /// (`UndoJournal.move`, steps 1 to 2).
    static func judge(
        _ step: UndoStep,
        direction: UndoDirection,
        journal: UndoJournal,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces
    ) -> Judged {
        guard let root = UndoCheck.root(of: step, resolveRoot: resolveRoot) else {
            return .cannotTellNow
        }
        if !UndoMaintainers.canRun(step.ops) {
            return .notAvailable
        }
        // A folder held by a zip: its zip judged by identity alone, as the
        // move does before it unzips; a folder the move would make from its
        // zip is judged by the move itself, after the unzip.
        var makesFromAZip: Bool = false
        for op in step.ops where op.heldBy != nil {
            let zipNow: String? = UndoHeldByZip.zipNow(of: op, in: step, direction: direction)
            let zipAnswer: UndoHeldByAnswer = UndoHeldByZip.answer(for: op, root: root, zipNow: zipNow)
            if zipAnswer == .cannotTellNow {
                return .cannotTellNow
            }
            if zipAnswer != .available {
                return .notAvailable
            }
            if UndoHeldByZip.makesFromTheZip(op, direction: direction) {
                makesFromAZip = true
            }
        }
        switch UndoReplaceContents.answer(step, direction: direction, root: root) {
        case .available:
            break
        case .notAvailable:
            return .notAvailable
        case .cannotTellNow:
            return .cannotTellNow
        }
        if makesFromAZip {
            return .goesAhead
        }
        let plan: UndoPlan = UndoCheck.plan(
            step.ops, direction: direction, root: root, journal: journal, places: places,
            keptOriginal: UndoRecovery.keptOriginal(of: step, root: root),
            leavesApart: true,
            ownSeq: step.seq
        )
        guard case .refused(let refusal) = plan else {
            // A website kept on this computer that is gone cannot be sent
            // again (#669, `githubPages.undoDeploy.greyedWhenTheKeptCopyIsGone`).
            if UndoKeptWebsiteCheck.aKeptWebsiteIsGone(step, direction: direction, root: root) {
                return .changedSince
            }
            return .goesAhead
        }
        if case .changedSince = refusal {
            return .changedSince
        }
        if refusal == .notReadable {
            return .notAvailable
        }
        // A file in use, one that cannot be read just now, or content the
        // list no longer holds: offered, and the move says so when chosen.
        return .goesAhead
    }
}
