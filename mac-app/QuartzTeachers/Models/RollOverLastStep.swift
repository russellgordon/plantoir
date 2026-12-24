import Foundation

/// The last step of Classes ▸ Roll Over… (#957, ruling 200): every change it
/// will make besides the dates, one row each, and what stopped it when it
/// could not be done. In the contract as `shared-rules.json` →
/// `subjectMenus.rollOverSheet.lastStep` and `whenItCannotFinish`.
nonisolated enum RollOverLastStep {

    // MARK: - Types

    /// What the rows are worked out from.
    struct Facts: Equatable, Sendable {

        // MARK: - Stored properties

        var website: RollOverFromTheMenu.Website = .asked
        var startsANewWebsite: Bool = false

        /// The custom domains asked about, each with its answer.
        var domains: [RollOverCustomDomain.Question] = []

        /// A deploy is set for later, and the section has a website's record
        /// to leave: a new website turns the deploy off.
        var aDeployIsScheduled: Bool = false

        /// The section has a record of which pages students could reach.
        var hasARecordOfPublishedPages: Bool = false
    }

    /// The file a rollover could not change, with nothing changed.
    enum Record: String, CaseIterable, Sendable {
        case theOldWebsite
        case publishedPages
        case answersAboutPublishing
        case classesKeptPublished

        // MARK: - Computed properties

        var likelyCause: String {
            if self == .answersAboutPublishing {
                return AssistWording.rollOverMayBeUsingThem
            }
            return AssistWording.rollOverMayBeUsingIt
        }

        // MARK: - Functions

        /// What Plantoir could not update.
        func sentence(noun: ClassNoun) -> String {
            switch self {
            case .theOldWebsite:
                return AssistWording.rollOverStoppedAtTheOldWebsite
            case .publishedPages:
                return AssistWording.rollOverStoppedAtPublishedPages
            case .answersAboutPublishing:
                return AssistWording.rollOverStoppedAtTheAnswers
            case .classesKeptPublished:
                return AssistWording.rollOverStoppedAtClassesKept(noun: noun)
            }
        }
    }

    // MARK: - Functions

    @MainActor
    static func rows(_ facts: Facts, noun: ClassNoun) -> [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = []
        rows.append(FactsQuestionRow(
            label: AssistWording.menuRollOverWebsiteLabel, value: websiteValue(facts, noun: noun)
        ))
        if facts.website == .asked && facts.startsANewWebsite {
            for domain in facts.domains {
                rows.append(FactsQuestionRow(label: AssistWording.rollOverDomainLabel, value: domain.lastStepValue))
            }
        }
        // Not on a website now can still have a deploy set for later: the
        // course moved to another web host after it was set.
        let startsAWebsite: Bool = facts.startsANewWebsite
            && (facts.website == .asked || facts.website == .notDeployedYet)
        if startsAWebsite && facts.aDeployIsScheduled {
            rows.append(FactsQuestionRow(
                label: AssistWording.menuRollOverScheduledDeployLabel, value: AssistWording.menuRollOverTurnedOff
            ))
        }
        if facts.hasARecordOfPublishedPages {
            rows.append(FactsQuestionRow(
                label: AssistWording.menuRollOverPublishedPagesLabel, value: AssistWording.menuRollOverRecordSetAside
            ))
        }
        return rows
    }

    private static func websiteValue(_ facts: Facts, noun: ClassNoun) -> String {
        switch facts.website {
        case .asked:
            if facts.startsANewWebsite {
                return AssistWording.menuRollOverNewAddressValue
            }
            return AssistWording.menuRollOverSameAddressValue(noun: noun)
        case .aNewWebsiteWouldReuseItsAddress:
            return AssistWording.menuRollOverSameAddressValue(noun: noun)
        case .notDeployedYet:
            return AssistWording.menuRollOverNoWebsiteYetValue
        case .deploysToAFolder:
            return AssistWording.menuRollOverFolderValue
        }
    }

    /// Which record stopped a rollover that changed nothing; nil for any
    /// other failure, which keeps its own sentence. A step left part way and
    /// a record moved first and not put back are never here: "Nothing was
    /// changed." would be false.
    static func record(thatStopped error: Error, section: Int) -> Record? {
        if error is DeployCommand.LegacyMarkerNotMovedIn {
            return .theOldWebsite
        }
        guard let path = PublishedPagesRecord.pathRefused(error) else {
            return nil
        }
        return record(atPath: path, section: section)
    }

    static func record(atPath path: String, section: Int) -> Record? {
        for part in path.split(separator: "/") {
            if part.hasPrefix("section\(section).published-pages") {
                return .publishedPages
            }
            if part.hasPrefix("section\(section).links-checklist-answered") {
                return .answersAboutPublishing
            }
            if part.hasPrefix("section\(section).later-classes-kept") {
                return .classesKeptPublished
            }
            if part == ".netlify_sites" || part == ".cloudflare_sites" {
                return .theOldWebsite
            }
        }
        return nil
    }
}

extension RollOverCustomDomain.Question {

    // MARK: - Computed properties

    /// This domain's row in the last step.
    @MainActor var lastStepValue: String {
        switch choice {
        case .remove:
            return AssistWording.menuRollOverDomainRemovedValue(address: address)
        case .keep:
            return AssistWording.menuRollOverDomainKeptValue(domain: domain, service: service)
        case .change:
            return AssistWording.menuRollOverDomainChangedValue(domain: newDomain, service: service)
        }
    }
}
