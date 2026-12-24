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

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            TaskProgressView(
                runner: planRunner.runner,
                title: planRunner.title,
                // Stopping a share asks "Stop this share?" first, as a deploy
                // asks (Russell, 2026-11-19, on #988), and its Cancel holds
                // Escape and Command-Period as the deploy's does. With the
                // question turned off, they stop the share at once.
                stopQuestion: .share,
                hidesSiteLink: true,
                onCancel: {
                    planRunner.cancel()
                },
                statusLines: planRunner.statusLines,
                cancelIsGrey: planRunner.cancelIsGrey,
                stopMessage: planRunner.stopMessage,
                notPutBackNotice: planRunner.notPutBackNotice
            )
            HStack {
                Spacer()
                Button("Done") {
                    planRunner.isShowingSheet = false
                }
                .defaultButton(isEnabled: !isUnderWay, isTheDefault: planRunner.stopping != .notPutBack)
                .accessibilityIdentifier("planShareDone")
                if planRunner.stopping == .notPutBack {
                    Button(PlanSharingWording.tryAgain) {
                        planRunner.tryPuttingBackAgain()
                    }
                    .keyboardShortcut(.defaultAction)
                    .accessibilityIdentifier("planSharePutBackTryAgain")
                }
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(PlanSharingWording.consoleSheetTitle)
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
