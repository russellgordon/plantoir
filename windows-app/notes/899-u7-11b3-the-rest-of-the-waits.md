# #899 u7-11b-3 (Mac): nothing typed is lost, and the other callers

Started 05:00 on 2026-12-17; hard stop 06:15. Branch `issue/899-u7-11b3-the-rest-of-the-waits` from `origin/day16/mac-line` (efbcbfdd9), worktree `wt-899-u7-11b3`.

## Done

1. **What is typed while Course Settings' Save waits is kept** (the review of part 2, LOW 1). `CourseConfiguration.writeAsOneStepOffTheMainActor` keeps the values handed over; once `finishWrite` has read the file back, an edit typed since is merged in per key (`merged(mine: typedSince, base: handedOver, onDisk: file)`). `lastSavedData` stays the file, so the edit shows as unsaved and Save can be pressed again. The form is not greyed. The Save's report (`hiddenAfter`, `printingAfter`, the deploys at save) is read in `whileTheFileIsShown`, while the copy is still exactly the file as saved, so the trail never calls the unsaved edit saved.
2. **A quit waits for a Save in hand** (LOW 2), as Windows' E1d does. `ButtonWaitsForTheList` counts every waiting press (`pressesUnderWay`); `AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans` decides to wait while one is under way, and `waitForWorkUnderWay` awaits each press's task: events only, no timed wait. Closing the window needs nothing new: the press's task holds the course and finishes the Save (the review's "What holds"); the app does not quit when its last window closes.
3. **The sweep of tree 35's Mac LOWs.**
   - LOW 3: "offered, not deleted" now says why, in brackets: "no token", "no account" (no Cloudflare account ID), "did not answer", or "the host answered {status}" (`UndoWebsiteHostOverHTTPS.whyNotDeleted`; a host that answers only yes or no says "the host did not delete it"). Never a token, a site id or an address.
   - LOW 4: `contracts/shared-rules.json`, `activityTrail.mustRecord`, "undid or redid a change" (the moved-step row): one added clause names the line and its three endings, and the why.
   - LOW 7: `NamedGapLedger.cs` holds the four website sentences by name (`Owed(UndoWordingHeldHere, …, Reason899U7_28, …)`), read by `UndoWordingHeldHereTests`; the comment that held them is gone. Checked: none of the four is said in Windows code today.
   - LOW 5, the apostrophes: left as ruled (straight). The rule was to match curly only if every other sentence of the contract does; it does not: across `shared-rules.json` 3275 strings use a straight apostrophe and 116 a curly one (in `undo.wording`, 6 curly, and the ruled website message the only straight one).
4. **Set School Year** (`SetSchoolYearSheet.writeJudgedOffTheMainActor`) and **Course Settings' Add Folder** (`noticeAfterAddingAFolder`, `createFoldersOnDiskOffTheMainActor`, the add popover's Add through `noticeAfterAdding`) go through the shared button of part 2: greyed, with the small spinner, the sheet or popover open, Cancel and Escape doing nothing, until the change is made; then it closes as before. The sync forms stay for tests and the contract players and share their plan and finish with the async forms (`notWritten`/`written`, `planFoldersOnDisk`/`noticeAfterFoldersMade`), so the two cannot drift apart.

## 5. The callers still waiting on the main actor (at this head)

`git grep -n "\.make()"` outside `Models/Undo/`, the synchronous main-actor ones (the already-detached `CourseArchiver` 272/354, `CoursePageCopier` 1165, `CourseRenamer` 366, `SpecialFolderRenamer` 520/765 left out, and the sync twins kept for tests: `CourseConfiguration.writeAsOneStep` 1701, `SectionAdder` 84, `CourseSettingsView.createFoldersOnDisk` 1687):
`AppSettings.swift` 365; `ClassesDatedLater.swift` 175; `CourseRestorer.swift` 324, 409; `HowITeachPage.swift` 219; `LinksChecklist/LinksChecklistOffer.swift` 288; `LinksChecklist/LinksChecklistPublisher.swift` 537; `ObsidianFigureAddOns.swift` 630; `PreviewSettingsStep.swift` 387; `ReferenceShelfStore.swift` 221, 750, 852; `ScheduledDeploy.swift` 1584, 3413; `SectionTimetable.swift` 474; `SiteHealthRepair.swift` 591; `TodaysClassOnTheFrontPage.swift` 140, 322; `Scripting/NewCourseCreator.swift` 566. The rename sheets (course and folder) are made detached already; their buttons do not yet wear the spinner. None converted here beyond 4.

## Tests

`SheetWaitsInSightTests`: 5 an edit typed while Save waits is kept (file holds the first value, the form the second, Save enabled, the report from the file); 6 a quit decides to wait for a Save in hand and its wait ends only once the settings are on disk; 7 Set School Year; 8 Add Folder; the source row now names Set School Year and the add popover too. `UndoNewWebsiteAfterRollOverTests.testNotDeletedSaysWhy`.

## Must-fail rows

`windows-app/notes/899-u7-11b3-mustfail.json`, 11 rows, each `find` once (checked by script). Not run by the writer. None can wait for ever: a step on the main actor gives up after the lock's 2 s, and the quit test's wait is bounded by the Save's own task.

## Set aside

- Course Settings' Save stopped part way while an edit was typed meanwhile: Put It Back's offer is built from the form's values (`wanted:`), which then hold the edit too. Reached only by a stop part way during a busy Save with typing in between; the offer's "wanted" names the edit as well. Its line: "could not save the settings for … stopped part way, offered to put back".
- The add popover closed by a click outside while Add Folder waits: the folders are still made and the notice shows. Nothing is lost; no line needed.

## Parked

None.

## Gates owed

Mac gate, and the Windows gate (`contracts/shared-rules.json` and `NamedGapLedger.cs` changed).

## Runs

- Items 1 and 2: 13 classes (own, the changed files' classes and their source readers), 225 tests, 0 failures, 1 skipped.
- Items 3 and 4: 23 classes, 384 tests, 0 failures, 1 skipped; then `SheetWaitsInSightTests` again after the source row's fix, 8 of 8.
- Tests-first commits (679b7d724, bc68c7947, 295f5f4f4) not run red by the writer; the must-fail rows stand for that.
