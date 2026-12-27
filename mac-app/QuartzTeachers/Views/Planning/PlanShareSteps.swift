import AppKit
import SwiftUI

/// The step that shows while the launcher runs and asks nothing: what it is
/// doing, and Cancel, which asks "Stop this share?" of a share first (#988).
struct PlanShareWorkingStep: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    @Binding var isShowingDetails: Bool

    @State var asking: StopQuestionAsking = StopQuestionAsking(question: nil, settings: AppSettings.shared)

    @Environment(\.controlActiveState) var controlActiveState

    // MARK: - Computed properties

    /// What the share says of itself; the phase the output shows when it says
    /// nothing.
    var lines: [String] {
        if planRunner.statusLines.isEmpty {
            return [planRunner.runner.friendlyPhase]
        }
        return planRunner.statusLines
    }

    /// The question the alert shows. Only ever asked of a share, which has
    /// one; the share's words stand in otherwise, never shown.
    var questionShown: StopQuestion {
        return planRunner.questionBeforeStopping ?? .share
    }

    var cancelKeysAreLive: Bool {
        return TaskProgressView.cancelHoldsTheKeys(
            takesTheCancelKeys: true,
            cancelIsShowing: !planRunner.cancelIsGrey,
            runIsUnderWay: planRunner.runner.isRunning,
            isAskingToStop: asking.isAsking,
            windowIsKey: controlActiveState == .key
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            PlanShareStatusLines(lines: lines)
            ProgressView()
                .progressViewStyle(.linear)
            WhyTakingLongButton()
            PlanShareDetails(runner: planRunner.runner, isShowingDetails: $isShowingDetails)
            HStack {
                DialogHelpButton(.sharePlan)
                TaskCancelButton(
                    title: "Cancel",
                    accessibilityIdentifier: "taskCancelButton",
                    holdsTheCancelKeys: cancelKeysAreLive,
                    isEnabled: !planRunner.cancelIsGrey,
                    action: {
                        pressCancel()
                    }
                )
                .stopQuestionAlert(asking, question: questionShown, stop: {
                    asking.chooseStop()
                    planRunner.cancel()
                })
                Spacer()
            }
        }
        .onChange(of: planRunner.cancelIsGrey) {
            // The share can no longer be stopped: an open question goes.
            if planRunner.cancelIsGrey {
                asking.taskEnded()
            }
        }
    }

    // MARK: - Functions

    /// By click or by key. The question is the one of the work running now:
    /// the sheet goes on from a Change Password, which asks nothing, to a
    /// share, which does.
    func pressCancel() {
        asking.question = planRunner.questionBeforeStopping
        if asking.pressCancel(taskCanStillBeStopped: !planRunner.cancelIsGrey) {
            planRunner.cancel()
        }
    }
}

/// "Show Details" and the launcher's own output, filling what is left of the
/// sheet above its buttons.
struct PlanShareDetails: View {

    // MARK: - Stored properties

    let runner: ScriptRunner

    @Binding var isShowingDetails: Bool

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            TaskDetailsButton(isShowingDetails: $isShowingDetails)
            // The row's own side margin, so its arrow lines up with the text.
            .padding(.leading, -12)
            if isShowingDetails {
                TaskConsoleView(runner: runner, allLegs: nil)
                    .frame(minHeight: 120, idealHeight: 200, maxHeight: .infinity)
                    .clipped()
            } else {
                Spacer(minLength: 0)
            }
        }
        .frame(maxHeight: .infinity, alignment: .top)
    }
}

/// The step that asks for the token, the Account ID, or the plans' username or
/// password.
struct PlanShareCredentialStep: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner
    let request: CredentialRequest

    // MARK: - Computed properties

    var canContinue: Bool {
        return CredentialRequestSheet.canSend(planRunner.typedAnswer, for: request)
    }

    // MARK: - Body

    var body: some View {
        @Bindable var planRunner = planRunner
        VStack(alignment: .leading, spacing: 16) {
            PlanShareStepHeading(question: request.title, explanation: request.explanation, identifier: "planShareCredential")
            CredentialRequestForm(
                request: request,
                answer: $planRunner.typedAnswer,
                refusedAnswer: nil,
                takesTheKeys: true,
                onSubmit: {
                    goOn()
                }
            )
            .frame(maxWidth: 460, alignment: .leading)
            // A new question, a new box with the keys in it.
            .id(request.name)
            if let problem = planRunner.whyItAsksAgain {
                Text(problem)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("credentialProblem")
            }
            Spacer(minLength: 0)
            HStack {
                DialogHelpButton(.sharePlan)
                Button("Cancel", role: .cancel) {
                    planRunner.cancelAtAQuestion()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("planShareCredentialCancel")
                Spacer()
                Button("Continue") {
                    goOn()
                }
                .defaultButton(isEnabled: canContinue)
                .accessibilityIdentifier("credentialSendButton")
            }
        }
    }

    // MARK: - Functions

    func goOn() {
        if canContinue {
            planRunner.sendTheAnswer(CredentialRequestSheet.answerToSend(planRunner.typedAnswer, for: request))
        }
    }
}

