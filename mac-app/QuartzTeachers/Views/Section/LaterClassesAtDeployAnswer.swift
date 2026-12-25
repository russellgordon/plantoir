import Foundation

/// What the question at Deploy does once it is answered (#475): the classes
/// left ticked are kept at their dates, and the ones the teacher unticked are
/// hidden first. The deploy waits until they are, and until the front page has
/// followed (rulings 227.2 and 228.2). When that hide is stopped, the system's alert over the question offers Cancel and Try Again
/// (ruling 225.10), or OK alone when the working folder was moved (ruling
/// 225.5). `shared-rules.json` → `classesDatedLater.answers`.
extension SectionVerbSheetModel {

    // MARK: - Types

    /// What the window does once the hide at Deploy, Finish or Try Again is
    /// over.
    enum AfterTheHideAtDeploy: Equatable {
        /// Every unticked class is hidden and the front page has followed.
        case goesOn
        /// The sheet says something, or it has gone.
        case waits
        /// Nothing is deployed, and there is nothing to read: the sheet closes.
        case isOver
    }

    // MARK: - Computed properties

    /// The deploy still waits for its answer, and a Cancel has not begun.
    private var waitsForTheHide: Bool {
        return answerAtDeploy != nil && !isTakingBackTheHide && !isCancelledWhileAtWork
    }

    /// How many of the classes the teacher unticked can still be seen by
    /// students, judged by the day the question was put: one asked about
    /// before midnight is not let through after it.
    private var untickedClassesStillSeen: Int {
        var unticked: Set<String> = []
        for page in laterHidden {
            unticked.insert(page.place)
        }
        var count: Int = 0
        for page in ClassesDatedLater.flagged(forSection: sectionNumber, in: course, today: dayAsked)
        where unticked.contains(page.place) {
            count += 1
        }
        return count
    }

    // MARK: - Functions

    /// Hides the classes the teacher unticked, with Hide Pages…'s own call
    /// (`unpublish_pages`: a copy of the course first, and Undo takes it
    /// back). The deploy goes on once they are hidden and the front page has
    /// followed (rulings 227.2 and 228.2); otherwise it waits, and the sheet
    /// says why. Try Again comes here too: the same classes, since the ticks
    /// behind the alert cannot be changed.
    ///
    /// The preview is not started for it: the deploy builds the site itself
    /// straight after.
    func hideTheUntickedClasses(with verbs: SectionVerbs, isTryingAgain: Bool = false) async -> AfterTheHideAtDeploy {
        return await answeringOnceItIsOver(with: verbs) {
            return await makeTheHide(with: verbs, isTryingAgain: isTryingAgain)
        }
    }

    /// One piece of work the deploy waits for. A Cancel meanwhile, the window
    /// closing say, is answered at its end, when the pages have settled: until
    /// then Deploy stays grey in the section's other windows.
    private func answeringOnceItIsOver(
        with verbs: SectionVerbs, _ work: () async -> AfterTheHideAtDeploy
    ) async -> AfterTheHideAtDeploy {
        isAtWorkOnTheHide = true
        let ending: AfterTheHideAtDeploy = await work()
        isAtWorkOnTheHide = false
        if isCancelledWhileAtWork {
            if takesBackTheHide != nil {
                takesBackTheHide = nil
                await takeBackTheHide(with: verbs)
            }
            answerThatNothingIsDeployed()
        }
        return ending
    }

    private func makeTheHide(with verbs: SectionVerbs, isTryingAgain: Bool) async -> AfterTheHideAtDeploy {
        if hideAtDeploy == nil {
            frontPageBeforeTheHide = verbs.frontPageAsRead(courseCode: course.code, sectionNumber: sectionNumber)
        }
        verbs.toolRunner.previewFollowsAChange = false
        let outcome: AssistToolOutcome = await hideWhatWasUnticked(with: verbs, isTryingAgain: isTryingAgain)
        verbs.toolRunner.previewFollowsAChange = true
        if let made = outcome.hideMade {
            hideAtDeploy = made
        }

        if outcome.leftPartWay != nil {
            // Said as Hide Pages… says it, one page alone included, with
            // the same three buttons (ruling 224.G3).
            show(finished: outcome)
            return .waits
        }
        // The working folder being away counts: a folder that is not there
        // shows no class, which must not read as every unticked class hidden.
        if outcome.isStoppedWithNothingChanged {
            if waitsForTheHide {
                show(finished: outcome)
            }
            return .waits
        }
        if let another = outcome.anotherProgramChanged, waitsForTheHide {
            // Said first (`messagesInOrder`): its OK goes on from here.
            isSayingAnotherProgramAtDeploy = true
            stoppedChange = StoppedChange(another)
            stage = stageLastRead
            return .waits
        }
        return await lookBeforeTheDeployGoesOn(
            with: verbs, saidBehind: outcome.frontPageStillShows, summary: outcome.summary
        )
    }

