# u7-9 (#899, Mac): setting or cancelling a deploy for later is one step

Branch `issue/899-u7-9-deploy-later-is-a-step`, from `origin/dev` 4772789b3. Started 15:16, hard stop 16:56. Writer: Opus.

## For PROGRESS

Ruling 23 (2026-11-14): "Setting or cancelling a deploy for later IS a step." On the Mac, setting a deploy for later (Schedule Deploy sheet; `schedule_deploy` from either assistant) and cancelling one (sidebar context menu; `cancel_scheduled_deploy` from either assistant) are each ONE step through the door, actions `scheduleDeploy` and `cancelScheduledDeploy`, holds `section`. Switch still off; nothing a teacher sees changed.

## For documentation 12

What Windows must do (its copy of U7, held under `Reason899U7` when its tests come):

- The step's one op is the `external` target `scheduledDeploy:<label>`, the same family the rollover and Rename Course use. Its value is the platform's own (Mac: `{"plist": <base64>, "script": <base64>}`; Windows: its Task Scheduler task, `file-formats.json` -> `undoJournal.opKinds.external`).
- Set: before = nothing, or the earlier job's value when the same section in the same working folder already has one (a replace); after = the new job. Cancel: one op per job the folder has for the section, before = its value, after = nothing.
- The step makes the change: today's set boots the earlier job out first (#409) and says what it always said on the trail; the job files are written and the job registered by the op's write. Registration refused: the step records nothing, and neither the job file nor its script is left.
- Undo/Redo: a new job is removed; a cancelled one is set again only while its moment is ahead (`canSet`), else left apart and named, as the rollover's; a replaced one is restored. Setting a job where one is registered under the same name takes the newer one down first, once the files are written, just before registering the earlier one.
- A write that fails before the job file leaves an earlier job's file as it was, so the existing "still stands" trail line stays true.
- Not a step: the tidy of jobs whose moment has passed (`cancel_scheduled_deploy` when nothing is ahead), the cleanups of #236, and the deploy when it fires (#1071 D6).

No contract key added or changed (see "Left for the next piece"), so no Windows test turns red and no ledger row is needed in this piece.

## Runs

- Tests first, 947881fb1, `UndoDeployLaterStepTests`: 6 of 6 red (10 failures). Lines:
  - 173 `testSettingADeployForLaterIsOneStepThatUndoCancelsAndRedoSetsAgain`: `("0") is not equal to ("1") - one step`
  - 215 `testCancellingIsOneStepThatUndoSetsAgainWhileItsMomentIsAhead`: `("0") is not equal to ("2") - the set, then the cancel`
  - 246 `testUndoOfAReplaceRestoresTheEarlierJob`: `("0") is not equal to ("2")`
  - 270 `testUndoAfterTheMomentLeavesTheJobApartAndSaysSo`: `("nothingToUndo") is not equal to ("undone(seq: 2, leftApart: ["scheduledDeploy:..."]...)")`
  - 293/302 `testTheAssistantsSetAndCancelAreTheSameSteps`: `("0") is not equal to ("2")`, keys `[]`
  - 316 `testALaunchdRefusalRecordsNothingAndChangesNothing`: `XCTAssertFalse failed` (the script was left behind)
