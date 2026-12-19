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

## Fix B (D4a2's review, MEDIUM 1): recovery puts a half-moved folder back
Started 21:57, hard stop 23:27 (90 minutes). Branch `issue/949-d4a2-fix-b-recovery-of-a-folder` from 32a6892cf.
Tests first: 78abcd625 and db0899d78 (seen red in vma: 7 of the 25 in `UndoDeployFolderTests`).

- Recovery judges a `folderDeploy` op FILE BY FILE (`UndoFolderDeploy.StatesOfEachFile`, called from
  `UndoRecovery.FileStates`): each file after, before or neither, named by its full place in the deploy
  folder; a file the same on both sides is not judged; a deploy folder not there, or a file held, is one
  cannot-tell entry (the step stays in flight, tried again). `StateOf` (the menu's and the plan's
  reading) is not changed: recovery no longer uses it for a folder op.
- `OpsToPutBack` takes a folder op when any of its places took effect; the move back leaves a file
  already on the side wanted, so some of each is put back file by file: `rolledBack`, one line.
- Before judging, recovery settles every folder op's cut-off exchange (`SettleEveryLeftover`, D4a2's
  settle split out of `Move`), in the deploy folder too, with the move's own trail line; one that cannot be
  settled leaves the step in flight (CannotTellNow), the held copy kept.
- An interrupted line names only places inside the working folder: a deploy folder's file is never named.
- Two folder ops in one step: possible (`MultiDestinationDeployRunner`, a section deployed to two
  folders, one step, one op per folder leg, `UndoDeployRecord` 324-334); each file's entry is its full
  place, so the ops never share one. Test: `TwoFolderOpsOfOneStepAreJudgedEachOnItsOwn`.
- LOW 2 (two trail lines when a settle repairs some files, then fails on one): left; both lines are true.
- Fix A's FL1 `LeftPartWay` (its must-fail row 6): applied on a throwaway (80f86d625, never pushed), the
  class stayed green. Why it cannot be seen red now: every door move recovers first, and recovery's own
  settle now meets the same refusal and leaves the step in flight before `Move` is reached; `Move`'s
  FL1 is only reached when a leftover appears between recovery and the move, which no test can stage.
- Tests (`UndoDeployFolderTests`): `ARedoCutAfterSomeFilesIsPutBackAtTheNextStart`,
  `AnUndoCutAfterSomeFilesIsPutBackAtTheNextStart`, `AnUndoCutBeforeAnyFileIsRecordedAsNotMade`,
  `AnUndoCutAfterEveryFileIsRecordedAsMade`, `ARedoCutBetweenTheCopiesAndTheRenamesIsPutBackWhole`,
  `AStepALiveProcessHoldsIsNotTouched`, `TwoFolderOpsOfOneStepAreJudgedEachOnItsOwn`.
- At 74ddf9f5c (vma): UndoDeployFolderTests, UndoDeployFolderLegStepTests, UndoDeployWebHostTests,
  EditUndoInUseByAProgramTests, UndoCheckContractTests, UndoWriterScanTests, NamedGapLedgerTests,
  UndoWebsiteRecoveryTests, UndoRecovery*: 498 passed, 1 skipped (pre-existing), of 499.
- Must-fail rows: `vm-tools/guest/1071-wd4a2fixb-mustfail.json`, 6.

## Fix C (re-review of fix A, MEDIUM 1 and L1 to L4): a step left part way can be chosen again
Started 22:10, hard stop 23:25 (75 minutes). Branch `issue/949-d4a2-fix-c-chosen-again` from dfa885e9b (fix B).
Tests first: 6caedef7f and 44bc5b7e6.

- The menu's reading only: `UndoLimits.Offer` takes `givenUpOnHere`; the Edit menu (`JudgeForTheMenu`)
  passes the door's `GivenUpOnHere` (an Undoing or Redoing step named by this process's own id whose
  abandoned key this process noted). Such a step is offered as it will be once settled: an Undo's as done,
  a Redo's as undone, so the title (Undo Deploy / Redo Deploy) and the other item are as before the refusal.
  The door's own reading is unchanged: choosing the item runs recovery at once (fix B's settle, the abandoned
  step settleable by `MaySettle`), then moves; still refused, the door answers the refusal that left it
  (`leftNewest`), the list kept, the abandoned key kept, so the item stays live. A step another live process
  holds is never noted here and stays greyed as before.
- Seen when proving: recovery's settle, refused at the rename into the held place, said cannot tell now with
  no deploy folder, so the alert of the step chosen again was none. The settle now keeps the system's error
  and recovery says it as the move does (`UndoSwap.RefusalOfAFolderFailure`): the same alert constant as the
  first refusal. A settle stopped by a test (no error) is cannot tell now, as before.