/// A step for any other question the launcher asks. None is expected of a
/// share.
struct PlanSharePlainQuestionStep: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    // MARK: - Body

    var body: some View {
        @Bindable var planRunner = planRunner
        VStack(alignment: .leading, spacing: 16) {
            PlanShareStepHeading(
                question: "Input required", explanation: planRunner.runner.pendingQuestion, identifier: "planSharePlainQuestion"
            )
            TextField("Your answer", text: $planRunner.typedAnswer)
                .borderedTextField()
                .frame(maxWidth: 460)
                .accessibilityIdentifier("taskAnswerField")
            Spacer(minLength: 0)
            HStack {
                DialogHelpButton(.sharePlan)
                Button("Cancel", role: .cancel) {
                    planRunner.cancelAtAQuestion()
                }
                .keyboardShortcut(.cancelAction)
                Spacer()
                Button("Send") {
                    planRunner.sendTheAnswer(planRunner.typedAnswer)
                }
            }
        }
    }
}

/// A step that asks with its facts as rows: "Share without a password?", and
/// "Share the plans again with the new password?" (#833, #834).
struct PlanShareQuestionStep: View {

    // MARK: - Stored properties

    let question: FactsQuestion

    /// Prefixes the controls' accessibility identifiers.
    let identifier: String

    /// Never for the question about a password: Return shares nothing (#973).
    let goAheadIsTheDefault: Bool

    /// Back, on the question that comes after the files.
    var goBack: (() -> Void)? = nil

    let goAhead: () -> Void
    let cancel: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            PlanShareStepHeading(question: question.title, explanation: question.message, identifier: identifier)
            FactsQuestionFacts(rows: question.rows, identifier: identifier)
                .frame(maxWidth: FactsQuestionSheet.width, alignment: .leading)
            Spacer(minLength: 0)
            HStack {
                DialogHelpButton(.sharePlan)
                Button(question.cancel, role: .cancel) {
                    cancel()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("\(identifier)Cancel")
                Spacer()
                if let goBack {
                    Button(PlanSharingWording.back) {
                        goBack()
                    }
                    .accessibilityIdentifier("\(identifier)Back")
                }
                Button(question.action) {
                    goAhead()
                }
                .defaultButton(isEnabled: true, isTheDefault: goAheadIsTheDefault)
                .accessibilityIdentifier("\(identifier)GoAhead")
            }
        }
    }
}

