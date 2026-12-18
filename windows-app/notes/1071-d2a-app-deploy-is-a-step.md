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
- The assistant window's deploy now writes the stamp (in the step), as the button and the mac's assistant (same sequencer) do; before D2a this loop wrote no stamp at all. Its "recorded … as deployed" trail line is not written (that loop never wrote one): see Questions.
- No kill test is written for the deploy's step: a step killed after its begin holds website ops that read cannot tell, and recovery's handling of those is D3a/D4a's; unproven here.
- No interface is changed (no word a teacher sees), so no HIG section applied; the trail lines are the mac's.
- The writer scan allows `door` only for `Plantoir.Core/Undo/` files, so MultiDestinationDeployRunner's line is `notAStep` (its writing calls are the launcher runs themselves; its run is recorded as one step), not `door` as the brief said; AssistWorkspace's line stays `waitsFor: W7` for its other writers and names the deploy loop as through the door.

## Runs (VM A)

- d2a-1 (0428f7b95): test build failed (helper named `Contracts`, a test fault).
- d2a-2 (568bf0c81): 213 of 215, 1 failed: `UndoWriterScanTests.EveryReasonIsOneOfTheThreeKinds` (the scan's `door` rule above).
- d2a-3 (c80d33f9d): 239 passed of 240, 0 failed, 1 skipped. Classes: UndoDeployStepRecordTests, MultiDestinationDeployRunnerTests, SectionPublishStateTests, UndoDeployOfferTests, UndoWriterScanTests, NamedGapLedgerTests, ContractTests, UndoDoorTests, UndoActionStepTests, UndoRestoreFromBackupStepTests, UndoRestoreSectionStepTests, UndoDeployStepTests, ClassesDatedLaterAtDeployTests, ReferenceRefusalTests, LauncherRunnerCaptureTests, BuildMachineLinesTests, FingerprintRuleTests, DeployWhileItsSectionDeploysTests, AssistTests, UndoStepContractTests. (`AssistToolRunnerTests` named in the brief is no class on Windows.)
- RED at the tests-first commit is by compile; not run here (the clerk's --red run shows it).

## Must-fail rows

`vm-tools/guest/1071-d2a-mustfail.json`, 8 rows, each `old` found exactly once at c80d33f9d: 1 a step made before the upload; 2 a failed leg's op recorded; 3 the outside assistants' deploy makes a step; 4 the stamp written outside the step; 5 the assistants' loop makes no step; 6 a step made with no leg succeeded; 7 the door plans the ops already made forward; 8 a leg with no line not said. Not run by me.

## Unproven

- The Deploy button's runner path is proved by the shared function's tests and a source-order test (`TheButtonsRunnerMakesTheStepAfterItsLastLeg`), not by a run of RunAsync (its legs are real ScriptRunner processes); ScriptRunner's collection of the line is not run in a test. Row 1 catches the order on the assistants' loop only.
- No kill test (above).

## Questions for Russell

- The brief's "Undo Deploy Section 1" against the contract's "Undo Deploy" (Round 20): the contract's words are kept; is "Section 1" meant anywhere?
- The assistant window's deploy now writes the stamp (in its step), which that loop never did; should it also write the "recorded … as deployed" trail line the button writes?

## Set aside (Round 30: the line that would show each)

- An Undo chosen while a deploy of the same section is still uploading goes ahead on the earlier step; the deploy's step lands on top when it finishes. Shown by the journal's lines in their order.
- A leg that succeeded with no `PLANTOIR_DEPLOY_REPLACED:` line: that leg records nothing. Shown by the trail's "reading what the deploy replaced" line.
- The door refusing the deploy's step: the deploy is not on the list, the stamp is written directly. Shown by the trail's "recording the deploy as a change Undo can take back" line.
- A fragment that cannot be read after the run, or lies outside the working folder: it is left out of the step silently. No line shows it (the step's ops).
