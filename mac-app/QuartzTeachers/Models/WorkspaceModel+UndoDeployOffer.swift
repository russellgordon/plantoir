import Foundation

/// #899 U6a: the offer to deploy a section after a live Undo, on the
/// window's model. For U7g: take `UndoDeployOffer.pageTexts(of:workingFolder:)`
/// of the step about to move, make the move (`undoNewestAndRederive` or
/// `redoNewestAndRederive`), then call `afterUndoMove` once with what it
/// came to. Edit ▸ Undo does so through `offerToDeployAfterTheMove`
/// (#899 u7-15).
extension WorkspaceModel {

    // MARK: - Functions

    /// After a live Edit ▸ Undo or Redo (#899 u7-15): `afterUndoMove`
    /// once, on the window Undo was chosen in, with what was read before
    /// the move. The list is the front window's folder's (Round 24, M2), so
    /// that window is on the step's folder; one that is not (it moved to
    /// another folder in that instant) is offered nothing.
    ///
    /// With deploys on the list (#1071), the offer is reached only when the
    /// deploy that carried the change is not on this computer's list: one
    /// typed in Terminal, or one made on another computer that shares the
    /// working folder (Round 9; an outside assistant's own `./deploy.sh` is
    /// the first kind).
    static func offerToDeployAfterTheMove(
        _ outcome: UndoOutcome,
        before: UndoDeployOffer.Before?,
        folderPath: String?,
        chosenIn chosen: WorkspaceModel?,
        in models: [WorkspaceModel] = windowModels
    ) {
        guard let before, let folderPath, let chosen else {
            return
        }
        var isOpenHere: Bool = false
        for model in models where model === chosen {
            isOpenHere = true
        }
        guard isOpenHere, let shownPath = chosen.undoMenuFolderPath else {
            return
        }
        if !FolderIdentity.isSameFolder(shownPath, folderPath) {
            return
        }
        chosen.afterUndoMove(outcome, step: before.step, pageTextsBeforeTheMove: before.pageTexts)
    }

    /// Whether the section's Deploy is greyed now, by the button's own rule
    /// (`SectionDetailView.deployIsAvailable`): its deploy running in any
    /// window, another program holding it, a copy, rename, restore or Undo
    /// of the course under way, the folder getting ready, a deploy folder
    /// that cannot be used (#986), or the course
    /// kept for reference (no Deploy at all). With no folder (a model a
    /// test made alone) nothing greys it.
    func sectionDeployIsGreyed(courseCode: String, section: Int) -> Bool {
        guard let folder = workspaceURL else {
            return false
        }
        for course in courses where course.code.lowercased() == courseCode.lowercased() && course.isKeptForReference {
            return true
        }
        let run: SectionDeployRun = SectionRuns.shared.deploy(folder: folder, courseCode: courseCode, sectionNumber: section)
        let heldElsewhere: Bool = LeaseWatchers.shared.watcher(forFolder: folder)?.holding(forCourse: courseCode, section: section) != nil
        var foldersAreUsable: Bool = true
        var accountNeed: DeployAccountNeed?
        for course in courses where course.code.lowercased() == courseCode.lowercased() {
            foldersAreUsable = DeployFolderLooks.shared.everyFolderIsUsable(
                in: course.configuration.savedDeployDestinations ?? []
            )
            accountNeed = DeployAccountNeed.first(
                destinations: course.configuration.savedDeployDestinations ?? [],
                accountID: AppSettings.shared.cloudflareAccountID, tokens: DeployTokenStates.shared.tokens
            )
        }
        let available: Bool = SectionDetailView.deployIsAvailable(
            run: run,
            folderPath: folder.path,
            courseCode: courseCode,
            sectionNumber: section,
            isBeingCopied: isBeingCopied(courseCode) || longChangeIsUnderWay(courseCode)
                || isBeingUndone(courseCode, section: section),
            folderIsGettingReady: folderIsGettingReady,
            heldElsewhere: heldElsewhere,
            deployFoldersAreUsable: foldersAreUsable,
            accountNeed: accountNeed
        )
        return !available
    }

