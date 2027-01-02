import SwiftUI

/// One stop of a change that could not be saved, with nothing changed, as the
/// system's alert says it over the sheet the change was asked from (rulings
/// 219.1 and 221.1): the title, short paragraphs, the way out and Try Again.
/// The words are the model's (`SaveThatStopped`, `BackupStopped`, `RollOverLastStep.Stop`).
/// A change only some of which was made says that instead, with Not Now, Put
/// Everything Back and Finish (`ChangeLeftPartWay`, drawings 25b and 26b); a
/// publish or a hide says it in the sheet itself (`ChangeLeftPartWayStep`).
/// A front page that could not follow a change that was made says which class
/// it still shows (`FrontPageStillShows`, ruling 222.3); at Deploy with Cancel.
/// A page another program changed at the same moment is said here too, with
/// Show in Finder and OK (`AnotherProgramChangedAPage`). The working folder
/// being away is said here as well, over a sheet or on the window itself
/// (`FolderThatIsAway`), with OK alone when it was moved. So are a course's
/// materials that could not be copied, or put back after an Undo (#1257).
///
/// Made at the moment of the stop: two stops with the same words are two
/// alerts, told apart by `id`.
struct StoppedChange: Identifiable, Equatable {

    // MARK: - Stored properties

    let id: UUID = UUID()
    let title: String
    let paragraphs: [String]

    /// Cancel, Done after Roll Over, or Not Now. It closes the sheet as well,
    /// but for Rename of the unit word (ruling 225.3).
    let leaveButton: String

    /// Try Again, or Finish: the default. Empty when there is only OK.
    let tryAgainButton: String

    /// The change only some of which was made, which has a third button.
    var leftPartWay: ChangeLeftPartWay?

    /// The front page that could not follow a change that WAS made: Done
    /// leaves the change's answer to be read, and Try Again is the front
    /// page's alone.
    var frontPage: FrontPageStillShows?

    /// A deploy waits for that front page: Cancel in place of Done, and the
    /// sheet goes with it (ruling 227.2).
    var holdsTheDeploy: Bool = false

    /// The page another program changed: nothing stopped, and there is
    /// nothing to try again.
    var anotherProgram: AnotherProgramChangedAPage?

    // MARK: - Computed properties

    /// Whether the sheet goes with the alert. It stays for one page published
    /// or hidden, and for a front page left behind, whose sheet has its own
    /// answer to read, but not at Deploy, which has none.
    var closesItsSheet: Bool {
        if frontPage != nil {
            return holdsTheDeploy
        }
        guard let anotherProgram else {
            return true
        }
        return anotherProgram.moment == .afterAButton
    }

    // MARK: - Initializer

    /// A change of several pages, or another change still being made.
    init(_ stopped: SaveThatStopped) {
        title = stopped.title
        paragraphs = stopped.paragraphsUnderTheTitle
        leaveButton = SaveThatStopped.Wording.cancelButton
        tryAgainButton = SaveThatStopped.Wording.tryAgainButton
    }

    /// The backup saved first could not be saved, so nothing was changed. The
    /// title says so already.
    init(_ stopped: BackupStopped) {
        title = stopped.title
        paragraphs = [stopped.sentence]
        leaveButton = BackupStopped.Wording.cancelButton
        tryAgainButton = BackupStopped.Wording.tryAgainButton
    }

    /// Only some of the change was made, and it could not be put back.
    init(_ change: ChangeLeftPartWay) {
        if let kept = change.anotherProgramsVersion {
            self.init(kept)
            return
        }
        if change.wasPutBackElsewhere {
            self.init(change.notMade)
            return
        }
        self.init(leftPartWay: change)
    }

    /// Another program changed a page at the same moment.
    init(_ another: AnotherProgramChangedAPage) {
        title = another.title
        paragraphs = another.paragraphsUnderTheTitle
        leaveButton = AnotherProgramChangedAPage.Wording.okButton
        tryAgainButton = ""
        anotherProgram = another
    }

    private init(leftPartWay change: ChangeLeftPartWay) {
        title = change.title
        paragraphs = change.paragraphsUnderTheTitle
        leaveButton = ChangeLeftPartWay.Wording.notNowButton
        tryAgainButton = ChangeLeftPartWay.Wording.finishButton
        leftPartWay = change
    }

    /// The change was made, and the front page is behind.
    init(_ behind: FrontPageStillShows) {
        title = behind.title
        paragraphs = behind.paragraphsUnderTheTitle
        leaveButton = FrontPageStillShows.Wording.doneButton
        tryAgainButton = FrontPageStillShows.Wording.tryAgainButton
        frontPage = behind
    }

    /// The classes unticked at Deploy are hidden, the front page is behind,
    /// and nothing is deployed yet (`whenItCannotFollow.atDeploy`).
    init(holdingTheDeploy behind: FrontPageStillShows) {
        title = behind.title
        paragraphs = behind.paragraphsUnderTheTitle
        leaveButton = FrontPageStillShows.Wording.cancelButton
        tryAgainButton = FrontPageStillShows.Wording.tryAgainButton
        frontPage = behind
        holdsTheDeploy = true
    }

