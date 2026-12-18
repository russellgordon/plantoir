# #899 Mac C: the Get Ready sheet's old undo mode leaves, and Mac riders 2

Started 00:44 on 2026-12-18; hard stop 03:00. Branch `issue/899-mac-c-get-ready-undo-mode-leaves` from `origin/issue/1094b-rest-of-app` (df3a09bdf), worktree `wt-899-mac-c`.

## Item 1: the Get Ready sheet's undo mode

Premise checked and true: the only places that build a `StartOfYearRequest` are `SidebarView.swift` (two, both `.getReady`); nothing outside the sheet named `StartOfYearSheetMode.undo`, `StartOfYearPreparation.undo`, `whatAnUndoWouldDo` or the registry's `entry`; Edit > Undo takes Get Ready back through the step Go writes (`StartOfYearPlanner.apply`, the door), not through the registry. Only tests opened the mode.

Removed (Mac only): `StartOfYearSheetMode` and `StartOfYearRequest.mode`; the sheet model's `mode`, `undoReady`/`undone` stages, `undo()` and their view branches, Put Them Back, the `fileList` helper; `StartOfYearUndoRegistry.swift` (whole); `StartOfYearPreparation`'s step 5 (hold the undo), `Undone`, `whatAnUndoWouldDo`, `undo`; `CourseActivity.beginPublish`'s `deployStarted` call; `StartOfYearPageNaming.names(ofFilesAt:)`; `StartOfYearWording`'s nine undo words. Stale comments in `AssistChangeHistory` and the sheet; documentation 09 and 10 (the undo passages now say Edit > Undo).

