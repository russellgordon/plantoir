import Foundation

/// The first deploy of a section stops on one line: "Paste Netlify token:".
///
/// That line is the whole question a teacher used to be asked. It names
/// something they have never heard of, does not say where to get it, and
/// arrives in a dialog with a text field and a Send button — so the honest
/// answer to it is "I have no idea". This turns those three requests into
/// something that can be acted on without leaving the app: what the
/// credential is for, the numbered steps that produce one, and the page to
/// get it from as a LINK the teacher clicks.
///
/// **The link is a link, never an automatic browser tab.** The launchers used
/// to `open` the page themselves the moment they asked. A browser jumping in
/// front of the app, unasked, reads as something going wrong rather than as
/// help — so the address is offered and the teacher decides when to follow it.
struct CredentialRequest: Equatable {

    // MARK: - Stored properties

    /// Which credential this is, so the interface can tell them apart
    /// without matching on wording.
    var name: String

    /// The dialog's title.
    var title: String

    /// Why this is being asked at all, in one short paragraph.
    var explanation: String

    /// What to do, in order.
    var steps: [String]

    /// What the link says.
    var linkTitle: String

    /// Where the link goes.
    var linkAddress: URL?

    /// The label beside the field the answer is typed into.
    var fieldLabel: String

    /// The placeholder text inside the field when empty.
    var fieldPlaceholder: String

    /// True when the answer is a secret and must not be shown as it is
    /// typed. A token is; an account's ID is not.
    var isSecret: Bool

    // MARK: - Computed properties

    /// What the two buttons say while a deploy waits on this request. A name
    /// that is taken has the same two on every service (ruling 316).
    var sendTitleDuringADeploy: String {
        return name == NamedQuestion.repositoryNameConflict ? WebsiteAddressWording.useButton : "Continue"
    }
    var cancelTitleDuringADeploy: String {
        return name == NamedQuestion.repositoryNameConflict ? WebsiteAddressWording.stopButton : "Cancel"
    }

    /// Netlify's personal access token, asked for the first time a section
    /// is deployed there.
    static var netlifyToken: CredentialRequest {
        return CredentialRequest(
            name: "netlifyToken",
            title: "Connect to Netlify",
            explanation: "Netlify hosts this section's website for free, and it needs to know that "
                       + "the deploys are coming from you. It does that with an access token — a "
                       + "long code that acts like a password made just for this app. Creating one "
                       + "takes about a minute, and you will not be asked again: it is saved "
                       + "securely on this computer.",
            steps: [
                "Open the Netlify page linked below, and sign in if you are asked to.",
                "Choose “New access token”.",
                "Describe it as something you will recognise later, such as “Class websites”.",
                "Change the expiry — it starts at 7 days. Set a date after the end of your "
                    + "school year: next July is a safe choice. Choose “No expiration” instead "
                    + "if it is offered. An expired token stops your deploys working. The next "
                    + "deploy then says the saved token no longer works, and Settings shows "
                    + "whether the saved token still works.",
                "Choose “Generate token”, then copy the long code Netlify shows you — it is only shown once.",
                "Paste it below.",
            ],
            linkTitle: "Open Netlify’s access tokens page",
            linkAddress: URL(string: "https://app.netlify.com/user/applications#personal-access-tokens")!,
            fieldLabel: "Netlify token",
            fieldPlaceholder: "Paste it here",
            isSecret: true
        )
    }

    /// GitHub's token, as page thirty-nine has its sheet (#669, ruling 303.3:
    /// `shared-rules.json` -> `githubPages.words`).
    static var githubToken: CredentialRequest {
        return githubToken(today: Date(), calendar: Calendar(identifier: .gregorian))
    }

    /// The five steps. A token made in June ends the next June, before the
    /// last classes, so the first step says so (ruling 304.6).
    static func githubTokenSteps(endsInJune: Bool) -> [String] {
        let endDate: String = endsInJune ? "next June" : "after your school year"
        return [
            "Open the GitHub page linked below, and sign in if you are asked to. Most of the form is "
                + "already filled in, with an end date " + endDate + ". After that date, deploys "
                + "stop until you make a new token.",
            "Under “Repository access”, choose “All repositories”. Plantoir makes a new repository for "
                + "each section, and GitHub lets a token make repositories only with this choice.",
            "Choose “Generate token”.",
            "Copy the long code GitHub shows you before you leave that page.",
            "Paste it below.",
        ]
    }