    /// After a live Undo or Redo of `step`: works out which sections'
    /// websites now show what the move took back, and offers or notes it.
    /// Nothing for a move that did not go ahead.
    func afterUndoMove(
        _ outcome: UndoOutcome,
        step: UndoStep,
        pageTextsBeforeTheMove: [String: String?]
    ) {
        let direction: UndoDeployOffer.Direction
        switch outcome {
        case .undone:
            direction = .undo
        case .redone:
            direction = .redo
        default:
            return
        }
        guard let workingFolder = workspaceURL, let code = step.course else {
            return
        }
        // The list keeps no lock: a reference course the move made again is
        // locked before anything else reads it (#899 u7-7b).
        ReferenceCourseUpkeep.lockAfterAnUndoOrRedo(of: step, inWorkingFolder: workingFolder)
        var found: Course? = nil
        for course in courses where course.code.lowercased() == code.lowercased() {
            found = course
        }
        guard let course = found else {
            return
        }
        var destinations: [String] = []
        for destination in course.configuration.allDeployDestinations {
            let word: String = UndoWebsite.recordWord(forDestinationType: destination.type)
            if !destinations.contains(word) {
                destinations.append(word)
            }
        }
        var sections: [UndoDeployOffer.SectionRecord] = []
        for section in course.sectionNumbers {
            sections.append(UndoDeployOffer.SectionRecord(
                section: section,
                record: UndoWebsite.readRecord(courseFolder: course.directoryURL, section: section),
                destinations: destinations,
                siteMarkers: UndoWebsite.siteMarkers(courseFolder: course.directoryURL, section: section, among: destinations)
            ))
        }
        let textsNow: [String: String?] = UndoDeployOffer.pageTexts(of: step, workingFolder: workingFolder)
        var pages: [UndoDeployOffer.PageText] = []
        for path in UndoDeployOffer.pagePaths(of: step) {
            let before: String? = pageTextsBeforeTheMove[path] ?? nil
            let after: String? = textsNow[path] ?? nil
            pages.append(UndoDeployOffer.PageText(path: path, textBeforeTheMove: before, textAfterTheMove: after))
        }
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: step, pages: pages, sections: sections
        )
        showTheDeployOffer(decision, direction: direction, courseCode: course.code)
    }

    /// Shows the alert for an Undo that leaves one section out of step;
    /// a Redo, and two or more sections, write the trail line only (Round
    /// 10, M2 and M1); so does a section whose Deploy is greyed at this
    /// moment (grey out before refusing).
    func showTheDeployOffer(_ decision: UndoDeployOffer.Decision, direction: UndoDeployOffer.Direction, courseCode: String) {
        let afterIt: String = direction == .undo ? "after an undo" : "after a redo"
        switch decision {
        case .nothing:
            return
        case .offer(let section):
            if direction == .undo && sectionDeployIsGreyed(courseCode: courseCode, section: section) {
                noteTheDeployOffer(
                    courseCode, section,
                    "Section \(section) of \(courseCode) no longer matches its website \(afterIt); its Deploy is greyed, so nothing was offered"
                )
                return
            }
            if direction == .undo {
                deployOfferAfterAnUndo = UndoDeployOffer.Offer(
                    id: UUID(),
                    courseCode: courseCode,
                    section: section,
                    title: UndoDeployOffer.title(section: section),
                    message: UndoDeployOffer.message(section: section)
                )
                return
            }
            noteTheDeployOffer(
                courseCode, section,
                "Section \(section) of \(courseCode) no longer matches its website \(afterIt); nothing was offered"
            )
        case .severalSections(let sections):
            noteTheDeployOffer(
                courseCode, 0,
                "Sections \(UndoDeployOffer.spoken(sections)) of \(courseCode) no longer match their websites \(afterIt); nothing was offered"
            )
        }
    }

    /// The teacher's answer to the offer the alert was shown with: Deploy
    /// selects that section in this window, as a click on its row does,
    /// and hands it the Section menu's Deploy (`performSiteMenuItem`, the
    /// button's own call), so its progress, refusals and result are the
    /// button's (Round 10, M3); Cancel changes nothing. Acts on `offer` as
    /// presented, so the order in which the alert is dismissed cannot
    /// change the answer.
    func answerTheDeployOffer(_ offer: UndoDeployOffer.Offer, deploy: Bool) {
        if deployOfferAfterAnUndo?.id == offer.id {
            deployOfferAfterAnUndo = nil
        }
        let chose: String = deploy ? UndoDeployOffer.deployButton : UndoDeployOffer.cancelButton
        let line: String = "offered to deploy Section \(offer.section) of \(offer.courseCode) after an undo; the teacher chose \(chose)"
        if deploy {
            selection = SidebarSelection.section(offer.courseCode, offer.section)
            if let press = pressTheSectionsDeployForTheOffer {
                press(offer.courseCode, offer.section)
            } else {
                // The section's window takes it when it shows the row, or
                // at once when it already does (`takeAVerbRequestIfItIsMine`).
                sectionVerbRequest = SectionVerbRequest(
                    item: SubjectMenuRules.Item.deploy, courseCode: offer.courseCode, sectionNumber: offer.section
                )
            }
        }
        noteTheDeployOffer(offer.courseCode, offer.section, line)
    }
}
