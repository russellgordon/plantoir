import Foundation

/// What Undo needs registered once, when the process starts (#899, mac-d).
///
/// A step that keeps a file true by a rule holds a `recompute`, and it is
/// available to Undo or Redo, and settled by recovery, only once its
/// maintainer has a runner (`UndoMaintainers`). The app's runners are
/// registered HERE, from `PlantoirMain.main`, before the app starts: so
/// before any window can show an Edit menu, before `applicationDidFinishLaunching`
/// starts the launch's recovery (`UndoLaunchRecovery.startAtLaunch`), and
/// before the assistant's server (`--mcp-stdio`) or a scheduled deploy,
/// both decided in `QuartzTeachersApp.init`, can make or settle a step.
///
/// Until 2026-12-18 nothing in the app registered the front page's runner:
/// only a test did, so in the real app publishing or hiding a page and Get
/// Ready were greyed in Edit > Undo, and recovery held such a step open.
///
/// Nothing is registered under the test host, as the launch's recovery
/// starts nothing there: each test registers the runner, or a stand-in,
/// that it needs.
enum UndoAppStartUp {

    // MARK: - Functions

    /// Registers the runner of every maintainer this version knows
    /// (`UndoOp.maintainersThisVersionKnows`); a source test checks that
    /// each one is named here.
    static func registerTheAppsMaintainers(isRunningTests: Bool = RealHome.isInsideTestBundle) {
        if isRunningTests {
            return
        }
        for maintainer in UndoOp.maintainersThisVersionKnows.sorted() {
            switch maintainer {
            case "sectionFrontPage":
                // The section's front page, re-derived by the app's own
                // rule on the main actor.
                UndoMaintainers.registerTheAppsFrontPage()
            default:
                // A maintainer with no case here has no runner, and its
                // steps stay greyed: `UndoAppStartUpTests` fails by name.
                break
            }
        }
    }
}
