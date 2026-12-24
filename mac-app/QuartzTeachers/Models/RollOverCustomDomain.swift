import Foundation

/// Classes ▸ Roll Over…'s second step (#957): what happens to the section's
/// custom domain when it starts a new website. The teacher's choice is the
/// only thing that changes it. In the contract as `shared-rules.json` →
/// `subjectMenus.rollOverSheet.customDomain`.
nonisolated enum RollOverCustomDomain {

    // MARK: - Types

    enum Choice: String, CaseIterable, Sendable {
        case remove
        case keep
        case change
    }

    /// One domain's step: the host that holds it, and what is chosen.
    struct Question: Equatable, Identifiable, Sendable {

        // MARK: - Stored properties

        /// The destination type that holds the domain.
        let destination: String

        let domain: String

        var choice: Choice = .remove

        /// What is in the box under Change it, exactly as typed.
        var typed: String = ""

        /// Whether its step was shown and gone on from.
        var isAnswered: Bool = false

        // MARK: - Computed properties

        var id: String {
            return destination
        }

        /// The service as its settings are named: never the other one.
        var service: String {
            return destination == "cloudflare_pages" ? "Cloudflare" : "Netlify"
        }

        /// The host's own address, as a teacher knows it.
        var address: String {
            return destination == "cloudflare_pages" ? "Cloudflare Pages" : "Netlify"
        }

        /// What is typed, reduced as Course Settings reduces it.
        @MainActor var newDomain: String {
            return CourseConfiguration.normalizedCustomDomain(typed)
        }

        /// Whether Continue can be pressed.
        @MainActor var goesOn: Bool {
            if choice != .change {
                return true
            }
            return !newDomain.isEmpty && CourseConfiguration.canBeAnAddress(newDomain)
        }

        /// The grey line under the chosen choice.
        var chosenLine: String {
            return line(under: choice)
        }

        /// This domain's line in the list of what will change.
        @MainActor var planLine: String {
            var line: String = AssistWording.rollOverDomainPlan(
                domain: domain, choice: Question.title(of: choice), line: chosenLine
            )
            if choice == .change {
                line += " " + AssistWording.rollOverDomainLabel + ": " + newDomain
            }
            return line
        }

        /// The answer as the call carries it.
        @MainActor var sent: [String: String] {
            if choice == .change {
                return ["choice": choice.rawValue, "was": domain, "domain": newDomain]
            }
            return ["choice": choice.rawValue, "was": domain]
        }

        // MARK: - Functions

        static func title(of choice: Choice) -> String {
            switch choice {
            case .remove:
                return AssistWording.rollOverDomainRemove
            case .keep:
                return AssistWording.rollOverDomainKeep
            case .change:
                return AssistWording.rollOverDomainChange
            }
        }

        func line(under choice: Choice) -> String {
            switch choice {
            case .remove:
                return AssistWording.rollOverDomainRemoveLine(address: address)
            case .keep:
                return AssistWording.rollOverDomainKeepLine(service: service)
            case .change:
                return AssistWording.rollOverDomainChangeLine(service: service)
            }
        }

        /// Whether the box is marked: a space at once, anything else that
        /// cannot be a domain when the box is left.
        @MainActor func isMarked(boxWasLeft: Bool) -> Bool {
            if typed.trimmingCharacters(in: .whitespaces).isEmpty {
                return false
            }
            if newDomain.isEmpty {
                return boxWasLeft
            }
            if CourseConfiguration.canBeAnAddress(newDomain) {
                return false
            }
            return boxWasLeft || newDomain.contains(" ")
        }
    }

    // MARK: - Stored properties

    /// The settings member that holds every section's domains.
    static let settingKey: String = "custom_domains"

    // MARK: - Functions

    /// One question for each host the course deploys to now that holds a
    /// domain for the section, the primary first.
    @MainActor
    static func questions(forSection sectionNumber: Int, in configuration: CourseConfiguration) -> [Question] {
        var questions: [Question] = []
        for destination in configuration.allDeployDestinations {
            let domain: String = configuration.customDomain(forSection: sectionNumber, destinationType: destination.type)
            if !domain.isEmpty {
                questions.append(Question(destination: destination.type, domain: domain))
            }
        }
        return questions
    }

    /// Whether an assistant hands this rollover to the menu, before anything
    /// is written (the contract's `assistantsCases`).
    static func anAssistantNeedsTheMenu(
        website: RollOverFromTheMenu.Website, answer: String, hasADomain: Bool
    ) -> Bool {
        let isOnAWebsite: Bool = website == .asked || website == .aNewWebsiteWouldReuseItsAddress
        return isOnAWebsite && hasADomain && answer != "same"
    }

    /// The answers a call carries put into the questions, or nil when one is
    /// missing, is about another domain, or could not have been chosen in the
    /// sheet.
    @MainActor
    static func answered(_ questions: [Question], with sent: [String: Any]) -> [Question]? {
        var answered: [Question] = []
        for question in questions {
            guard let answer = sent[question.destination] as? [String: Any],
                  answer["was"] as? String == question.domain,
                  let choice = Choice(rawValue: answer["choice"] as? String ?? "") else {
                return nil
            }
            var copy: Question = question
            copy.choice = choice
            copy.typed = answer["domain"] as? String ?? ""
            if !copy.goesOn {
                return nil
            }
            answered.append(copy)
        }
        return answered
    }

    /// `values` with each answer carried out for this section, and nothing
    /// else touched.
    @MainActor
    static func carryingOut(
        _ answers: [Question], forSection sectionNumber: Int, in values: [String: Any]
    ) -> [String: Any] {
        var changed: [String: Any] = values
        for answer in answers {
            switch answer.choice {
            case .keep:
                continue
            case .remove:
                changed = putting(nil, forSection: sectionNumber, destination: answer.destination, in: changed)
            case .change:
                changed = putting(answer.newDomain, forSection: sectionNumber, destination: answer.destination, in: changed)
            }
        }
        return changed
    }

    /// `values` with one domain of one section put in, or taken out.
    @MainActor
    static func putting(
        _ domain: String?, forSection sectionNumber: Int, destination: String, in values: [String: Any]
    ) -> [String: Any] {
        let copy: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: Data())
        copy.setCustomDomain(domain ?? "", forSection: sectionNumber, destinationType: destination)
        if domain != nil {
            return copy.values
        }
        // Taken out: no empty entry is left behind.
        var changed: [String: Any] = copy.values
        let sectionKey: String = "section\(sectionNumber)"
        guard var domains = changed[settingKey] as? [String: Any],
              var sections = domains["sections"] as? [String: Any],
              var here = sections[sectionKey] as? [String: Any] else {
            return changed
        }
        here.removeValue(forKey: destination)
        if here.isEmpty {
            sections.removeValue(forKey: sectionKey)
        } else {
            sections[sectionKey] = here
        }
        domains["sections"] = sections
        changed[settingKey] = domains
        return changed
    }

    /// After Delete Website put the old website's record back (an Undo of a
    /// rollover that left it): the domain that host had goes back with it,
    /// unless it was changed since the rollover. Throws when the settings
    /// cannot be read or written.
    @MainActor
    static func putBack(
        with step: UndoStep, destination: String, forSection sectionNumber: Int, root: URL
    ) throws {
        for op in step.ops where op.goesWithTheWebsiteRecords {
            guard let path = op.path else {
                continue
            }
            let file: URL = root.appendingPathComponent(path)
            let read: Data = try Data(contentsOf: file)
            guard let onDisk = CourseConfiguration.decodedDictionary(read) else {
                throw CourseConfigurationError.notADictionary
            }
            let before: String = domain(in: op.valueBefore, of: onDisk, forSection: sectionNumber, destination: destination)
            let after: String = domain(in: op.valueAfter, of: onDisk, forSection: sectionNumber, destination: destination)
            let now: String = CourseConfiguration(values: onDisk, lastSavedData: Data())
                .customDomain(forSection: sectionNumber, destinationType: destination)
            if before == after || now != after {
                continue
            }
            let changed: [String: Any] = putting(
                before.isEmpty ? nil : before, forSection: sectionNumber, destination: destination, in: onDisk
            )
            var bytes: Data = try JSONSerialization.data(
                withJSONObject: changed, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
            )
            bytes.append(contentsOf: [0x0A])
            if let members = CourseConfiguration.memberChanges(from: read, to: changed) {
                bytes = members.bytes
            }
            try bytes.write(to: file, options: .atomic)
            WorkspaceModel.followTheFile(at: file)
        }
    }

    /// One domain as a step's own value of the whole setting holds it.
    @MainActor
    private static func domain(
        in value: UndoJSON?, of settings: [String: Any], forSection sectionNumber: Int, destination: String
    ) -> String {
        var asItWas: [String: Any] = settings
        asItWas.removeValue(forKey: settingKey)
        if let value, let data = try? JSONEncoder().encode(value),
           let decoded = try? JSONSerialization.jsonObject(with: data, options: [.fragmentsAllowed]) {
            asItWas[settingKey] = decoded
        }
        return CourseConfiguration(values: asItWas, lastSavedData: Data())
            .customDomain(forSection: sectionNumber, destinationType: destination)
    }
}