    /// Finish worked, or the message about another program's change was read:
    /// the deploy goes on as after a hide that worked at once. The front page
    /// may still have to follow, and its message comes then.
    func goOnAfterFinish(with verbs: SectionVerbs) async -> AfterTheHideAtDeploy {
        finishHasWorkedAtDeploy = false
        isSayingAnotherProgramAtDeploy = false
        letGoOfTheStop()
        stage = .working
        return await answeringOnceItIsOver(with: verbs) {
            return await lookBeforeTheDeployGoesOn(with: verbs, saidBehind: nil, summary: "")
        }
    }

    /// Try Again on the front page: the front page alone, then the deploy goes
    /// on. While it still cannot follow, the same message again.
    func tryTheFrontPageAgainAtDeploy(
        _ behind: FrontPageStillShows, with verbs: SectionVerbs
    ) async -> AfterTheHideAtDeploy {
        letGoOfTheStop()
        stage = .working
        return await answeringOnceItIsOver(with: verbs) {
            var stillBehind: FrontPageStillShows?
            if FolderThatIsAway.look(atPath: verbs.folderPath) == nil {
                verbs.toolRunner.previewFollowsAChange = false
                stillBehind = await verbs.tryTheFrontPageAgain(behind, item: .hidePages).stillBehind
                verbs.toolRunner.previewFollowsAChange = true
            }
            return await lookBeforeTheDeployGoesOn(with: verbs, saidBehind: stillBehind, summary: "")
        }
    }

    /// Finish at Deploy: which step a Cancel at the front page then takes
    /// back. Nothing for any other sheet, or once the question is answered.
    func noteThatFinishWorked(_ left: ChangeLeftPartWay) {
        guard waitsForTheHide else {
            return
        }
        finishHasWorkedAtDeploy = true
        hideAtDeploy = AssistToolOutcome.HideMade(
            step: left.left.stepOnItsList, pagesHidden: left.left.pagesChanged.count,
            previewWasStopped: left.previewWasStopped, isTheNewestChange: false
        )
    }

    /// The one way to the deploy after a hide: the folder is there, no
    /// unticked class can be seen, and the front page has followed, in that
    /// order. `saidBehind` is the front page the hide or Try Again has just
    /// been refused.
    private func lookBeforeTheDeployGoesOn(
        with verbs: SectionVerbs, saidBehind: FrontPageStillShows?, summary: String
    ) async -> AfterTheHideAtDeploy {
        guard waitsForTheHide else {
            // The window closed while the hide was at work: nobody is there to
            // be told of the front page, so it is as if Cancel was chosen.
            if saidBehind != nil {
                await takeBackTheHide(with: verbs)
            }
            return .waits
        }
        takesBackTheHide = { [weak self] in
            await self?.takeBackTheHide(with: verbs)
        }
        if let away = FolderThatIsAway.look(atPath: verbs.folderPath) {
            stoppedChange = StoppedChange.theFolderIsAway(away)
            stage = stageLastRead
            return .waits
        }
        let stillSeen: Int = untickedClassesStillSeen
        if stillSeen > 0 {
            // Not a front page: what was hidden stays, whatever is answered.
            takesBackTheHide = nil
            guard !summary.isEmpty else {
                // After Finish or Try Again the hide itself said nothing of it.
                stoppedChange = StoppedChange.classesCanBeSeenAgain(title: titleWhenSeenAgain(stillSeen))
                stage = stageLastRead
                return .waits
            }
            cancelTheDeploy()
            body = summary
            stage = .finished
            return .waits
        }
        if let saidBehind {
            sayTheFrontPageHoldsTheDeploy(saidBehind)
            return .waits
        }
        // A hide that moved nothing leaves the front page the teacher chose.
        guard let hideAtDeploy else {
            return .goesOn
        }
        let followed: FrontPageStillShows.AtDeploy = await verbs.theFrontPageAfterTheHideAtDeploy(
            courseCode: course.code, sectionNumber: sectionNumber, pagesHidden: hideAtDeploy.pagesHidden,
            before: frontPageBeforeTheHide
        )
        guard waitsForTheHide else {
            return .waits
        }
        switch followed {
        case .hasFollowed:
            return .goesOn
        case .behind(let behind):
            sayTheFrontPageHoldsTheDeploy(behind)
            return .waits
        case .cannotTell:
            cancelTheDeploy()
            return .isOver
        }
    }

