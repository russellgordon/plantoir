# #1071 D2: the format holds a deploy (Mac line, contract)

Started 00:40 on 2026-12-17, hard stop 02:10. Branch `issue/1071-d2-format-holds-a-deploy` from `origin/day16/mac-line` 9e9abcb4c. Tests first: fdd813072 (RED by compile: `UndoDeployStep`, `folderDeploy`, `beforeCreated` did not exist; not run at red).

## What landed

- `contracts/shared-rules.json` → `undo.deployStep` (website op, the order D4a follows, the folder leg, the step, titles, greyed, the two alerts with `clearsTheList`, words, the scheduled run, the after-effect, one parked question), `undo.websiteCheckCases` (7), `undo.websiteReachCases` (12), `undo.deployStepCases` (4: one destination, two, a first deploy, a folder deploy), each with its How.
- `contracts/file-formats.json` → `opKinds.external` knows family `website`; new `opKinds.folderDeploy`; new event `scheduleRan` and its fold row (`done` → `ranOut`); `madeBy` gains `scheduledRun` (replacing "a deploy is not a step").
- Swift: `UndoDeployStep` (new file; the name `UndoWebsite` was taken by U6a) holds the shape checks, the two verdicts, the greyed reason, the words and `alertClearsTheList`; `UndoFormat` reads and writes `beforeCreated` and the folder op's keys; `UndoOpKind.folderDeploy`; `UndoEventKind.scheduleRan` with `job`; `UndoFold` takes a done Schedule Deploy step to `ranOut`. Nothing performs a website or folder op: the app's places answer cannotTell for `website:` (no reader), and `folderDeploy`'s whole state is cannotTell, so a step holding one is refused without clearing until D4a/D4b. No step holds one before D3.
- Windows: `NamedGapLedger` holds the new fold row under `Reason1071D2`; comment lines for the three new case arrays and the unknown family/kind. Not run here: win-precheck owed.

## Where the brief was changed, and why

- Titles: Round 20 names the item "Undo Deploy"/"Redo Deploy"; `menuTitleCases` already had the `deploySection` row (u7-13 merged), so no new row. No " (Claude)" (Round 27 number 3).
- Redo words: Round 12 ruled them, so no `pendingWords`; Redo has no changed-since alert (greyed instead, Round 12).
- The greyed rows are `undo.websiteReachCases`, not `undo.reachCases` (those are u7-18's where-is-the-folder rows, replayed by other keys on both platforms); checks are `undo.websiteCheckCases` for the same reason (both platforms' checkCases replays would choke on a `live` reading).
- Traces: `undo-action-steps.json` is written from the real code only, so the four step shapes are `undo.deployStepCases`; D3 records the real ones.
- Order chosen (item 1): website ops FIRST, both directions; a later leg or file op that fails sets the rolled legs back.
- Round 24: the step is on the list of the section's own working folder; nothing spans folders.

## Runs

- `UndoWebsiteOpFormatTests` 7 of 7 (label d2b).
- Changed and related classes (label d2c): UndoJournalContractTests, UndoJournalCoreTests, UndoOpKindsTests, UndoMenuAnswerTests, UndoReachOpenRecentTests, UndoDeployOfferTests, UndoDeployLaterStepTests, UndoScheduleStepCases, UndoRolloverStepTests, UndoSweepFindingsTests, UndoTrashOpTests, UndoHeldByZipTests, FileFormatsContractTests, SharedRulesContractTests, UndoWebsiteOpFormatTests: 15 of 15 classes, but one test in the batch failed, `UndoHeldByZipTests.testUndoMakesTheFolderFromTheZip`; it passed on its own (label d2d, 13 of 13), so it looks order-dependent and has nothing to do with this change (no heldBy code touched).
- `scripts/test_make_undo_traces.py`: the events set now includes `scheduleRan` (updated here). One failure that was already there at the base: `test_the_clear_reasons_are_the_four_written` (`handedOver` came in before this branch). `scripts/test_netlify_record_a_deploy_reads.py` OK.

## Must-fail rows

`windows-app/notes/1071-d2-mustfail.json`, 6 rows, every `find` exactly once at head: website family unreadable (1, testAWebsiteOpRoundTrips); added list dropped on writing (2, testTheFolderOpRoundTripsWithItsAddedList); a word in the host alert (3) and the host alert marked clearing (4), both testTheWordsAreRussellsLetterForLetter; scheduleRan takes any done step (5, testAScheduleRanLineTakesOnlyThatStepOffTheList); a before that could not be read undone (6, testTheContractReplaysThroughSwiftsReaders).

## Parked for Russell

- The second alert's last line says "choose Edit ▸ Undo Deploy Section 1 again" (Round 9 Q3), but Round 20 names the menu item "Undo Deploy". Recommended: "…then choose Edit ▸ Undo Deploy again." (Redo the same.) The words stay as ruled until he answers.

## Set aside (Round 30: the log line that would show each)

- Two web legs: the second fails and setting the first back fails too, so one leg is left on the earlier version. Shown by the undo's `failed`/`interrupted` journal line; no trail line until D4a writes one.
- The website changes between the menu's reading and a Redo click. Shown by the journal's `dropped` line with reason `redoRefused`.
- A folder leg whose keeping failed (D1 printed `"kept":null`, a full disk): D3 records no folderDeploy op for it. Shown by the deploy console's `PLANTOIR_DEPLOY_REPLACED` line with `"kept":null`.
- A paid Netlify plan keeps deploys for 90 days, but Undo is still greyed after 30. No log line would show it; the teacher can deploy again.
