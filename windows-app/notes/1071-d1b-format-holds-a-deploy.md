# D1b (#1071, Windows): the Undo list's format holds a deploy

Start: 06:47 (2026-12-18). Hard stop: 08:27.
Branch `issue/949-d1b-format-holds-a-deploy` from `dev` 00bb7bfe3 (the director's name for it; the brief said `issue/1071-d1b-...`). Tests first: 4e7c2a87e (RED by compile: `UndoDeployStep`, `UndoOp.FolderDeploy`, `UndoEvent.ScheduleRan`, `UndoStepState.RanOut` did not exist). Product: 5652edacd.

## What landed

- `UndoFormat`: `UndoOp.FolderDeploy` is a kind this version knows (and a whole op); the external family `website` is known; `beforeCreated` is read on an `external` op alone (on another family, or not a string, the op is unreadable); the folder deploy's keys (`destination`, `keptIn`, `keptFiles`, `written`, `added`, `section`) on a `folderDeploy` alone; `blobs` on a folderDeploy makes it unreadable. Event `scheduleRan` with its `job` (`UndoLine.Job`; a line with no job is read and ignored by the fold). `madeBy` was already an open string: `scheduledRun` reads (test).
- `UndoFold`: `UndoStepState.RanOut`; the contract's fold row is in `Moves`; a `scheduleRan` takes a done step that set `scheduledDeploy:<job>` (after not null) to `RanOut` (off the list); anything else ignored.
- `UndoDeployStep` (new, Core, pure): the shape checks (the mac's `shapeIsKnown`, `folderShapeIsKnown`), `UndoVerdictOf`/`RedoVerdictOf`, `GreyedReason`, `AlertWords`, `AlertClearsTheList`, the words table, and the lines' writers (`WebsiteOp`, `FolderDeployOp`, `ScheduleRanLine`) for D3 and D6.
- `UndoCheck.WholeStateOf`: a `website:` op and a `folderDeploy` op are cannot tell (no place reads either yet), so an Undo of one is refused as cannot tell, never guessed.
- Ledger: the `UndoFoldMoves` row and `Reason1071D2` are gone; the comment-holds now say websiteCheckCases and deployStepCases are replayed; `websiteReachCases` (D5) and `stoodInCases` (D4b/D4d) stay held.
- `UndoFoldMovesContractTests.TheTableIsTheContracts`: the count is 22 (the contract's rows, none deferred).

## Where Windows reads wider than "with its drive"

- A folderDeploy's `destination` is read when it is a fully qualified Windows path OR the mac's own form (a path from `/`), because the contract's `deployStepCases` row is written in the mac's form and the Windows reader must accept every shape the mac's does. A relative destination is unreadable.

## Runs

- d1b-1 (head 5652edacd): UndoDeployStepTests, UndoFormatTests, UndoFoldMovesContractTests, UndoStackContractTests, ContractTests, NamedGapLedgerTests, UndoWriterScanTests, UndoOpKindsContractTests, UndoCheckContractTests, UndoWebsiteContractTests, UndoScheduledDeployPlaceTests, UndoRecoveryContractTests, UndoStepContractTests, FileFormatContractTests, SharedRuleContractTests, UndoJournalReadingTests: 872 passed of 873, 0 failed, 1 skipped (06:54 to 06:57). RED at the tests-first commit is by compile (not run here; the clerk's --red run shows it).

## Must-fail rows

`vm-tools/guest/1071-d1b-mustfail.json`, 7 rows, each `old` found exactly once at 5652edacd: 1 beforeCreated dropped on write; 2 folderDeploy read as unknown; 3 scheduleRan folds to undone; 4 before unknown treated as unchanged; 5 a website op's place answers changed since; 6 the host alert clears the list; 7 beforeCreated read on any family. Not run by me (the clerk runs them).

## Questions for Russell

- None new. (The mac's parked question on "Edit ▸ Undo Deploy Section 1" no longer applies: the contract's words already read "Edit ▸ Undo Deploy again".)

## Set aside (Round 30: the line that would show each)

- An existing `preference:` op whose place answers cannot tell is judged changed since by `WholeStateOf` (an unknown reading matches neither side). Older than this piece and outside its invariant; shown by the journal's `cleared` line with refusal changedSince. Noted, not changed.
