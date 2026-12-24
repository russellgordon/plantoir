import SwiftUI

/// One destination's token in Plantoir ▸ Settings ▸ Deploying (#696): the
/// token as dots or "None yet", Add Token… or Remove Token and Change Token…,
/// the status line and Check Again, with the sheet and the questions they open. The words are `DeployTokenWording`.
struct DeployTokenRows: View {

    // MARK: - Stored properties

    @Bindable var panel: DeployTokenPanel

    /// The question about the class websites that is, or was last, on
    /// screen, and whether it is showing.
    @State private var shownWebsitesQuestion: FactsQuestion?
    @State private var isShowingTheWebsitesQuestion: Bool = false

    // MARK: - Computed properties

    var service: String {
        return panel.destination.serviceName
    }

    /// The status line is orange when something needs doing.
    var statusNeedsAttention: Bool {
        guard case .answered(let answer) = panel.status else {
            return false
        }
        if answer.answer == "refused" {
            return true
        }
        if answer.answer == "accepted" {
            let reading: DeployTokenEndDate.Reading = DeployTokenEndDate.reading(
                endsOn: answer.endsOn, now: Date(), timeZone: TimeZone.current
            )
            return reading.state == .endsSoon || reading.state == .ended
        }
        return false
    }

    /// The status line has a checkmark when the token works and nothing needs
    /// doing.
    var isConnected: Bool {
        guard case .answered(let answer) = panel.status else {
            return false
        }
        return answer.answer == "accepted" && !statusNeedsAttention
    }

    var isChecking: Bool {
        return panel.status == .checking
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            LabeledContent(DeployTokenWording.tokenLabel) {
                if panel.hasNoToken {
                    Text(DeployTokenWording.filled(DeployTokenWording.statusNotConnected, ["service": service]))
                        .accessibilityIdentifier("\(panel.destination.rawValue)NoToken")
                } else if panel.hasSavedToken {
                    // Dots, never the token: the app cannot read it.
                    Text(verbatim: "••••••••••••")
                        .accessibilityHidden(true)
                }
            }
            HStack {
                Spacer()
                if panel.hasNoToken {
                    Button(DeployTokenWording.addButton) {
                        panel.openTheSheet()
                    }
                    .disabled(panel.status == .noWorkingFolder)
                    .accessibilityIdentifier("\(panel.destination.rawValue)AddTokenButton")
                } else {
                    Button(DeployTokenWording.removeButton) {
                        panel.isAskingToRemove = true
                    }
                    .disabled(!panel.hasSavedToken)
                    .accessibilityIdentifier("\(panel.destination.rawValue)RemoveTokenButton")
                    Button(DeployTokenWording.changeButton) {
                        panel.openTheSheet()
                    }
                    .disabled(panel.status == .noWorkingFolder)
                    .accessibilityIdentifier("\(panel.destination.rawValue)ChangeTokenButton")
                }
            }
            if panel.showsTheStatusLine {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    if isChecking {
                        ProgressView()
                            .controlSize(.small)
                    } else if isConnected {
                        Image(systemName: "checkmark")
                            .foregroundStyle(.green)
                            .accessibilityHidden(true)
                    }
                    StatusColour.sentence(panel.statusLine(), wornAs: statusNeedsAttention ? .warning : nil)
                        .foregroundStyle(statusNeedsAttention ? AnyShapeStyle(StatusColour.warning.style) : AnyShapeStyle(Color.primary))
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("\(panel.destination.rawValue)TokenStatus")
                    Spacer()
                    Button(DeployTokenWording.checkAgainButton) {
                        Task { @MainActor in
                            await panel.check()
                        }
                    }
                    .buttonStyle(.link)
                    .disabled(isChecking)
                    .accessibilityIdentifier("\(panel.destination.rawValue)CheckTokenAgainButton")
                }
            }
        }
        .sheet(isPresented: $panel.isShowingChange) {
            CredentialRequestSheet(
                request: panel.destination.credentialRequest,
                confirmTitle: DeployTokenWording.changeConfirm,
                title: DeployTokenWording.filled(
                    panel.isAdding ? DeployTokenWording.addTitle : DeployTokenWording.changeTitle, ["service": service]
                ),
                problem: panel.sheetProblem,
                problemIsTheAnswer: panel.sheetProblemIsTheToken,
                isBusy: panel.isSaving,
                busyMessage: DeployTokenWording.filled(DeployTokenWording.checkingNewToken, ["service": service]),
                keepsTheAnswer: true,
                helpAnchor: DeployTokenWording.helpAnchor,
                onSend: { pasted in
                    Task { @MainActor in
                        await panel.save(pasted: pasted)
                    }
                },
                onCancel: {
                    panel.cancelChange()
                }
            )
            // Both questions about the class websites. Closed by any route but
            // a button, they are answered Cancel (#987).
            .factsQuestionSheet(isPresented: $isShowingTheWebsitesQuestion) {
                FactsQuestionSheet(
                    question: shownWebsitesQuestion
                        ?? DeployTokenWording.sitesNotCheckedQuestion(places: [], destination: panel.destination),
                    identifier: "\(panel.destination.rawValue)TokenWebsites",
                    // Try Again changes nothing, so it takes Return (#925).
                    // The other question has no default: its only way
                    // forward would move students' links.
                    goAheadIsTheDefault: shownWebsitesQuestion?.otherAction != nil,
                    otherGoAhead: {
                        panel.useTheNewTokenAnyway()
                    },
                    goAhead: {
                        if shownWebsitesQuestion?.otherAction != nil {
                            panel.tryAgain()
                        } else {
                            panel.useTheNewTokenAnyway()
                        }
                    },
                    cancel: {
                        panel.keepTheOldToken()
                    }
                )
            }
            // The question as it was asked is kept while its sheet closes.
            .onChange(of: panel.websitesQuestion) { (_: FactsQuestion?, asked: FactsQuestion?) in
                if let asked {
                    shownWebsitesQuestion = asked
                }
                isShowingTheWebsitesQuestion = asked != nil
            }
        }
        .factsQuestionSheet(isPresented: $panel.isAskingToRemove) {
            FactsQuestionSheet(
                question: DeployTokenWording.removeQuestion(destination: panel.destination),
                identifier: "\(panel.destination.rawValue)RemoveToken",
                goAhead: {
                    panel.isAskingToRemove = false
                    Task { @MainActor in
                        await panel.remove()
                    }
                },
                cancel: {
                    panel.isAskingToRemove = false
                }
            )
        }
    }
}
