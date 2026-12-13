# #899 W-U4c-1: a staged folder is taken in whole (Windows)

Branch `issue/899-wu4c-1-a-staged-folder-is-taken-in-whole`, base `origin/dev` ccb71d831. Tests-first commits a8b0082d6 and 94cd8ca5e (the second adds test 4c and the "no begin line" check of test 5 to the first; both before any product change). Brief: `vm-tools/briefs/2026-12-13-win-1-a-staged-folder-is-taken-in-whole.md`. The Mac's twin: `windows-app/notes/899-u4c-1-a-staged-folder-is-taken-in-whole.md`.

## For PROGRESS

Windows: the Undo door can take in a folder already made on disk under a staged name as ONE `createTree` at its place, by one rename that never replaces (`MoveFileEx` without `MOVEFILE_REPLACE_EXISTING`), its files' bytes copied into the content store one file at a time, a megabyte at a time (never held in memory). No caller yet (Win-5 and Win-6 wire New Course; Install Example Course follows). Switch off; nothing a teacher sees changes; no word changes.

## For documentation 12

What Windows now has (the copy of the Mac's U4c-1, with U4c-5's two LOWs built in once):

- **Planning.** `UndoActionStep.TakeInTree(stagedFull, fullPath)` reads the staged folder with `UndoTreeReading.Read` (every item listed, the Finder's `.DS_Store` left out as always; `.merged_output` is Win-3's), hashing each file as it is read and keeping no bytes. A staged folder that cannot be listed refuses at once, `cannotTellNow`, planning nothing. `PlannedTrees` shows the plan (a taken-in tree has no contents and names its staged place).
- **Recording.** An ordinary `createTree` at the place (`UndoOpsDraft.BlobFiles`, `UndoOpsDraft.TakenIn`). The listing blob is given in memory; each file's blob is written at the begin, inside the list's lock, by `UndoJournalWriter.WriteBlob(UndoBlobFile)`: copied into `content\aa\.tmp-<guid>` a megabyte at a time while hashed (`IncrementalHash`), flushed, compared with the planned hash, then `File.Move` with no overwrite (an existing blob that hashes right is kept; a torn one removed and the move tried once more). A file whose hash differs, or that is gone, throws `UndoBlobFileChangedException` and the door refuses the step `changedSince` naming the place, BEFORE the begin line: nothing on the list, nothing changed.
- **Forward.** `UndoCheck.Plan(..., takingIn, blobIsHeld)`: for a taken-in path the plan checks each file's blob exists (`File.Exists`, never read) and returns `UndoSwapChange.TakeInTree(FromFull, ListingSha)`. The swap makes the place's parent at staging, then: read the place (cannot read: `cannotTellNow`; anything there: `changedSince`); ONE rename, no replace; read the placed folder ONCE: cannot read it → renamed back, `cannotTellNow`; listing differs → renamed back, `changedSince`; a rename back that fails → `cannotTellNow`. A later target refused: the reversal renames the place back onto the staged name, no replace.
- **Shadow, list cannot be written.** `MakeAsOps`' plain path (`WritePlainlyQuietly`) takes the folder in by the same `TakeInTree` change alone, with the one `wentAhead` trail line.
- **Undo and Redo** are `createTree`'s own, unchanged. The staged folder is never recreated by Undo.

No contract key added or changed; no ledger row moves.

## Runs

VM A, `vm-tools/guest/899-wu4c-1-classes.ps1` (own classes plus every source-scan class, one `dotnet test` filter: 92 classes, 1,248 tests).

- Tests first (94cd8ca5e), `UndoTakeInTreeTests`: 12 of 12 RED, for example `TheSwapRechecksThatThePlaceIsFree` line 248 (Expected ChangedSince, Actual NotReadable), `AStagedFileChangedAfterPlanningRefusesTheStep` line 268 (no exception thrown), `APlannedTakeInHoldsNoFilesBytes` line 202 (collection empty), `UndoTakesItOutAndRedoMakesItAgainFromTheList` line 382 (NothingToUndo).
- dd45ce2d7: 1,247 of 1,248; the one failure `UndoWriterScanTests.EveryWriterIsTheDoorOrNamedWithAReason` (the streamed copy's four writing calls). `UndoJournalWriter.cs`'s allowed count moved 6 to 10 with its reason (8795198b5).
- 8795198b5: 1,247 of 1,248, the scan green; the one failure `RestoreSettleTests.TwoSettlersRacingForOneRecordOnlyOneTakesTheClaim` (line 667), a race test that passed in the run before and passed alone at once (81 of 81), while VM B ran a build beside it. Nothing this piece changes is on its path (`RenameIfNoOneElseHasIt` untouched).

## Must-fail

`vm-tools/guest/899-wu4c-1-mustfail.json`, 4 rows, every `old` found exactly once at the head (checked by script). Written, not run (the clerk runs them):

1. the swap's place re-check removed → `TheSwapRechecksThatThePlaceIsFree`;
2. the hash compare at the blob copy removed → `AStagedFileChangedAfterPlanningRefusesTheStep` (a begin line is then written; the test asks for none);
3. the take-in rename made with replace → `APlaceTakenJustBeforeTheRenameIsNeverReplaced` (a file put at the place by the `EachRename` seam; if the replacing rename cannot put a folder over a file on NTFS the row stays green, and the clerk says so);
4. the read once after the rename skipped → `TheSwapRefusesAStagedFolderWhoseListingChanged`.

## Set aside

- The Mac's four stand: a staged folder on another volume than its place (only by hand-moving folders mid-run: the rename fails, `fileIsInUse`, nothing changes); the disk filling while blobs are written (no begin, nothing changes; half-written temporaries are the content store's to prune); a file changed in the millisecond between the placed read and a failed rename back (the folder stays at the place, refused `cannotTellNow`); a link inside the staged folder (the listing walk refuses it as not a tree, so the take-in refuses `cannotTellNow`; links get no code, #1055).
- A list folder on a volume whose move cannot refuse to replace (exFAT, a network share): `WriteBlob(UndoBlobFile)` has no exclusive-create fallback, unlike `WriteBlob(byte[])`; the copy refuses as content that could not be stored (`couldNotRecordTheStep`; in shadow the folder still goes in). The list lives in `%LOCALAPPDATA%`, NTFS on every supported machine.

## Self-check

One invariant; tests-first commits compile and were seen red; own classes plus source-scan only; rows written, counted, not run; no `Task.Delay` or timed waits added; every sentence on a failure path true (no new sentence); `dev` merged in; switch off, nothing a teacher sees changes; no link code (#1055); Set aside filled.
