import Foundation

/// The words of the sheets that ask what a section's Netlify website is
/// called (#1019). `contracts/shared-rules.json` → `websiteAddress.words` holds
/// each one, and `WebsiteAddressTests` compares them.
nonisolated enum WebsiteAddressWording {

    // MARK: - Stored properties

    static let lastNameOnlyTitle: String = "Enter Your Last Name"
    static let lastNameOnlyExplanation: String = "Plantoir puts it in the addresses of your class websites, "
        + "such as ics3u-s2-2026-quillfeather."
    static let lastNameLabel: String = "Last name"
    static let lastNameNote: String = "Asked once, then remembered."
    static let cancelButton: String = "Cancel"
    static let deployButton: String = "Deploy"
    static let takenTitle: String = "Choose Another Website Address"
    static let takenSteps: [String] = [
        "Add a number suffix (such as -01, pre-filled below).",
        "Or add your school’s initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
        "Use only lowercase letters, numbers, and hyphens.",
    ]
    static let addressLabel: String = "Website address"
    static let addressSuffix: String = ".netlify.app"
    static let addressCannotBeUsed: String = "Use only lowercase letters, numbers, and hyphens."
    static let stopButton: String = "Stop Deploying"
    static let useButton: String = "Use This Address"

    // MARK: - Functions

    static func chooseTitle(section: String) -> String {
        return "Choose a Website Address for Section \(section)"
    }

    static func chooseNewTitle(section: String) -> String {
        return "Choose a New Website Address for Section \(section)"
    }

    static func chooseExplanation(course: String, section: String) -> String {
        return "Students and families will open \(course) Section \(section) at this address. "
            + "Nobody else on Netlify can have the same one."
    }

    static func takenExplanation(address: String) -> String {
        return "Someone else on Netlify already uses \(address).netlify.app. "
            + "Adding your school’s initials usually makes it unique."
    }

    static func addressNote(address: String) -> String {
        return "Students will open https://\(address).netlify.app"
    }
}
