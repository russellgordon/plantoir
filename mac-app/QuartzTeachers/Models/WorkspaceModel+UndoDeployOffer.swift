import Foundation

/// #899 U6a: the offer to deploy a section after a live Undo, on the
/// window's model. For U7g: take `UndoDeployOffer.pageTexts(of:workingFolder:)`
/// of the step about to move, make the move (`undoNewestAndRederive` or
/// `redoNewestAndRederive`), then call `afterUndoMove` once with what it
/// came to.
extension WorkspaceModel {

    // MARK: - Functions

    /// STUB (u7-15 tests first).
    static func offerToDeployAfterTheMove(
        _ outcome: UndoOutcome,
        before: UndoDeployOffer.Before?,
        folderPath: String?,
        chosenIn chosen: WorkspaceModel?,
        in models: [WorkspaceModel] = windowModels
    ) {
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
        for destination in course.configuration.allDeployDestinations where !destinations.contains(destination.type) {
            destinations.append(destination.type)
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
    /// for what has no ruled words (a Redo, two or more sections) writes
    /// the trail line only.
    func showTheDeployOffer(_ decision: UndoDeployOffer.Decision, direction: UndoDeployOffer.Direction, courseCode: String) {
        let afterIt: String = direction == .undo ? "after an undo" : "after a redo"
        switch decision {
        case .nothing:
            return
        case .offer(let section):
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
    /// presses that section's own Deploy, so its refusals are said as they
    /// are today; Cancel changes nothing. Acts on `offer` as presented, so
    /// the order in which the alert is dismissed cannot change the answer.
    func answerTheDeployOffer(_ offer: UndoDeployOffer.Offer, deploy: Bool) {
        if deployOfferAfterAnUndo?.id == offer.id {
            deployOfferAfterAnUndo = nil
        }
        let chose: String = deploy ? UndoDeployOffer.deployButton : UndoDeployOffer.cancelButton
        var line: String = "offered to deploy Section \(offer.section) of \(offer.courseCode) after an undo; the teacher chose \(chose)"
        if deploy {
            if let press = pressTheSectionsDeployForTheOffer {
                press(offer.courseCode, offer.section)
            } else if let folder = workspaceURL,
                      let controller = SectionWindowControllers.shared.controller(
                        folderPath: folder.path, courseCode: offer.courseCode, sectionNumber: offer.section
                      ) {
                controller.pressDeploy()
            } else {
                line += "; no window shows that section, so nothing was deployed"
            }
        }
        noteTheDeployOffer(offer.courseCode, offer.section, line)
    }
}
