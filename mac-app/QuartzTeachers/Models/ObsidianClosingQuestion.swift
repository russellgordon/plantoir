import Foundation

/// "Close Obsidian to open {course}?" (#995, D21): asked before Plantoir
/// closes Obsidian to add a course it has never seen to Obsidian's list.
///
/// Obsidian keeps that list in memory while it runs and writes it back
/// whole when it quits, so a course can be added only while Obsidian is
/// closed. Until #995 a running Obsidian was simply quit, with every course
/// open in it, and nobody was asked (Russell's ruling Q13 on #975: never
/// without asking, and the button that goes ahead says Obsidian will be
/// closed). The words and the rule are `contracts/shared-rules.json` →
/// `obsidianNeverClosedUnasked`.
struct ObsidianClosingRequest: Identifiable {

    // MARK: - Stored properties

    let course: Course
    let folder: URL
    var page: URL? = nil

    // MARK: - Computed properties

    var id: String {
        return course.code + "|" + folder.path
    }
}

/// One wait for Obsidian to close, from "Close Obsidian and Open" until it
/// has gone (#1008), or until a minute after Cancel. A window has one at a
/// time, and only a wait that is still `.waiting` may show the sheet, so
/// nothing that ends it (Cancel, another press, Obsidian closing) can be
/// followed by its sheet.
@MainActor
final class ObsidianWait {

    // MARK: - Types

    enum State {

        /// Waiting, to open the course.
        case waiting

        /// Cancel was pressed on the waiting sheet, less than a minute ago.
        case cancelled

        /// Nothing more comes of this wait: Obsidian has closed, the same
        /// window has begun another wait, or the minute has passed.
        case over
    }

    // MARK: - Stored properties

    /// The wait whose sheet was cancelled while Obsidian was still open, if
    /// any: should Obsidian close within the minute, what it had open opens
    /// again (Russell's rulings 132 and 157). One for the whole app, since there is one
    /// Obsidian; the next close anyone agrees to takes its place.
    private(set) static var cancelledOne: ObsidianWait?

    /// Every vault Obsidian had open when it was asked to quit.
    let vaultsToOpenAgain: [String]

    private(set) var state: State = .waiting

    /// Ends when Obsidian has closed.
    private var closing: Task<Void, Never>?

    /// Brings the sheet up after its five seconds.
    private var sheet: Task<Void, Never>?

    /// Drops the wait a minute after Cancel.
    private var limit: Task<Void, Never>?

    // MARK: - Computed properties

    /// Whether this cancelled wait still opens Obsidian again.
    var opensAgain: Bool {
        return ObsidianWait.cancelledOne === self
    }

    // MARK: - Initializer

    init(vaultsToOpenAgain: [String]) {
        self.vaultsToOpenAgain = vaultsToOpenAgain
    }

    // MARK: - Functions

    /// Shows the sheet once `delay` is over, if this wait still goes on.
    func showTheSheet(after delay: @escaping @MainActor () async -> Void, show: @escaping @MainActor () -> Void) {
        sheet = Task { @MainActor in
            await delay()
            if self.state == .waiting {
                show()
            }
        }
    }

    /// Returns when Obsidian has closed, or when this wait is over first.
    func untilClosed(_ obsidianCloses: @escaping @MainActor () async -> Void) async {
        let closing: Task<Void, Never> = Task { @MainActor in
            await obsidianCloses()
        }
        self.closing = closing
        await closing.value
    }

    /// Cancel on the sheet. An Obsidian that closes before `limit` is over
    /// was still answering Plantoir; one that closes later was closed by the
    /// teacher, and is left alone (ruling 157).
    func cancel(limit: @escaping @MainActor () async -> Void) {
        state = .cancelled
        sheet?.cancel()
        ObsidianWait.cancelledOne = self
        self.limit = Task { @MainActor in
            await limit()
            if self.state == .cancelled {
                self.end()
            }
        }
    }

    /// Nothing more comes of this wait.
    func end() {
        state = .over
        if ObsidianWait.cancelledOne === self {
            ObsidianWait.cancelledOne = nil
        }
        closing?.cancel()
        sheet?.cancel()
        limit?.cancel()
    }

    /// Another close has been agreed to, and opens again what is open for
    /// itself: the cancelled wait has nothing left to do.
    static func forgetTheCancelledOne() {
        cancelledOne = nil
    }
}

/// "Could not open {course} in Obsidian" (#1008), waiting to be shown:
/// Obsidian is closed, but the course could not be added to its list.
struct ObsidianNotAddedRequest {

    // MARK: - Stored properties

    let opening: ObsidianClosingRequest

    /// What Obsidian had open, still to be opened again; empty when Plantoir
    /// did not close it.
    let vaultsToOpenAgain: [String]

    /// The trail line once Try Again has opened the course: `.opened` when
    /// Plantoir closed Obsidian for it, `.notNeeded` when it was not running.
    let lineOnceOpened: ObsidianClosingTrail.Outcome
}

