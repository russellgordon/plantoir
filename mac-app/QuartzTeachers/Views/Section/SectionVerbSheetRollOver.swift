import SwiftUI

/// Classes ▸ Roll Over…'s choosing stage (#897 piece B), in its
/// own file so the sheet's main file changes by a case or two
/// (`SectionVerbSheet.swift`, which #900's tree of checkboxes rebuilds next).
extension SectionVerbSheet {

    // MARK: - Roll Over…

    /// The dates the rollover will use, a line when they look like last
    /// year's, then the website: the question with NOTHING chosen where the
    /// section has a website (the window's own question, guessing neither
    /// answer), or one line saying why there is no question
    /// (`RollOverFromTheMenu.website`).
    @ViewBuilder
    var rollOverChoosing: some View {
        if let showing = rollOverDomainShowing {
            RollOverDomainStep(question: Binding(
                get: { return model.rollOver.question(forService: showing.destination) ?? showing },
                set: { changed in model.rollOver.take(changed) }
            ))
            .id(showing.destination + " " + showing.domain)
        } else {
            rollOverFirstStep
        }
    }

    /// The custom domain whose step is showing (#957); nil on the first step.
    var rollOverDomainShowing: RollOverCustomDomain.Question? {
        guard model.kind == .rollOver, let service = model.rollOver.domainShowing else {
            return nil
        }
        for question in model.rollOver.domainsAskedAbout where question.destination == service {
            return question
        }
        return nil
    }

    @ViewBuilder
    var rollOverFirstStep: some View {
        if !model.rollOver.classDates.isEmpty {
            FactsQuestionFacts(
                rows: [FactsQuestionRow(
                    label: AssistWording.menuClassDatesLabel(noun: model.noun), value: model.rollOver.classDates
                )],
                identifier: "sectionVerbSheetRollOverDates"
            )
        }
        if model.rollOver.datesAreOld {
            Text(AssistWording.menuRollOverDatesAreOld(noun: model.noun))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("sectionVerbSheetRollOverDatesAreOld")
        }
        switch model.rollOver.website {
        case .asked:
            Text(AssistWording.rolloverWebsiteQuestion(for: model.noun))
                .fixedSize(horizontal: false, vertical: true)
            // In the question's own order: a new website, or the same one.
            Picker("", selection: Binding(
                get: { return model.rollOver.answer },
                set: { chosen in model.rollOver.answer = chosen }
            )) {
                RollOverDomainStep.choice(
                    AssistWording.menuRollOverNewWebsite, line: AssistWording.menuRollOverNewWebsiteLine
                )
                    .tag(Optional(RollOverFromTheMenu.Answer.startANewWebsite))
                RollOverDomainStep.choice(
                    AssistWording.menuRollOverKeepWebsite, line: AssistWording.menuRollOverKeepWebsiteLine(noun: model.noun)
                )
                    .tag(Optional(RollOverFromTheMenu.Answer.keepTheSameWebsite))
            }
            .pickerStyle(.radioGroup)
            .labelsHidden()
            .accessibilityLabel(Text(AccessibilityNames.rollOverWebsite))
            .accessibilityIdentifier("sectionVerbSheetRollOverWebsite")
        case .notDeployedYet:
            Text(AssistWording.menuRollOverNotDeployedYet)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("sectionVerbSheetRollOverNoQuestion")
        case .deploysToAFolder:
            Text(AssistWording.menuRollOverDeploysToAFolder)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("sectionVerbSheetRollOverNoQuestion")
        case .aNewWebsiteWouldReuseItsAddress:
            Text(AssistWording.menuRollOverANewWebsiteWouldReuseItsAddress)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("sectionVerbSheetRollOverNoQuestion")
        }
    }
}
