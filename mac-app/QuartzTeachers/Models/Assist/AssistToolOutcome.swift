import Foundation

/// What running one tool produced.
///
/// Two audiences, deliberately kept apart. `summary` is the line the teacher
/// sees in the transcript — one sentence, no paths, no counts they did not ask
/// for. `detail` is what goes back to the model, and can be as long as the
/// answer needs to be.
///
/// `shouldContinue` is the whole turn-taking rule in one flag. A READ hands
/// back so the model can answer the question it was reading for. A WRITE is the
/// end of the turn: the teacher asked for something, it happened, and another
/// lap round the model can only invent a follow-up nobody asked for. That
/// applies to a write that REFUSED, too — a refusal the model can retry from is
/// a refusal it can retry forever.
struct AssistToolOutcome: Sendable, Equatable {

    // MARK: - Types

    /// A hide as it went in.
    nonisolated struct HideMade: Equatable, Sendable {

        // MARK: - Stored properties

        let step: UndoStepOnItsList

        /// Every page hidden, those that links led to counted
        /// (`whenItCannotFollow.sentencesFill`).
        let pagesHidden: Int

        /// The section's preview was stopped for it.
        let previewWasStopped: Bool

        /// It is the newest of the window's own changes: not after a Finish,
        /// which those do not hold.
        let isTheNewestChange: Bool
    }

    // MARK: - Stored properties

    /// One line for the transcript, in the teacher's language.
    let summary: String

    /// What the model is told, at whatever length it needs.
    let detail: String

    /// Whether the model gets another turn after this.
    let shouldContinue: Bool

    /// A longer answer written FOR the teacher, shown by unfolding the result
    /// in the transcript — or nil when the one-line summary is the whole of
    /// what a teacher needs.
    ///
    /// Deliberately not `detail`. That is written for the model and often ends
    /// with instructions addressed to it; showing it would be the same leak
    /// `forTheCard` exists to prevent. Only a tool whose long answer is a
    /// TEACHER's answer fills this in — `check_section`'s list of what is
    /// broken and what is stranded, which is useless as a count and useful as
    /// a list.
    ///
    /// It also gets to be LONGER than what the model sees: the model's copy is
    /// capped so a list of ninety pages does not fill the context before the
    /// question is considered, while the teacher's copy is the whole list,
    /// because a truncated list of what is broken cannot be acted on.
    let teacherDetail: String?

    /// Whether this outcome really IS a plan — something that would happen if
    /// the teacher agreed.
    ///
    /// A plan twin can come back with a refusal instead: the page was not
    /// found, the section does not exist. Those used to be shown with "Shall I
    /// go ahead?" and two buttons underneath, which asks a teacher to approve
    /// an explanation of why nothing can be done — and in the transcript that
    /// prompted this, four times in a row.
    let isPlan: Bool

    /// What a Go/Cancel card shows the teacher.
    ///
    /// The same as `detail` for everything except a PLAN, where `detail` ends
    /// with a sentence addressed to the model — "Nothing has been changed.
    /// Show this to the teacher and ask before going ahead." That sentence is
    /// right where it goes: over MCP, Claude Code has no plan mode and has to
    /// be told to ask. It was WRONG on the card, where it appeared directly
    /// above the Go and Cancel buttons that are the asking, addressed a
    /// teacher as though they were the model, and described machinery.
    ///
    /// The two audiences were always meant to be apart; the card simply reused
    /// the wrong one of them.
    let forTheCard: String

    /// The plan as rows, for the Section menu's plan sheet (#524) — or nil
    /// for every outcome that is not a page plan asked for from the menu.
    ///
    /// Built from the same plan, in the same call, as `forTheCard`, and read
    /// by nothing but the sheet: the model's `detail` and the assistant's
    /// card are exactly what they were.
    let planTable: AssistPlanTable?

    /// A re-date's plan as rows, for the menu's sheet (#1118).
    let reDateTable: ReDateTable?

    /// What a rollover from the menu changes besides the dates, one row each
    /// (#957).
    let otherChanges: [FactsQuestionRow]

    /// What stopped a rollover, with nothing changed (#958).
    let rollOverStoppedAt: RollOverLastStep.Stop?

    /// A change of several pages that could not be saved, every page put back
    /// (#1068): the menu's sheet shows it with Try Again.
    let saveStopped: SaveThatStopped?

    /// A change that was not begun because the backup saved first could not be
    /// saved (ruling 223.1): the menu's sheet shows it with Try Again.
    let backupStopped: BackupStopped?

