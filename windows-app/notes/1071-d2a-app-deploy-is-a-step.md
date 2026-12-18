# #1071 D2a (Windows): every deploy the app runs is one step

Start: 06:58 (2026-12-18). Hard stop: 08:58.
Branch `issue/949-d2a-app-deploy-is-a-step` from 6ea84bea1 (D1b's head; the director's name for it). Tests first: 77813edd5 (RED by compile: `UndoDeployRecord`, `UndoDeployLeg`, `UndoDeployStepAnswer`, `LaunchOutcome.DeployReplacedLines` did not exist). Product: 0428f7b95.

## What landed

- The door's "ops already made" (absent on Windows, measured): `UndoOpsDraft.OpsAlreadyMade` (written in the begin before `Ops`, vetted as they are, never planned forward; `AllOps`), `UndoActionStep.RecordAlreadyMade(op, blobs)`. The mac's `opsAlreadyMade` / `recordAlreadyMade`.
- `UndoDeployRecord.RecordTheDeploysStep` (Core, new): the ONE function both loops call after their last leg. A `website` op per web leg that succeeded, from its `PLANTOIR_DEPLOY_REPLACED:` line (`WebsiteOpOf`, the mac's `UndoDeployRecord.websiteOp`); each fragment in `.publish_state/section<N>.published-pages/` the run made (by name, never time) as a made `writeFile`; the stamp (`SectionPublishState.StampBytes`, new) planned through the door when every leg succeeded. No leg succeeded, or nothing to record: no step. A folder leg records nothing here (D2b).
- The Deploy button: `MultiDestinationDeployRunner.RecordTheDeploysStep` in RunAsync's `finally`, after the legs; maker `sheet`, action `deploySection`. The lines are read by `ScriptRunner.DeployReplacedLines` before the transcript hides them. Stamp written directly only when no step was made or the door changed nothing (the mac's `theDoorChangedNothing`); a step left part way already holds it.
- The assistants' loop (`AssistWorkspace.Deploy`): fingerprint and fragment names taken before the build; lines from `LaunchOutcome.DeployReplacedLines` (filled by `Plantoir.Mcp/LauncherRunner`'s capture, `BuildMachineLines.IsADeployReplacedLine`); the step for the window and the menu (`IsOutside` false), none for an outside assistant, which stamps nothing, as before.
- Trail: a leg that succeeded with no line: one `action met an error` line, "reading what the deploy replaced" / "Edit ▸ Undo does not take back the deploy to <destination>."; the door refusing: "recording the deploy as a change Undo can take back" / "The website was deployed; Edit ▸ Undo does not list this deploy." (the mac's words letter for letter).
- Writer scan: MultiDestinationDeployRunner is `door` (was `waitsFor: W8`); AssistWorkspace's line names its deploy loop as door; no `waitsFor: #1071` anywhere. UndoDeployRecord writes nothing itself (the stamp's folder is made by the swap).

## Where Windows differs from the brief, and why

- Edit ▸ Undo's title: the contract's `undo.menuTitleCases` deploySection row reads "Undo Deploy", not "Undo Deploy Section 1" (D1b found the same). The test reads the row and compares; nothing changed in `UndoMenuAnswer.cs`.
- The assistant window's deploy now writes the stamp (in the step), as the button and the mac's assistant (same sequencer) do; before D2a this loop wrote no stamp at all. Its "recorded … as deployed" trail line is written too since the fix round.
- No kill test is written for the deploy's step: a step killed after its begin holds website ops that read cannot tell, and recovery's handling of those is D3a/D4a's; unproven here.
- No interface is changed (no word a teacher sees), so no HIG section applied; the trail lines are the mac's.
- The writer scan allows `door` only for `Plantoir.Core/Undo/` files, so MultiDestinationDeployRunner's line is `notAStep` (its writing calls are the launcher runs themselves; its run is recorded as one step), not `door` as the brief said; AssistWorkspace's line stays `waitsFor: W7` for its other writers and names the deploy loop as through the door.

## Runs (VM A)

