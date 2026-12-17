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

    /// The trail as it stood before this launch wrote anything.
    static func trailLinesBeforeThisLaunch(store: ProblemReportStore = ActivityTrail.store) -> [String] {
        let url: URL = store.folderURL.appendingPathComponent(ProblemReportStore.activityFileName)
        guard let text = ProblemReportStore.trailText(at: url) else {
            return []
        }
        return text.components(separatedBy: "\n")
    }

    /// Judges the runs in `linesBefore`, writes a line for each, and returns
    /// the one to offer: the newest offered one. Several at once (only a
    /// first launch after several endings) get one dialog, for the newest.
    @discardableResult
    static func judge(linesBefore: [String], facts: EndedByItself.Facts) -> EndedByItself.EndedRun? {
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

    /// Called once from `applicationDidFinishLaunching`, with the trail read
    /// before the launch lines were written.
    static func startAtLaunch(linesBefore: [String]) {
        if WorkspaceModel.isRunningTests || EndedByItself.isRunFromXcode() {
            return
        }
        guard let run = judge(linesBefore: linesBefore, facts: EndedByItself.factsOfThisMac()) else {
            return
        }
        let offer: EndedRunOffer = EndedRunOffer(run: run)
        waiting = offer
        offer.waitForAWindow()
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