    /// `classesDatedLater.seenAgain`: none of the unticked classes is hidden
    /// now, or only some of them (ruling 226.1). One class, and a whole unit,
    /// are named.
    private func titleWhenSeenAgain(_ stillSeen: Int) -> String {
        var files: [URL] = []
        for page in laterHidden {
            files.append(course.directoryURL.appendingPathComponent(page.place + ".md"))
        }
        let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.whatWasAsked(
            for: files, classes: ClassPages.list(forSection: sectionNumber, in: course),
            unitWord: course.configuration.unitWord, fromASheet: true, untickedAtDeploy: true, noun: noun
        )
        if stillSeen < laterHidden.count {
            return ChangeLeftPartWay.title(of: .hidden(asked), noun: noun)
        }
        return SaveThatStopped.Change.hidden(asked).title(noun: noun)
    }

    /// The message with Cancel, over the question as it was answered.
    private func sayTheFrontPageHoldsTheDeploy(_ behind: FrontPageStillShows) {
        behind.noteThatItIsSaid()
        stoppedChange = StoppedChange(holdingTheDeploy: behind)
        stage = stageLastRead
    }

    private func takeBackTheHide(with verbs: SectionVerbs) async {
        guard let hide = hideAtDeploy else {
            return
        }
        hideAtDeploy = nil
        let isTakenBack: Bool = await verbs.takeBackTheHideAtDeploy(
            hide, courseCode: course.code, sectionNumber: sectionNumber
        )
        noteAfterCancel(isTakenBack: isTakenBack)
    }

    /// What became of the unticked classes, on the trail (ruling 240.3): the
    /// pages are read again, since somebody else may have published one.
    private func noteAfterCancel(isTakenBack: Bool) {
        let unticked: [ClassesDatedLater.Flagged] = laterHidden
        let stillHidden: [ClassesDatedLater.Flagged] = ClassesDatedLater.stillHidden(
            unticked, among: ClassesDatedLater.classPages(forSection: sectionNumber, in: course)
        )
        guard let line = ClassesDatedLater.afterCancelLine(
            unticked: unticked, stillHidden: stillHidden, isTakenBack: isTakenBack, noun: noun
        ) else {
            return
        }
        ActivityTrail.note(.untickedClassesAfterCancel, line, course: course.code, section: sectionNumber)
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
        guard waitsForTheHide, let answerAtDeploy else {
            return
        }
        takesBackTheHide = nil
        let kept: [ClassesDatedLater.Flagged] = laterKept
        ClassesDatedLater.keep(kept, forSection: sectionNumber, in: course)
        noteTheAnswerAtDeploy(hidden: laterHidden.count, kept: kept.count, cancelled: false)
        answerAtDeploy(.goAhead)
    }

    /// The deploy does not go ahead: Cancel at the question or at the alert
    /// over it, the sheet gone, or classes that could not all be hidden and
    /// cannot be tried again. Classes hidden for it already are published
    /// again first, so whoever asked for the deploy is told once the pages are
    /// as they were. Nothing more once the question is answered.
    func cancelTheDeploy() {
        guard waitsForTheHide else {
            return
        }
        if isAtWorkOnTheHide {
            isCancelledWhileAtWork = true
            return
        }
        guard let takeBack = takesBackTheHide else {
            answerThatNothingIsDeployed()
            return
        }
        takesBackTheHide = nil
        isTakingBackTheHide = true
        Task { @MainActor in
            await takeBack()
            self.answerThatNothingIsDeployed()
        }
    }

    private func answerThatNothingIsDeployed() {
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
