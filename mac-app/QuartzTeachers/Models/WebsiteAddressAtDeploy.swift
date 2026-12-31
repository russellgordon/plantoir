import Foundation

/// What a deploy asks about a section's website address before anything
/// starts (#1019, `contracts/shared-rules.json` → `websiteAddress`): when it
/// is asked, what the sheet holds, and who the answers go to.
enum WebsiteAddressAtDeploy {

    // MARK: - Types

    /// The contract's names for the two sheets (`websiteAddress.sheets`).
    enum Sheet: String {
        /// The address, and the last name when none is saved.
        case atDeploy
        /// The last name alone: Plantoir makes the address itself.
        case lastNameOnly
    }

    // MARK: - Functions

    /// The sheet a deploy of the section shows first, or nil when nothing has
    /// to be asked. `course` is the course as saved: its saved destinations
    /// are where the deploy goes.
    static func sheet(for course: Course, section: Int, workingFolder: URL) -> Sheet? {
        var asksTheLastName: Bool = false
        for destination in course.configuration.allDeployDestinations {
            switch destination.type {
            case "netlify":
                if DeployCommand.netlifyRecordADeployReads(forSection: section, in: course) == .none {
                    return .atDeploy
                }
            case "cloudflare_pages", "github_pages":
                if isAboutToNameAWebsite(forSection: section, in: course, destinationType: destination.type) {
                    asksTheLastName = true
                }
            default:
                break
            }
        }
        if asksTheLastName && !lastNameIsSaved(in: workingFolder) {
            return .lastNameOnly
        }
        return nil
    }

    /// Whether a deploy to Cloudflare Pages or GitHub Pages makes a new
    /// website and its name (`websiteAddress.lastNameOnly.rule`): there is no
    /// record of one, and Roll Over left no name.
    static func isAboutToNameAWebsite(forSection section: Int, in course: Course, destinationType: String) -> Bool {
        if let recordURL = DeployCommand.firstDeployMarkerURL(
            forSection: section, in: course, destinationType: destinationType
        ), let data = try? Data(contentsOf: recordURL), DeployCommand.parsedRecord(data) != nil {
            return false
        }
        return RollOverAddressWord.waitingName(
            forSection: section, in: course.directoryURL, destinationType: destinationType
        ) == nil
    }

    /// Whether the working folder has a last name `deploy.py` would use
    /// (`websiteAddress.lastName.askedWhen`). Read here, and written only by
    /// `deploy.py`.
    static func lastNameIsSaved(in workingFolder: URL) -> Bool {
        return !savedLastName(in: workingFolder).isEmpty
    }

    /// The letters of the last name saved in the working folder, or none.
    static func savedLastName(in workingFolder: URL) -> String {
        let profileURL: URL = workingFolder.appendingPathComponent("courses/.internal/profile.json")
        guard let data = try? Data(contentsOf: profileURL),
              let profile = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let lastName = profile["teacher_last_name"] as? String else {
            return ""
        }
        return WebsiteAddress.lettersKept(ofLastName: lastName)
    }

    /// The trail's one line for a sheet, answered (`websiteAddress.trail`).
    /// Nothing that was typed is in it.
    static func answeredLine(for sheet: Sheet, deployWasPressed: Bool) -> String {
        var askedFor: String = "the website address"
        if sheet == .lastNameOnly {
            askedFor = "a last name"
        }
        var button: String = WebsiteAddressWording.cancelButton
        if deployWasPressed {
            button = WebsiteAddressWording.deployButton
        }
        return "asked for \(askedFor) before deploying — \(button)"
    }

    /// This year as `deploy.py` counts it.
    static func thisYear() -> Int {
        return Calendar(identifier: .gregorian).component(.year, from: Date())
    }
}

/// What the teacher gave at Deploy, to be typed when the script asks
/// (`websiteAddress.duringADeploy.held`).
nonisolated struct AnswersAtDeploy: Equatable, Sendable {

    // MARK: - Stored properties

    /// Nothing was asked.
    static let nothingAsked: AnswersAtDeploy = AnswersAtDeploy()

    var lastName: String?
    var address: String?

    // MARK: - Functions

    /// Hands the answers to the runner of one place the deploy goes to. Each
    /// place is a run of its own, so each has the last name; the address is
    /// Netlify's.
    @MainActor
    func hold(on runner: ScriptRunner, destinationType: String) {
        if let lastName {
            runner.holdAnswer(lastName, toQuestionNamed: NamedQuestion.teacherSurname)
        }
        if let address, destinationType == "netlify" {
            runner.holdAnswer(address, toQuestionNamed: NamedQuestion.siteName)
        }
    }
}

