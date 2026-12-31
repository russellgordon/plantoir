import Foundation

/// Which username a share of unit plans can use
/// (unitPlanning.share.credential.usernamePattern).
nonisolated enum PlanUsernameCheck {

    // MARK: - Stored properties

    static let longest: Int = 32

    // MARK: - Functions

    /// The username that is sent: spaces picked up at either end of a paste
    /// are not part of it.
    static func answerToSend(_ typed: String) -> String {
        return typed.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    static func canBeUsed(_ typed: String) -> Bool {
        let username: String = answerToSend(typed)
        if username.isEmpty || username.unicodeScalars.count > longest {
            return false
        }
        for scalar in username.unicodeScalars {
            switch scalar {
            case "A"..."Z", "a"..."z", "0"..."9", ".", "_", "-":
                continue
            default:
                return false
            }
        }
        return true
    }
}

/// The words of the two steps of the share's sheet that ask the teacher for
/// something of their own (#1019): the last name, and the plans' username and
/// password (unitPlanning.share.lastNameStep and .usernameAndPassword).
/// `PlanShareAnswersTests` compares each one with the contract.
nonisolated enum PlanShareAnswersWording {

    // MARK: - Stored properties

    static let lastNameHeading: String = "Enter Your Last Name"
    static let lastNameExplanation: String = "Plantoir puts it in the address of your unit plans."
    static let lastNameLabel: String = "Last name"
    static let lastNameNote: String = "Asked once, then remembered."

    static let heading: String = "Choose a Username and Password for These Plans"
    static let explanation: String = "Colleagues will be asked for these before the unit plans open. "
        + "Do not use a password from one of your own accounts."
    static let usernameLabel: String = "Username"
    static let usernameNote: String = "Type a username of 1 to 32 letters, digits, dots, dashes or underscores."
    static let passwordLabel: String = "Password"
    static let passwordNote: String = "Use 8 to 64 letters, digits, spaces or symbols."

    static let cancelButton: String = "Cancel"
    static let continueButton: String = "Continue"

    /// What the activity trail says was asked for: one line for the step, the
    /// same on Windows.
    static let trailName: String = "Username and Password"
}

extension CredentialRequest {

    // MARK: - Functions

    /// Whether a question is for the username or the password of shared unit
    /// plans, which one step asks for together.
    static func isForSharedUnitPlans(named name: String) -> Bool {
        return name == NamedQuestion.unitPlanUsername || name == NamedQuestion.unitPlanPassword
    }
}

extension PlanSharing {

    // MARK: - Functions

    /// unitPlanning.share.lastNameStep: whether the sheet asks for the last
    /// name before it starts. Only a share can make the year's project, which
    /// the last name is part of the name of, and it makes none when the
    /// year's marker names one.
    static func asksForTheLastName(
        choice: Choice, courseDirectory: URL, year: Int, workingFolder: URL
    ) -> Bool {
        if CourseActivity.PlanWork.of(choice) != .sharing {
            return false
        }
        if namesAProject(markerURL: markerURL(courseDirectory: courseDirectory, year: year)) {
            return false
        }
        return !aLastNameIsSaved(in: workingFolder)
    }

    /// Whether a year's marker has the project's name. `share_plan.py` writes
    /// that before the address, so a `Marker` cannot say.
    static func namesAProject(markerURL: URL) -> Bool {
        guard let data = try? Data(contentsOf: markerURL),
              let marker = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let name = marker["name"] as? String else {
            return false
        }
        return !name.isEmpty
    }

    /// Whether the working folder has a last name the scripts would use
    /// (`websiteAddress.lastName.askedWhen`). Written only by `deploy.py`.
    static func aLastNameIsSaved(in workingFolder: URL) -> Bool {
        let profileURL: URL = workingFolder.appendingPathComponent("courses/.internal/profile.json")
        guard let data = try? Data(contentsOf: profileURL),
              let profile = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let lastName = profile["teacher_last_name"] as? String else {
            return false
        }
        return WebsiteAddress.hasALetterLeft(inLastName: lastName)
    }
}
