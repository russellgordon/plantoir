# #899 W9b (Win-8): a step holds its pictures in the store until the prune deletes its content

Brief: `vm-tools/briefs/2026-12-13-win-8-w9b-a-step-holds-its-pictures.md` (amended 2026-12-15, Round 15 ruling 1; rider of 2026-12-16). Writer started 00:16 on 2026-12-16, **hard stop 01:56**. Base: Win-7's head 0a9578a70 with `origin/day15/integration-25` 13d4735bb merged in (175e25d3f). `origin/dev` 895dbb3c9 is already in. Branch `issue/899-w9b-a-step-holds-its-pictures`.

## Rider (commit 33f186427, comments and dead text only)

Tree 25 sweep lows 1 to 4: `MoveAFile`'s doc comment back above `MoveAFile` (the three external functions moved above it); "wired by Win-28"; `CourseRenamer.cs` and `SidebarPane.xaml.cs` say the worker sets only the course's settings record (`FinishRecord`) while the claim greys those settings; `Reason899U4d` (and its orphaned heading comment) removed; `Reason899W7U3b`'s clause "as is a deploy set for later the swap cannot set at an Undo or Redo (the U3b review's LOW 3)" cut. Low 5: rows 4 and 9 of `vm-tools/guest/899-wu4d-6s-mustfail.json` re-aimed at Win-30's `DefinitionOf` (three-part tuple; the schtasks route's `RunApart` line); every row of that file found exactly once at this head (checked by script). Not run.

## Premise check (re-done at the base)

All true: `KeepForUndo` and `ReleaseForUndo` had no caller; Windows wrote no `undo\computer-id`; `storeHeld` was an unknown kind; nine `UndoStoreHeldCases` rows held under `Reason899U5`; Win-7's trash door wrote the begin after the call, with the size check before it.

## What was built

- **Shape** (`UndoFormat.cs`): `UndoOp.StoreHeld` known; `Store`, `ListName`. Readable only as `{kind, store, listName}`: no other key at all, `store` exactly `SharedMediaNames.StoreRelativePath` (`courses/_backups/.shared-media`, new constant), `listName` `undo-<id>.json` with `SharedMediaStore.IsUsableStepId(id)` (`UndoOp.HoldStepIdIn`).
- **computer-id** (`UndoJournal.ComputerId()`): the mac's, copied:

  ```swift
  func computerID() throws -> String {
      try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
      return try UndoIdentifierFile.readOrCreate(at: computerIDFileURL)
  }
  ```

  Windows: the list's folder made, then `FolderIdentityFile(undo\computer-id).ReadOrMake()` (written whole, once, exclusively); "not yet" throws `UndoJournalException` (could not record the step). Called inside the lock.