    /// The same sheet on any day: its link carries the end date to fill in.
    static func githubToken(today: Date, calendar: Calendar) -> CredentialRequest {
        return CredentialRequest(
            name: "githubToken",
            title: "Add your GitHub token",
            explanation: "GitHub keeps each class website in a repository, its word for a folder of files. "
                       + "This token lets Plantoir make them for you.\n\n"
                       + "The website’s files can be seen by anyone on GitHub. A page you hide later may "
                       + "still be found there.\n\n"
                       + "This token can also read, change or delete any other repository you own, private "
                       + "ones too. Keep it private, as you would a password.",
            steps: githubTokenSteps(endsInJune: GitHubTokenLink.endsInJune(from: today, calendar: calendar)),
            linkTitle: "Open GitHub’s token page, filled in",
            linkAddress: GitHubTokenLink.address(today: today, calendar: calendar),
            fieldLabel: "GitHub token",
            fieldPlaceholder: "Paste it here",
            isSecret: true
        )
    }

    /// Cloudflare's API token, asked for the first time a section is
    /// deployed to Cloudflare Pages.
    static var cloudflareToken: CredentialRequest {
        return CredentialRequest(
            name: "cloudflareToken",
            title: "Connect to Cloudflare",
            explanation: "Cloudflare hosts this section's website for free, and it needs to know that "
                       + "the deploys are coming from you. It does that with an API token — a long "
                       + "code that acts like a password made just for this app. Creating one takes "
                       + "about two minutes, and you will not be asked again: it is saved securely on "
                       + "this computer.",
            steps: [
                "Open the Cloudflare page linked below, and sign in if you are asked to.",
                "Choose “Create Token”, then “Create Custom Token”.",
                "Name it something you will recognise later, such as “Class websites”.",
                "Give it one permission, chosen from the three dropdowns: Account, then "
                    + "Cloudflare Pages, then Edit.",
                "Under “Account Resources”, choose “Include” and then your own account by "
                    + "name. A token that names no account cannot deploy anything, and what "
                    + "you get back if you skip this does not mention accounts at all.",
                "Under “TTL”, set the end date to after the end of your school year — next "
                    + "July is a safe choice — or leave it with no end date. An expired token "
                    + "stops your deploys working. Plantoir shows the end date in Settings and "
                    + "warns you on the Deploy screen for the last 30 days before it.",
                "Choose “Continue to summary”, then “Create Token”.",
                "Copy the long code Cloudflare shows you — it is only shown once — and paste it below.",
            ],
            linkTitle: "Open Cloudflare’s API tokens page",
            linkAddress: URL(string: "https://dash.cloudflare.com/profile/api-tokens")!,
            fieldLabel: "Cloudflare token",
            fieldPlaceholder: "Paste it here",
            isSecret: true
        )
    }

    /// Where an Account ID is found. Written once and used by both of the
    /// requests below, because they differ only in why they are asking:
    /// two copies would drift, and the steps are the part that must not.
    static var accountIDSteps: [String] {
        return [
            "Open the Cloudflare dashboard linked below, and sign in if you are asked to.",
            "Choose “Workers & Pages” from the list on the left.",
            "Find “Account ID” on the right-hand side, and copy it.",
            "Paste it below. (It is also the long code in your browser's address bar, "
                + "just after dash.cloudflare.com/.)",
        ]
    }

    /// Cloudflare's account ID, asked only when the token cannot say which
    /// account it belongs to.
    static var cloudflareAccountID: CredentialRequest {
        return CredentialRequest(
            name: "cloudflareAccountID",
            title: "One more thing from Cloudflare",
            explanation: "The token you just made is allowed to deploy, but not to look up which "
                       + "Cloudflare account it belongs to — so the account's ID is needed as well. "
                       + "This is the only time you will be asked for it.",
            steps: CredentialRequest.accountIDSteps,
            linkTitle: "Open the Cloudflare dashboard",
            linkAddress: URL(string: "https://dash.cloudflare.com")!,
            fieldLabel: "Account ID",
            fieldPlaceholder: "Paste it here",
            isSecret: false
        )
    }