- Head (64280dac6 plus these notes; `origin/dev` merged in, already up to date at 4772789b3, no merge commit): 36 of 36 classes, 461 tests, 0 failures, once: `UndoDeployLaterStepTests`, `UndoWriterScanTests`, `ScheduledDeployTests`, `ScheduledDeployCleanupTests`, `ScheduledDeployAsSetNowTests`, `ScheduledPublishNoticeTests`, `ReferenceRefusalTests`, `UndoRolloverStepTests`, `UndoRenameCourseStepTests`, and every class that reads a changed file as source text (`AccessibilityNamesTests`, `ActsUseTheSavedSettingsTests`, `AdoptRestoredPathCallersTests`, `AssistSettingsFreshnessTests`, `BackupProblemTitleTests`, `BuiltBeforeDeployingReportTests`, `DeployAsksAboutLaterClassesTests`, `DeployTokenTests`, `DeployWhileItsSectionDeploysTests`, `FolderRenameGreysMenuBarTests`, `FolderRenameGreysRowMenuTests`, `FolderRenameRefusesLinksAndGetReadyTests`, `LaterClassesQuestionComesForwardTests`, `NoBackupShowsASizeTests`, `ObsidianOpensThePreviewedPageTests`, `RealHomeTripwireTests`, `SectionProblemsTests`, `SettingsSaveNoticeTests`, `SheetTitleScanTests`, `SidebarDeleteKeyTests`, `SidebarMinusButtonTests`, `StartOfYearRestoreOfferTests`, `UndoDeleteArchiveStepTests`, `UndoDeleteBackupStepTests`, `UndoObsidianHoldTests`, `UndoPreviewDatesStepTests`, `WorkingFolderReachTests`).
- One existing assertion changed: `ScheduledDeployTests.testAReplacementThatFailsRecordsTheDeployItTurnedOff` (line 400) counted boot-out calls; the step now boots the same label out a second time as it sets the new job where the old plist stood, so it counts distinct labels.

## Must-fail lines

`windows-app/notes/899-u7-9-mustfail.json`, 8 rows, each `find` exactly once at the head (checked by script). Not run by the writer.

## Left for the next piece

- `contracts/undo-action-steps.json` traces for set, cancel and replace, and `undo.stepCases` rows. Past the stop figure. The plist names the test host's own executable (a DerivedData path), so the recording needs a masked or fixed program path first, as Rename Course fixed its folder; `testEveryDailyActionIsOneStepThroughTheDoor` also asserts every step has a file, which an external-only step does not. Windows' `Reason899U7` held rows come with those rows.

## Set aside

- A job set by a copy of Plantoir older than #237 (a label without `labelPrefix`): the cancel step reads it as "cannot tell" and says "The scheduled deploy could not be removed: ..." (the same as u7-3's removal). How reached: a one-shot job set before September 2026 and never re-set. What goes wrong: the teacher cannot cancel it from the sidebar until its moment passes.
- A replace whose script write succeeds and whose plist write then fails: the earlier plist stands with the new script beside it. How reached: the disk fills between two small writes. What goes wrong: the earlier job runs the newer job's script at its moment.
- launchd refuses a new job and its plist cannot then be taken away (`startsAtTheNextLogin` at make): the step is recorded and the refusal is said. How reached: LaunchAgents becomes read-only between two calls. What goes wrong: the step says set, the trail says refused; it loads at the next login.
- A job's files unreadable (not a file, a permission) at a set: the set refuses with "The scheduled deploy could not be written: ..." instead of writing over them. How reached: the teacher changes permissions in LaunchAgents by hand. What goes wrong: they must remove the file first.

## Parked

None.

## For U7

None beyond the menu titles for `scheduleDeploy` and `cancelScheduledDeploy` (u7-13's table).

## For the director

- Gates: no `contracts/` change in this piece, so the Mac gate only; the contract rows above, when built, need both.
- Sibling u7-3 not built on or contradicted: its removal cancels jobs as `scheduledDeploy:` ops inside its own step; this piece leaves `ScheduledDeployCleanup` untouched and uses the same family and the same refusal for a pre-#237 label.

## Self-check

1. One invariant; files changed: `ScheduledDeploy.swift`, `UndoScheduledDeploys.swift`, the four call sites (`ScheduleDeploySheet`, `SidebarView`, `AssistToolRunner` x2), the new test class, one assertion in `ScheduledDeployTests`, the scan entry, documentation 09, these notes, the must-fail JSON. Yes.
2. Tests-first commit 947881fb1 compiles (the `maker` parameters added unused) and was seen red, lines above. Yes.
3. Own classes and source-text readers only, through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. 8 must-fail rows, every `find` unique; none run. Yes.
5. House style: the grep for GCD, `map`/`filter`/`reduce`, `$0` on added lines is empty; MARK sections in the new types (`LaunchdRefusalNoting`, the test class). Yes.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change (every sentence said is one said today). Yes.
7. No contract row added; nothing to hold. Yes.
8. Set aside filled. Yes.
