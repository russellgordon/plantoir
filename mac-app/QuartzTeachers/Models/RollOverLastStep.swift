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

    /// What can hold a rollover up, with nothing changed, each with its own
    /// sentence.
    enum Record: String, CaseIterable, Sendable {
        case theOldWebsite
        case publishedPages
        case answersAboutPublishing
        case classesKeptPublished
        case aPage
    }

    /// What is wrong with the page itself, when the Mac says (the contract's
    /// `whenItCannotFinish.aPageLockedOrReadOnly`, ruling 216).
    enum PageProblem: String, Sendable {
        case locked
        case readOnly
    }

    /// What a rollover stopped at.
    struct Stop: Equatable, Sendable {

        // MARK: - Stored properties

        let record: Record

        /// The page's title, from the plan; empty for every other record.
        var page: String = ""

        /// Why the page could not be changed; nil when the Mac did not say,
        /// and for every other record.
        var problem: PageProblem? = nil

        // MARK: - Computed properties

        var likelyCause: String {
            if record == .answersAboutPublishing {
                return AssistWording.rollOverMayBeUsingThem
            }
            return AssistWording.rollOverMayBeUsingIt
        }

        // MARK: - Functions

        /// What the sheet says under its title, a paragraph each: a locked or
        /// read-only page says which and how to put it right (ruling 216);
        /// anything else says what could not be changed and its likely
        /// cause, then to wait.
        func paragraphs(noun: ClassNoun) -> [String] {
            switch problem {
            case .locked:
                return [AssistWording.rollOverPageLocked(page)]
            case .readOnly:
                return [AssistWording.rollOverPageReadOnly(page)]
            case nil:
                return [sentence(noun: noun) + " " + likelyCause, AssistWording.rollOverWaitAndTryAgain]
            }
        }

        /// What Plantoir could not update or change.
        func sentence(noun: ClassNoun) -> String {
            switch record {
            case .theOldWebsite:
                return AssistWording.rollOverStoppedAtTheOldWebsite
            case .publishedPages:
                return AssistWording.rollOverStoppedAtPublishedPages
            case .answersAboutPublishing:
                return AssistWording.rollOverStoppedAtTheAnswers
            case .classesKeptPublished:
                return AssistWording.rollOverStoppedAtClassesKept(noun: noun)
            case .aPage:
                return AssistWording.rollOverStoppedAtAPage(page)
            }
        }
    }

    /// The activity record's words about a rollover's website: "old", never
    /// "last year's" (ruling 209.24F; contract `rollOverSheet.activityRecord`).
    enum TrailWords {

        // MARK: - Stored properties

        static let keptTheWebsite: String = "kept the old website when rolling the section over"
        static let puttingTheRecordBack: String = "putting the old website's record back"

        // MARK: - Functions

        static func startedANewWebsite(keptAt places: [String]) -> String {
            return "rolled the section over onto a new website — the old website's details kept at "
                + places.joined(separator: ", ")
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
                let label: String = facts.domains.count > 1
                    ? AssistWording.rollOverDomainLabel(onAService: domain.service)
                    : AssistWording.rollOverDomainLabel
                rows.append(FactsQuestionRow(label: label, value: domain.lastStepValue))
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
        case .notDeployedYet:
            return AssistWording.menuRollOverNoWebsiteYetValue
        case .deploysToAFolder:
            return AssistWording.menuRollOverFolderValue
        }
    }

    /// What stopped a rollover that changed nothing; nil for any other
    /// failure, which keeps its own sentence. A step left part way and a
    /// record moved first and not put back are never here: "Nothing was
    /// changed." would be false. Nor is a full disk, which no other program
    /// caused. `pages` are those the rollover would give a new date.
    @MainActor
    static func whatStopped(_ error: Error, section: Int, pages: [ReDatedPage]) -> Stop? {
        if error is DeployCommand.LegacyMarkerNotMovedIn {
            return Stop(record: .theOldWebsite)
        }
        if case JournaledStepError.refused(.couldNotWrite(_, let diskIsFull, _), _) = error, diskIsFull {
            return nil
        }
        guard let path = PublishedPagesRecord.pathRefused(error) else {
            return nil
        }
        if let record = record(atPath: path, section: section) {
            return Stop(record: record)
        }
        let ending: String = "/" + path.precomposedStringWithCanonicalMapping
        for page in pages {
            if page.fileURL.path.precomposedStringWithCanonicalMapping.hasSuffix(ending) {
                return Stop(record: .aPage, page: page.title, problem: problem(of: page.fileURL, error: error))
            }
        }
        return nil
    }

    /// What is wrong with the page itself: the system's own reason for
    /// refusing the write, and the page as it is now, must agree. A refusal
    /// that comes from the page's folder is never said of the page.
    static func problem(of page: URL, error: Error) -> PageProblem? {
        guard case JournaledStepError.refused(.couldNotWrite(_, _, let reason), _) = error else {
            return nil
        }
        switch reason {
        case .locked:
            // Made here, so nothing it was asked before is remembered.
            let asItIsNow: URL = URL(fileURLWithPath: page.path)
            let values: URLResourceValues? = try? asItIsNow.resourceValues(forKeys: [.isUserImmutableKey])
            return values?.isUserImmutable == true ? .locked : nil
        case .readOnly:
            let folder: String = page.deletingLastPathComponent().path
            let onlyThePage: Bool = !FileManager.default.isWritableFile(atPath: page.path)
                && FileManager.default.isWritableFile(atPath: folder)
            return onlyThePage ? .readOnly : nil
        case .notTold:
            return nil
        }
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