/// How the sheet at Deploy ended.
nonisolated enum WebsiteAddressAnswer: Equatable, Sendable {

    /// The deploy goes ahead, with what the teacher gave, if asked.
    case goAhead(AnswersAtDeploy)

    /// Cancel: nothing is stopped, built or changed.
    case cancelled

    /// Something else is on the window, so the sheet could not be shown.
    case cannotAsk
}

/// What the sheet at Deploy holds as it is filled in. The address follows the
/// last name until the teacher changes the address; from then on it is the
/// teacher's.
struct WebsiteAddressEntry {

    // MARK: - Stored properties

    let sheet: WebsiteAddressAtDeploy.Sheet
    let course: String
    let section: String
    let year: Int
    let savedLastName: String

    private(set) var lastName: String = ""
    private(set) var address: String
    private(set) var addressIsTheTeachers: Bool = false

    // MARK: - Computed properties

    var asksTheAddress: Bool {
        return sheet == .atDeploy
    }

    var asksTheLastName: Bool {
        return sheet == .lastNameOnly || savedLastName.isEmpty
    }

    /// Whether Deploy may be pressed (`websiteAddress.sheetsHow`).
    var canDeploy: Bool {
        if asksTheAddress && WebsiteAddress.state(of: address) != .canBeUsed {
            return false
        }
        return !asksTheLastName || WebsiteAddress.hasALetterLeft(inLastName: lastName)
    }

    var answers: AnswersAtDeploy {
        return AnswersAtDeploy(
            lastName: asksTheLastName ? lastName : nil,
            address: asksTheAddress ? address : nil
        )
    }

    // MARK: - Initializer

    init(sheet: WebsiteAddressAtDeploy.Sheet, course: String, section: String, year: Int, savedLastName: String) {
        self.sheet = sheet
        self.course = course
        self.section = section
        self.year = year
        self.savedLastName = savedLastName
        address = WebsiteAddress.suggested(course: course, section: section, year: year, lastName: savedLastName)
    }

    // MARK: - Functions

    mutating func typeTheLastName(_ typed: String) {
        lastName = typed
        if !addressIsTheTeachers {
            address = WebsiteAddress.suggested(course: course, section: section, year: year, lastName: typed)
        }
    }

    /// The box says the same address again as it takes the keyboard; only a
    /// change makes the address the teacher's.
    mutating func typeTheAddress(_ typed: String) {
        let held: String = WebsiteAddress.held(typed: typed)
        if held == address {
            return
        }
        address = held
        addressIsTheTeachers = true
    }
}

/// One showing of the sheet at Deploy, and the deploy that waits for it. The
/// deploy goes on only when the sheet has left the window, so whatever it
/// shows next has the window to itself.
@Observable
final class WebsiteAddressQuestionAtDeploy: Identifiable {

    // MARK: - Stored properties

    /// The course as the teacher reads its name.
    let courseName: String
    var entry: WebsiteAddressEntry

    /// Cancel, until Deploy is pressed.
    private(set) var answer: WebsiteAddressAnswer = .cancelled
    @ObservationIgnored private var continuation: CheckedContinuation<WebsiteAddressAnswer, Never>?

    // MARK: - Initializer

    init(courseName: String, entry: WebsiteAddressEntry) {
        self.courseName = courseName
        self.entry = entry
    }

    // MARK: - Functions

    func wait(on continuation: CheckedContinuation<WebsiteAddressAnswer, Never>) {
        self.continuation = continuation
    }

    /// Deploy was pressed: false while the boxes cannot be used.
    func deploy() -> Bool {
        if !entry.canDeploy {
            return false
        }
        answer = .goAhead(entry.answers)
        return true
    }

    /// The sheet has gone: the trail says which button was pressed, and the
    /// deploy goes on, or is over. Once only.
    func finish() {
        guard let waiting = continuation else {
            return
        }
        continuation = nil
        ActivityTrail.note(
            .websiteAddressAskedAtDeploy,
            WebsiteAddressAtDeploy.answeredLine(for: entry.sheet, deployWasPressed: answer != .cancelled),
            course: entry.course, section: Int(entry.section) ?? 0
        )
        waiting.resume(returning: answer)
    }
}
