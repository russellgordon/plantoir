import Foundation

/// What the question at Deploy does once it is answered (#475): the classes
/// left ticked are kept at their dates, and the ones the teacher unticked are
/// hidden first. When that hide is stopped with nothing changed, the deploy
/// waits, and the system's alert over the question offers Cancel and Try Again
/// (ruling 225.10), or OK alone when the working folder was moved (ruling
/// 225.5). `shared-rules.json` → `classesDatedLater.answers`.
extension SectionVerbSheetModel {

    // MARK: - Computed properties

    /// Whether a class the teacher unticked can still be seen by students,
    /// judged by the day the question was put: one asked about before midnight
    /// is not let through after it.
    private var anUntickedClassIsStillShowing: Bool {
        var unticked: Set<String> = []
        for page in laterHidden {
            unticked.insert(page.place)
        }
        for page in ClassesDatedLater.flagged(forSection: sectionNumber, in: course, today: dayAsked)
        where unticked.contains(page.place) {
            return true
        }
        return false
    }

    /// The menu item whose change the front page could not follow, for the
    /// trail's line on Try Again. The question at Deploy has none of its own:
    /// it hides with Hide Pages…'s call (#1175).
    var itemTheFrontPageFollows: SubjectMenuRules.Item? {
        if kind == .laterClassesAtDeploy {
            return .hidePages
        }
        return item
    }

    // MARK: - Functions

    /// Hides the classes the teacher unticked, with Hide Pages…'s own call
    /// (`unpublish_pages`: a copy of the course first, and Undo takes it
    /// back), and answers its outcome, or nil when they are not all hidden and
    /// the sheet says why. Try Again comes here too: the same classes, since
    /// the ticks behind the alert cannot be changed.
    ///
    /// The preview is not started for it: the deploy builds the site itself
    /// straight after.
    ///
    /// A front page that could not follow the hide is kept by `run`, and said
    /// over the window once the deploy is over, or once this sheet has gone
    /// when nothing is deployed (#1175).
    func hideTheUntickedClasses(
        with verbs: SectionVerbs, for run: SectionDeployRun, isTryingAgain: Bool = false
    ) async -> AssistToolOutcome? {
        verbs.toolRunner.previewFollowsAChange = false
        let outcome: AssistToolOutcome = await hideWhatWasUnticked(with: verbs, isTryingAgain: isTryingAgain)
        verbs.toolRunner.previewFollowsAChange = true

        // The working folder being away counts: a folder that is not there
        // shows no class, which must not read as every unticked class hidden.
        let isStoppedWithNothingChanged: Bool = outcome.isStoppedWithNothingChanged
        if isStoppedWithNothingChanged && answerAtDeploy != nil {
            // The deploy goes on waiting, and nothing is written about the
            // answer until there is one.
            show(finished: outcome)
            return nil
        }
        let aDeployFollows: Bool = !isStoppedWithNothingChanged && outcome.leftPartWay == nil
            && !anUntickedClassIsStillShowing
        run.keepTheFrontPage(leftBehind: outcome.frontPageStillShows, aDeployFollows: aDeployFollows)
        if !aDeployFollows {
            cancelTheDeploy()
            if outcome.leftPartWay != nil {
                // Said as Hide Pages… says it, one page alone included, with
                // the same three buttons (ruling 224.G3).
                show(finished: outcome)
                return nil
            }
            body = outcome.summary
            stage = .finished
            return nil
        }
        return outcome
    }

    /// Try Again with the deploy over: a hide left part way was put back by
    /// another window, so the same classes are hidden again, and the sheet
    /// says what came of it, as after Hide Pages…. Nothing is deployed, so the
    /// preview follows this one.
    func hideAgainWithTheDeployOver(with verbs: SectionVerbs, isTryingAgain: Bool) async {
        show(finished: await hideWhatWasUnticked(with: verbs, isTryingAgain: isTryingAgain))
    }

    /// Hide Pages…'s own call for the classes unticked in the question. After
    /// another change stopped it, every later try goes on with that attempt, as
    /// `goAhead` does for the menus, so the backup made then is replaced and
    /// not left over (`theCopyOfTheCourse`).
    private func hideWhatWasUnticked(with verbs: SectionVerbs, isTryingAgain: Bool) async -> AssistToolOutcome {
        let hidden: [ClassesDatedLater.Flagged] = laterHidden
        var names: [String] = []
        for page in hidden {
            names.append(page.place)
        }
        verbs.toolRunner.hidesWhatWasUntickedAtDeploy = true
        let outcome: AssistToolOutcome = await verbs.perform(
            SectionVerbs.hidePages(course: course.code, section: sectionNumber, names: names, planning: false),
            item: .hidePages, courseCode: course.code, sectionNumber: sectionNumber,
            counts: AssistWording.untickedAtDeployCounts(count: hidden.count, noun: noun),
            isTryingAgain: isTryingAgain || wasStoppedForAnotherChange
        )
        verbs.toolRunner.hidesWhatWasUntickedAtDeploy = false
        return outcome
    }

    /// Every unticked class is hidden, or none was unticked: the ticked ones
    /// are kept at their dates, and the deploy goes ahead. Kept only here, so
    /// a hide that was stopped, or a Cancel after it, records nothing.
    /// Nothing when the question has gone meanwhile, its window closed: that
    /// was a Cancel.
    func letTheDeployGoAhead() {
        guard let answerAtDeploy else {
            return
        }
        let kept: [ClassesDatedLater.Flagged] = laterKept
        ClassesDatedLater.keep(kept, forSection: sectionNumber, in: course)
        noteTheAnswerAtDeploy(hidden: laterHidden.count, kept: kept.count, cancelled: false)
        answerAtDeploy(.goAhead)
    }

    /// The deploy does not go ahead: Cancel at the question or at the alert
    /// over it, the sheet gone, or classes that could not all be hidden and
    /// cannot be tried again. Nothing more once the question is answered.
    func cancelTheDeploy() {
        guard let answerAtDeploy else {
            return
        }
        noteTheAnswerAtDeploy(hidden: 0, kept: 0, cancelled: true)
        answerAtDeploy(.cancelled)
    }

    /// The trail's line for the question, answered: the one place that writes
    /// it, once, when the answer is known (#533), so it never says that a
    /// class was hidden which is still visible.
    private func noteTheAnswerAtDeploy(hidden: Int, kept: Int, cancelled: Bool) {
        ActivityTrail.note(
            .laterClassesAsked,
            ClassesDatedLater.askedLine(
                route: route, flagged: laterClasses.count,
                hidden: hidden, kept: kept, cancelled: cancelled, noun: noun
            ),
            course: course.code, section: sectionNumber
        )
    }
}
