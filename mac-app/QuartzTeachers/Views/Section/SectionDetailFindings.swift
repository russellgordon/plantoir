import SwiftUI

/// The section page's band about what its last build found (#991): where its
/// two lines come from, and what their buttons do. Nothing here opens an
/// alert or a sheet except the press of Review….
extension SectionDetailView {

    // MARK: - Computed properties

    /// "2 new problems in ICS3U Section 1.", while a problem is unanswered.
    var problemsLine: String? {
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        return SectionProblemsWording.bandLine(
            newCount: SectionProblems.shared.unansweredCount(
                folder: folder, courseCode: course.code, sectionNumber: sectionNumber
            ),
            course: course.displayCode, section: sectionNumber
        )
    }

    /// "Pages students can see link to 3 hidden pages.", while unanswered.
    var hiddenPagesLine: String? {
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        return LinksChecklistWording.bandLine(count: SectionProblems.shared.hiddenPagesCount(
            folder: folder, courseCode: course.code, sectionNumber: sectionNumber
        ))
    }

    var findingsBand: some View {
        SectionFindingsBand(
            problemsLine: problemsLine,
            hiddenPagesLine: hiddenPagesLine,
            canReview: !workspace.startOfYearGroupWaits(course.code),
            canDismissHiddenPages: !workspace.folderIsAway,
            showProblems: showTheNewProblems,
            dismissProblems: {
                answerTheProblemsLine("Dismiss")
            },
            reviewHiddenPages: reviewTheHiddenPages,
            dismissHiddenPages: dismissTheHiddenPagesLine
        )
        .onChange(of: problemsLine, initial: true) { _, sentence in
            tellVoiceOver(sentence, line: "problems")
        }
        .onChange(of: hiddenPagesLine, initial: true) { _, sentence in
            tellVoiceOver(sentence, line: "hidden pages")
        }
        // An Edit ▸ Undo or Redo chosen in any window on this folder: a
        // Dismiss taken back brings the line back here at once.
        .onChange(of: workspace.undoResultsShown) { (_: Int, _: Int) in
            reloadTheHiddenPages()
        }
        // Back again: what was not read while the drive was away.
        .onChange(of: workspace.folderIsAway) { _, isAway in
            if !isAway {
                reloadTheFindings()
                reloadTheCoverage(afterThisRunsMarker: false)
            }
        }
    }

    // MARK: - Functions

    /// Reads what the band says again: the course's Problems records, and
    /// the hidden pages the last build found links to.
    func reloadTheFindings() {
        reloadTheProblems()
        reloadTheHiddenPages()
    }

    /// The hidden pages' line alone, for every window showing the section.
    /// Left as it is while the folder's drive is not connected (#1068).
    func reloadTheHiddenPages() {
        guard let folder = workspace.workspaceURL, !workspace.folderIsAway else {
            return
        }
        SectionProblems.shared.reloadTheHiddenPages(folder: folder, course: course, sectionNumber: sectionNumber)
    }

    /// Show: the Problems tab, which names each problem.
    func showTheNewProblems() {
        guard let folder = workspace.workspaceURL else {
            return
        }
        answerTheProblemsLine("Show")
        SectionProblems.shared.show(.problems, folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
    }

    /// Remembers the answer to the problems line, and puts it on the trail.
    func answerTheProblemsLine(_ answer: String) {
        guard let folder = workspace.workspaceURL else {
            return
        }
        SectionProblems.shared.answer(
            with: answer, folder: folder, courseCode: course.code, sectionNumber: sectionNumber
        )
    }

    /// Review…: the list of those pages, as the section's menu opens it.
    func reviewTheHiddenPages() {
        guard let workspaceURL = workspace.workspaceURL else {
            return
        }
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: reviewTheHiddenPages) {
            return
        }
        let opened: LinksChecklistSheetModel? = LinksChecklistSheetModel.opened(
            .fromTheBand, course: course, sectionNumber: sectionNumber, workspaceURL: workspaceURL
        )
        if (opened?.hasNothingToList ?? true)
            && workspace.stopsBecauseTheFolderIsAway(goingOnWith: reviewTheHiddenPages) {
            return
        }
        linksChecklist = opened
        if linksChecklist == nil {
            // The build since has nothing to list: the line goes.
            reloadTheHiddenPages()
        }
    }

    /// While the folder is away the answer could not be kept, so the line
    /// stays and the window says why (#1068).
    func dismissTheHiddenPagesLine() {
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: dismissTheHiddenPagesLine) {
            return
        }
        if let offer = LinksChecklistOffer.read(courseDirectory: course.directoryURL, section: sectionNumber)?.offer {
            let answered: LinksChecklistAnswered? = LinksChecklistAnswered.read(
                courseDirectory: course.directoryURL, section: sectionNumber
            )
            LinksChecklistPublisher.dismiss(
                offer: offer, answered: answered, course: course, sectionNumber: sectionNumber
            )
        }
        reloadTheHiddenPages()
    }

    /// VoiceOver hears a line once, when it appears or its words change (HIG,
    /// VoiceOver: "Inform VoiceOver when visible content or layout changes
    /// occur").
    func tellVoiceOver(_ sentence: String?, line: String) {
        guard let folder = workspace.workspaceURL else {
            return
        }
        SectionProblems.shared.announceOnce(
            sentence, line: line, folder: folder, courseCode: course.code, sectionNumber: sectionNumber
        )
    }
}
