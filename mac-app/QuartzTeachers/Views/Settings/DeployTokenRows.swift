import SwiftUI

/// One destination's token in Plantoir ▸ Settings ▸ Deploying (#696): the
/// token as dots or "None yet", Add Token… or Remove Token and Change Token…,
/// the status line and Check Again, with the sheet and the questions they open. The words are `DeployTokenWording`.
struct DeployTokenRows: View {

    // MARK: - Stored properties

    @Bindable var panel: DeployTokenPanel

    /// The question about the class websites that was last on screen.
    @State private var lastWebsitesQuestion: FactsQuestion?

    // MARK: - Computed properties

    /// The question the sheet shows, or nil when it shows the box. While the
    /// sheet closes on a question, that question.
    var questionInTheSheet: FactsQuestion? {
        if let asked = panel.websitesQuestion {
            return asked
        }
        return panel.isShowingChange ? nil : lastWebsitesQuestion
    }

    var service: String {
        return panel.destination.serviceName
    }

    /// The mark the status line wears when something needs doing, or nil: red
    /// for a token that does not work, the triangle for one that ends soon or
    /// is past its end date (`problemMarks`, ruling 278.1).
    var statusMark: StatusColour? {
        guard case .answered(let answer) = panel.status else {
            return nil
        }
        if answer.answer == "refused" {
            return .blocking
        }
        if answer.answer == "accepted" {
            let reading: DeployTokenEndDate.Reading = DeployTokenEndDate.reading(
                endsOn: answer.endsOn, now: Date(), timeZone: TimeZone.current
            )
            if reading.state == .endsSoon || reading.state == .ended {
                return .warning
            }
        }
        return nil
    }

    /// The status line's colour: its mark's, or that of ordinary words.
    var statusStyle: AnyShapeStyle {
        if let statusMark {
            return AnyShapeStyle(statusMark.style)
        }
        return AnyShapeStyle(Color.primary)
    }

    /// The status line has a checkmark when the token works and nothing needs
    /// doing.
    var isConnected: Bool {
        guard case .answered(let answer) = panel.status else {
            return false
        }
        return answer.answer == "accepted" && statusMark == nil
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
                    .disabled(!panel.canRemove)
                    .accessibilityIdentifier("\(panel.destination.rawValue)RemoveTokenButton")
                    Button(DeployTokenWording.changeButton) {
                        panel.openTheSheet()
                    }
                    .disabled(!panel.canChange)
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
                            .foregroundStyle(StatusColour.finished.style)
                            .accessibilityHidden(true)
                    }
                    StatusColour.sentence(panel.statusLine(), wornAs: statusMark)
                        .foregroundStyle(statusStyle)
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
        // One sheet, never one over another (Apple's HIG, Sheets: "close the
        // first sheet before displaying the new one. If necessary, you can
        // display the first sheet again"): a question about the class
        // websites takes the box's place, and the box comes back, with what
        // was pasted, while the token is checked again.
        .sheet(isPresented: $panel.isShowingChange, onDismiss: {
            // Closed by any route but a button: answered Cancel (#987).
            if panel.isAskingAboutWebsites {
                panel.keepTheOldToken()
            }
        }) {
            if let question = questionInTheSheet {
                websitesQuestionSheet(question)
            } else {
                CredentialRequestSheet(
                    request: panel.destination.credentialRequest,
                    initialAnswer: panel.pasteForTheSheet,
                    confirmTitle: DeployTokenWording.changeConfirm,
                    title: DeployTokenWording.filled(
                        panel.isAdding ? DeployTokenWording.addTitle : DeployTokenWording.changeTitle, ["service": service]
                    ),
                    problem: panel.sheetProblem,
                    problemIsTheAnswer: panel.sheetProblemIsTheToken,
                    isBusy: panel.isSaving,
                    busyMessage: DeployTokenWording.filled(DeployTokenWording.checkingNewToken, ["service": service]),
                    keepsTheAnswer: true,
                    helpPage: .deployTokens,
                    onSend: { pasted in
                        Task { @MainActor in
                            await panel.save(pasted: pasted)
                        }
                    },
                    onCancel: {
                        panel.cancelChange()
                    }
                )
            }
        }
        // The question as it was asked is kept while the sheet closes on it.
        .onChange(of: panel.websitesQuestion) { (_: FactsQuestion?, asked: FactsQuestion?) in
            if let asked {
                lastWebsitesQuestion = asked
            }
        }
        .factsQuestionSheet(isPresented: $panel.isAskingToRemove) {
            FactsQuestionSheet(
                question: DeployTokenWording.removeQuestion(destination: panel.destination),
                identifier: "\(panel.destination.rawValue)RemoveToken",
                helpPage: .deployTokens,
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

    // MARK: - Functions

    /// Either question about the class websites.
    func websitesQuestionSheet(_ question: FactsQuestion) -> some View {
        FactsQuestionSheet(
            question: question,
            identifier: "\(panel.destination.rawValue)TokenWebsites",
            goAheadIsTheDefault: DeployTokenRows.goAheadTakesReturn(question),
            otherGoAhead: {
                panel.useTheNewTokenAnyway()
            },
            helpPage: .deployTokens,
            goAhead: {
                if question.otherAction != nil {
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

    /// Try Again changes nothing, so it takes Return (#925). The other
    /// question has no default: its only way forward would move students'
    /// links.
    static func goAheadTakesReturn(_ question: FactsQuestion) -> Bool {
        return question.otherAction != nil
    }
}
