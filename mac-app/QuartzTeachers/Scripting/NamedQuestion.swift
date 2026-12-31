import Foundation

/// A question a script is about to ask, by its name, read from the
/// `PLANTOIR_QUESTION: <id> <facts>` line it prints just before asking
/// (`contracts/app-rules.json` → `scriptQuestions`, #1019). The app knows the
/// question by its id and never by its words.
nonisolated struct NamedQuestion: Equatable, Identifiable {

    // MARK: - Types

    /// What answers a question.
    enum AnsweredIn: Equatable {
        /// The website address sheet.
        case websiteAddressSheet
        /// The sheet, or the step of a share's sheet, for a token, an Account
        /// ID, a taken repository name, or the plans' username and password.
        case credentialSheet
        /// The step of a share's sheet with the two tables.
        case theFilesOfUnitPlans
        /// The answers a new course was given before its script began.
        case settings
        /// No sheet: the run is stopped, because nobody could answer.
        case nothing
    }

    // MARK: - Stored properties

    static let markerPrefix: String = "PLANTOIR_QUESTION:"

    /// The question asked when no last name is saved and a website, or a
    /// year's project, is about to be named.
    static let teacherSurname: String = "teacherSurname"

    /// The question asked when Netlify has no website for the section.
    static let siteName: String = "siteName"

    /// The question asked when the address is somebody else's.
    static let siteNameConflict: String = "siteNameConflict"

    /// The question asked when the teacher's GitHub account already has a
    /// repository of that name.
    static let repositoryNameConflict: String = "repositoryNameConflict"

    /// The questions for the username and the password of shared unit plans.
    static let unitPlanUsername: String = "unitPlanUsername"
    static let unitPlanPassword: String = "unitPlanPassword"

    /// The tokens, and the Account ID a Cloudflare token cannot say.
    static let netlifyToken: String = "netlifyToken"
    static let cloudflareToken: String = "cloudflareToken"
    static let githubToken: String = "githubToken"
    static let cloudflareAccountID: String = "cloudflareAccountID"

    /// "Share these files?", asked once the two lists have been printed.
    static let unitPlanLists: String = "unitPlanLists"

    /// Each question of a new course's settings.
    static let newCourseSettings: String = "newCourseSettings"

    /// The question's id in the contract.
    let name: String

    /// What the script said about it, such as the address that is taken.
    let facts: [String: String]

    /// Which asking this is, counted by the runner: the same question asked
    /// again is a new one, and its sheet opens afresh.
    var asking: Int = 0

    // MARK: - Computed properties

    var id: Int {
        return asking
    }

    /// What the script would take if the teacher simply agreed, which the
    /// sheet's box starts with; empty when it offered nothing.
    var suggested: String {
        return facts["suggested"] ?? ""
    }

    /// Where the question is answered, by its id and never by its words
    /// (`scriptQuestions.questions`, `answeredBy`).
    var answeredIn: AnsweredIn {
        switch name {
        case NamedQuestion.siteName, NamedQuestion.siteNameConflict:
            return .websiteAddressSheet
        case NamedQuestion.netlifyToken, NamedQuestion.cloudflareToken, NamedQuestion.githubToken,
             NamedQuestion.cloudflareAccountID, NamedQuestion.repositoryNameConflict,
             NamedQuestion.unitPlanUsername, NamedQuestion.unitPlanPassword:
            return .credentialSheet
        case NamedQuestion.unitPlanLists:
            return .theFilesOfUnitPlans
        case NamedQuestion.newCourseSettings:
            return .settings
        default:
            // The last name too: it is asked before a run starts, never
            // during one (ruling 318.1).
            return .nothing
        }
    }

    /// Whether the website address sheet asks it.
    var asksForAWebsiteAddress: Bool {
        return answeredIn == .websiteAddressSheet
    }

    // MARK: - Functions

    /// The question a whole line names, or nil for any other line.
    static func reading(_ line: String) -> NamedQuestion? {
        let trimmed: String = line.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmed.hasPrefix(markerPrefix) {
            return nil
        }
        let said: String = String(trimmed.dropFirst(markerPrefix.count)).trimmingCharacters(in: .whitespaces)
        let parts: [Substring] = said.split(separator: " ", maxSplits: 1)
        guard let name = parts.first else {
            return nil
        }
        var facts: [String: String] = [:]
        if parts.count == 2,
           let object = try? JSONSerialization.jsonObject(with: Data(parts[1].utf8)) as? [String: Any] {
            for (key, value) in object {
                if let text = value as? String {
                    facts[key] = text
                }
            }
        }
        return NamedQuestion(name: String(name), facts: facts)
    }

    /// What the script takes as the way out of a question whose sheet says
    /// Stop Deploying, or nil where it has none: anything typed at `siteName`
    /// becomes the address, so a deploy is stopped there by ending its task
    /// (`websiteAddress.duringADeploy.stopDeploying`).
    static func wayOut(ofQuestionNamed name: String) -> String? {
        if name == siteNameConflict || name == repositoryNameConflict {
            return "q"
        }
        return nil
    }
}

/// What a deploy's panel says when the deploy stopped at a question Plantoir
/// has no sheet for (`scriptQuestions.deployWithNoSheet`, rulings 317 and
/// 318.4). `NoInputBoxTests` compares each word with the contract.
nonisolated enum DeployWithNoSheetWording {

    // MARK: - Stored properties

    static let title: String = "Something went wrong"

    /// A paragraph each.
    static let says: [String] = [
        "The deploy stopped at a question that Plantoir could not show you.",
        "This is most likely a fault in Plantoir, not something you did.",
        "Choose Deploy again. If it happens again, choose Report a Problem… from the Help menu.",
    ]
}
