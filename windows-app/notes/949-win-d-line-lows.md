# 949 Windows D line lows and #1112 (wdlows)

Started 02:51; hard stop 04:06 (75 minutes).

- #1112: DONE. PowerShellText (Models) is the one quoting function, used by TaskScheduling.PsQuote and FolderContainers.LauncherRunningFor (the same fault, found by grep); the wrapper is now written UTF-8 with a BOM, since Windows PowerShell read the BOM-less file in the ANSI code page (accents were broken too, seen red). The scheduled task's own command line carries only the task name (course code, section, folder id): no change. No root *.ps1 change.
- Batch 7 L1 (read-only file in a kept folder): DONE. `UndoFolderDeploy.DeleteClearingReadOnlyMarks`, used by `UndoKeptPlaceSweep` and `UndoDeployRecord.RemoveKeptPlaces`; a refusal still writes the trail line. The first red of its test was for the wrong reason (no step listed, so the sweep never ran); the setup was corrected; must-fail row 4 is its proof.
- Batch 7 L2 (row for the unreadable-step stop): DONE, new test `AStepThatCannotBeReadStopsTheSweep`, row 5.
- D4c3 one-read read-back: NOT DONE (budget): it changes the website-host interface, the fake and the recovery watcher; too large for what was left.
- Sweep of int/49, D6b review, D5a/D5a2/D5b review, Fix D, Fix C, D3b, D4a1 L2/L3, D4c3 LOW 2, batch 3: NOT DONE (budget).

## Part 2 (wdlows2, branch issue/949-d-line-lows-2, base 30b6ae95e)

Started 03:37; hard stop 04:37.

- Sweep of int/49, `App.xaml.cs` comment: DONE. A deploy set for later runs no recovery here but does open the list to record its step (D6a2).
- Sweep of int/49, `UndoRedoChangedSince.Candidate`: DONE. It offers by the menu's own given-up rule (`UndoDoor.GivenUpOnBy`, shared with `JudgeForTheMenu`), so a Redo Deploy this process left part way is asked about. Test `UndoDeployFolderTests.ARedoDeployLeftPartWayIsTheOneTheHostIsAskedAbout`, seen red on the base product.
- Sweep of int/49, point (c) at `UndoMenuAnswer.cs` 317: WRONG AS FEARED. Test `AStepLeftPartWayThatAFactGreysShowsItsLine` passes on the base product: an Undo Deploy left part way (file still in use, and after) that an offline fact greys shows the offline line under the item; the plan check there does not judge the part-way files changed since. No product change; the test stays as proof.
- Review of #1112 L1: DONE. `ScheduledWrapperRunTests.RunWrapper` asserts the file the product wrote starts with EF BB BF; must-fail row 2 (corrected) reverts `TaskScheduling.cs` 1041.
- Review of #1112 L2: DONE. `UndoKeptPlaceSweepTests.AKeptFolderNoOpNamesHoldingAReadOnlyFileIsRemoved`; row 3.
- Review of #1112 L3: DONE. The sweep test's `finally` clears both read-only files.
- D6b review (three lows and row 7), D5a/D5a2/D5b review, D4c3 LOW 2, batch 3's test, Fix D, Fix C, D3b, D4a1 L2/L3: NOT DONE (budget). For D6b's row 7: `DeployCommand.Arguments` drops `--keep-replaced-in` for every web leg (`DeployCommand.cs` 76-92), so that row's mutation cannot make a web leg carry it; a test with a folder leg BEFORE a web leg (kept places `[kept, null]`) makes the same mutation red, since the folder leg then gets the last entry, null.

## Part 3 (wdlows3, branch issue/949-d-line-lows-3, base d96b7096a)

Started 03:58; hard stop 04:58.