    /// Roll Over, at the record or the page that stopped it.
    init(rollOver stop: RollOverLastStep.Stop, course: String, section: Int, noun: ClassNoun) {
        title = AssistWording.rollOverStoppedTitle(course: course, section: String(section))
        paragraphs = stop.paragraphs(noun: noun)
        leaveButton = AssistWording.rollOverDoneButton
        tryAgainButton = AssistWording.rollOverTryAgainButton
    }

    /// Words given as they are, with Cancel and Try Again.
    private init(title: String, paragraphs: [String]) {
        self.title = title
        self.paragraphs = paragraphs
        leaveButton = SaveThatStopped.Wording.cancelButton
        tryAgainButton = SaveThatStopped.Wording.tryAgainButton
    }

    /// An Undo or a Redo brought courses back and could not put their
    /// materials back: part of it was made, so Not Now and Try Again (ruling
    /// 384, 3a; `backups.materials.wording.notPutBack`).
    private init(materialsNotPutBackOf named: String, several: Bool) {
        title = "The materials of \(named) could not be put back."
        let whatIsBack: String
        if several {
            whatIsBack = "\(named) are restored, and Plantoir still has a copy of their materials."
        } else {
            whatIsBack = "\(named) is restored, and Plantoir still has a copy of its materials."
        }
        paragraphs = [whatIsBack, "Make room on the disk, then try again."]
        leaveButton = ChangeLeftPartWay.Wording.notNowButton
        tryAgainButton = SaveThatStopped.Wording.tryAgainButton
    }

    /// The working folder is away. Moved, it has OK alone: trying again would
    /// not help.
    private init(away: FolderThatIsAway) {
        title = FolderAwayWording.title(folderName: away.folderName)
        paragraphs = FolderAwayWording.paragraphs(for: away.reason)
        switch away.reason {
        case .driveNotConnected:
            leaveButton = FolderAwayWording.cancelButton
            tryAgainButton = FolderAwayWording.tryAgainButton
        case .gone:
            leaveButton = FolderAwayWording.okButton
            tryAgainButton = ""
        }
    }

    /// A course refused a rename in words of its own, with OK alone.
    private init(title: String, onlyToRead message: String) {
        self.title = title
        paragraphs = [message]
        leaveButton = FolderAwayWording.okButton
        tryAgainButton = ""
    }

    // MARK: - Functions

    /// At Deploy, classes the teacher unticked can be seen again after Finish
    /// or Try Again (`classesDatedLater.seenAgain`): the title alone, with
    /// Cancel and Try Again (rulings 226.1 and 225.10).
    static func classesCanBeSeenAgain(title: String) -> StoppedChange {
        return StoppedChange(title: title, paragraphs: [])
    }

    /// A course or a club not renamed because of another change, or of its
    /// folder itself (rulings 227.6 and 227.7).
    static func courseNotRenamed(because stopped: CourseRenameStopped) -> StoppedChange {
        return StoppedChange(
            title: CourseRenamer.couldNotRenameTitle(course: stopped.course), paragraphs: stopped.paragraphs
        )
    }

    /// The other refusals of a rename, for which trying again would not help.
    static func courseNotRenamed(course: String, message: String) -> StoppedChange {
        return StoppedChange(title: CourseRenamer.couldNotRenameTitle(course: course), onlyToRead: message)
    }

    /// A course's materials could not be copied, so nothing was changed
    /// (#1257; `backups.materials.wording.notCopied`).
    static func materialsNotCopied(_ stopped: MaterialsNotCopied, title: String) -> StoppedChange {
        return StoppedChange(title: title, paragraphs: stopped.paragraphs)
    }

    static func materialsNotPutBack(ofCourses names: [String]) -> StoppedChange {
        return StoppedChange(
            materialsNotPutBackOf: RestoreWholeCourseWording.list(names), several: names.count > 1
        )
    }

    /// The working folder is away (#1068, ruling 225.5), with one line on the
    /// trail each time it is said, as Open Recent has.
    @MainActor
    static func theFolderIsAway(_ away: FolderThatIsAway) -> StoppedChange {
        ActivityTrail.note(
            .workingFolderNotReopened,
            "did not reopen the working folder " + LogRedactor.redacting(away.path)
                + " as " + WorkspaceModel.ReopenOccasion.command.rawValue + " — " + away.reason.rawValue
        )
        return StoppedChange(away: away)
    }

    /// A course's word for a unit, not renamed because the disk is full or a
    /// place could not be written to (rulings 224.3 and 211.25E).
    static func unitWordNotRenamed(because reason: UnitWordNotRenamed) -> StoppedChange {
        return StoppedChange(title: reason.title, paragraphs: [reason.whatToDo])
    }

    /// The same, stopped by `error` at the backup saved first (ruling 225.2).
    /// A full disk keeps its own words there too.
    static func unitWordNotRenamed(course: String, backupStoppedBy error: Error) -> StoppedChange {
        if FullDisk.isTheReason(for: error) {
            return unitWordNotRenamed(because: .theDiskIsFull)
        }
        return StoppedChange(BackupStopped(course: course, notDone: .nothingRenamed, error: error))
    }
}

