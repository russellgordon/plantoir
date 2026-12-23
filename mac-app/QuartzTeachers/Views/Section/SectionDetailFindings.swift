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
        return LinksChecklistWording.bandLine(count: hiddenPagesLinked)
    }

    var findingsBand: some View {
        SectionFindingsBand(
            problemsLine: problemsLine,
            hiddenPagesLine: hiddenPagesLine,
            canReview: !deployRun.isBusy,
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
    }

    // MARK: - Functions

    /// Reads what the band says again: the course's Problems records, and
    /// the hidden pages the last build found links to.
    func reloadTheFindings() {
        reloadTheProblems()
        reloadTheHiddenPages()
    }

    /// Two small files, read when one can have changed and never while the
    /// view is drawn (`linksChecklist.offeredWhen.whenItIsRead`).
    func reloadTheHiddenPages() {
        let offer: LinksChecklistOffer? = LinksChecklistOffer.read(
            courseDirectory: course.directoryURL, section: sectionNumber
        )?.offer
        let answered: LinksChecklistAnswered? = LinksChecklistAnswered.read(
            courseDirectory: course.directoryURL, section: sectionNumber
        )
        let count: Int = LinksChecklistGate.bandCount(
            offer: offer, answered: answered, isKeptForReference: course.isKeptForReference
        )
        if hiddenPagesLinked != count {
            hiddenPagesLinked = count
        }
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
        linksChecklist = LinksChecklistSheetModel.opened(
            .fromTheBand, course: course, sectionNumber: sectionNumber, workspaceURL: workspaceURL
        )
        if linksChecklist == nil {
            // The build since has nothing to list: the line goes.
            reloadTheHiddenPages()
        }
    }

    func dismissTheHiddenPagesLine() {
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
        let isNew: Bool = SectionProblems.shared.isNewToVoiceOver(
            sentence, line: line, folder: folder, courseCode: course.code, sectionNumber: sectionNumber
        )
        if isNew, let sentence {
            AccessibilityNotification.Announcement(sentence).post()
        }
    }
}