- D6b review L1: DONE. `ScheduledRunLegs.RecordAndRemove` writes D2c's dropped line (`RecordingWhatTheBuildFound` / `TheReportWasDroppedNext`) when the build wrote a report that would change something and no `report` line was handed over (the uncaptured build). Test `UndoScheduledDeployRunStepTests.AReportWithNoLineHandedOverIsNotedAsDropped`, seen red on the base product; must-fail row 1.
- D6b review L2: DONE (test only). `ScheduledWrapperRunTests.AKeptPlaceAndAReportFileReachTheDeployAndTheBuild`: a real run of the wrapper hands `--keep-replaced-in` and `--report-preflight-changes`, both under "work with spaces", to a fake deploy.ps1 and preview.ps1 as themselves.
- D6b review L3: noted, no change. The wrapper's text carries the report flag on the build lines even when the build is reused; those lines do not run then, so "byte for byte D6a2" holds for the step, not for the wrapper's text.
- D6b must-fail row 7: replaced by row 2 of `vm-tools/guest/949-wdlows3-mustfail.json`, the same mutation against the new test `UndoScheduledDeployRunStepTests.AFolderLegAheadOfAWebLegKeepsItsOwnPlace` (a folder leg ahead of a web leg, kept places `[kept, null]`).
- Lows piece 2 review's low: DONE. The part-way Redo test asserts `ReasonFromTheHostAsync` is null (the Redo stays offered).
- D5a / D5a2 / D5b review: NOT DONE. Tried and dropped (never pushed): LOW 1 (note "came to the front" only when not `Deactivated`), LOW 2 (a last `catch (Exception)` in `UndoRedoHostAsking.Ask`, one line through `UndoReach.Diagnostic`), LOW 3 (keeping a new answer drops every other kept answer with its `_asked` and `_newestAskingFor` marks). Both new tests went red on the base; with the fix `UndoRedoGreyedChangedSinceTests` HUNG in VM A (alone it takes 0.2 minutes; stopped after 10). Cause not found; the LOW 3 prune (dropping `_asked` marks, so a held test may ask again and again) is the first suspect. The next writer should do LOW 1 and LOW 2 alone first, then LOW 3 without touching `_asked`.
- D4c3 LOW 2 tests, batch 3's test, E3g2's low, Fix D, Fix C, D3b, D4a1 L2/L3: NOT DONE (budget).
- Russell's ruling of 2026-12-19 (wdlows3b, started 07:32, hard stop 07:52): on the no-line-handed-over path `ScheduledRunLegs.RecordAndRemove` now ends the trail line with the new `UndoDeployRecord.TheNextBuildFindsThemAgain`; `TheReportWasDroppedNext` and its other uses are unchanged (the preflight test's page-changed path keeps it).
- The review's second low: DONE. `AReportWithNoLineHandedOverIsNotedAsDropped` checks the line is written exactly once, by the new constant, and does not hold `TheReportWasDroppedNext`; must-fail row 1 still matches the code, file unchanged.

## Part 4 (wdlows4, branch issue/949-d-line-lows-4, base 4f12f1dde)

Started 07:35; hard stop 08:15. VM A.

- E3g2's low: DONE. `UndoJournal.ReleaseUnneededHolds` finds, for each held zip, the newest step in the list's files (on the list or not) naming it by heldBy, and `UndoHeldByZip.ReleaseZipsInTheHeldPlace` never puts back a `from` a NEWER step names (new parameter `namedByANewerStep`); that step's own release deletes it (S1). The clean-up only does less: an archive no listed or newer step names is put back as before. Test `UndoRemoveCourseStepTests.ARestoreLeavingTheListTakesItsArchiveEvenWithAnOlderRolledBackRemovalOfIt` (walk 2, then the list cleared): red with the fix reverted ("Item found in collection": the archive listed again under Archived); must-fail row 1 in `vm-tools/guest/949-wdlows4-mustfail.json`.
- D4c3 LOW 2 (tests only): DONE. `UndoFirstDeployStandInTests.ALostAnswerAndAHostNotAnsweringTheReadBackIsTheHostAlertAndKeepsTheList` (CouldNotWrite, list kept, no stoodIn) and `ACloudflareSecondRoundWithALostAnswerRecordsTheNewPageAndRedoJudgesAgainstIt`. Both pass on the code as it is.
- Batch 3's LOW 1 (test only): DONE. `EditUndoSaysWhyTests.KeptFilesGoneSayTheirSentenceThroughTheMenuAndClearTheList`: a real step whose kept content is deleted, chosen through `EditUndoMenu`, says `EditUndoWording.UndoKeptFilesDeleted` (by constant) and clears the list; the page is untouched.
