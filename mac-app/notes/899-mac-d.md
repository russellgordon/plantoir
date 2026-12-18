# 899 mac-d: the front page runner registered at the app start

Started 06:38, hard stop 07:53.

## The fault

Confirmed by reading: no file under `QuartzTeachers/` called
`UndoMaintainers.registerTheAppsFrontPage()` or `register("sectionFrontPage"…)`
in any spelling; only `UndoOpKindsTests` and the test stand-in
`UndoContractReplay.registerTheFrontPageMaintainer()` did. `UndoCheck` and the
menu answer ask `UndoMaintainers.canRun`, so in the real app every step holding
`recompute sectionFrontPage` (publishing or hiding pages, Get Ready) showed
greyed in Edit > Undo, and recovery held such a step open.

## The fix

`UndoAppStartUp.registerTheAppsMaintainers(isRunningTests:)` (new,
`Models/Undo/UndoAppStartUp.swift`) registers the runner of every name in
`UndoOp.maintainersThisVersionKnows`. It is called from `PlantoirMain.main`,
just before `QuartzTeachersApp.main()`.

Order: `PlantoirMain.main` runs before `QuartzTeachersApp`'s stored property
initialisers (`EditUndoCommandsModel.forTheApp()`) and `init`, so before any
window or Edit menu, before `applicationDidFinishLaunching` calls
`UndoLaunchRecovery.startAtLaunch()`, and before `init`'s headless branches
(`--mcp-stdio`, the scheduled deploy), which may make or settle steps too (the
MCP server runs `dispatchMain`, so the runner's main-actor hop is served). Only
`--serve-deployed-folder` and the Debug Trash proof come first; both exit and
touch no Undo list.

Under the test host nothing is registered, as `startAtLaunch` starts nothing
there: the suite keeps its present baseline (tests register what they need).

## Tests (UndoAppStartUpTests)

- The very function the app calls, from no runner at all: every known
  maintainer has a runner after it, and a step with `recompute sectionFrontPage`
  goes from `.notAvailable` to `.undone`. Restores whatever was registered
  before, so it neither fools nor is fooled by other tests.
- Under the test host it registers nothing.
- Source tripwire: `PlantoirMain.swift` calls it, in code not a comment, before
  `QuartzTeachersApp.main()`.
- Source tripwire: `UndoAppStartUp.swift` names a case for every name in
  `maintainersThisVersionKnows`.

Results: UndoAppStartUpTests 4/4, DataRaceOptOutTripwireTests 3/3,
UndoOpKindsTests and RealHomeTripwireTests 42/42. No opt-out added.

## Other seams checked

- `UndoWebsiteRecovery.useHost`: the app sets it in `applicationDidFinishLaunching`, before recovery. Not the fault.
- `UndoTrail.install()` (the trail-line hooks in `UndoTrailHook`): installed lazily by every list the app makes (`UndoJournalLocation.journal…`, `everyList`). Not the fault.
- `UndoUITestSeam.installIfAsked`: Debug UI-test seam, set in `init`. Test-only by design.
- `UndoTrashing.overrideSeam`, `UndoFolderDeploy.stopsAtSeam`, the `JournaledWrite` failure seams, `UndoLock.aWaitBeginsSeam`, `JournaledStep.readAheadHookSeam`: failure or observation hooks whose nil is the app's real behaviour.
- `UndoMenuState.register`, `WorkspaceModel.registerWindowModel`: called by the app.
None other is the same fault.

## Must-fail rows

`notes/899-mac-d-mustfail.json`: 3 rows (call removed, registration removed
from the function, call moved after the app starts). Not run.

## Questions for Russell

None.

## Set aside

1. The assistant's server process (`--mcp-stdio`) never sets
   `UndoWebsiteRecovery.useHost`, so a recovery there of an Undo Deploy cut
   off cannot read the website's host. Very unlikely (a cut-off Undo Deploy
   recovered first by the assistant's server rather than the app); not built.
   Support-log line: none new.
