import Foundation

/// Who made a backup — the first thing a teacher looking at five of them
/// needs to know.
///
/// This rides in the file's NAME rather than in a note beside it: a sidecar
/// file can fall out of step with the zip it describes, or be lost when the
/// zip is moved, and then the record is worse than none at all. In the name,
/// the zip stays the whole record.
enum BackupMaker: Hashable {

    /// The teacher asked for it — by pressing Back Up, or by doing something
    /// (adding a class, say) that saves a copy on their behalf.
    case teacher

    /// Plantoir's assistant made it, before the first change of one
    /// conversation about this section.
    case assistant(sectionNumber: Int)

    /// The Section or Classes menu made it, before one change it made to
    /// this section (#457 batch B) — Publish Pages…, Hide Pages… and the rest
    /// of the assistant's functions, run from the menu. One per change, so
    /// the menus clear up after themselves the way the assistant does: their
    /// five most recent of a course are kept, counted apart from the
    /// assistant's. `inMenu` is the menu the item is in
    /// (`SubjectMenuLayout`, #990, Russell's ruling "name the real menu"):
    /// a Section copy is named `_menu-section<N>`, as every menu copy was
    /// until #990, and a Classes copy `_classes-section<N>`. The menu has no
    /// default: a caller that forgets to name it does not compile.
    case menu(sectionNumber: Int, inMenu: SubjectMenuLayout.Menu)

    // MARK: - Computed properties

    /// What this adds to a backup's file name. A teacher's backup adds
    /// NOTHING, which is what keeps every backup ever made — all of them
    /// theirs — readable by the parser below. `nonisolated` so the backup
    /// door, which runs off the main actor, reads it from the occasion
    /// (785b-4); its value is unchanged.
    nonisolated var nameSuffix: String {
        switch self {
        case .teacher:
            return ""
        case .assistant(let sectionNumber):
            return "_assistant-section\(sectionNumber)"
        case .menu(let sectionNumber, let inMenu):
            return "_" + BackupMaker.namePrefix(of: inMenu) + "\(sectionNumber)"
        }
    }

    /// The end of the sentence a teacher reads in the Backups list. `noun`
    /// is what the backup's course calls its class pages, so a menu copy
    /// names the menu by the title that course's menu bar gives it
    /// (Meetings in a club, #990).
    func description(noun: ClassNoun) -> String {
        switch self {
        case .teacher:
            return "made by you"
        case .assistant(let sectionNumber):
            return "before an assistant chat about Section \(sectionNumber)"
        case .menu(let sectionNumber, let inMenu):
            return "before a change from the \(SubjectMenuLayout.title(of: inMenu, noun: noun)) menu to Section \(sectionNumber)"
        }
    }

    // MARK: - Functions

    /// Reads the "assistant-section3" piece of a backup's name. Returns nil
    /// for anything else, so an unrecognised piece makes the whole name
    /// unrecognised rather than quietly reading as a teacher's own backup.
    nonisolated static func reading(_ piece: String) -> BackupMaker? {
        let assistantPrefix: String = "assistant-section"
        if piece.hasPrefix(assistantPrefix) {
            if let sectionNumber = Int(piece.dropFirst(assistantPrefix.count)) {
                return .assistant(sectionNumber: sectionNumber)
            }
        }
        for inMenu in SubjectMenuLayout.Menu.allCases {
            let menuPrefix: String = namePrefix(of: inMenu)
            if piece.hasPrefix(menuPrefix) {
                if let sectionNumber = Int(piece.dropFirst(menuPrefix.count)) {
                    return .menu(sectionNumber: sectionNumber, inMenu: inMenu)
                }
            }
        }
        return nil
    }

    /// The piece of the name before the section number for a menu's copy:
    /// "menu-section" for Section (every menu copy before #990 reads as
    /// Section's, which is what it was written with) and "classes-section"
    /// for Classes (`course-management.json` → `zipNames`).
    nonisolated static func namePrefix(of inMenu: SubjectMenuLayout.Menu) -> String {
        switch inMenu {
        case .section:
            return "menu-section"
        case .classes:
            return "classes-section"
        }
    }
}

