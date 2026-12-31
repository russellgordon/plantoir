import SwiftUI

/// The one sheet a share of a course's unit plans has, from the press on the
/// share bar to its end (#992, unitPlanning.share.oneSheet). It changes in
/// place through its steps, and no other sheet is ever put over it. Sheets,
/// https://developer.apple.com/design/human-interface-guidelines/sheets:
/// "Display only one sheet at a time from the main interface."
///
/// Which step shows is `PlanShareRunner.step`, worked out from the running
/// launcher every time. What the teacher types and moves is the runner's,
/// never a step's: a line of output takes a step away for a moment.
struct PlanShareSheet: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    /// Whether the launcher's own output shows, on the steps that have it.
    @State var isShowingDetails: Bool = false

    // MARK: - Computed properties

    /// The size of the two tables, or of a line and its buttons. One size
    /// from the start of a run to its end. Sheets: "Present a sheet in a
    /// reasonable default size."
    var smallestSize: CGSize {
        return planRunner.isTheSizeOfTheFiles ? CGSize(width: 900, height: 500) : sizeWithoutTheFiles
    }

    var idealSize: CGSize {
        return planRunner.isTheSizeOfTheFiles ? CGSize(width: 1040, height: 580) : sizeWithoutTheFiles
    }

    /// A Change Password has the two boxes, and room for what is wrong with a
    /// password.
    var sizeWithoutTheFiles: CGSize {
        let asksForAPassword: Bool = CourseActivity.PlanWork.of(planRunner.choice) == .changingPassword
        return CGSize(width: 520, height: asksForAPassword ? 400 : 320)
    }

    /// Only the last step may be closed by the system. Its Done takes Return
    /// when it is the one button there, and a sheet closes itself on Escape.
    var hasItsOwnCancel: Bool {
        return planRunner.step != .result
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            switch planRunner.step {
            case .lastName:
                PlanShareLastNameStep(planRunner: planRunner)
            case .usernameAndPassword:
                PlanShareUsernameAndPasswordStep(planRunner: planRunner)
            case .working:
                PlanShareWorkingStep(planRunner: planRunner, isShowingDetails: $isShowingDetails)
            case .credential:
                if let request = planRunner.runner.pendingCredentialRequest {
                    PlanShareCredentialStep(planRunner: planRunner, request: request)
                }
            case .files:
                if let tables = planRunner.runner.planShareTables {
                    PlanShareFilesStep(
                        model: tables,
                        asksAboutThePasswordNext: planRunner.runner.planShareWarns,
                        goOn: {
                            planRunner.goOnFromTheFiles()
                        },
                        cancel: {
                            planRunner.cancelAtAQuestion()
                        }
                    )
                }
            case .passwordQuestion:
                if let tables = planRunner.runner.planShareTables {
                    PlanShareQuestionStep(
                        question: PlanSharing.warningQuestion(
                            shared: tables.sharedCount,
                            heldBack: tables.heldBackCount,
                            keysInShared: tables.answerKeysInShared
                        ),
                        identifier: "planShareWarning",
                        goAheadIsTheDefault: false,
                        goBack: {
                            planRunner.goBackToTheFiles()
                        },
                        goAhead: {
                            planRunner.shareTheFiles()
                        },
                        cancel: {
                            planRunner.cancelAtAQuestion()
                        }
                    )
                }
            case .plainQuestion:
                PlanSharePlainQuestionStep(planRunner: planRunner)
            case .newPasswordQuestion:
                PlanShareQuestionStep(
                    question: PlanSharing.newPasswordQuestion(earlierYearShared: planRunner.earlierYearShared),
                    identifier: "planShareNewPassword",
                    goAheadIsTheDefault: true,
                    goAhead: {
                        planRunner.shareAgain()
                    },
                    cancel: {
                        planRunner.closeTheSheet()
                    }
                )
            case .result:
                PlanShareResultStep(planRunner: planRunner, isShowingDetails: $isShowingDetails)
            }
        }
        .padding([.horizontal, .bottom], 20)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .sheetTitle(planRunner.sheetTitle, identifier: "planShareSheetTitle")
        .frame(
            minWidth: smallestSize.width, idealWidth: idealSize.width, maxWidth: .infinity,
            minHeight: smallestSize.height, idealHeight: idealSize.height, maxHeight: .infinity
        )
        .interactiveDismissDisabled(hasItsOwnCancel)
        .onChange(of: planRunner.runner.pendingQuestion, initial: true) {
            planRunner.beginTheAnswer()
        }
        .onChange(of: planRunner.step, initial: true) {
            planRunner.beginTheAnswer()
            sayTheStep()
        }
    }

    // MARK: - Functions

    /// Tells VoiceOver what the sheet has changed to; nothing as it closes.
    func sayTheStep() {
        if !planRunner.isShowingSheet {
            return
        }
        switch planRunner.step {
        case .lastName:
            PlanShareAnnouncer.say(PlanShareAnswersWording.lastNameHeading)
        case .usernameAndPassword:
            PlanShareAnnouncer.say(PlanShareAnswersWording.heading)
        case .working:
            break
        case .credential:
            PlanShareAnnouncer.say(planRunner.runner.pendingCredentialRequest?.title ?? "")
        case .files:
            PlanShareAnnouncer.say(PlanSharingWording.listsSheetTitle)
        case .passwordQuestion:
            PlanShareAnnouncer.say(PlanSharingWording.crawlerWarningTitle)
        case .plainQuestion:
            PlanShareAnnouncer.say(planRunner.runner.pendingQuestion)
        case .newPasswordQuestion:
            PlanShareAnnouncer.say(PlanSharingWording.newPasswordSavedTitle)
        case .result:
            switch planRunner.outcome {
            case .failed(let says, let why):
                PlanShareAnnouncer.say(says ?? why ?? "")
            case .done:
                PlanShareAnnouncer.say(PlanShareResultStep.done)
            case .nothingToTell:
                break
            }
        }
    }
}

/// What a step asks, under the sheet's title: bold and a little smaller than
/// the title's `.headline`, with the sentence under it the same smaller size
/// (Russell's ruling 269.4). Typography,
/// https://developer.apple.com/design/human-interface-guidelines/typography:
/// "Adjust font weight, size, and color as needed to emphasize important
/// information and help people visualize hierarchy."
struct PlanShareStepHeading: View {

    // MARK: - Stored properties

    let question: String
    let explanation: String
    let identifier: String

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(question)
                .font(.callout.bold())
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("\(identifier)Title")
            if !explanation.isEmpty {
                Text(explanation)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("\(identifier)Message")
            }
        }
    }
}
