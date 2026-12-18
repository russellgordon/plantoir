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
