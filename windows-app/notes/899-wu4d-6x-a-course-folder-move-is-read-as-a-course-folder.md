# #899 Win-24: a move of a course's own folder is read by the course-folder rule (Windows copy of U4d-6x)

Writer: Opus, 2026-12-13, started 19:14, hard stop 20:34 (the brief's 80 minutes). Base: Win-23's head f3d845866 (one stack). Branch `issue/899-wu4d-6x-a-course-folder-move-is-read-as-a-course-folder`.

## Old path, kept or dropped (listed before code)

Every read of a folder move's listing at f3d845866, and its rule:
1. The plan's `listingSha`: `UndoActionStep.MoveFolder` read `EveryItem`. CHANGED only by `ForMove` of the two relative places the op will name (`MovePaths`); a place outside the working folder (no root, a shadow step with none) stays `EveryItem`.
2. The pair's judgement of `atFrom` and `atTo`, with the carried-edit override listing (`UndoCheck.WholeStateOf` -> `UndoMoveSides.Read` -> `ReadNamingFoldersLeftOut`): `EveryItem`. CHANGED only by `ForMove(op.From, op.To)`; the override walk over the listing is unchanged.
3. The check before a swap and the swap's re-check (`UndoSwap.SwapAWholeOp`, `MoveHere`: `ReadNamingFoldersLeftOut` and `Read`): the same one reading as 2, so CHANGED by it alone.
4. Recovery (`UndoRecovery.FileStates` -> `CarryingMoveState` / `UndoCheck.WholeStateOf`): the same one reading as 2, CHANGED by it alone.
5. An unrecorded step's swap (`WritePlainlyQuietly`): its move op named FULL slashed paths, so `ForMove` there would have been every item while the plan read the course-folder rule (the Mac note's "a shadow step with no record must give its move op the same relative paths it planned with"). The op now names `MovePaths` (the planned relative places) when both are inside the working folder, else the full paths as before; the swap target and the refusal's named place stay the full paths.

Reads that only ask whether anything is at a place stay `EveryItem` (one line each):
- `UndoSwap.cs` `MakeTree` "is anything here" (line 610 in the brief): not a move; KEPT.
- `UndoSwap.cs` `TakeInTree` first read (632): not a move; KEPT. Its placed read is `ForPlace`, unchanged.
- `UndoRecovery.IsAtItsOldPlace`: `UndoLinks.Look`, no listing; KEPT.
- `UndoMoveSides.SpellingListed` (a case-only move): directory entries only, no listing; KEPT.

The brief's premise named `UndoOpKinds.cs` 955 and `UndoSwap.cs` 610/632 as folder-move listing reads; at f3d845866 the move reading is `UndoOpKinds.cs` 1016 (one function for judgement, swap and recovery), and 610/632 are the "is anything here" reads above. `ForPlace` and `LeavesOut` are reused unchanged.

## What landed

- `UndoListingRules.ForMove(from, to)` (`UndoOpKinds.cs`): course-folder rule when `ForPlace(from)` and `ForPlace(to)` both are it, else every item; from the two relative paths alone.
- `UndoMoveSides.ReadNamingFoldersLeftOut` reads by `ForMove(op.From, op.To)`.
- `UndoActionStep.MoveFolder` lists by `ForMove` of `MovePaths(from, to)`; `WritePlainlyQuietly`'s op names the same places.
- Ledger: the `UndoCheckCasesListedEveryItem` row removed (its constant and `UndoCheckContractTests`' handling kept, as Win-23 kept `UndoListingCases`); its three cases now pass by `UndoCheckContractTests`, and the two other U4d-6x cases (deeper down; one side only) still pass.
- Bytes: nothing written changes. A move's `listingSha` changes only when both sides are a course's own folder and the folder holds a built site, a links checklist or an otherwise-empty `.publish_state` at its top. No action makes such a move yet (Win-26's Rename Course will).
- A move found changed since answers as today (the same refusal); nothing new reaches a teacher.

## Runs (VM A; commit line checked after every sync)

- a1fe6c004 (tests first) did not compile: the helper is `WindowsActionsOnTheMacFixture.AppliedBegins`. Fixed by 3745e26b8, the tests-first commit to prove red with (`--red 3745e26b8`).
- 3745e26b8, `899-wu4d-6x-classes.ps1 Own` (`UndoCourseFolderMoveListingTests`, `UndoCheckContractTests`): 8 failed of 303. The three U4d-6x check cases (changedSince for canUndo/alreadyBack); tests 1 (listingSha), 2, 3 (Undo refused), 4 (Redo refused), 7 (recovery Neither). Green there, as designed: 5 and 6 (every item), 8 (both read every item at the base).
- e2c5b257c, `All` (the brief's 13 classes, the new class, `NamedGapLedgerTests`): 885 passed, 0 failed.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-6x-mustfail.json`, 4 rows, each `old` once at the head, ASCII only, each `new` read to compile: (1) `ForMove` checks only `from`; (2) the plan's `listingSha` read every item; (3) a move's sides read every item: the brief's rows 3 (the swap's re-check) and 4 (recovery) are ONE line on Windows, the one reading judgement, swap and recovery share, so one row bites both tests 2 and 7; (4) an unrecorded move's op names full paths (its swap re-check reads every item).

## Set aside

- A teacher's own file inside `.merged_output` at a course's top travels with the folder and is never judged (as for a tree op since U4c-5; the Mac's same note).
- A move with one place inside the working folder and one outside it: both sides decide every item (no action plans one).

## Parked

None.

## Self-check

1. One invariant; files: `UndoOpKinds.cs`, `UndoActionStep.cs`, the new test class, the ledger, notes, the guest scripts.
2. Tests first 3745e26b8 (fixing a1fe6c004) compiles and was seen red in VM A.
3. Own classes only, VM A; no PC, no suite; no timed waits in tests.
4. Must-fail rows 4, none run by me.
5. No teacher-facing words; no written bytes change.
