# #899 pm-4: a deploy set for later is written from any thread (Mac)

Branch `issue/899-pm4-schedules-written-from-any-thread`, worktree `wt-899-pm4`, base `origin/dev` 4c9d8a990.

## For PROGRESS

`LaunchControlRunning` (now `nonisolated protocol … : Sendable`), `LaunchControl` (`nonisolated struct`) and `UndoScheduledDeploys` (plain `Sendable`, `let runner`, no `@unchecked`) carry no thread rule: the two `Thread.isMainThread` guards and the three `MainActor.assumeIsolated` hops are gone. `UndoAppPlaces` drops `@unchecked` too (every stored property is `Sendable`). A step, an Undo or a Redo made off the main actor sets and removes a deploy for later exactly as on it.

## For documentation 12

Windows' counterpart is a Task Scheduler task; there is no Windows writer of the `scheduledDeploy:` family yet (`git grep "scheduledDeploy:" -- 'windows-app/*.cs'` finds none), so there is no thread rule to match. When it is built: it must not refuse, or answer differently, off the UI thread; a refusal by Task Scheduler answers as launchd's does on the Mac (left apart at Undo/Redo, the step refused when making it).

Contract: `contracts/shared-rules.json`, two clauses lose the off-the-main-thread case: the replay row name at `undo.stackCases` ("U3b: a deploy set for later that cannot be set again at Undo (launchd refuses it) is left as it is …") and the `linear` rule ("…(launchd refuses the job; a write is made the same way on any thread)…"). The renamed row is held by exact name under `Reason899W7U3b` in `NamedGapLedger.cs` (updated byte for byte). No key added.

## Runs

- Tests first, `b59bfc872`, `UndoRolloverStepTests`: 40 run, 11 failures, all in the three new tests:
  - `testAStepMadeOffTheMainActorSetsTheDeployForLater`: `refused(… couldNotWrite(path: "scheduledDeploy:…"))` is not equal to `applied(seq: 1)`.
  - `testAStepUndoneOffTheMainActorRemovesTheDeployForLater`: `undone(seq: 1, leftApart: ["scheduledDeploy:…"])` is not equal to `undone(seq: 1, leftApart: [] …)`.
  - `testALaunchdRefusalOffTheMainActorAnswersAsOnIt`: `undone(… leftApart: ["scheduledDeploy:…"], startsAtTheNextLogin: [])` is not equal to `undone(… leftApart: [], startsAtTheNextLogin: ["scheduledDeploy:…"])`; red because the guard refused first (launchd was never asked), not because of the answer to a refusal.
- At head, 14 classes (UndoRolloverStepTests, ScheduledDeployTests, UndoWriterScanTests, UndoJournalContractTests, AssistCurriculumMentionsTests, BuiltBeforeDeployingReportTests, DeployAsksAboutLaterClassesTests, DeployTokenTests, DeployWhileItsSectionDeploysTests, RealHomeTripwireTests, ScheduledDeployAsSetNowTests, ActsUseTheSavedSettingsTests, ReferenceLockTests, ScheduledDeployCleanupTests): 267 passed of 267, 0 skipped.
- `python3 scripts/test_make_undo_traces.py`: 38 OK; traces not stale.

## Must-fail lines

`windows-app/notes/899-pm4-schedules-any-thread-mustfail.json`, 2 rows (the set guard: test 1; the remove path: test 2). Every `find` checked unique by script. Not run by the writer.

## What stayed main-actor, and why

Nothing in the three types. `ActivityTrail.note` is already `nonisolated` (its enum is), so `noteItStartsAtTheNextLogin(plist:)` lost its `@MainActor`; it reaches `ScheduledDeploy.dayAndTimeText`, `dayText` and `timeText` (pure `DateFormatter` calls), now `nonisolated`. `LaunchControl.run` reads `ScheduledDeploy.launchAgentsDirectoryOverride` (`nonisolated(unsafe)` already), `BuildOutputLocation.isRunningTests` and `RealHome.stateDirectory` (both `nonisolated` enums): nothing parked.

## Set aside

none (the ORDER's own: a course renamed in the same second a scheduled publish fires).

## Parked

none.

## For the director

- `scripts/make_undo_traces.py` 1583, the docstring of `set_or_leave_apart`, still says "or the write is off the main thread". Not changed, because a `scripts/` change needs `win-precheck.sh` (14 minutes) for one comment; fold it into the next piece that touches `scripts/`.
- The fakes `FakeLaunchControl` and `PlistWatchingLaunchControl` hold their record behind one `Mutex` (Synchronization, macOS 15), no `@unchecked`; `onBootstrap` is `@Sendable` and runs outside the lock.

## Self-check

1. One invariant; files changed: the brief's, plus `UndoCheck.swift` 876 (the same stale comment), documentation 09 (the stale sentence and the pm-4 paragraph), the held ledger row. Yes.
2. Tests-first commit compiles and was seen red (above). Yes.
3. Own classes only, once green; no gate, no suite, no UI class. Yes.
4. Must-fail rows in the JSON, finds unique, none run by me. Yes.
5. House style: no `DispatchQueue`, `map`/`filter`/`reduce`, `$0`, `Thread.isMainThread` on my lines; MARK sections present. Yes.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change. Yes.
7. The renamed contract row is in the Mac's replay and held by exact name in the ledger, byte for byte (checked by script). Yes.
8. Set aside: none.
