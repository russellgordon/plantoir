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
5 and 2. Table: product 111 -> 55, tests 60 -> 39.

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

Not done (outside this piece): the 50 opt-outs left outside `Models/Undo/`
and the 37 in tests that are not Undo's.

## Second piece: the rest of the app and the tests (2026-12-17/18)

Branch `issue/1094b-rest-of-app` from ccd616f6d, worktree `wt-1094b`.
Started 23:52; hard stop 03:00.

### The review's lows

- L1: every read-then-write on a seam (`x.value += 1`, `x.value.append`)
  now goes through `change { }`, in the five Undo test files and
  `UndoNoCourseStepTests.TrailCatch` (one `note(line:course:change:)`).
  `UndoSeam` is now `Models/LockedValue.swift`'s `LockedValue`, since it
  serves the whole app; `UndoSeam` stays as its other name (a typealias), so
  no Undo call site changed. Its doc says `value +=` takes the lock twice and
  `change(_:)` is the way. `UndoUITestSeam.Once` left as the review said.
- L2: the tripwire counts `@unchecked` alone (it means nothing else) and
  `nonisolated( unsafe )` with any spaces. The table's names are unchanged.
  `@preconcurrency` is left out: a question for Russell (below).
- L3: "6 and 2" is now "5 and 2".

### The app outside `Models/Undo/`: 50 to 4

How, by kind:

- Test seams (a static a test sets and the app reads): `static let <name>Seam:
  LockedValue<T>` and a computed `static var <name>` of the old name, so no
  call site changed; closure types became `@Sendable`. `ActivityTrail.store`,
  `ScheduledPublishNotice.poster`, the folder overrides (`BuildOutputLocation`,
  `WorkingFolderReach`, `ScheduledDeploy` x2, `ClaudeCodeLauncher`,
  `AssistModelStore`), `DeployCommand.momentForATest`,
  `ScheduledDeploy.earlierDeployIsWorkingOverride`, and the hooks of
  `LegacyNetlifyRecord`, `SectionAdder`, `ReferenceShelfStore`,
  `SiteHealthRepair`, `UnitWordRenamer`, `CourseRestorer.whileStaged`,
  `CourseRenamer`, `CoursePageCopier`, `ObsidianFigureAddOns`,
  `SpecialFolderRenamer` x2; the thread notes `ReferenceLock`,
  `CourseArchiver`, `CoursePageCopier`; `SharedMediaSweeping`'s four (Debug
  only; `startCount += 1` through `change`).
- `NSLock` and `var`s became one `Mutex`: `OutputBuffer`, `HeldChoiceClaim`,
  `UndoMenuFlag`, `LaunchdRefusalNoting`, `CommandLineState`, `OneAnswer`,
  `ObsidianFigureAddOns`' pass counts, `ProblemReport`'s measured helper line.
- Checked `Sendable` (all `let`s already): `ReferenceReplacer.Planned`,
  `SharedMediaRestore` and its `Source`, `SharedMediaFiles.Folder`,
  `AssistModelStore`'s download delegate. `SharedMediaLock`'s descriptor is in
  a `Mutex` (taken and set to -1 under the lock, then unlocked and closed, as
  before); `SharedMediaRestore.lock` is a `let` (its release does nothing the
  second time, as `end()` setting it nil did).
- Main actor: `UnitTestHostWindows.isInstalled` (set and read only in its
  `@MainActor` install); `ChevronNSButton.mouseDownMonitor` (an `isolated
  deinit`, as `AppSettings` already has).
- `ScheduledDeploy`'s `runsFolderLegs` local: a `LockedValue`, filled inside
  the main-actor reading.
- `CourseRestorer.SectionSwapHooks`: `Sendable`, its two closures
  `@Sendable`, so a test's hooks go with a restore run off the main actor.

Stayed, each with its comment beside it:

