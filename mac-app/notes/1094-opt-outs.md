# #1094: no opt-outs of Swift 6 data-race checking (Mac writer, 2026-12-17)

Started 22:58; hard stop 01:30.

## The check

`Tests/QuartzTeachersTests/DataRaceOptOutTripwireTests.swift`, shaped like
`RealHomeTripwireTests` (and borrowing its `codePart`, so comments are not
counted). It counts `nonisolated(unsafe)` and `@unchecked Sendable` per file
and spelling, in `QuartzTeachers/` and in `Tests/`, against an exact table:
more is red (with what to do instead), fewer is red as stale. A file not in
the table allows none. Starting table: product 111, tests 60 (occurrences, not
lines). Must-fail row 1 in `1094-mustfail.json` (proved red: one new
`nonisolated(unsafe)` in `Models/RealHome.swift`, a file the table does not list).

## The Undo folder

Before: 61 in `Models/Undo/` (49 `nonisolated(unsafe)`, 12 `@unchecked
Sendable`), 23 in the Undo tests (and helpers they set them through). After:
6 and 2. Table: product 111 -> 55, tests 60 -> 39.

How:

- `Models/Undo/UndoSeam.swift` (new): a `Sendable` final class around a
  `Mutex<Value>`, with `value` (get/set) and `change(_:)` (read-then-write
  under the lock). Each single test seam (`UndoKillPoints.*`,
  `UndoTrailHook.*`, `UndoFolderDeploy.stopsAt`, `UndoMenuReading.computedHook`,
  `UndoLock.aWaitBegins`, `JournaledStep.readAheadHook`,
  `UndoTrashLocation.override`) is a `static let <name>Seam` plus a computed
  `static var <name>` of the same name, so no call site changed. Closure types
  became `@Sendable`.
- Lock-guarded statics and classes: the `NSLock` and its `var`s became one
  `Mutex<State>` (`UndoFoldCache`, `UndoRecovery.tidied`, `UndoRefusedSwaps`,
  `UndoErrorsSaid`, `UndoStepsLeftHere`, `UndoWebsiteRecovery`,
  `UndoWebsiteAnswerWatcher`, `UndoWebsiteReadings`, `UndoStandIns`,
  `UndoWebsiteSecrets`, `UndoStandInRun`, `UndoDeployNetwork`,
  `UndoMaintainers`, `UndoTrail.install`, `UndoJournalLocation.folderOverride`).
- `UndoMoment`'s two `ISO8601DateFormatter`s (not `Sendable` in the SDK): each
  in a `Mutex`. `UndoJournal`: checked `Sendable` (all `let`s already).
- `UndoUITestSeam.Once`: `Sendable`, its two values in `UndoSeam`s.
- `JournaledStep.planning`: kept in the thread's own dictionary. The body of
  `whilePlanning` runs at once on the calling thread, so its reads see the
  plan exactly as before; a reader on another thread reads the disk instead
  of racing on a reference another thread sets and clears.
- Tests: a `var` a hook sets became `let x: UndoSeam<T>`; helper classes
  (`LockSeen`, `TrailCatch`, `HeldStep`, `SeenAtTheSeam`, `LinesSaid`,
  `UndoMainThreadFlag`, `UndoRunnerCalls`, `PlanPageCount`, the counting
  Trashes, `FakeDeployFacts`, `FakeWebsiteHost`, `LockWatchingWebsiteHost`,
  `StandInWebsiteHost`, `DeletingWebsiteHost`, `HeldWebsiteHost`,
  `UndoMemoryPlaces`) hold their state in a `Mutex` or `UndoSeam`. One replay
  case (`undoWhileAStepBegins`) works out the held step's draft and journal
  before setting the hook, since the hook may not capture the replay's local
  `var`s; the undo has changed nothing on the disk by its check.

Stayed, each with a comment beside it:

- `UndoLockRequest`, `UndoWebsiteAnswerBox`, `UndoStandInOutput`
  (`@unchecked Sendable`): every `var` only under an `NSCondition`, and a
  thread must block on it, which a `Mutex` cannot do. Same in the tests:
  `RenameHold`, `EveryPlanHold`.
- `UndoAppPreferences` (`@unchecked Sendable`): one `let UserDefaults`,
  documented thread-safe, not marked `Sendable` in the SDK.
- `UndoScheduledDeployRun.landTheReport`'s `nonisolated(unsafe) let
  stepToPlan`: hands the caller's own step into `MainActor.assumeIsolated`;
  its comment already says why; the step cannot be `sending` (the caller
  uses it after).

Not done (outside this piece): the 49 opt-outs left outside `Models/Undo/`
and the 37 in tests that are not Undo's.