    /// The same instructions, shown because the TEACHER asked for them —
    /// the button beside the Account ID field in Course Settings and in the
    /// new-course wizard.
    ///
    /// A separate request rather than a flag on the one above, because the
    /// two are asking at opposite moments and only the WHY differs. The
    /// launcher's version arrives mid-deploy and explains itself as "one
    /// more thing"; this one is opened by somebody filling in a form who
    /// has quite reasonably no idea what a Cloudflare account ID is, and
    /// may not have made a token yet — so it must not talk about the token
    /// they just made.
    static var cloudflareAccountIDHelp: CredentialRequest {
        return CredentialRequest(
            name: "cloudflareAccountIDHelp",
            title: "Where to find your Account ID",
            explanation: "Cloudflare gives every account a 32-character ID, and it says which "
                       + "account your class websites are deployed into. It identifies you "
                       + "rather than a class, so you enter it once here and every course "
                       + "deployed to Cloudflare uses it.",
            steps: CredentialRequest.accountIDSteps,
            linkTitle: "Open the Cloudflare dashboard",
            linkAddress: URL(string: "https://dash.cloudflare.com")!,
            fieldLabel: "Account ID",
            fieldPlaceholder: "Paste it here",
            isSecret: false
        )
    }

    /// The teacher's surname, asked once per working folder on a first deploy
    /// so that website addresses can be built automatically.
    static var teacherSurname: CredentialRequest {
        return CredentialRequest(
            name: "teacherSurname",
            title: "Teacher Surname",
            explanation: "Your surname is used to create a clear, recognizable web address for your "
                       + "students and families (such as mcv4u-s1-2026-quillfeather), and to prevent naming "
                       + "conflicts with other classes. It is saved on this computer and only asked once.",
            steps: [
                "Type your surname below using letters only (for example, “Quillfeather”).",
                "It will be combined with course codes and the school year to name your class websites.",
            ],
            linkTitle: "",
            linkAddress: nil,
            fieldLabel: "Surname",
            fieldPlaceholder: "e.g. Quillfeather",
            isSecret: false
        )
    }

    /// The website address (subdomain), asked the first time a section is deployed.
    static var siteName: CredentialRequest {
        return CredentialRequest(
            name: "siteName",
            title: "Choose a Website Address",
            explanation: "Every website deployed to Netlify (*.netlify.app) or Cloudflare Pages "
                       + "(*.pages.dev) needs a unique web address. On Netlify, this name is shared "
                       + "globally with all users across the world.",
            steps: [
                "Standard address (recommended): <course>-s<section>-<year>-<surname> (e.g. mcv4u-s1-2026-quillfeather)",
                "With school abbreviation: <school>-<course>-s<section>-<year>-<surname> (e.g. jhc-mcv4u-s1-2026-quillfeather)",
                "Use only lowercase letters, numbers, and hyphens.",
            ],
            linkTitle: "",
            linkAddress: nil,
            fieldLabel: "Website address",
            fieldPlaceholder: "e.g. mcv4u-s1-2026-quillfeather",
            isSecret: false
        )
    }

    /// Prompted when the chosen website address is already taken on Netlify.
    static var siteNameConflict: CredentialRequest {
        return CredentialRequest(
            name: "siteNameConflict",
            title: "Website Address Already Taken",
            explanation: "That website address is already in use by another site on Netlify. You can "
                       + "add a number suffix or include your school's initials to make it unique.",
            steps: [
                "Add a number suffix (such as -01, pre-filled below).",
                "Or add your school's initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
                "Use only lowercase letters, numbers, and hyphens.",
            ],
            linkTitle: "",
            linkAddress: nil,
            fieldLabel: "Website address",
            fieldPlaceholder: "e.g. mcv4u-s1-2026-quillfeather-01",
            isSecret: false
        )
    }

    /// Asked when the teacher's GitHub account already has a repository with
    /// the website's name (#669, ruling 304.7): the sheet Netlify's taken name
    /// has, with its own first line.
    static var repositoryNameConflict: CredentialRequest {
        return CredentialRequest(
            name: "repositoryNameConflict",
            title: "Website Address Already Taken",
            explanation: "You already have a repository with that name on GitHub.",
            steps: [
                "Add a number suffix (such as -2, pre-filled below).",
                "Or add your school’s initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
                "Use only lowercase letters, numbers, and hyphens.",
            ],
            linkTitle: "",
            linkAddress: nil,
            fieldLabel: "Website address",
            fieldPlaceholder: "e.g. mcv4u-s1-2026-quillfeather-2",
            isSecret: false
        )
    }

    /// The username colleagues are asked for before a course's shared unit
    /// plans open (#709). The teacher's own choice, not an account.
    static var unitPlanUsername: CredentialRequest {
        return unitPlanUsername(machine: MachineWord.onThisPlatform)
    }