- `PlantoirDefaults.shared` (`nonisolated(unsafe) static let`): a
  `UserDefaults`, documented thread-safe, not marked `Sendable` in the SDK
  (checked: no `NS_SWIFT_SENDABLE` in `NSUserDefaults.h`), set once.
- `StepHandedOver` (`@unchecked Sendable`): hands a planned `JournaledStep`
  (a mutable class) to the thread or task that makes it; the caller does not
  touch it until that ends, and uses it after, so it cannot be `sending`.
  Making `JournaledStep` itself thread-safe is a rewrite of Undo's core.
- `UndoMenuState.arrivals` and `ScheduledPublishWatcher`'s observer tokens
  (`nonisolated(unsafe) let`): `any NSObjectProtocol` is not `Sendable`; the
  tokens go only back to the notification centre, which is thread-safe.
  Removing them means a different way of listening, which is a behaviour
  change.

Real races in the shipped app, of those removed: `ReferenceLock.
lastPassRanOnTheMainThread`, `CourseArchiver.lastZipRanOnTheMainThread` and
`CoursePageCopier.lastPassRanOnTheMainThread` are written by every pass in a
Release build, off the main actor, so two passes at once wrote one unguarded
`Bool?` together (nothing in the product reads them, so no teacher could see
it). Every other one was a test-only write, a value already under an
`NSLock`, a `let`, or main-thread only: no race in the shipped app.

### The tests: 37 to 2

- XCTest classes marked `@MainActor` with `nonisolated(unsafe) private var`
  set in `setUpWithError`: the vars are plain, and the four with sync set-up
  use `setUp() async throws` / `tearDown() async throws`, which run on the
  main actor (as 40-odd classes here already do).
- Observers registered once (`ActivationHandBack`, `TemporaryFolderSweeper`,
  `UITestFolders`, `SheetsHungOffScreenStayThere`, `SheetAnimationSuppressor`):
  `shared` and their state in a `Mutex` or `LockedValue`, and checked
  `Sendable`. `ActivationHandBack` and `SheetAnimationSuppressor` do not
  import the app, so they use `Mutex` directly; so does the UI target
  (`IsolatedLaunch.lastLaunched` and `copiesLaunchedHere`, `UITestFolders`).
- Boxes (`ChangeCounter`, `NoticeBox`, `RenameNoticeBox`, `ResultBox`) are
  gone: a `LockedValue` at the test. `ThreadSeen`, `OpenedAddresses`,
  `LineCollector`, `LockedBox`, `FakeFetch`, `SharedMediaTestClock`,
  `SharedMediaTestBox`, `RecordingNotifications`, `StubEngine`,
  `OneSectionFixture.MoveCounter`: state under a `Mutex` or `LockedValue`.
  `StubEngine` keeps each request's bytes and decodes them when read, since a
  decoded body (`[String: Any]`) is not `Sendable`.
- Hooks now `@Sendable` meant a test's captured `var`s became `LockedValue`s
  (`ScheduledDeployTests`, `SharedMediaSweepDoorTests`,
  `UndoRestoreFromArchivedStepTests`, `SectionRestoreSettleTests`,
  `UndoSectionContentsTests`, `UndoRestoreSectionStepTests`,
  `UndoRestoreSetAsideRestoreTests`); one hook that runs on the test's own
  thread reads the main actor through `MainActor.assumeIsolated`.
- `OneSectionFixture.MoveCounter` was a `@MainActor` class whose move hook
  changed `count` from whatever thread the restore ran on: a race in the
  tests, now one `change` per move.

Stayed: `RenameHold` and `EveryPlanHold` (`NSCondition`, as the first piece
said).

