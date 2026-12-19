# #1071 D4a2 (Windows): a folder deploy's move that was cut off is finished, and the only copy is never lost

Writer, 2026-12-18. Started 20:54, hard stop 22:24. Base D4a1's head 8fec8d650. Brief:
`vm-tools/briefs/2026-12-18-eve-win-D4a-undo-deploy-puts-a-folder-back.md`, D4a2. Tests first: 7fd8915a0.

## What landed
- `UndoFolderDeploy.cs`, the mac's 48-69, 223, 253, 280 onto D4a1's exchange: `ExchangeStop`
  (`AfterTheCopies`, `AfterTheFirstRename`, `AtTheSettleRename`), `Leftover` (none, remove the copies,
  rename the copy into the held place, remove the held duplicate, not an exchange), `LeftoverOf`,
  `SettledHoldings`, `SettleTheLeftover` (nothing, repaired, could not repair).
- `VerdictOf` judges each file as its leftover will stand once settled, read never written: a cut-off
  move is never greyed as changed since (the menu, the plan and recovery all read it).
- `Move` settles every file's leftover first. Settled: one trail line, "finishing a folder deploy's move
  that was cut off (N files)", no path. The held copy cannot be renamed in (FL1): the move stops, refused
  as could not write (D4a1's refusal and its trail reason), one trail line "could not finish a folder
  deploy's move that was cut off", and the held copy is never removed.
- The trail line goes where the door's and recovery's lines go: `UndoSwapChange.FolderMove.Note`, set by
  `UndoDoor.TargetsOf(ready, root, UndoDoor.NoteFor(step, trail))` in the door and in recovery
  (`action met an error`, the step's course and section). No trail: no line (tests never write the real trail).
- The cut points are a seam per object, `UndoSeams.FolderExchangeStopsAt` (default stops nowhere); carried
  into recovery's seams. At `AfterTheCopies` / `AfterTheFirstRename` it throws `CutOffByATest`, which the
  swap turns into `StoppedByATest`: a process killed there, nothing reversed or tidied (the mac's seam
  returns false instead, so its move reverses the files before; Windows' is the truer kill).
  D4a1's `FolderExchangeStopsAfterTheCopies` is left as it was.
- `UndoWriterScanTests`: `UndoFolderDeploy.cs` 12 (the settle's rename).

## Not proven on Windows
- The cross-disk case: the mac's tests put the destination on a second disk image; a VM has one disk, so
  every cut here is on one disk.

## Tests
`UndoDeployFolderTests` (four new): `AnUndoCutAfterTheCopiesGoesInNextTime` (recovery removes the spare
copies, then Undo goes in), `AnUndoCutAfterTheFirstRenameIsFinishedAndNothingIsLost` (the menu's reading
is not changed since and writes nothing; Undo then Redo), `ASettleThatCannotRenameStopsTheMoveAndKeepsTheOnlyCopy`, and for D4a1's review LOW 1
`AFailedSecondRenameIsSettledLikeACutAndNothingIsLost` (a Redo's rename into the held place refused by a
read-only file: the copy beside it, the only copy of the replaced file, is kept; the next Redo settles it
before Exchange's opening deletes and goes in; the menu reads it settled, never changed since).

## Found false: recovery at start does not settle a half-moved folder (not done)
`UndoFolderDeploy.StateOf` (`UndoFolderDeploy.cs` 99-105, the mac's `state(of:root:)` 161 the same)
reads a folder whose files are partly moved as `After` (its backward verdict is CanMove), so recovery of a
dead process's cut-off Undo closes the step with no swap and leaves the destination half moved (seen in
VM B at efa3416e0: one step settled, the files exactly as the kill left them). The next Undo still puts
everything right (the cut-off tests above go that way), so no file is lost; but "a recovery at launch
settling the leftover" is not proven and its test was taken out. The fix (a mixed state read as neither
side, and what recovery then does with it) needs ruling on both platforms.

## Runs (vmb)
- RED at 7fd8915a0: the class did not build (`UndoFolderDeploy.ExchangeStop`).
- RED for LOW 1's test: a throwaway commit 2ac40600c (every leftover read as none), never pushed:
  `AFailedSecondRenameIsSettledLikeACutAndNothingIsLost` and the three cut-off tests failed.
- At f7c07f398: UndoDeployFolderTests, UndoDeployFolderLegStepTests, UndoDeployWebHostTests,
  EditUndoInUseByAProgramTests, EditUndoTheWordsOfRound33Tests, UndoWordingHeldHereTests,
  UndoCheckContractTests, UndoWriterScanTests, NamedGapLedgerTests, UndoRecovery*: 490 passed, 1 skipped
  (pre-existing), of 491.
- Must-fail rows: `vm-tools/guest/1071-wd4a2-mustfail.json`, 6, each `old` found once at the head.

## Fix A (D4a2's review, HIGH 1): a refused move leaves each file where it started
Started 21:44, hard stop 22:54 (70 minutes). Branch `issue/949-d4a2-fix-a-refused-move` from 5a3c11022.

- `Exchange`: when the rename onto the held file (or its delete) is refused, `PutTheDestinationBack`
  copies the `.plantoir-exchange-` copy beside the held file to beside the destination, renames it in,
  and only then removes the copy; the destination file it replaces is Plantoir's own copy of the held
  file, so its read-only attribute is cleared first. The teacher's file comes back from a copy of a copy
  of itself, attributes and all. If the put-back is refused, the copy beside the held file (the only copy
  of the destination's old file) is kept and the failure says `LeftPartWay`.
- `Move`: all or nothing: the files moved before the refused one are exchanged back (as before); if any
  of them cannot be, or the refused file was left part way, the failure says `LeftPartWay`.
- FL1 (a settle that cannot rename the held copy in) also says `LeftPartWay`: the review found the same
  state after it on a Redo.
- `LeftPartWay` reaches the swap as `UndoRefusal.LeftAFolderPartWay`; the swap returns
  `Refused { LeftPartWay = true }`, and the door leaves the step in flight (Undoing / Redoing), never
  "failed", so the Redo list is not dropped and no prune runs on it. Words are unchanged: the refusal's
  kind and constants are D4a1's (in use, could not be changed, disk full).
- The held file (Plantoir's own kept copy) has a read-only attribute cleared just before the rename onto
  it, the commonest cause; the teacher's file in the deploy folder keeps its attributes (it is copied
  before the clear). Proven with the prune: after a Redo onto a read-only held file, releasing the step
  deletes the kept folder (D4a1's review, L4).
- The old test `AFailedSecondRenameIsSettledLikeACutAndNothingIsLost` is replaced: a read-only held file no
  longer refuses the rename, and a refused rename no longer leaves a leftover (the cut-off tests still
  cover the settle). New: `ARedoOntoAReadOnlyHeldFileGoesInAndTheKeptFolderIsPruned`,
  `ARedoRefusedAtTheHeldFileLeavesTheTeachersFilesInTheFolder`,
  `AnUndoRefusedAtTheHeldFileLeavesTheDeploysFilesInTheFolder` (the review's LOW 1),
  `APutBackRefusedLeavesTheStepInFlightAndKeepsTheOnlyCopy` (seam `ExchangeStop.AtThePutBack`, asked
  after the put-back's copy stands and before its rename in). A held file "in use" is one opened with
  `FileShare.Read`: the copies can read it, the rename onto it is refused.
- LOW 2 (two trail lines when a settle repairs some files, then cannot repair one): not changed. Each line
  is true; one line saying both would need new words. Parked.
- LOW 3 (FL1 always "could not write"): left as it is.
- `UndoWriterScanTests`: `UndoFolderDeploy.cs` 12 to 16.
