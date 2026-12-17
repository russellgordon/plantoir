# #899 Win-31: a step with no working folder (Windows copy of the mac's U4d-7a)

Base: Win-39's head db467f9f3 (the director's prompt). Started 22:24, hard stop 23:39.

Shadow struck (Round 25 and the per-folder ORDER: no piece writes shadow, a switch or "while the switch is off"): no shadow test and no shadow row. The refusal sits before any mode is asked, so it holds in every mode anyway.

## What landed

- `UndoActionStep.WithNoWorkingFolder(maker, undo, door)`: a factory beside `WithNoCourse`, not a constructor. The constructor's null working folder already means "a course not inside a working folder", whose refusal (live) and plain write (shadow) are kept exactly as they were; a private flag marks a step made with no folder by design.
- `Make()` sends such a step to `MakeWithNoWorkingFolder()`: a planned file (write, remove, member edit), file move, folder move, folder made or taken in, or front page throws `UndoStepWithNoWorkingFolderNamesAPathException` (an `InvalidOperationException`, the mac's `aStepWithNoWorkingFolderNamesAPath`) before anything is written or recorded; otherwise its external ops go through `MakeAsOps` with no working folder, so the door's `Begin` writes no `workingFolder` member and never touches `FolderIdentityFile`.
- The door, the list, Undo, Redo and recovery needed nothing new: `Perform(UndoOpsDraft)` already took a null working folder, and the stack case `setAPreference` (`UndoStackContractTests`, a draft with no folder) passes unchanged.

## Old path, kept

Every step WITH a folder (and the constructor's null-folder case) takes the same path as before: plan, draft, lock, identity, begin, swap, applied, trail. The only line added on that path is the flag check at the top of `Make()`. Bytes of a step with a folder are pinned by the existing classes run (`UndoActionStepTests`, `UndoNoCourseStepTests`, `UndoFormatTests`).

## Tests

`UndoStepWithNoFolderTests` (4): one step with no `workingFolder`, `course`, `section` or `holds` and one `external` op; Undo and Redo set the value back and forward; a step left in flight after its begin by a gone process is settled by recovery (nothing took effect); a file, a move, a folder or a front page planned into it is refused with its own exception, nothing written, the value not set, nothing recorded.

Tests first 1ad6b567f, seen red in VM A: 4 of 4 failed (`AnythingThatNamesAPath...`: expected `UndoStepWithNoWorkingFolderNamesAPathException`, actual `UndoStepRefusedException`; `AStepLeftInFlight...`: expected `UndoStepStoppedByATestException`, actual `UndoStepRefusedException`; the other two refused as "cannot be named").

At the head 54771cef8, VM A, once (`vm-tools/guest/899-win-31-classes.ps1`): UndoStepWithNoFolderTests, UndoDoorTests, UndoFormatTests, UndoStackContractTests, UndoRecoveryTests, UndoShadowTests, UndoOpKindsContractTests, UndoWriterScanTests, UndoNoCourseStepTests, UndoActionStepTests, RealStateTripwireTests, UndoWordingHeldHereTests, ObsidianNeverClosedUnaskedTests, NoBackupShowsASizeTests: 434 of 434 passed. No class reads `UndoActionStep.cs` by name; `UndoWriterScanTests` scans every Core file.

## Must-fail rows

`windows-app/notes/899-win-31-mustfail.json`, 5 rows on `UndoActionStep.cs`, every `old` found exactly once at the head (script). Not run by me.

## Set aside

- An external-only step whose value is changed by another window between plan and make: refused as any external step is (Win-26's rule); support log: the step's refusal line. Not built.

## Parked

None.