Tables: product 55 -> 9, tests 39 -> 2 (37 here plus the first piece's).

### Question for Russell

- `@preconcurrency` (on an import or a conformance) also switches off the
  check for what it covers. Should the tripwire count it too? Not counted
  now; #1094 names only the two spellings. The app and tests use it 0 times.

## `@preconcurrency` counted (Round 38 number 6, #899 Mac E, 2026-12-18)

Russell: "We want to use approachable concurrency as intended by Apple." `@preconcurrency` also quiets a data-race check for what it marks (an import or a conformance), so the tripwire counts it as a third spelling (pattern `@preconcurrency\b`), zero allowed in `QuartzTeachers/` and `Tests/` (0 today; neither table gains a row). Checked by `testAnOptOutIsCountedInCodeAndNotInAComment` (`899-mac-e-mustfail.json` row 8).

## P1: every box a thread waits on, and every observer token, checkably `Sendable` (2026-12-18)

Started 07:39; hard stop 09:29.

What was done:

- `UndoLockRequest`, `UndoWebsiteAnswerBox`, `UndoStandInOutput` (app) and
  `RenameHold`, `EveryPlanHold` (tests): each keeps its `NSCondition` for
  waiting and signalling, and its `var`s moved into one `Sendable` struct
  `State` held as `let state: Mutex<State>`. The mutex is taken only while
  the condition is locked, never across a wait (the `while` test is its own
  short `withLock` through a private `hasFinished`/`hasEnded`/`isOpenNow`),
  so the order is always condition, then mutex. `signal` and `broadcast`
  are unchanged. `UndoLockRequest` decides grant or abandon under the
  condition exactly as before; `flock` stays outside it; the descriptor is
  closed by the request's thread when abandoned, by the caller when the
  kernel refused, and by `UndoLock` when granted. `RenameHold`'s
  `wasOnTheMainThread`, read by one test, is now a get-only computed
  property under the same two locks.
- `Models/NotificationTokens.swift` (new): `Sendable`, a
  `Mutex<[any NSObjectProtocol]>` made by `init(_: sending ...)`;
  `removeAll()` removes each observer under the lock and empties the list,
  so a second call does nothing. `UndoMenuState.arrivals` and
  `ScheduledPublishWatcher.appComingBackToTheFront` register synchronously
  in the builder as before, then hand the tokens to it; `onTermination`
  calls `removeAll()`.
- Tripwire: tables app 9 -> 4 (`PlantoirDefaults`, `SpecialFolderRenamer`,
  `UndoOpKinds`, `UndoScheduledDeployRun`), tests 2 -> `[:]`.
  `@preconcurrency` was already counted (Mac E); added
  `testNeitherTableAllowsAPreconcurrency` and the opening comment now says
  three spellings.
- Tests: `ConditionBoxesTests` (9 tests). Rows: `1094-p1-mustfail.json`
  (4 rows, not run here).
- Race found: none. Every `var` was already touched only under the
  condition; the compiler now proves it.

The design compiled as written; no warnings in the changed files.

Runs (own derived data, through `xlock.sh`): `ConditionBoxesTests` and
`DataRaceOptOutTripwireTests` 13/13; the brief's named classes 360 run, 0
failed, 3 skipped (two real-host opt-ins, one release check);
`UndoJournalCoreTests` (where `UndoCoreChecks` runs) 18/18. The brief's
`UndoRedoGreyedChangedSinceTests` does not exist on this base, so it was not
run. The four rows' breaks, applied together, compile (`build-for-testing`);
the rows themselves were not run.

Set aside: none.

## P2: preferences are named, never shared, off the main actor (2026-12-18)

Started 07:54; hard stop 09:44.

What was done:

- `PlantoirDefaults.shared` (`nonisolated(unsafe)`): now `@MainActor static
  let`, same value and identity, so every `===` guard and `@AppStorage` is
  unchanged and `makeStore`'s note is still written once.
- `UndoAppPreferences` (`@unchecked Sendable`): holds `let store:
  PreferenceStore` (new `nonisolated enum`, `.theApps` or `.suite(name:)`,
  in `PlantoirDefaults.swift`) and resolves it at each `read` and `write`
  through `PlantoirDefaults.defaultsOffTheMainActor(_:)`; now checkably
  `Sendable`. The resolution is a pure function of the state folder
  (`defaultsOffTheMainActor(_:stateDirectory:)`): `UserDefaults.standard`
  with none (the very object `shared` is), a new instance of the state
  folder's path suite with one, a new instance of a test's suite.
  `defaults(for:)` is the main-actor twin (`shared` for `.theApps`).
- `AppSettings`: `init(store:windows:)`; keeps `defaults` as
  `PlantoirDefaults.defaults(for: store)` (so `canRemember`'s `===` guard
  holds); `UndoAppPreferences(store: store)` at both sites; follows
  `didChangeNotification` with `object: nil`.
- The compiler named one off-main reader: `AppDelegate`'s recovery host
  maker (a `@Sendable` closure run on recovery's thread) now resolves
  `.theApps` there. **Trap:** that read of the now-`@MainActor` `shared`
  was only a WARNING in Swift 6 mode, not an error; P3 should grep its
  build log for "can not be referenced from a Sendable closure".
  `ScheduledDeploy.runScheduled`'s read is inside `MainActor.assumeIsolated`,
  so it is on the main actor and was left as it is.
- Tests: `TestDefaults.makeStore()` (and `open(_:)` for a test's own handle);
  73 `AppSettings(defaults:)` and 5 `UndoAppPreferences(store:)` constructions
  changed mechanically; `UndoOpKindsTests`' preference test uses
  `.suite(name:)`. New `PreferenceStoreTests` (3 tests: the brief's 1 to 3).
- Docs: `documentation/09-mac-app.md`, the state-folder section, one
  paragraph "Off the main actor, a store is named, never shared".
- Tripwire: app 4 -> 2. What remains is P3's (the `JournaledStep` hand-over):
  `SpecialFolderRenamer.swift | @unchecked Sendable` (`StepHandedOver`) and
  `UndoScheduledDeployRun.swift | nonisolated(unsafe)` (`stepToPlan`).
  Tests 0, `@preconcurrency` 0.

The one behaviour change (`object: nil`) is proved by
`testSettingsShowsAChangeWrittenThroughAnotherInstanceOfItsStore` (row 2
turns it red). What a teacher could notice: nothing; in a teacher's own copy
of Plantoir, Settings already showed a setting changed by Undo, and still does.

The design compiled as written; no new warnings in the changed files.

Runs (derived data `cache/p1-dd`, through `xlock.sh`): the brief's classes,
every class that constructs `AppSettings` or `UndoAppPreferences`, and three
`AssistFixture` users (`PublishStoppedPartWayTests`, `HowITeachTests`,
`RefusedBuildAnswersTests`): 587 run, 0 failed, 23 skipped (all
`ProgressCancelKeysTests`, which press real keys only with
`PLANTOIR_KEY_TESTS=1`). `UndoActionStepsFigureAddOns`, named in the brief,
is no class on this base. Not run: `StateDirectoryUITests` (UI target, never
run by a writer), and the other `AssistFixture` users (their change is one
line in the fixture). Rows: `1094-p2-mustfail.json`, 3 rows, not run; their breaks, applied
together, compile (`build-for-testing`), then were put back.

Set aside (very unlikely, not built):

- `AgentGuidance.declinedSignature`/`rememberDeclined`/`forgetDeclined`
  default to `UserDefaults` `.standard` written as `.standard`, which the
  preferences tripwire's literal `UserDefaults.standard` does not catch, so
  under a state folder they write the real store. Not a data-race opt-out;
  outside P2. Support log: none (no line is written for it).

## P3: a planned step guards its own plan: `JournaledStep` is `Sendable` (2026-12-18)

Started 08:19; hard stop 10:19 (no test run on this Mac after 09:25).

Done: all of P3 (P3a and P3b together; no split was needed).

- `JournaledStep` is `nonisolated final class JournaledStep: Sendable`. Its
  18 planned `var`s are one `Sendable` value, `JournaledStep.Planned`
  (same names, types and initial values), held as `private let planned:
  Mutex<Planned>`. The seven `let`s are unchanged.
- R1: no `withLock` body calls a method or computed property of the step
  (36 bodies, checked by a script). The pure helpers that read the plan
  (`placeOnDiskNow`, `namedPath`, `placeALinkLeadsTo`, `plannedKey`,
  `isEmpty`, `isMixed`, `plansAnythingThatNamesAPath`, the four
  `recordable*`) moved VERBATIM into `Planned` as its methods; the step's
  versions of the outside-read ones are wrappers.
- R2: the disk is read with no lock held. `plan(_:at:)` takes three short
  locks: is the caller's own place planned; is the file planned (and where
  it is on disk now); then, after `UndoItem.read`, insert only if still
  absent, and set the after. `editJSON` checks and plans under one lock.
  Hashes, listings and zip identities are read before the lock, as are
  `rule(forTreeAt:)` and the folder move's listing. The readers
  (`readData`, `readText`, `readTextOrThrow`, `fileExists`,
  `markdownFiles`, `namedPath`, `placeALinkLeadsTo`) take one copy of
  the plan (`copyOfThePlan()`) and read the disk from it with no lock.
- R3: `make()` takes one copy and `makeAsOps(_:)` is given it; the making
  code reads `plan.<field>` where it read the field.
- R4: every name read from outside keeps its type (get-only computed
  properties under the lock; `places` and `scheduledDeployThatRan` get/set).
  `places` is now spelled `any UndoExternalPlaces` (same type).
- R5: `planning` and `whilePlanning` untouched.
- R6: `StepHandedOver` is gone with its comment. Every `into handed:`
  is `into step: JournaledStep` and every `handed.step` is `step`
  (`SpecialFolderRenamer.make`, `UnitWordRenamer`, both `CourseArchiver`
  sites and their two helpers, `CourseRenamer`, `ReferenceReplacer`).
  `makeOffTheMainActor` captures `self` in its `Thread`.
  `landTheReport` captures `step` in `MainActor.assumeIsolated`, and its
  comment says why that is now checked. No site's order of effects changed.
- Tripwire: `productAllowances: [:]`, `testAllowances: [:]`,
  `@preconcurrency` 0.

The hand-overs were race-free by discipline (design section 2): each one
plans, hands over and awaits before touching the step again. The compiler
now proves memory safety for every access to a step from any thread; order
stays a discipline (the awaits give it), and a broken order could now at
worst interleave whole calls, never corrupt the plan.

The design compiled as written. The build log has no warning in a changed
file and none "can not be referenced from a Sendable closure" (P2's trap).

Tests (new class `JournaledStepAcrossThreadsTests`, the brief's 1 to 4; test
4 uses the existing door hook `UndoKillPoints.hook` at `.afterBegin`).
Tests-first commit 4741e2f6c.

Runs before 09:25 (derived data `cache/p1-dd`, through `xlock.sh`), all
green unless said: the new class, `JournaledStepTests`,
`DataRaceOptOutTripwireTests`, `UndoMainActorNeverWaitsTests`,
`UndoScheduledDeployRunStepTests`, `UndoTakeInTreeTests`, `UndoOpKindsTests`
(80); the brief's site classes (254, 1 skipped: the release check); the
kill-point and recovery classes (157, twice; the first time
`UndoDeployWebHostTests.testRedoDeployMakesTheDeploysVersionLiveAgain` failed
once, `host.rollBacks()` empty, then passed in that class alone twice and in
the same combined run again: a timing flake, not explained; the director's
three runs should watch it); 22 more planning-path classes (270). The
brief's `CourseRenameAwaiting`, `UndoActionStepsRenameCourse` and
`UndoActionStepsReferenceCourse` are files of `UndoActionStepsTests`
(ran with it), not classes; `UndoContractReplay` is an enum that
`UndoJournalContractTests` and `UndoFilesContractTests` drive.

Rows: `1094-p3-mustfail.json`, 3 rows, not run. Their breaks, applied
together, compile (`build-for-testing`), then were put back. Row 1 turns
only the new test 2 red: no `JournaledStepTests` case plans one file twice,
so the brief's "the changedSince case goes red too" does not hold.

For the director's three runs (97 classes: every `Undo*Tests` class, 88,
plus `JournaledStepTests`, `JournaledStepAcrossThreadsTests`, every other
class using `UndoKillPoints`, and the kill-point and recovery classes):

HowITeachTests JournaledStepAcrossThreadsTests JournaledStepTests PublishStoppedPartWayTests ReferenceReplacerTests RestoreRecoveryTests SpecialFolderRenamerTests StartOfYearRestoreOfferTests TheWordsApprovedOn1217Tests UndoActionStepsTests UndoAddSectionStepTests UndoAppStartUpTests UndoArrivalFromBackupsStepTests UndoBackUpNowIsNotAStepTests UndoCopyAPageStepTests UndoCourseFolderMoveListingTests UndoCourseListingTests UndoCourseSettingsStepTests UndoDeleteArchiveStepTests UndoDeleteBackupStepTests UndoDeployFolderAndFirstTests UndoDeployGreyedTests UndoDeployLaterStepTests UndoDeployOfferTests UndoDeployOfferWiringTests UndoDeployPreflightTests UndoDeployRealHostsTests UndoDeployStepTests UndoDeployWebHostTests UndoDoorGuardTests UndoEveryWindowShowsItTests UndoFigureAddOnsStepTests UndoFilesContractTests UndoFirstDeployStandInTests UndoHeldByZipTests UndoHoldsTheLeaseTests UndoJournalContractTests UndoJournalCoreTests UndoKeptCloneTests UndoKeptCopiesTests UndoKeptPageUnderAVisibleNameTests UndoLaunchRecoveryTests UndoLinksChecklistListingTests UndoListPerFolderTests UndoLockedTreeTests UndoMadeFolderCheckTests UndoMainActorNeverWaitsTests UndoMakeRoomLinkedPageTests UndoMenuAnswerTests UndoMenuFrontFolderTests UndoNameBytesBackwardTests UndoNameBytesForwardTests UndoNewCourseStepTests UndoNewWebsiteAfterRollOverTests UndoNoCourseStepTests UndoNoFolderStackTests UndoNoFolderStepTests UndoNothingStartsWhileUndoingTests UndoObsidianFirstOpenTests UndoObsidianHoldTests UndoOpKindsTests UndoOutsideAssistantOffTheStackTests UndoPreviewDatesStepTests UndoPreviewFoundFoldersStepTests UndoReachOpenRecentTests UndoReadAheadTests UndoRealTrashProofSeamTests UndoReferenceImportStepTests UndoReferenceLandingTests UndoReferenceShelfStepTests UndoRemoveCourseStepTests UndoRenameCourseStepTests UndoRenameFolderStepTests UndoReplaceContentsTests UndoReplaceReferenceStepTests UndoReplacementPairTests UndoRestoreFromArchivedStepTests UndoRestoreFromBackupStepTests UndoRestoreSectionStepTests UndoRestoreSetAsideRestoreTests UndoRestoreSetAsideTests UndoRolloverStepTests UndoScheduledDeployRunStepTests UndoSectionContentsTests UndoSettingsOnTheFrontFolderTests UndoSettingsStepTests UndoShadowPublishTests UndoSiteHealthRepairStepTests UndoStoppedStepTests UndoStoreHoldTests UndoSweepFindingsTests UndoTakeInTreeTests UndoTrailGapsTests UndoTrashOpTests UndoUnitWordRenameStepTests UndoWebsiteOpFormatTests UndoWriterScanTests

Set aside: none.