Kept: `ActivityTrail.startOfYearUndoneLine` (the assistant's `undo_last_change` of Get Ready still writes it).

Contract keys left because Windows still reads them (`StartOfYear.cs` ByKey, `StartOfYearDialog.cs`, until its E10): `startOfYear.wording.undoTitle`, `undoIntro`, `undoSkipped`, `undoAllAlreadyBack`, `undoButton`, `undone`, `undoLeftSome`, `undoHasEnded`, `backupHoldsIt`, and the prose `startOfYear.undo.app`. `StartOfYearTests.saidOnlyByWindows` names the nine; the wording test fails when they leave the contract, so they leave the list then.

Tests: removed the ones that only tested the mode (`StartOfYearTests`: the undo sheet puts everything back, a deploy / a visibility change / a scheduled deploy ends the undo, the sheet sorts by the undo's rule; `FolderRenameRefusesLinksAndGetReadyTests.testUndoIsRefusedWhileAFolderIsRenamedAndStaysHeld`; `StartOfYearNamingTests.testTheUndoListNamesEachFileByItsTitle`; two `SharedMediaContractTests` builder rows). Re-pointed: `UndoActionStepsTests.testTodaysUndoAnswersExactlyAsBefore` takes the sheet's Go back through the journal's `undoNewestAndRederive` (Edit > Undo's call) and checks every page byte for byte. Renamed: `testGoMakesTheTeachersBackupAndStopsAndStartsThePreview` (its registry check went).

## Item 2: Mac riders 2

1. Done. A refused Add Folder writes `actionMetAnError` in both forms: "addFolder met an error making the folder <name> in <course> (<list key>): <error kind>. No folder was made." (`CourseSettingsView.foldersNotMadeTrailLine`; error by kind, never `localizedDescription`). Test `FolderScaffoldTests.testARefusedAddFolderLeavesATrailLineInBothForms`.
2. Done for three callers a click reaches first, through u7-11b's wait in sight (HIG Progress indicators read 2026-12-18: a spinner "next to a specific control, such as a button"; "Avoid labeling a spinning progress indicator"); no new words:
   - the links checklist's Publish (`LinksChecklistPublisher.publish`: `makeOffTheMainActor`; new stage `.writing` after the copy, still greyed, the same wheel unspoken);
   - the timetable sheet's Remember These Dates (`applyRememberTimetableOffTheMainActor`, `SectionScheduleSheet.saveOffTheMainActor`; Back, Cancel, Escape do nothing while it waits);
   - Course Settings' How I Teach Create and Open (`HowITeachPage.startOrFindOffTheMainActor`).
   Still on the main actor (at this head): `AppSettings.swift` 366; `ClassesDatedLater.swift` 175; `CourseRestorer.swift` 334, 419; `LinksChecklist/LinksChecklistOffer.swift` 288; `ObsidianFigureAddOns.swift` 646; `PreviewSettingsStep.swift` 387; `ReferenceShelfStore.swift` 231, 760, 862; `ScheduledDeploy.swift` 1604, 3447; `SiteHealthRepair.swift` 601; `TodaysClassOnTheFrontPage.swift` 140, 322; `Scripting/NewCourseCreator.swift` 566. Sync twins kept for tests and the assistant: `SectionTimetable.swift` 455 (`applyRememberTimetable`, the assistant's, `AssistToolRunner`), `CourseConfiguration.swift` 1701, `SectionAdder.swift` 94, `CourseSettingsView.swift` 1701.
3. Done: documentation 04's "It is described fully"; `ScriptRunnerIntegrationTests` drops the OverflowList id normalizer and its stale comment; documentation 12, no menu answer row held under `Reason949E1Judge` (E1f drove the last three). Sweep 35's LOWs 2, 3, 4 and 7 were closed by u7-11b-3; LOW 5 (apostrophes) was settled there as ruled (straight).

## Tests run

- Item 1 and rider 1, 3: 25 classes, 305 tests, 0 failures, 2 skipped (`ScriptRunnerIntegrationTests`, needs `INTEGRATION_WORKSPACE`).
- Links checklist: 12 classes, 99 tests, 0 failures.
- Timetable: 18 classes, 375 tests, 0 failures, 2 skipped (`ClassDatesBoxKeyTests`, its own skips).
- How I Teach: 12 classes, 143 tests, 0 failures.
- `DataRaceOptOutTripwireTests` and `RealHomeTripwireTests` in every run. No new `nonisolated(unsafe)` or `@unchecked Sendable`.

## Must-fail rows

`899-mac-c-mustfail.json`, 5 rows (riders 1 and 2; row 5 the review's LOW 4), each `find` once. Not run by the writer.

## The review's five LOWs (2026-12-18)

1. Documentation 09's links checklist passage says `.writing`, `isWaitingForThePress`, the unspoken wheel and test 7.
2. Help's Get Ready step: "To take it back, choose Edit > Undo." (the `takeThisBack` words, no deploy limit); `about` left ("its undo" is Edit > Undo's). Help's unittest files all pass.
3. Documentation 09: the three undo clauses gone, "the undo names" dropped, Get Ready through Edit > Undo at the U3 section.
4. The checklist's Publish runs through `ButtonWaitsForTheList` (`publishWait`), so a quit waits for it; `LinksChecklistSafetyCopyTests.testAQuitWaitsForAPublishThatIsWaiting` (test first, seen failing), must-fail row 5.
5. `startOrFindOffTheMainActor` takes `beforeWriting`; the two tests (and every other caller) use the off-main forms; `HowITeachPage.startOrFind` and `SectionScheduleSheet.save` removed (no app caller). Steps table row updated.

Run: 18 classes, 245 tests, 0 failures (the touched classes, `LinksChecklist*`, `HowITeachTests`, `UndoActionStepsTests`, `SheetWaitsInSightTests`, both tripwires).

## Set aside

- A Create and Open pressed in two windows on one course at once while the list is busy: the second finds the first's page (`notStarted` opens the page that appeared). Line: "started an empty How I Teach page from Course Settings", once.

## Parked

None.

## Gates owed

Mac gate. Nothing in `contracts/`, `scripts/` or `windows-app/` changed; `documentation/` 04, 09, 10, 12 did.
