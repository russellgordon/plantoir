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