/// How the run ended: what it did, or what did not happen, why, and Try Again.
struct PlanShareResultStep: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    @Binding var isShowingDetails: Bool

    static let done: String = "Done"

    // MARK: - Computed properties

    /// What Try Again does; nil for no button.
    ///
    /// It puts a stopped share back (#992), runs again the share or the Stop
    /// Sharing whose address is still open (#1087), or starts what failed
    /// once more.
    var tryAgain: (() -> Void)? {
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
        if planRunner.outcome == .done || planRunner.outcome == .nothingToTell {
            return nil
        }
        return {
            planRunner.tryAgain()
        }
    }

    /// Whether the sheet is closing on a run that was cancelled or put back.
    var closesWithoutAWord: Bool {
        return planRunner.outcome == .nothingToTell && !planRunner.isShowingSheet
    }

    var builderTrouble: BuilderTrouble? {
        return TaskProgressView.builderTrouble(of: planRunner.runner)
    }

    // MARK: - Body

    var body: some View {
        if !closesWithoutAWord {
            VStack(alignment: .leading, spacing: 10) {
                howItEnded
                PlanShareDetails(runner: planRunner.runner, isShowingDetails: $isShowingDetails)
                HStack {
                    DialogHelpButton(.sharePlan)
                    Spacer()
                    if let tryAgain {
                        Button(PlanShareResultStep.done) {
                            planRunner.closeTheSheet()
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
                        Button(PlanShareResultStep.done) {
                            planRunner.closeTheSheet()
                        }
                        .defaultButton(isEnabled: true)
                        .accessibilityIdentifier("planShareDone")
                    }
                }
            }
            .onAppear {
                openTheDetailsWhenTheyListWhatToFix()
            }
        }
    }

    @ViewBuilder
    var howItEnded: some View {
        if let couldNotStart = planRunner.couldNotStart {
            // The last thing pressed, so it comes before how an earlier run
            // ended.
            PlanShareFailureSummary(says: nil, why: couldNotStart)
        } else if let notPutBackNotice = planRunner.notPutBackNotice {
            PlanNotPutBackSummary(notice: notPutBackNotice)
            if let builderTrouble {
                BuilderTroubleView(trouble: builderTrouble, task: .other)
            }
        } else if let builderTrouble {
            BuilderTroubleView(trouble: builderTrouble, task: .other)
        } else if let stillOpenNotice = planRunner.runner.planStillOpenNotice {
            PlanStillOpenSummary(notice: stillOpenNotice)
        } else {
            switch planRunner.outcome {
            case .done:
                Label(PlanShareResultStep.done, systemImage: "checkmark.circle.fill")
                    .foregroundStyle(StatusColour.finished.style)
                    .accessibilityIdentifier("planShareIsDone")
                if let address = planRunner.sharedAddress {
                    PlanShareAddressRow(address: address)
                }
            case .failed(let says, let why):
                PlanShareFailureSummary(says: says, why: why)
            case .nothingToTell:
                EmptyView()
            }
        }
    }

    // MARK: - Functions

    /// Only the details hold the things in the plans that need fixing first.
    /// After any other failure they stay closed, one with no known cause
    /// included (ruling 269.5). Disclosure controls: "Use a disclosure control
    /// to hide details until they're relevant."
    func openTheDetailsWhenTheyListWhatToFix() {
        if planRunner.notPutBackNotice != nil || builderTrouble != nil || planRunner.runner.planStillOpenNotice != nil {
            return
        }
        if planRunner.theDetailsListWhatToFix {
            isShowingDetails = true
        }
    }
}

/// What did not happen, with the sign of something wrong, then why
/// (unitPlanning.share.oneSheet.failed). When Plantoir does not know why, what
/// to do instead, a line each (`noKnownCause`, ruling 269.5). Writing: "be
/// clear about what someone can do to fix it."
struct PlanShareFailureSummary: View {

    // MARK: - Stored properties

    let says: String?
    let why: String?

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let says {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    Image(systemName: StatusColour.blocking.filledSymbolName)
                        .foregroundStyle(StatusColour.blocking.style)
                        .accessibilityHidden(true)
                    Text(says)
                        .bold()
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("planShareFailure")
                }
            }
            if let why {
                Text(why)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("planShareFailureWhy")
            } else {
                Text(PlanSharingWording.tryAgainAdvice)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("planShareFailureTryAgain")
                Text(PlanSharingWording.reportIfItHappensAgain)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("planShareFailureReport")
            }
        }
        .accessibilityElement(children: .contain)
    }
}

/// The plans' address, and Copy Link.
struct PlanShareAddressRow: View {

    // MARK: - Stored properties

    let address: String

    // MARK: - Body

    var body: some View {
        HStack(spacing: 8) {
            if let link = URL(string: address) {
                Link(address, destination: link)
                    .accessibilityIdentifier("planShareAddress")
            } else {
                Text(address)
            }
            Button(PlanSharingWording.copyLink) {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(address, forType: .string)
            }
            .accessibilityIdentifier("planShareCopyLink")
            Spacer()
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
/// choice 4 of prototype page seven): a paragraph each, with no sign (ruling
/// 221.3).
struct PlanNotPutBackSummary: View {

    // MARK: - Stored properties

    let notice: PlanSharing.Notice

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(notice.title)
                .bold()
            ForEach(notice.lines, id: \.self) { (line: String) in
                Text(line)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planShareNotPutBack")
    }
}

/// What a share's sheet says when it ended with the plans' address still open
/// (#1087, ruling 187): the notice's title in bold with no sign (ruling
/// 221.3), then its sentences, a paragraph each.
struct PlanStillOpenSummary: View {

    // MARK: - Stored properties

    let notice: PlanSharing.Notice

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(notice.title)
                .bold()
            ForEach(notice.lines, id: \.self) { (line: String) in
                Text(line)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planStillOpenSummary")
    }
}