    /// A change only some of which was made (#1068, drawing 25b): the menu's
    /// sheet shows it with Put Everything Back and Finish.
    let leftPartWay: ChangeLeftPartWay?

    /// The pages were published or hidden, and the front page could not
    /// follow (#1175): the menu's sheet shows it with Try Again.
    let frontPageStillShows: FrontPageStillShows?

    /// The one page published or hidden, which another program saved at the
    /// same moment (#1068, ruling 223.7): the change is made, and the menu's
    /// sheet says this over its answer. An assistant reads it in its answer.
    var anotherProgramChanged: AnotherProgramChangedAPage?

    /// The hide this was, for the menu alone: a deploy that waits for it may
    /// have to take it back (#1068, ruling 227.2). Nil when no page changed.
    var hideMade: HideMade?

    /// The pages an assistant's publish or hide changed, which its window
    /// lists under the answer when there is more than one (#1001, ruling
    /// 304.11). Nil from the menu, whose table came before Go.
    var changedPages: AssistChangedPages?

    /// The working folder was away, so nothing was read or changed. Only for
    /// the menu's own functions (`SectionVerbs`), never an assistant's answer
    /// (#1068, ruling 225.5).
    var folderAway: FolderThatIsAway?

    /// True when the section's window has already shown `summary` in its own
    /// alert, so the Section menu shows no sheet with the same words
    /// (#1033). The assistant's window says the summary either way.
    let isShownInTheWindow: Bool

    // MARK: - Computed properties

    /// Whether what stopped the change has a message of its own, which stays.
    var saysWhatStoppedIt: Bool {
        return saveStopped != nil || backupStopped != nil || leftPartWay != nil || rollOverStoppedAt != nil
            || anotherProgramChanged != nil || isShownInTheWindow
    }

    /// Whether the change was stopped with nothing changed, and can be tried
    /// again: the working folder was away, or the backup or a page could not
    /// be saved. What waits for the change, a deploy, waits still (#1068).
    var isStoppedWithNothingChanged: Bool {
        return folderAway != nil || saveStopped != nil || backupStopped != nil
    }

    // MARK: - Initializer

    init(summary: String,
         detail: String,
         shouldContinue: Bool,
         forTheCard: String? = nil,
         teacherDetail: String? = nil,
         isPlan: Bool = false,
         planTable: AssistPlanTable? = nil,
         reDateTable: ReDateTable? = nil,
         otherChanges: [FactsQuestionRow] = [],
         rollOverStoppedAt: RollOverLastStep.Stop? = nil,
         saveStopped: SaveThatStopped? = nil,
         backupStopped: BackupStopped? = nil,
         leftPartWay: ChangeLeftPartWay? = nil,
         frontPageStillShows: FrontPageStillShows? = nil,
         isShownInTheWindow: Bool = false) {
        self.summary = summary
        self.detail = detail
        self.shouldContinue = shouldContinue
        self.forTheCard = forTheCard ?? detail
        self.teacherDetail = teacherDetail
        self.isPlan = isPlan
        self.planTable = planTable
        self.reDateTable = reDateTable
        self.otherChanges = otherChanges
        self.rollOverStoppedAt = rollOverStoppedAt
        self.saveStopped = saveStopped
        self.backupStopped = backupStopped
        self.leftPartWay = leftPartWay
        self.frontPageStillShows = frontPageStillShows
        self.isShownInTheWindow = isShownInTheWindow
    }

    // MARK: - Functions

    /// The working folder is away: nothing was done.
    static func stopped(by away: FolderThatIsAway) -> AssistToolOutcome {
        var outcome: AssistToolOutcome = AssistToolOutcome(summary: "", detail: "", shouldContinue: false)
        outcome.folderAway = away
        return outcome
    }

    /// The same outcome of a write, saying as well what another program did
    /// to its page: in the menu's alert, or in an assistant's answer.
    func telling(_ another: AnotherProgramChangedAPage, inTheMenu: Bool) -> AssistToolOutcome {
        if inTheMenu {
            var told: AssistToolOutcome = self
            told.anotherProgramChanged = another
            return told
        }
        return AssistToolOutcome.wrote(
            summary + " " + another.asSentences, detail: detail + "\n\n" + another.asSentences,
            isShownInTheWindow: isShownInTheWindow
        )
    }

