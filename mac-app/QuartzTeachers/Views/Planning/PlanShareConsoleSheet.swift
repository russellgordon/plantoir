import SwiftUI

/// The share's console (#709), as a section's deploy shows it, titled the
/// one way every sheet is (`SheetTitle`), with Done once the launcher has
/// finished: grey, and not the default, while it cannot be pressed.
struct PlanShareConsoleSheet: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    // MARK: - Computed properties

    /// Whether anything still runs, the moment between the share's end and
    /// the putting back included.
    var isUnderWay: Bool {
        return planRunner.runner.isRunning || planRunner.isPuttingBack
    }

    /// What Try Again does once a run has ended with something left to do:
    /// put the stopped share back (#992), or run the share or the Stop
    /// Sharing whose address is still open again (#1087). Nil for no button.
    var tryAgain: (() -> Void)? {
        if isUnderWay {
            return nil
        }
        if planRunner.stopping == .notPutBack {
            return {
                planRunner.tryPuttingBackAgain()
            }
        }
        if let choice = planRunner.runner.planStillOpenNotice?.tryAgain {
            return {
                planRunner.startAgain(choice)
            }
        }
        return nil
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            TaskProgressView(
                runner: planRunner.runner,
                title: planRunner.title,
                // Stopping a share asks "Stop this share?" first, as a deploy
                // asks (Russell, 2026-11-19, on #988), and its Cancel holds
                // Escape and Command-Period as the deploy's does. With the
                // question turned off, they stop the share at once. A Stop
                // Sharing and a Change Password ask nothing (ruling 209.13).
                stopQuestion: planRunner.questionBeforeStopping,
                hidesSiteLink: true,
                stillOpenNotice: planRunner.runner.planStillOpenNotice,
                onCancel: {
                    planRunner.cancel()
                },
                statusLines: planRunner.statusLines,
                cancelIsGrey: planRunner.cancelIsGrey,
                notPutBackNotice: planRunner.notPutBackNotice
            )
            HStack {
                Spacer()
                if let tryAgain {
                    Button("Done") {
                        planRunner.isShowingSheet = false
                    }
                    .keyboardShortcut(.cancelAction)
                    .accessibilityIdentifier("planShareDone")
                    Button(PlanSharingWording.tryAgain) {
                        tryAgain()
                    }
                    // Grey while a later try has the course, as the share
                    // bar's is: it could not start.
                    .defaultButton(isEnabled: !planRunner.aLaterTryHasTheCourse)
                    .accessibilityIdentifier("planShareSheetTryAgain")
                } else {
                    Button("Done") {
                        planRunner.isShowingSheet = false
                    }
                    .defaultButton(isEnabled: !isUnderWay)
                    .accessibilityIdentifier("planShareDone")
                }
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(planRunner.sheetTitle)
        .frame(minWidth: 520, minHeight: 320)
        // After Change Password (#833): the teacher must answer.
        .factsQuestionSheet(isPresented: Binding(
            get: { planRunner.isAskingAboutNewPassword },
            set: { (showing: Bool) in
                if !showing {
                    planRunner.isAskingAboutNewPassword = false
                }
            }
        )) {
            FactsQuestionSheet(
                question: PlanSharing.newPasswordQuestion(earlierYearShared: planRunner.earlierYearShared),
                identifier: "planShareNewPassword",
                goAheadIsTheDefault: true,
                goAhead: {
                    planRunner.shareAgain()
                },
                cancel: {
                    planRunner.isAskingAboutNewPassword = false
                }
            )
        }
    }
}

/// What a share is doing, under its sheet's title (#992).
struct PlanShareStatusLines: View {

    // MARK: - Stored properties

    let lines: [String]

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            ForEach(lines, id: \.self) { (line: String) in
                Text(line)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planShareStatusLines")
    }
}

/// What a stopped share's sheet says when it could not be put back (#992,
/// choice 4 of prototype page seven): a paragraph each.
struct PlanNotPutBackSummary: View {

    // MARK: - Stored properties

    let notice: PlanSharing.Notice

    // MARK: - Body

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Image(systemName: StatusColour.warning.symbolName)
                .foregroundStyle(StatusColour.warning.style)
                // Decorative: the words beside it say it all (#993, D20).
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 8) {
                Text(notice.title)
                    .bold()
                ForEach(notice.lines, id: \.self) { (line: String) in
                    Text(line)
                }
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planShareNotPutBack")
    }
}