    /// The same request with `machine` where the computer's name goes
    /// (#863). The contract's readout is written with `MachineWord.placeholder`
    /// so Windows fills in its own word; this app shows "Mac", so what a
    /// teacher reads here did not change.
    static func unitPlanUsername(machine: String) -> CredentialRequest {
        return CredentialRequest(
            name: "unitPlanUsername",
            title: "Choose a Username for These Plans",
            explanation: "Colleagues will be asked for this username and a password before the unit "
                       + "plans open. Choose ones made for them, not the password to your own accounts. "
                       + "Plantoir keeps them securely on this \(machine), so you are asked once.",
            steps: [
                "Type a username of 1 to 32 letters, digits, dots, dashes or underscores.",
                "Give it, and the password you choose next, to the colleagues you plan with.",
            ],
            linkTitle: "",
            linkAddress: nil,
            fieldLabel: "Username",
            fieldPlaceholder: "e.g. science-dept",
            isSecret: false
        )
    }

    /// The password that goes with it (#709). A secret, so it is not shown
    /// as it is typed.
    static var unitPlanPassword: CredentialRequest {
        return CredentialRequest(
            name: "unitPlanPassword",
            title: "Choose a Password for These Plans",
            explanation: "Colleagues type this password with the username before the unit plans open. "
                       + "Choose one made for them, 8 to 64 characters, not the password to your own accounts.",
            steps: [
                "Type a password of 8 to 64 letters, digits, spaces or symbols.",
                "Keep a copy somewhere safe to give to colleagues: Plantoir does not show it again.",
            ],
            linkTitle: "",
            linkAddress: nil,
            fieldLabel: "Password",
            fieldPlaceholder: "8 to 64 characters",
            isSecret: true
        )
    }

    /// Every request there is, so a test can walk them.
    static var all: [CredentialRequest] {
        return all(machine: MachineWord.onThisPlatform)
    }

    /// Every request, with `machine` where a sentence names the computer:
    /// `MachineWord.placeholder` for the contract's readout, this platform's
    /// word for everything a teacher sees.
    static func all(machine: String) -> [CredentialRequest] {
        return [
            CredentialRequest.netlifyToken,
            CredentialRequest.cloudflareToken,
            CredentialRequest.cloudflareAccountID,
            CredentialRequest.cloudflareAccountIDHelp,
            CredentialRequest.teacherSurname,
            CredentialRequest.siteName,
            CredentialRequest.siteNameConflict,
            CredentialRequest.unitPlanUsername(machine: machine),
            CredentialRequest.unitPlanPassword,
            // Last, so each request above keeps its place in the contract's
            // readout, where other lists point at them by number (#669).
            CredentialRequest.githubToken,
            CredentialRequest.repositoryNameConflict,
        ]
    }

    // MARK: - Functions

    /// The request a launcher's one-line prompt is asking for, or nil when
    /// it is asking something ordinary that the plain dialog handles.
    ///
    /// Matched on the words that name the credential rather than on the
    /// whole line, because the same prompt is worded slightly differently
    /// by the two launchers and neither wording is worth pinning.
    static func matching(_ question: String) -> CredentialRequest? {
        let wording: String = question.lowercased()
        // First, and on words no other prompt uses: a unit plan's username
        // and password (#709) are the teacher's own choice, never a host's.
        if wording.contains("unit plans") || wording.contains("username of") || wording.contains("password of") {
            if wording.contains("password") {
                return CredentialRequest.unitPlanPassword
            }
            if wording.contains("username") {
                return CredentialRequest.unitPlanUsername
            }
        }
        if wording.contains("last name") || wording.contains("surname") {
            return CredentialRequest.teacherSurname
        }
        if wording.contains("github") && wording.contains("name") && !wording.contains("token") {
            return CredentialRequest.repositoryNameConflict
        }
        if wording.contains("choose a different netlify site name") || wording.contains("different netlify site name") {
            return CredentialRequest.siteNameConflict
        }
        if wording.contains("enter netlify site name") || wording.contains("netlify site name") || wording.contains("website name") {
            return CredentialRequest.siteName
        }
        if wording.contains("netlify") && (wording.contains("token") || wording.contains("personal access")) {
            return CredentialRequest.netlifyToken
        }
        if wording.contains("cloudflare") && (wording.contains("account id") || wording.contains("account")) {
            return CredentialRequest.cloudflareAccountID
        }
        if wording.contains("cloudflare") && wording.contains("token") {
            return CredentialRequest.cloudflareToken
        }
        if wording.contains("github") && wording.contains("token") {
            return CredentialRequest.githubToken
        }
        return nil
    }
}