- L1: the put-back gives the destination's file back its attributes when it is refused
  (`GiveBackTheAttributes`). L3: the prune deletes a kept folder through `UndoFolderDeploy.DeleteTheKeptFolder`,
  each read-only file cleared first. L2: the writer-scan lines for both files say so. L4: the choosing-again
  tests below.
- Tests (`UndoDeployFolderTests`, the menu answer read there by `JudgeForTheMenu`):
  `ARedoLeftPartWayCanBeChosenAgain`, `AnUndoLeftPartWayCanBeChosenAgain`,
  `ARefusedPutBackLeavesTheTeachersFileItsReadOnlyMark`, `TheKeptFolderIsPrunedWhileItHoldsAReadOnlyFile`,
  `AStepAnotherLiveProcessLeftInFlightIsStillNotOffered`.
- Red at 44bc5b7e6 (vma): 4 of 30 in `UndoDeployFolderTests` (the live-process test green, as it should be).
- At 7578f72cf (vma): UndoDeployFolderTests, UndoDeployFolderLegStepTests, UndoDeployWebHostTests,
  EditUndoInUseByAProgramTests, UndoCheckContractTests, UndoWriterScanTests, NamedGapLedgerTests,
  UndoWebsiteRecoveryTests, UndoRecovery*, UndoHeldByZipTests, UndoMenuAnswerCasesTests, EditUndoMenuTests,
  UndoMenuDuplicateStepTests: 528 passed, 1 skipped (pre-existing), of 529.
- Must-fail rows: `vm-tools/guest/1071-wd4a2fixc-mustfail.json`, 5.

## Fix D (review of fix B, MEDIUM 1, L1, L2): recovery puts back every file it can verify
Started 22:22, hard stop 23:37 (75 minutes). Branch `issue/949-d4a2-fix-d-recovery-puts-back-what-it-can` from f89c29734 (fix C).
Tests first: 58687e59e (seen red in vma: 7 of 35 in `UndoDeployFolderTests`, the five new and the two changed for L2).

- Recovery puts a folder deploy back FILE BY FILE (`UndoFolderDeploy.PutBackEachFileJudged`, from
  `UndoRecovery.Settle`): only the files `StatesOfEachFile` judged at the end are exchanged back; a file
  changed by hand (neither side) is never moved, copied over or deleted. The other ops of the step go by the
  plan as before. Then, as `undo.rule.recovery` says for any file NEITHER: interrupted (changedByHand),
  naming each file in the way by its path WITHIN the deploy folder (`PathInTheDeployFolder`), the list
  cleared, the existing interrupted trail line. `couldNotPutBack` no longer lists a folder file already put back.
- The contract is silent on one case (parked): a Redo (or the deploy itself) cut part way, then a page it had
  ALREADY moved changed by hand: the teacher's old page is then only in the held place and the clearing would
  delete it. Recovery puts back every other file, then leaves the step in flight (refusal ChangedSince naming
  the deploy folder, existing words), so nothing clears that copy (`FileWhoseOldPageIsOnlyHeld`). An Undo cut
  the same way holds no old page only in the held place that its start did not already hold there: cleared
  as the contract says (the deploy's own copy of the changed page goes with the held place).
- L1: `NamesThePlace` matches by name only, nothing hashed; each file is hashed once per recovery (by
  `StatesOfEachFile`), no cache to go stale.
- L2: by the contract ("one trail line"), the settle's "finishing a folder deploy's move that was cut off"
  line is folded into recovery's own closing line when recovery writes one; when the step is left in flight
  (or nothing else is written) it is said as before. Two tests changed to count all lines.
- Tests (`UndoDeployFolderTests`): `ARedoCutThenAPageItHadNotReachedChangedPutsBackEveryOtherFile`,
  `ARedoCutThenAPageItHadMovedChangedPutsBackEveryOtherFileAndKeepsTheOldPage`,
  `AnUndoCutThenAPageItHadNotReachedChangedPutsForwardEveryOtherFile`,
  `AnUndoCutThenAPageItHadMovedChangedPutsForwardEveryOtherFile`, `ARecoveredCutWritesOneTrailLine`.
- At d6ff09414 (vma): UndoDeployFolderTests, UndoDeployFolderLegStepTests, UndoDeployWebHostTests,
  EditUndoInUseByAProgramTests, UndoCheckContractTests, UndoWriterScanTests, NamedGapLedgerTests,
  UndoWebsiteRecoveryTests, UndoRecoveryContractTests, UndoRecoveryHoldsTests, UndoRecoveryReviewFixesTests,
  UndoRecoveryTests, UndoRecoveryTrailTests, UndoHeldByZipTests, UndoMenuAnswerCasesTests, EditUndoMenuTests,
  UndoMenuDuplicateStepTests, UndoCarryingMoveTests: 563 passed, 1 skipped (pre-existing), of 564.
- Must-fail rows: `vm-tools/guest/1071-wd4a2fixd-mustfail.json`, 5 (the brief's stale-cache row is replaced by
  one for the interrupted event's path: no cache was built).
