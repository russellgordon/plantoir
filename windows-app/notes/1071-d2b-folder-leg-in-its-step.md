# #1071 D2b (Windows): a folder leg's step holds what it replaced

Started 08:18 on 2026-12-18; hard stop 09:33 (75 minutes). Branch `issue/949-d2b-folder-leg-in-its-step`, base 682762435 (D1a's head, on D2c, D2a, D1b; S1's held place and prune present). Tests first: 66d24f98e. Piece: 1d4860c29.

## Premise check

- S1: `UndoHeldByZip.HeldPlace`, `IsInTheHeldPlace`, `NamesHeldZips`, `ReleaseZipsInTheHeldPlace` present. D1a: `deploy.ps1 --keep-replaced-in` and the line's `kept` present. Both at the base.

## What landed

- `DeployCommand.Arguments(…, keepReplacedIn:)`: a folder leg appends `--keep-replaced-in <dir>` after `--to-folder <folder>`; a web leg never does (the mac's `arguments(keepReplacedIn:)`).
- `UndoDeployRecord.NewKeptPlace(workingFolder)`: `<working folder>\courses\_backups\.plantoir-undo-held\deploy-<guid>`; deploy.ps1 makes it. The Deploy button's runner sets it on each folder leg (`Leg.KeptPlace`, set and read on the window's thread) before the leg runs.
- `UndoDeployRecord.FolderOpOf`: from the leg's line, one `folderDeploy` op (`UndoDeployStep.FolderDeployOp`): `destination` the section folder deploy.ps1 copied into (`DeployedFolderOffer.SectionFolder`, absolute), `section`, `keptIn` the held place's relative name, `keptFiles` every file in the kept folder with its SHA-256, `written` the destination's SHA-256 of every kept path and added file that is there, `added` the line's list. Null (no op, a "reading what the deploy replaced" trail line) when `kept` is null or names any other folder than this leg's.
- `RecordTheDeploysStep`: records the op as already made; every leg's kept folder no recorded op names is removed (`RemoveKeptPlaces`, the mac's `removeKeptPlaces`): no leg succeeded, no step, made, the door refused (all removed), left part way (the recorded ones stay with the step). Only a `deploy-` folder directly in `.plantoir-undo-held` is ever removed.
- The prune: `NamesHeldZips` is true for a `folderDeploy` op with `keptIn`; `ReleaseZipsInTheHeldPlace` deletes its `keptIn` folder when it is in the held place (the mac's `UndoHeldByZip` D3a branch).
- `UndoWriterScanTests`: `UndoHeldByZip.cs` 7 → 8 (the mac's 10 → 11); `UndoDeployRecord.cs` added, 1. The runner's entry is NOT touched.
- Thread safety: no new shared state; `KeptPlace` is a per-leg property confined to the window's thread, as the leg's other marks are.

## Interface

Nothing a person sees changed: no window, menu or alert. The trail's step words are the mac's, letter for letter ("reading what the deploy replaced"; "removing a deploy's kept folder", "The folder is left as it was."). No HIG or Microsoft guidance applied.

## Tests: `UndoDeployFolderLegStepTests` (SharedActivityState collection)

1 a new kept place directly in the held place; 2 the flag on a folder leg only; 3 a folder leg is one readable `folderDeploy` op with its kept folder (shape by `FolderShapeIsKnown`, the contract's checker); 4 `kept` null: no op, no folder; 5 a failed leg: no step, no folder; 6 the prune removes the kept folder; 7 the step names something the journal's prune releases; 8 behavioural: `RunAsync` with a fake deploy.ps1 that reads the flag, keeps the old page there and prints the line; the op's `keptIn` is a real folder in the held place holding it. Destinations are a temporary folder the test makes outside the working folder; no host.

Kill test (all or none after recovery): NOT written. The kept folder is made by deploy.ps1 before the step begins, so a kill before the step is made leaves an unnamed `deploy-` folder in the held place; nothing removes it (see Set aside).

## Runs

- `d2b-1` (VM A, 1d4860c29): UndoDeployFolderLegStepTests, UndoDeployStepRecordTests, UndoDeployPreflightTests, UndoHeldByZipTests, NamedGapLedgerTests, UndoWriterScanTests, ContractTests, StopQuestionsContractTests, DeployFolderLegSaysWhatItReplacedTests, UndoDeployStepTests, HeadlessCloudflareDeployTests, ScheduledPublishOutcomeTests, DeployedFolderOfferTests. 183 passed of 184, 0 failed, 1 skipped (the proof prints no per-class detail).
- `d2b-2` (VM A, 1d4860c29, the new class alone): 8 passed of 8.

## Must-fail rows

`vm-tools/guest/1071-d2b-mustfail.json`, 6 rows (each `old` found once at 1d4860c29): 1 the kept folder outside the held place; 2 not pruned; 2b the journal's prune never reaches the step; 3 an op recorded for `kept` null; 4 the folder left behind for `kept` null; 5 the button's leg passes no flag. Clerk: `--red 66d24f98e --red-classes UndoDeployFolderLegStepTests` (at that commit the class does not compile).

## Not done

- The assistant window's deploy loop (`AssistWorkspace`) and the scheduled deploy (`TaskScheduling`) pass no flag: their folder legs record no op (as before). The mac's scheduled deploy passes it (D6 on Windows).
- Putting the folder back: D4a.

## Files changed outside windows-app/

None (rows file in `vm-tools`).

## Questions for Russell

- None.

## Set aside (Round 30: the line that would show each)

- The app ended between the folder leg and its step: an unnamed `deploy-` folder stays in the held place for good. Shown by the deploy's `PLANTOIR_DEPLOY_REPLACED:` line in the trail with no deploySection step after it.
- A kept folder that cannot be removed (a file in it open elsewhere): left as it is. Shown by "removing a deploy's kept folder" … "The folder is left as it was."
- A file in the kept folder that cannot be read for its SHA-256: left out of `keptFiles`. No line shows it (the op's `keptFiles`).

## Fix round (review 2026-12-18-review-1071-d2b.md)

Start: 08:46. Hard stop: 10:01. Tests first: 1351c27b3. Fixes: 181d8a1b4.

- MEDIUM 1: the assistant window's loop (`AssistWorkspace.Deploy`) gives a folder leg `NewKeptPlace(_folder)` when `!IsOutside`, passes `keepReplacedIn`, and builds the `UndoDeployLeg` with `KeptPlace` and the section folder. An outside assistant passes no flag. Tests (9) `TheAssistantWindowsFolderLegIsAFolderDeployOp` and (10) `AnOutsideAssistantsFolderLegKeepsNothing`, through the loop with a fake launcher. Row 8.
- LOW 1: two passes in `RecordTheDeploysStep`: every website op (leg order), then every folderDeploy op, then the fragments, as `undo.deployStep.step` says. Test (12) `TheWebsiteOpComesBeforeTheFolderOp`. No row: the order is two loops, not one line.
- LOW 2: not this writer's (a question for Russell, both platforms).
- LOW 3: `FilesAndHashes` returns null when the kept folder is missing or cannot be listed whole (an entry that throws, a file that cannot be hashed). `FolderOpOf` then returns null: no op, the kept folder removed, and the trail line in the existing words for a leg that could not be recorded ("reading what the deploy replaced" … "Edit ▸ Undo does not take back the deploy to <destination>."). Test (11) `AKeptFolderThatCannotBeReadWholeRecordsNoOp` (a kept file held open with no sharing). Row 9.
- LOW 4: test (8)'s fake writes the deployed page into `<--to-folder>\section1`; it asserts the op's destination is the section folder, fully qualified, and `written` holds the deployed page's SHA-256. Row 7.
- Rows 1 to 6: each `old` is still found once.

## For the Mac

- LOW 1 is the Mac's too: `MultiDestinationDeployRunner.recordTheDeploysStep` records ops in leg order in one loop, so [folder, Netlify] puts `folderDeploy` before the website op. `undo.deployStep.step` says the website ops come first. The fix is the same two passes.
- LOW 4: the review's "For the director" says the Mac's runner records the wrong destination. See the review.

### Fix-round runs

- `d2bf-1` (VM A, 181d8a1b4): no result (the proof file was empty, with no CLASSES line). Not retried under that label.
- `d2bf-2` (VM A, 181d8a1b4, the same 13 classes as `d2b-1`): 187 passed of 188, 0 failed, 1 skipped. That is 4 more than `d2b-1`: the 4 new tests (9 to 12).

Unproven: test (11) relies on Windows refusing to read a file held open with `FileShare.None`. It passed on VM A.

- Re-review (director's fix): the check for a reparse point in `FilesAndHashes` is gone. Symbolic links are not supported and get no code of their own; and the check would have dropped the folder op for OneDrive's Files On-Demand files.