    /// A read: the same words to both, and the model gets to answer.
    ///
    /// `showingTheTeacher` is the longer answer a teacher can unfold in the
    /// transcript, when there is one worth unfolding.
    static func read(_ summary: String,
                     detail: String,
                     showingTheTeacher teacherDetail: String? = nil) -> AssistToolOutcome {
        return AssistToolOutcome(
            summary: summary,
            detail: detail,
            shouldContinue: true,
            teacherDetail: teacherDetail
        )
    }

    /// A PLAN: what would happen if this went ahead, and nothing done yet.
    ///
    /// The plan itself is written for the teacher, because the teacher is who
    /// decides. Only the instruction to ask is added for the model, and only
    /// on its way out — see `forTheCard`.
    ///
    /// `card` is the same plan in the course's own noun (#267) — "meeting"
    /// where a club says it — and goes ONLY on the card. The model reads
    /// `plan`, rendered with "class" whatever the course says, so a club
    /// changes nothing the model is given; nil means the two are the same.
    ///
    /// `table` is the same plan as rows, for the Section menu's sheet (#524).
    static func planned(_ summary: String,
                        plan: String,
                        card: String? = nil,
                        table: AssistPlanTable? = nil,
                        reDateTable: ReDateTable? = nil,
                        otherChanges: [FactsQuestionRow] = []) -> AssistToolOutcome {
        return AssistToolOutcome(
            summary: summary,
            detail: plan + "\n\n" + AssistToolOutcome.askBeforeGoingAhead,
            shouldContinue: true,
            forTheCard: card ?? plan,
            isPlan: true,
            planTable: table,
            reDateTable: reDateTable,
            otherChanges: otherChanges
        )
    }

    /// Addressed to whatever is reading a plan on a surface with no Go and
    /// Cancel of its own — which means Claude Code over MCP, and never the
    /// teacher.
    static let askBeforeGoingAhead: String = AssistWording.askBeforeGoingAhead

    /// A read answered IN FULL, in code: the teacher has the answer, and the
    /// turn is over (#167).
    ///
    /// Only for a read the model was never asked for. A code-matched turn never
    /// puts the teacher's sentence into the model's conversation, so handing
    /// back would give the model a tool result with no question in front of it
    /// — and on the smaller assistant, the lap that followed is where a
    /// read-only question turned into a publish plan.
    static func answered(_ summary: String, detail: String) -> AssistToolOutcome {
        return AssistToolOutcome(summary: summary, detail: detail, shouldContinue: false)
    }

    /// A write: it happened, and the turn is over.
    static func wrote(_ summary: String, detail: String, isShownInTheWindow: Bool = false) -> AssistToolOutcome {
        return AssistToolOutcome(
            summary: summary, detail: detail, shouldContinue: false, isShownInTheWindow: isShownInTheWindow
        )
    }

    /// A write that did not go ahead. The reason is an answer, not a crash:
    /// the teacher reads it and says what to do instead.
    static func refused(_ reason: String) -> AssistToolOutcome {
        return AssistToolOutcome(summary: reason, detail: reason, shouldContinue: false)
    }

    /// A refusal whose teacher's line is said in the course's noun (#1027):
    /// the model reads `reason`, the class form, as it reads every detail
    /// (#267); the window shows `teacherReason`.
    static func refused(_ reason: String, showingTheTeacher teacherReason: String) -> AssistToolOutcome {
        return AssistToolOutcome(summary: teacherReason, detail: reason, shouldContinue: false)
    }

    /// A read that could not be answered. Reads hand back either way, so the
    /// model can say plainly what was missing rather than inventing it.
    ///
    /// **Never return this from a tool that has already written anything.**
    /// `shouldContinue: true` is what lets a turn take another lap, and a lap
    /// that comes back cut off winds the whole turn out of the conversation
    /// (`AssistAgent.sayTheAnswerDidNotFinish`) — including this outcome's own
    /// tool result. That is safe today only because a lap can never follow a
    /// write: every write answers `wrote` or `refused`, and the two
    /// `couldNotRead` returns that live inside write-shaped functions
    /// (`backUpCourse`, `makeRoomForClasses`) are pre-write guards. Return it
    /// after a write and the model would lose the record of a change that
    /// really happened, which is exactly what the design promises cannot
    /// occur.
    static func couldNotRead(_ reason: String) -> AssistToolOutcome {
        return AssistToolOutcome(summary: reason, detail: reason, shouldContinue: true)
    }

    /// `couldNotRead` with the teacher's line in the course's noun (#1027).
    static func couldNotRead(_ reason: String, showingTheTeacher teacherReason: String) -> AssistToolOutcome {
        return AssistToolOutcome(summary: teacherReason, detail: reason, shouldContinue: true)
    }
}