- **The ops door** (`UndoDoor.Perform(UndoOpsDraft)`, `Begin`): `UndoOpsDraft.PicturesToHold`. Pictures with no working folder: refused `notReadable` before anything. Inside the lock, after the blobs and once `NextSeq` is known, `HoldThePictures` writes the hold whole (`KeepForUndo(<computer id>-<seq>, pictures, the journal's now = madeAt)`) and adds the `storeHeld` op after the caller's ops; a `SharedMediaProblem` becomes `UndoJournalException`, so the step is `couldNotRecordTheStep`, nothing written, no begin. A begin that cannot be appended or synced removes the hold (the mac's `beginOps`).
- **The trash door** (`UndoTrashOp.cs`, Win-7's lines changed only here): inside the lock, after the identity is read again and the number is known, the hold is written BEFORE the size check and the call (Round 15 ruling 1); its failure refuses `couldNotRecordTheStep` with no call. Ops: `trash` then `storeHeld`. Every path that records no step releases it: no Recycle Bin, the call failed, a place the op cannot hold, a begin never appended, the list failing around the lock. A begin appended but not made durable keeps its hold (the mac's late-3 review LOW).
- **Undo, Redo, checks**: `UndoCheck.Plan` passes over `storeHeld` (beside `recompute`); `StateOf` answers it as it is; `UndoRecovery.ChangesOnlyFilesAndMoves` treats it like `recompute`.
- **Release** (`UndoJournal.ReleaseUnneededHolds`, in `Prune` after the blobs and before the segments): live only, fresh reading only; every readable step not on the list, each `storeHeld` op with the exact store and a usable list name, working folder resolved and reachable now (`CanReach`, as the staged-file tidy): `ReleaseForUndo`. At every prune; idempotent.
- **Ledger**: the nine `UndoStoreHeldCases` rows removed (names equal the contract's byte for byte, by script: `True 9`); `Reason899U5`'s text unchanged (the heldBy rows still use it). The reader is `UndoStoreHoldTests.EveryStoreHeldCase` (theory, `StillNamed` and `Holding`), `pageEndsAt` `inTheTrash` read as the stand-in Recycle Bin.

## Win-7's review fixes (5cbab6979), merged

One conflict, at the call: Win-7's `UndoNoRecycleBinException` (a delete for good the shell offered, refused) is `NoRecycleBin`, and like every path that records no step it releases the hold (test `ARefusedDeleteForGoodLeavesNoStepAndNoHold`).

## Tests

`UndoStoreHoldTests`: the mac's thirteen by name and meaning, plus the too-big row (amendment), pictures with no working folder, the shape theory, and the shadow prune (for must-fail row 5).

## Runs

Classes: the brief's ten, UndoOpKindsContractTests, UndoStackContractTests, NamedGapLedgerTests and every source-scan class (CourseSettingsHeldFileTests among them); list in the writer's runs.

- The first tests-first commit 6cd9c662f did not build (`UndoOffer.StepsKept`; the constant is `UndoLimits`'): a36713353 is it built, the test class as at the head, no product change, merged into the branch (93a295bbc), so it is the tests-first commit.
- `win-proof.sh vmb w9b-writer2 93a295bbc ... --red a36713353 --red-classes UndoStoreHoldTests`: RED 19 failed of 35 at a36713353 (InShadowThePruneReleasesNoHold, UndoAndRedoLeaveTheHold, AHoldThatCannotBeWrittenRefusesTheStep, TheSweepKeepsAHeldPictureNoBackupLists, +7 more named); classes 1665 of 1666, the one failure `UndoWriterScanTests.EveryWriterIsTheDoorOrNamedWithAReason` (my `Directory.CreateDirectory` in `ComputerId`; removed, `FolderIdentityFile` makes the folder).
- After Win-7's fixes merged, `win-proof.sh vma w9b-writer3 2c61b5d8f ...`: 1673 of 1674; the one failure `ToolchainReadinessTests.ACopyWaitsForAnEarlierCopyByAnotherProgram`, a waiting-on-another-program test this piece does not touch (no toolchain file changed), which passed at 93a295bbc in VM B. Not re-run.

## Must-fail rows

`vm-tools/guest/899-w9b-mustfail.json`, 9 rows, each `find` exactly once at the head (checked by script). Rows 6 and 8 overlap (8's find is inside 6's): each is applied alone. Row 9 guards the refused delete for good Win-7's review fix added. Not run by me.

## Parked

None.

## Set aside (as the mac's)

- Two computers carrying one `computer-id` (a list folder copied to a second computer): one's prune could release the other's hold early. Ruled "build nothing; rely on the identifier" (#912 ORDER Q2).
- A working folder unreachable at the prune (a drive unplugged): the hold is never released by the list; it ends by its own 61 days. Pictures kept up to 61 days longer; nothing lost.
- A trash step's file left in the Recycle Bin without a step: its hold is released with the rest; a teacher who restores that backup from File Explorer by hand may later find some of its pictures gone after a sweep.

## Gates owed

Windows-only, no `contracts/`: PC suite only.
