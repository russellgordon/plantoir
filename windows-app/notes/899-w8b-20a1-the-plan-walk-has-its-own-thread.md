# W8b-20a1: a rename's plan walk has its own thread (#899, Windows #949)

Base: `origin/issue/899-w8b-19b3-the-row-and-the-sheet-show-the-rename` (ad029058e), which already holds `origin/dev` (no merge needed, checked at hand-back). Tests-first commit: df395665b. Code: 87ed930c2; then the three checks' trailing comments (comment-only, for the must-fail rows).

## Built

- `SpecialFolderRenamer.OnItsOwnThread<T>(Func<T>)`: THE function that starts a rename's work (its plan and the make after it), `Task.Factory.StartNew(…, TaskCreationOptions.LongRunning, TaskScheduler.Default)`: a thread of its own, never the pool. `CourseSettingsView.RenameFolderAsync` calls it inside `RenameHoldingTheCourse`; no `Task.Run` wraps `Rename` anywhere (`git grep`). The plan and the make stay on one thread (the ruling allows it; nothing in the invariant needs them split).
- `CancellationToken cancellation = default` on both `Rename`s and on `PlanRelinkedPages`. THE check is `StopIfThePlanIsHalted(token)` (the mac's `stopIfThePlanIsHalted`): before each folder's move is planned (between folders), and before and after each page is read. Every check is before the swap question and `record.RenameIsStarting`, so a cancelled plan throws `OperationCanceledException` out of `Rename` with nothing written and no record (the planning catch takes only IO, access and JSON errors, so the cancellation passes through it).
- Test hook `PlanPlannedAFolder` (internal, null in the app), beside the existing `PlanReadAPage`, so a test can cancel between folders.
- The brief's plan fitted this base; nothing was done otherwise. The Rename sheet, its press (`args.Cancel`, no deferral) and `FolderRenameChanged`'s subscribers are untouched: no new subscriber.
- Riding low (19a2 review 1 LOW 2): `CourseActivity` has `CourseIsBeingRestoredLocked` and `MarkSwappingLocked`, each the one body of its rule; `RenameSwapBegins` calls both inside its single `lock (_gate)`; `CourseIsBeingRestored` and `FolderRenameSwapBegins` call the same helpers. `FolderRenameSwapBegins` is kept (tests in `FolderRenameClaimTests` and `FolderRenameGreysTests` use it) as a caller of the one mark. No behaviour change.

## For PROGRESS

- Windows #899 W8b piece 20a1: a Rename folder's plan and make run on a thread of their own (`SpecialFolderRenamer.OnItsOwnThread`), and the plan walk stops at a cancelled token between folders and around each page, writing nothing and leaving no record. Nothing a teacher sees changes; nothing cancels the token yet (20a2).

## For documentation 12

"What W8 owes from U4b2-8", first two bullets: Windows now owes neither (done in W8b-20a1: `OnItsOwnThread`, `StopIfThePlanIsHalted`); the Windows numbers are below. Who cancels is still 20a2's.

## The measurement (VM A, Windows 11 ARM64, 4 processors, x64 under emulation)

`FolderRenameWalkTests.SixteenHeldPlansAllStartAndThePoolStaysFree`: sixteen plans held at 19a4a's hook, each in its own course; an unrelated `Task.Run` job while they are held; process thread count.

| | before | sixteen held | after release | time |
|---|---|---|---|---|
| At df395665b (`Task.Run`, the pool) | 22 | 36 | 37 | 34 s (the pool injected threads one by one before all sixteen started) |
| At 87ed930c2 (own threads) | 21 | 38 | 23 | 2 s |
| The Mac (U4b2-8) | 7 / 10 | 23 / 26 | 7 / 10 | |

On their own threads all sixteen start at once and their threads end with them (23 after, against 37 left in the pool).

## Must-fail lines

`vm-tools/guest/899-w8b-20a1-mustfail.json`, five rows, ASCII only, each `old` exactly once at the head (checked): 1 `OnItsOwnThread` back on `Task.Run`; 2 both page checks removed; 3 the between-folders check removed; 4 the record written before the plan; 5 `RenameSwapBegins` asks `CourseIsBeingRestored` before its lock (a source test of the one lock entry: a concurrency test of "one entry" cannot be made to fail reliably). Not run by me; the clerk's proof runs them.

## Runs (VM A)

- Tests-first df395665b: `FolderRenameWalkTests` 6 failed of 7 (the thread: pool thread; the measurement: plan 0 on the pool; the three token tests: no exception thrown; the lock: "the restore is not asked inside the lock"). The source test of `RenameFolderAsync` passed (the view calls `OnItsOwnThread` from the tests-first commit on, as the brief's split allows).
- 87ed930c2: `FolderRenameWalkTests`, `SpecialFolderRenamerTests`, `FolderRenameClaimTests`, `FolderRenameRefusalTests`, `FolderRenameApplyTests`, `UndoRenameFolderStepTests`, `RenameFolderHeldForTestsTests`, `NamedGapLedgerTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests`, `UndoStackContractTests`, `FolderRenameGreysTests`, `FolderRenameButtonsTests`, `FolderRenameShownTests`: 393 passed of 393. No UI class (nothing a teacher sees changed; the app was not rebuilt).

## For the next piece (20a2)

- The token: the last parameter of `SpecialFolderRenamer.Rename(…, swapBegins, cancellation)` (public and internal). A caller cancels by keeping a `CancellationTokenSource` and passing its `Token` inside the delegate given to `OnItsOwnThread`; `Cancel()` from any thread stops the plan at its next check, and `Rename` throws `OperationCanceledException` (not a `RenameException`: the view's `catch (RenameException)` does not take it yet; what a halted rename says is 20a2's).
- The view passes no token today (`default`).
- Checks stop at the swap question: a cancellation after it is not seen, as the halt's "refused once swapping" needs.

## For the director

- Parked: none.

## Self-check

1. One invariant; nothing out of scope touched (no Cancel, no halt, no close, no sentence, no contract). Yes.
2. One function (`OnItsOwnThread`) starts the work on its own thread; `git grep` finds no `Task.Run` around `Rename`. Yes.
3. The token checked between folders and before and after each page; a cancelled plan writes nothing, leaves no record (three tests, tree compared byte for byte). Yes.
4. No sleep or timer in product or test; the measurement waits on the hold's event and on tasks. Yes.
5. The riding low done; `FolderRenameClaimTests` green. Yes.
6. The tests-first commit compiles; red: 6 of 7 in `FolderRenameWalkTests`, named above. Yes.
7. Every must-fail `old` occurs exactly once at the head. Yes.
8. No run left going; VM A's lock was mine, released; VM A parked. Yes.