/// Why a copy of a course is being saved: said by every caller of the
/// backup door (`CourseArchiver.backUpCourse` and `backingUp`), which has
/// no default, so a caller that forgets does not compile (#785, 785b-4).
///
/// Russell's ruling on #785 (2026-11-13): only the copy a teacher saves by
/// pressing Back Up stays whole; every copy Plantoir saves on its own is
/// made small. Nothing a teacher sees tells the two apart (ANSWERS,
/// 2026-12-06): a copy saved before an action is named, listed and
/// described exactly as a pressed Back Up is, so both have `.teacher` as
/// their maker.
nonisolated enum BackupOccasion: Hashable, Sendable {

    /// The teacher pressed Back Up (`WorkspaceModel.backUp(_:)`, the one
    /// caller that says so).
    case teacherPressedBackUp

    /// Plantoir, before an action: getting a course ready for a new year,
    /// renaming the word for a unit, replacing a reference course, Copy a
    /// Page. One case for all four: nothing differs between them.
    case beforeAnAction

    /// The assistant, before the first change of one conversation about
    /// this section.
    case assistant(sectionNumber: Int)

    /// A menu, before one change it makes to this section.
    case menu(sectionNumber: Int, inMenu: SubjectMenuLayout.Menu)

    // MARK: - Computed properties

    /// Who the copy is named for. The only way a maker is chosen for a new
    /// copy, so its name, its words in Backups and its pruning come from
    /// one place and cannot disagree with why it was made.
    var maker: BackupMaker {
        switch self {
        case .teacherPressedBackUp:
            return .teacher
        case .beforeAnAction:
            return .teacher
        case .assistant(let sectionNumber):
            return .assistant(sectionNumber: sectionNumber)
        case .menu(let sectionNumber, let inMenu):
            return .menu(sectionNumber: sectionNumber, inMenu: inMenu)
        }
    }

    /// Whether Plantoir saved the copy on its own, rather than the teacher
    /// pressing Back Up. Only such a copy makes room for itself under the
    /// limit on what backups use (#1063).
    var isPlantoirsOwn: Bool {
        switch self {
        case .teacherPressedBackUp:
            return false
        case .beforeAnAction, .assistant, .menu:
            return true
        }
    }

    /// Whether the copy keeps each Media file once, in the working folder's
    /// shared store (#785, Russell's ruling 2026-11-13): every copy Plantoir
    /// saves on its own does; a Back Up the teacher pressed is a whole zip
    /// that can be carried anywhere. Read by the backup door alone
    /// (`CourseArchiver.backingUp`).
    var keepsPicturesOnce: Bool {
        switch self {
        case .teacherPressedBackUp:
            return false
        case .beforeAnAction:
            return true
        case .assistant:
            return true
        case .menu:
            return true
        }
    }
}

/// A saved copy of a whole course, made on purpose before risky editing —
/// handing a pile of pages to an LLM, say — so there is always a way back.
///
/// Backups live beside the archives in `courses/_backups/<CODE>/`, told
/// apart by name: a backup is `<CODE>_backup_<timestamp>.zip`, an archive
/// is `<CODE>_<timestamp>.zip`, and the setup wizard's automatic zips are
/// `<timestamp>.zip` alone. Each parser accepts only its own form, so the
/// three kinds can never appear in each other's lists.
///
/// One backup carries more than its date: the assistant's own are named
/// `<CODE>_backup_<timestamp>_assistant-section<N>.zip`, so a teacher can
/// see which copies Plantoir made and what each one was for. A name without
/// that ending is one of the teacher's own — which is exactly what every
/// backup made before this existed is.
struct BackupItem: Identifiable, Hashable {

    // MARK: - Stored properties

    /// The course this is a copy of.
    let courseCode: String

    /// When the copy was made.
    let backedUpAt: Date

    /// Where the zip is, so it can be restored, revealed, or deleted.
    let fileURL: URL

    /// Who made it: the teacher, or the assistant before a conversation
    /// changed anything.
    let maker: BackupMaker

    // MARK: - Computed properties

    var id: String {
        return fileURL.path
    }

    var title: String {
        return courseCode
    }

    /// Whether this is a small backup (its Media pictures kept once, in the
    /// store, rather than in the zip). Read from the file's own name by the
    /// store's rule, so it cannot disagree with the file. Read by code only:
    /// nothing a teacher sees changes with it (THE MODEL, line 1).
    nonisolated var isSmall: Bool {
        return SharedMediaStore.isSmallBackupName(fileURL.lastPathComponent)
    }

    /// "11 August 2026 at 10:15 PM" — the moment alone, with the time,
    /// because a careful teacher may make several backups in one evening.
    nonisolated var whenDescription: String {
        let formatter: DateFormatter = DateFormatter()
        formatter.dateStyle = .long
        formatter.timeStyle = .short
        return formatter.string(from: backedUpAt)
    }

    /// "Backed up 11 August 2026 at 10:15 PM · made by you", or
    /// "Backed up 11 August 2026 at 10:15 PM · before an assistant chat
    /// about Section 1" — because choosing between five copies of the same
    /// course is a choice about what each one was FOR.
    func subtitle(noun: ClassNoun) -> String {
        return "Backed up \(whenDescription) · \(maker.description(noun: noun))"
    }

    /// The label of the pane's row, and the heading of All Backups' column.
    nonisolated static let keptLabel: String = "Kept"

    /// How long this copy stays, in full, for its own pane
    /// (`backups.howLongItStays.inThePane`). It differs by who made it: a
    /// teacher deciding whether to delete a copy needs THAT copy's answer.
    var keptDescription: String {
        switch maker {
        case .teacher:
            return "Until you delete it"
        case .assistant, .menu:
            return "Until there are five newer ones, or backups reach their space limit"
        }
    }