- d2a-1 (0428f7b95): test build failed (helper named `Contracts`, a test fault).
- d2a-2 (568bf0c81): 213 of 215, 1 failed: `UndoWriterScanTests.EveryReasonIsOneOfTheThreeKinds` (the scan's `door` rule above).
- d2a-3 (c80d33f9d): 239 passed of 240, 0 failed, 1 skipped. Classes: UndoDeployStepRecordTests, MultiDestinationDeployRunnerTests, SectionPublishStateTests, UndoDeployOfferTests, UndoWriterScanTests, NamedGapLedgerTests, ContractTests, UndoDoorTests, UndoActionStepTests, UndoRestoreFromBackupStepTests, UndoRestoreSectionStepTests, UndoDeployStepTests, ClassesDatedLaterAtDeployTests, ReferenceRefusalTests, LauncherRunnerCaptureTests, BuildMachineLinesTests, FingerprintRuleTests, DeployWhileItsSectionDeploysTests, AssistTests, UndoStepContractTests. (`AssistToolRunnerTests` named in the brief is no class on Windows.)
- d2af-1 (c04bb7a9f): test build failed (`Workspace` named the test's own helper; a test fault).
- d2af-2 (af5dde972): 274 passed of 275, 0 failed, 1 skipped. The 20 classes above plus StopQuestionsContractTests and BuiltBeforeDeployingTrailTests.
- RED at the tests-first commit is by compile; not run here (the clerk's --red run shows it).

## Must-fail rows

`vm-tools/guest/1071-d2a-mustfail.json`, 8 rows, each `old` found exactly once at c80d33f9d: 1 a step made before the upload; 2 a failed leg's op recorded; 3 the outside assistants' deploy makes a step; 4 the stamp written outside the step; 5 the assistants' loop makes no step; 6 a step made with no leg succeeded; 7 the door plans the ops already made forward; 8 a leg with no line not said. Not run by me.
Fix round: 9 the button's step made before its upload (fails test 12, and the source-order test 10); 10 the assistants' recorded line dropped (fails test 6); 11 the runner does not keep the line (fails test 13). Rows 1 to 8 unchanged; each old found once at c04bb7a9f.

## Unproven

- The Deploy button's runner path is proved by the shared function's tests and a source-order test (`TheButtonsRunnerMakesTheStepAfterItsLastLeg`), not by a run of RunAsync (its legs are real ScriptRunner processes); ScriptRunner's collection of the line is not run in a test. Row 1 catches the order on the assistants' loop only.
- No kill test (above).

## Fix round (review 2026-12-18-review-1071-d2a.md)

Start: 07:34. Hard stop: 09:04.

- MEDIUM 1: `MultiDestinationDeployRunner.NoteWhatWentOut(courseCode, section, destinationNames, recorded)` is static (the instance one builds the names from `Legs`); the assistants' loop calls it after `Made` with the stamp planned (`recorded: true`) and after its fallback `RecordPublish`, with that call's answer. The Deploy button's words, unchanged.
- MEDIUM 2: the runner's scan entry is `waitsFor: W8` again, naming #1071 D2c (the build before a deploy still writes course_config.json and folder notes itself). `waitsFor: #1071` is refused by `EveryReasonIsOneOfTheThreeKinds` (`^waitsFor: W(7|8|9|11a)`), so the W8 form the review offers.
- MEDIUM 3: (12) `TheDeployButtonsRunIsOneStepBelowWhatWasMadeDuringTheUpload` runs `RunAsync` on a one-thread context with a fake deploy.ps1 that prints the line; a savePage step made as the upload starts sits below the deploy's; the website op, the stamp and the trail line are asserted. (13) `TheRunnerKeepsTheLineForTheStepAndOutOfTheConsole` (`ScriptRunner.ReceiveOutput`). Must-fail row 9 records a step before the button's upload.
- LOW 1: (a) written, `AnAppEndedDuringTheUploadLeavesNothingOnTheList` (the launcher throws after writing a fragment). (b), a kill after the begin and recovery, is NOT written.
- LOW 2: the comment says the step assert cannot fail and the stamp assert is the one that does.
- LOW 3: StopQuestionsContractTests and BuiltBeforeDeployingTrailTests added to the run.
- Also: the class is now in the `SharedActivityState` collection (it sets the process-wide trail path).

## For D4a

- The begin does not mark which ops were already made (here, on both platforms). Once a website can be read, a step killed after its begin reads as mixed (website and fragment at `after`, stamp at `before`), and recovery's put-back (`OpsToPutBack`, UndoRecovery.cs) would roll the website back and delete the fragment: it would silently undo a deploy that went out, contacting the host as the app opens. D4a must complete a begun deploy forward and never put back its already-made ops; its kill test (review LOW 1 (b): `Stops("afterBegin")` on the step `RecordTheDeploysStep` makes, then `UndoRecovery.Run`) should check that the fragment stays and no already-made op is put back. Not fixed in D2a, by the brief.

## Questions for Russell

- None: the review settled both from the contract and the mac ("Undo Deploy"; both trail lines written).

## Set aside (Round 30: the line that would show each)

- The assistants' fallback (the door refused, the stamp written directly) is not driven by a test: the assistant's step always has a working folder, and nothing in a test makes its door refuse with nothing changed. Its line is the same static call; shown by the trail's "recording the deploy as a change Undo can take back" line followed by the stamp's line.

- An Undo chosen while a deploy of the same section is still uploading goes ahead on the earlier step; the deploy's step lands on top when it finishes. Shown by the journal's lines in their order.
- A leg that succeeded with no `PLANTOIR_DEPLOY_REPLACED:` line: that leg records nothing. Shown by the trail's "reading what the deploy replaced" line.
- The door refusing the deploy's step: the deploy is not on the list, the stamp is written directly. Shown by the trail's "recording the deploy as a change Undo can take back" line.
- A fragment that cannot be read after the run, or lies outside the working folder: it is left out of the step silently. No line shows it (the step's ops).
