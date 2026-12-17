import AppKit
import Foundation

/// The report offered at launch after a crash or a Force Quit (#1084).
///
/// At launch the trail is read for runs that opened and never closed
/// (`EndedByItself`), each is judged once and written on the trail, and the
/// newest one the teacher is offered a report for is offered — once the
/// first window is up and no sheet or other dialog is showing, so it never
/// covers one. Never under the test host, and never from a run Xcode
/// started (that run judges nothing, and leaves the judging to the next).
@MainActor
final class EndedRunOffer {

    // MARK: - Stored properties

    /// The one waiting for a window, kept alive until it has offered.
    static var waiting: EndedRunOffer?

    let run: EndedByItself.EndedRun
    var observers: [NSObjectProtocol] = []
    var offered: Bool = false

    // MARK: - Initializer

    init(run: EndedByItself.EndedRun) {
        self.run = run
    }

    // MARK: - Functions

    /// The trail as it stood before this launch wrote anything: every line
    /// before this run's own "Plantoir opened" line (#1084 review, L1: read
    /// off the main actor, after the launch lines are written).
    nonisolated static func trailLinesBeforeThisLaunch(
        store: ProblemReportStore = ActivityTrail.store,
        processIdentifier: Int32 = ProcessInfo.processInfo.processIdentifier
    ) -> [String] {
        let url: URL = store.folderURL.appendingPathComponent(ProblemReportStore.activityFileName)
        guard let text = ProblemReportStore.trailText(at: url) else {
            return []
        }
        let lines: [String] = text.components(separatedBy: "\n")
        let ownOpening: String = " · " + EndedByItself.openedPrefix
        let ownPid: String = " · pid \(processIdentifier) · "
        var index: Int = lines.count - 1
        while index >= 0 {
            let line: String = lines[index]
            if line.contains(ownOpening) && line.contains(ownPid) {
                return Array(lines[0..<index])
            }
            index -= 1
        }
        return lines
    }

    /// Judges the runs in `linesBefore`, writes a line for each, and returns
    /// the one to offer: the newest offered one. Several at once (only a
    /// first launch after several endings) get one dialog, for the newest.
    @discardableResult
    nonisolated static func judge(linesBefore: [String], facts: EndedByItself.Facts) -> EndedByItself.EndedRun? {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(trailLines: linesBefore, facts: facts)
        var toOffer: EndedByItself.EndedRun?
        for run in ended {
            ActivityTrail.note(.appEndedByItself, EndedByItself.endedLine(run))
            if run.isOffered {
                toOffer = run
            }
        }
        return toOffer
    }

    /// Whether this launch judges anything: never under the unit tests, a
    /// UI test (#1084 review, MEDIUM 2) or Xcode.
    static func judgesAtThisLaunch(isRunningTests: Bool, isUnderUITest: Bool, isRunFromXcode: Bool) -> Bool {
        return !isRunningTests && !isUnderUITest && !isRunFromXcode
    }

    /// Called once from `applicationDidFinishLaunching`, after the launch
    /// lines. The trail is read and judged off the main actor, so the first
    /// window is never held up; the offer then waits for that window.
    static func startAtLaunch() {
        let judges: Bool = judgesAtThisLaunch(
            isRunningTests: WorkspaceModel.isRunningTests,
            isUnderUITest: RealHome.isUnderUITest,
            isRunFromXcode: EndedByItself.isRunFromXcode()
        )
        if !judges {
            return
        }
        Task.detached(priority: .utility) {
            let lines: [String] = EndedRunOffer.trailLinesBeforeThisLaunch()
            guard let run = EndedRunOffer.judge(linesBefore: lines, facts: EndedByItself.factsOfThisMac()) else {
                return
            }
            await MainActor.run {
                let offer: EndedRunOffer = EndedRunOffer(run: run)
                EndedRunOffer.waiting = offer
                offer.waitForAWindow()
            }
        }
    }

    /// Waits for a window to come up, and for any sheet to end.
    func waitForAWindow() {
        let centre: NotificationCenter = NotificationCenter.default
        let names: [Notification.Name] = [
            NSWindow.didBecomeKeyNotification,
            NSWindow.didEndSheetNotification,
            NSWindow.didBecomeMainNotification,
        ]
        for name in names {
            let observer: NSObjectProtocol = centre.addObserver(forName: name, object: nil, queue: .main) { _ in
                Task { @MainActor in
                    EndedRunOffer.waiting?.offerIfClear()
                }
            }
            observers.append(observer)
        }
        Task { @MainActor in
            self.offerIfClear()
        }
    }

    /// Whether a window of the app is up and nothing is in front of it.
    static func isClearToOffer(windows: [NSWindow], modalWindow: NSWindow?) -> Bool {
        if modalWindow != nil {
            return false
        }
        var aWindowIsUp: Bool = false
        for window in windows {
            if window.attachedSheet != nil || window.isSheet {
                return false
            }
            if window.isVisible && !(window is NSPanel) && window.styleMask.contains(.titled) {
                aWindowIsUp = true
            }
        }
        return aWindowIsUp
    }

    /// Offers the report, once, if a window is up and nothing covers it.
    func offerIfClear() {
        if offered || !EndedRunOffer.isClearToOffer(windows: NSApp.windows, modalWindow: NSApp.modalWindow) {
            return
        }
        offered = true
        for observer in observers {
            NotificationCenter.default.removeObserver(observer)
        }
        observers = []
        ActivityTrail.note(.reportOfferedAfterItEnded, ActivityTrail.reportOfferedLine(run))
        let answer: String = ProblemReportPresenter.makeAReport(after: run)
        ActivityTrail.note(.reportOfferedAfterItEnded, ActivityTrail.reportAnsweredLine(answer))
        EndedRunOffer.waiting = nil
    }
}
