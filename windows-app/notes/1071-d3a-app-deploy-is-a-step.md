# #1071 D3a: every app deploy is a step (Mac line)

Started 01:02 on 2026-12-17, hard stop 03:02. Branch `issue/1071-d3a-app-deploy-is-a-step` from `origin/day16/mac-line` a5ea9efb6.
Tests first: d4b8332e5 (RED by compile: `run(maker:)`, `deploy(maker:)`, the step did not exist).

## What landed

- `MultiDestinationDeployRunner.recordTheDeploysStep`: after the last leg, ONE step (`deploySection`) on the list of the section's own working folder: a `website` op per web leg that succeeded (from its `PLANTOIR_DEPLOY_REPLACED:` line, `UndoDeployRecord.websiteOp`), a `folderDeploy` op per folder leg that succeeded and kept what it replaced, each fragment the run made (names before and after, never times) as a made `writeFile`, and the stamp (when every leg succeeded) planned through the door. No leg succeeded: nothing. The list's lock is taken only there (`makeOffTheMainActor`), so the teacher's steps during the upload sit below.
- The door: `UndoOpsDraft.opsAlreadyMade` / `JournaledStep.recordAlreadyMade`: ops whose change the action made before its step, written in the begin and vetted, never planned forward (a website op reads cannotTell until D4a, a folderDeploy until D4b, so the forward plan could not take them).
- Folder leg: `DeployCommand.arguments(keepReplacedIn:)`, a new `deploy-<uuid>` folder directly in `courses/_backups/.plantoir-undo-held/`; pruned by `UndoHeldByZip.releaseZipsInTheHeldPlace` when its step leaves the list. `"kept":null` records no folder op.
- Makers: the button is a sheet's; `AssistSiteWork.deploy(maker:)` and the window's `deploy` closure take the asking assistant's `undoMaker`; an outside assistant's appends nothing (Round 27 numbers 3 and 5: no step; its stamp goes through the door on a list of its own).
- `ScriptRunner.deployReplacedLines`; `SectionPublishState.stampBytes`. Scan: DeployCommand's and the runner's texts rewritten, UndoHeldByZip 10 → 11.
- A leg that succeeded with no line, and a step the door refused, each write an `actionMetAnError` trail line; on a refusal the stamp is written as before.

## Where the brief was changed, and why

- One mode: no shadow test (11) and no mode seam (Round 25).
- Case 6: an outside deploy makes no step, and an earlier deploy step's website op then reads changedSince (Round 27).
- The scheduled run (`ScheduledDeploy`, `--run-scheduled-deploy`) still stamps by `recordPublish`: that is D6.
- No contract change: D2's `undo.deployStep` already says what is recorded; nothing new for Windows to replay, so nothing in NamedGapLedger.

## Runs

- `UndoDeployStepTests` 12 of 12 (d3a-7).
- Changed and related (d3a-4, d3a-5, d3a-6): UndoWriterScanTests, HeadlessDeployAnswersTests, ReferenceRefusalTests, WhileACopyIsSavedTests, WorkLeaseDecliningTests, ActsUseTheSavedSettingsTests, AssistSettingsFreshnessTests, AssistCurriculumMentionsTests, NextClassTests, SectionPublishStateTests, MultiDestinationDeployRunnerTests, PublishingDestinationsTests, UndoHeldByZipTests, AssistToolRunnerTests, SectionRunsTests, UndoDeployOfferTests, UndoPreviewFoundFoldersStepTests, UndoWebsiteOpFormatTests, AppRulesContractTests, AssistWorkspaceTests, CloudflareDeployTests, ScheduledDeployTests, UndoJournalCoreTests, UndoJournalContractTests, UndoOpKindsTests: 25 of 25 (two source-reading tests updated for the new signatures).

## Must-fail rows

`windows-app/notes/1071-d3a-mustfail.json`, 8 rows, every `find` exactly once at head; not run here.

## Set aside (Round 30: the log line that would show each)

- An Undo chosen while a deploy of the same section is still uploading goes ahead on the earlier step; the deploy's step lands on top when it finishes. Not given its own test (test 9 shows the list is free during the upload). Shown by the journal's lines in their order.
- A leg that succeeded with no `PLANTOIR_DEPLOY_REPLACED:` line (never expected: one bundle): that leg records nothing. Shown by the trail's "recording a change met an error reading what the deploy replaced" line.
- The door refusing the deploy's step (list busy past its wait, an earlier step left part way): the deploy is not on the list, the stamp is written directly. Shown by the trail's "recording the deploy as a change Undo can take back" line.