/// The words of the waiting sheet and of the alert (#1008, prototype page
/// four, drawings 33b and 33a): `contracts/shared-rules.json` →
/// `obsidianNeverClosedUnasked.waiting` and `.couldNotOpen`, and the numbers
/// from `.afterClosing`.
nonisolated enum ObsidianWaitingWording {

    // MARK: - Stored properties

    static let waitingTitle: String = "Waiting for Obsidian to close"
    static let waitingMessage: String = "{course} will open as soon as it does."
    static let couldNotOpenTitle: String = "Could not open {course} in Obsidian"
    static let couldNotOpenMessage: String = "{course} could not be added to Obsidian’s list."
    static let likelyCauseLabel: String = "Likely cause"
    static let likelyCauseValue: String = "Another program, such as antivirus software, was using the list; or the disk is full"
    static let cancel: String = "Cancel"
    static let tryAgain: String = "Try Again"

    /// How long Obsidian has to close before the waiting sheet comes up: a
    /// sheet that came and went at once would be a flash.
    static let secondsBeforeTheSheet: Double = 5

    /// How long after Cancel an Obsidian that closes still opens again.
    static let secondsReopenedAfterCancel: Double = 60

    /// How many times adding the course is tried before the alert, and how
    /// far apart.
    static let tries: Int = 5
    static let secondsBetweenTries: Double = 0.5

    // MARK: - Functions

    /// The sentence, then the likely cause as a labelled fact on a line of
    /// its own, as the closing question gives its facts.
    static func couldNotOpenText(course: String) -> String {
        return ObsidianClosingWording.filling(couldNotOpenMessage, course: course)
            + "\n\n" + likelyCauseLabel + ": " + likelyCauseValue
    }
}

/// The words of the question, and the go-ahead button the add-ons offer
/// shows when its yes closes Obsidian.
nonisolated enum ObsidianClosingWording {

    // MARK: - Stored properties

    static let title: String = "Close Obsidian to open {course}?"
    static let message: String = "Obsidian has not opened {course} before. It can add a course to its list only while it is closed, so Plantoir closes Obsidian, adds {course}, and opens it again."
    static let closesLabel: String = "Closes"
    static let closesValue: String = "Obsidian, with every course open in it"
    static let opensAgainLabel: String = "Opens again"
    static let opensAgainValue: String = "{course}, and everything else Obsidian had open"
    static let keptLabel: String = "Kept"
    static let keptValue: String = "Everything you have written"

    /// The question's two buttons.
    static let closeAndOpen: String = "Close Obsidian and Open"
    static let cancel: String = "Cancel"

    /// The add-ons offer's yes, in place of "Add Them", whenever that yes
    /// closes Obsidian: the course is open in it, or Plantoir cannot tell.
    static let offerAddClosingObsidian: String = "Close Obsidian and Add Them"

    // MARK: - Functions

    static func titleText(course: String) -> String {
        return filling(title, course: course)
    }

    /// The sentence, then the three facts a line each, as the add-ons
    /// offer gives them (#834's shape: one sentence and labelled facts).
    static func messageText(course: String) -> String {
        var lines: [String] = [filling(message, course: course), ""]
        lines.append(closesLabel + ": " + filling(closesValue, course: course))
        lines.append(opensAgainLabel + ": " + filling(opensAgainValue, course: course))
        lines.append(keptLabel + ": " + filling(keptValue, course: course))
        return lines.joined(separator: "\n")
    }

    static func filling(_ sentence: String, course: String) -> String {
        return sentence.replacingOccurrences(of: "{course}", with: course)
    }
}

/// What each answer to the question leaves on the trail (#995):
/// `contracts/shared-rules.json` → `obsidianNeverClosedUnasked.trail`.
nonisolated enum ObsidianClosingTrail {

    // MARK: - Types

    enum Outcome: String, CaseIterable, Sendable {
        case opened
        case cancelled
        case notNeeded
        case didNotClose
        case openedAgainAfterCancel
        case notAdded
    }

    // MARK: - Functions

    static func line(_ outcome: Outcome, course: String) -> String {
        switch outcome {
        case .opened:
            return course + " · closed Obsidian to add the course to its list, and opened it"
        case .cancelled:
            return course + " · chose Cancel: Obsidian was not closed and the course did not open"
        case .notNeeded:
            return course + " · opened in Obsidian without closing it: by the answer, Obsidian had quit or knew the course"
        case .didNotClose:
            return course + " · Obsidian did not close, so the course was not added to its list and did not open"
        case .openedAgainAfterCancel:
            return course + " · Obsidian closed after Cancel, so Plantoir opened it again"
        case .notAdded:
            return course + " · Obsidian closed, but the course could not be added to its list, so it did not open"
        }
    }
}

/// When Open in Obsidian has to ask before it goes on (#995).
enum ObsidianClosingRule {

    // MARK: - Functions

    /// Whether handing Obsidian this file means closing it first: Obsidian
    /// is running and no vault in its list holds the file. Closed, Obsidian
    /// reads its list fresh when the link starts it, so nothing is asked.
    /// A list that cannot be read holds nothing, so it asks: the safe
    /// direction, since the other way closes Obsidian unasked.
    static func mustAsk(targetPath: String, obsidianRunning: Bool, registryData: Data?) -> Bool {
        if !obsidianRunning {
            return false
        }
        return !FolderActions.folderIsInRegisteredVault(targetPath, registryData: registryData)
    }
}
