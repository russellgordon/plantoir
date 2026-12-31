import Foundation

/// A question a script is about to ask, by its name, read from the
/// `PLANTOIR_QUESTION: <id> <facts>` line it prints just before asking
/// (`contracts/app-rules.json` → `scriptQuestions`, #1019). The app knows the
/// question by its id and never by its words.
nonisolated struct NamedQuestion: Equatable, Identifiable {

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

    /// Whether the website address sheet asks it.
    var asksForAWebsiteAddress: Bool {
        return name == NamedQuestion.siteName || name == NamedQuestion.siteNameConflict
    }

    /// Whether the share's step for a username and password asks it.
    var asksForThePlansCredential: Bool {
        return name == NamedQuestion.unitPlanUsername || name == NamedQuestion.unitPlanPassword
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
