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
            // The word's box sits under the choice it belongs to, so where a
            // word is needed the choices are two groups of one.
            if model.rollOver.word == nil {
                rollOverChoices(RollOverFromTheMenu.Answer.newThenSame, identifier: "sectionVerbSheetRollOverWebsite")
            } else {
                rollOverChoices([.startANewWebsite], identifier: "sectionVerbSheetRollOverWebsite")
                if model.rollOver.asksForAWord, let question = model.rollOver.word {
                    RollOverAddressWordField(question: Binding(
                        get: { return model.rollOver.word ?? question },
                        set: { changed in model.rollOver.word = changed }
                    ))
                }
                rollOverChoices([.keepTheSameWebsite], identifier: "sectionVerbSheetRollOverSameWebsite")
            }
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
        }
    }

    // MARK: - Functions

    /// The website question's answers, as one radio group.
    private func rollOverChoices(_ answers: [RollOverFromTheMenu.Answer], identifier: String) -> some View {
        return Picker("", selection: Binding(
            get: { return model.rollOver.answer },
            set: { chosen in model.rollOver.answer = chosen }
        )) {
            ForEach(answers, id: \.self) { (answer: RollOverFromTheMenu.Answer) in
                rollOverChoice(answer).tag(Optional(answer))
            }
        }
        .pickerStyle(.radioGroup)
        .labelsHidden()
        // A group of one button is otherwise given one line, and loses its
        // grey one.
        .fixedSize(horizontal: false, vertical: true)
        .accessibilityLabel(Text(AccessibilityNames.rollOverWebsite))
        .accessibilityIdentifier(identifier)
    }

    private func rollOverChoice(_ answer: RollOverFromTheMenu.Answer) -> Text {
        switch answer {
        case .startANewWebsite:
            return RollOverDomainStep.choice(
                AssistWording.menuRollOverNewWebsite, line: AssistWording.menuRollOverNewWebsiteLine
            )
        case .keepTheSameWebsite:
            return RollOverDomainStep.choice(
                AssistWording.menuRollOverKeepWebsite, line: AssistWording.menuRollOverKeepWebsiteLine(noun: model.noun)
            )
        }
    }
}