    /// The same, short enough for All Backups' column
    /// (`backups.howLongItStays.inAllBackups`).
    var keptInBrief: String {
        switch maker {
        case .teacher:
            return "Until you delete it"
        case .assistant, .menu:
            return "Until newer ones replace it"
        }
    }

    /// A different mark for each kind of maker, so they can be told apart
    /// down a list without reading a word.
    var symbolName: String {
        switch maker {
        case .teacher:
            return "clock.arrow.circlepath"
        case .assistant:
            return "sparkles"
        case .menu:
            return "filemenu.and.selection"
        }
    }

    // MARK: - Functions

    /// What its pane says, as rows (ruling 200): when it was made, who or
    /// what made it, and how long it stays. `noun` is what the course calls
    /// its class pages: a club's menus are Section and Meetings (#990).
    func paneRows(noun: ClassNoun) -> [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = [FactsQuestionRow(label: "Backed up", value: whenDescription)]
        if maker == .teacher {
            rows.append(FactsQuestionRow(label: "Made by", value: "You"))
        } else {
            let madeWhen: String = maker.description(noun: noun)
            rows.append(FactsQuestionRow(label: "Made", value: madeWhen.prefix(1).uppercased() + madeWhen.dropFirst()))
        }
        rows.append(FactsQuestionRow(label: BackupItem.keptLabel, value: keptDescription))
        return rows
    }

    /// A backup's file name as every sentence that names it shows it: a
    /// small backup's name without `SharedMediaStore.smallBackupEnding`,
    /// which is exactly the name its whole twin has and the name every such
    /// sentence has always shown; any other name unchanged. The one place
    /// the ending is taken off (THE MODEL, lines 1 and 4). The trail keeps
    /// the real file name, because support needs the file on disk
    /// (785b-5a-2).
    nonisolated static func nameAsShown(_ fileName: String) -> String {
        if !SharedMediaStore.isSmallBackupName(fileName) {
            return fileName
        }
        let ending: String = SharedMediaStore.smallBackupEnding + ".zip"
        return String(fileName.dropLast(ending.count)) + ".zip"
    }

    /// Reads a backup's name: `<CODE>_backup_<timestamp>.zip` for one the
    /// teacher made, and `<CODE>_backup_<timestamp>_assistant-section<N>.zip`
    /// for one the assistant made. Returns nil for anything else — archives
    /// and the wizard's automatic zips included.
    ///
    /// A small backup's name is read as its whole twin's (`nameAsShown`),
    /// so it lists, sorts and prunes exactly as that backup would
    /// (785b-5a-1).
    nonisolated static func from(fileURL: URL, courseCode: String) -> BackupItem? {
        if fileURL.pathExtension.lowercased() != "zip" {
            return nil
        }
        let shownFileName: String = BackupItem.nameAsShown(fileURL.lastPathComponent)
        let name: String = (shownFileName as NSString).deletingPathExtension
        let expectedPrefix: String = "\(courseCode)_backup_"
        if !name.hasPrefix(expectedPrefix) {
            return nil
        }

        // What is left is "2026-08-11_221530", possibly followed by one more
        // underscore-separated piece saying who made it. The timestamp holds
        // an underscore of its own, so it is the first two pieces.
        let remainder: String = String(name.dropFirst(expectedPrefix.count))
        let pieces: [String] = remainder.components(separatedBy: "_")
        if pieces.count < 2 || pieces.count > 3 {
            return nil
        }
        // A second copy saved within the same second carries `-2` after its
        // time (`CourseArchiver.unusedBackupName`, #457 batch B): read past
        // it, and nothing else.
        var timePiece: String = pieces[1]
        if let dash = timePiece.firstIndex(of: "-") {
            let counter: String = String(timePiece[timePiece.index(after: dash)...])
            guard let number = Int(counter), number >= 2 else {
                return nil
            }
            timePiece = String(timePiece[..<dash])
        }
        let stamp: String = pieces[0] + "_" + timePiece
        guard let backedUpAt = ArchiveStamp.moment(from: stamp) else {
            return nil
        }

        var maker: BackupMaker = .teacher
        if pieces.count == 3 {
            guard let namedMaker = BackupMaker.reading(pieces[2]) else {
                return nil
            }
            maker = namedMaker
        }

        return BackupItem(
            courseCode: courseCode,
            backedUpAt: backedUpAt,
            fileURL: fileURL,
            maker: maker
        )
    }
}

/// What `BackupSpaceKeeper.heldPaths` asks about.
nonisolated extension BackupItem: StampedBackup {

    // MARK: - Computed properties

    var isTheAssistants: Bool {
        if case .assistant = maker {
            return true
        }
        return false
    }
}