/// The alert itself: one for the Section menu's sheets, Roll Over, the links
/// checklist, Get Ready for the Start of the Year, Rename of the unit word and
/// Course Settings' Curriculum connections, over the settings themselves.
struct StoppedChangeAlert: ViewModifier {

    // MARK: - Types

    enum Answer {
        case leave
        case showInFinder
        case putEverythingBack
        case tryAgain
    }

    // MARK: - Stored properties

    /// The last stop, or nil when nothing stopped.
    let stopped: StoppedChange?
    let leave: () -> Void
    let tryAgain: () -> Void

    /// Put Everything Back or Finish, for a change left part way.
    let settle: (ChangeLeftPartWay, UndoSettleWish) -> Void

    /// The stop the alert says. Kept while the alert closes, when `stopped`
    /// may be gone already, so its words do not vanish under the teacher.
    @State private var said: StoppedChange?
    @State private var isUp: Bool = false

    /// The button pressed, until it is acted on.
    @State private var answer: Answer?

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .alert(said?.title ?? "", isPresented: $isUp) {
                if said?.anotherProgram != nil {
                    // OK is the default, on the trailing side, as in the
                    // front page's own alert.
                    Button(said?.leaveButton ?? "") {
                        answer = .leave
                    }
                    .keyboardShortcut(.defaultAction)
                    Button(AnotherProgramChangedAPage.Wording.showButton) {
                        answer = .showInFinder
                    }
                } else if said?.tryAgainButton.isEmpty == true {
                    Button(said?.leaveButton ?? "") {
                        answer = .leave
                    }
                    .keyboardShortcut(.defaultAction)
                } else {
                    Button(said?.leaveButton ?? "", role: .cancel) {
                        answer = .leave
                    }
                    .keyboardShortcut(.cancelAction)
                    Button(said?.tryAgainButton ?? "") {
                        answer = .tryAgain
                    }
                    .keyboardShortcut(.defaultAction)
                    if said?.leftPartWay != nil {
                        Button(ChangeLeftPartWay.Wording.putEverythingBackButton) {
                            answer = .putEverythingBack
                        }
                    }
                }
            } message: {
                if let left = said?.leftPartWay {
                    ChangeLeftPartWayMessage(change: left)
                } else {
                    Text((said?.paragraphs ?? []).joined(separator: "\n\n"))
                }
            }
            .alertLook(
                .changeNotSaved, .changeOnlyPartlyMade, .backupStoppedAChange, .anotherChangeIsStillBeingMade,
                .sectionNotRolledOver, .unitWordNotRenamed, .frontPageStillShows, .anotherChangeReachedAPage,
                .anotherProgramsVersionWasKept, .commandNeedsTheFolder, .couldNotRename,
                .materialsCouldNotBeCopied, .materialsCouldNotBePutBack
            )
            .onChange(of: stopped, initial: true) {
                if let stopped {
                    said = stopped
                    answer = nil
                    isUp = true
                } else if answer == nil {
                    // Taken away with no button pressed: the window has gone
                    // to another working folder, and it is not about that one.
                    isUp = false
                }
            }
            .onChange(of: isUp) {
                actOnTheAnswer()
            }
            .onChange(of: answer) {
                actOnTheAnswer()
            }
    }

    // MARK: - Functions

    /// Does what the button pressed says, once the alert has gone. SwiftUI
    /// lets the alert go on ANY button, so its going is never read as an
    /// answer: Try Again pressed is not Cancel. Acting only then also leaves
    /// the way free for the next stop's alert, however soon it comes.
    private func actOnTheAnswer() {
        guard !isUp, let given = answer else {
            return
        }
        answer = nil
        switch given {
        case .leave:
            if let left = said?.leftPartWay {
                ChangesLeftPartWay.shared.notNow(left)
            }
            leave()
        case .showInFinder:
            if let another = said?.anotherProgram {
                FolderActions.showInFinder(files: another.filesToShow)
            }
            leave()
        case .putEverythingBack:
            if let left = said?.leftPartWay {
                settle(left, .everythingBack)
            }
        case .tryAgain:
            if let left = said?.leftPartWay {
                settle(left, .everythingMade)
            } else {
                tryAgain()
            }
        }
    }
}

extension View {

    // MARK: - Functions

    /// Says `stopped`, when there is one, in the system's alert over this
    /// sheet, which stays as it was behind it. `leave` closes the sheet, but
    /// for Rename of the unit word, which goes back to it (ruling 225.3).
    func stoppedChangeAlert(
        _ stopped: StoppedChange?, leave: @escaping () -> Void, tryAgain: @escaping () -> Void,
        settle: @escaping (ChangeLeftPartWay, UndoSettleWish) -> Void = { (_: ChangeLeftPartWay, _: UndoSettleWish) in }
    ) -> some View {
        return modifier(StoppedChangeAlert(stopped: stopped, leave: leave, tryAgain: tryAgain, settle: settle))
    }
}
