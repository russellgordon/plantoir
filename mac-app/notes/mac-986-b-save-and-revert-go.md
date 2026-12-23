# Mac #986 b: Save, Revert and the unsaved-settings notices go

Started 00:55 on 2026-12-23; hard stop 02:55. Base `issue/986-a-writes-as-it-changes` fd72e04a1. Contract commit b4b0aa00a, pushed first. The first writer stopped at the token budget; a second did the removal.

## Built
- The strip says Round 42 item 30's words, with the button Preview. When it shows is as before (H2 is held).
- `SettingsSaveNotice.showing(_:after:stillToCome:)`: a later write keeps a sentence that is still true, and nothing is said twice (`savingSettings.theStrip`). The trail line still carries the write's own notice.
- Try Again beside the sentence for a change that is not written (words already in the app, `RestoreWholeCourseWording.tryAgainButton`).
- `SettingsAutosave.writeWhatWasNotKept()` serves Try Again and Put It Back: a change finished behind a write that stopped is kept and written after Put It Back. After Not Now, Try Again is there for it.
- A folder that could not be made is forgotten once its name has left the list.
- "It happens straight away." alone in the two rename explanations.

## Removed (second writer, from 01:09 on 2026-12-23)
- The Save row, its held-back and "waits for" lines, "Saved", Command-S, both Course menu items with `CourseSettingsCommands`, and the Planning tab's Save. The bottom row now shows only when a change could not be written, with Try Again.
- `SaveEnablement.swift`, `revertToFile`, `savedExcludedItems`, `deployDestinationsDifferFromSaved`, `anyCopyHasUnsavedChanges`, and `deployAndWait`'s `pressedByTheAssistant`, which only the notice used. `discardChanges` stays: two tests use it, the app does not.
- Every unsaved-settings notice, in the window, the schedule sheet and the assistant's reply, with `UnsavedSettingsNoticeView`. No plain band was kept: `issue/1002-a-remove-and-restore` has a view of its own (`TurnedOffDeployNoticeView`) and names this one only in a comment and in `AccessibilityNamesTests`' list, which its merge must drop. The lesson, no `fixedSize` on a band's sentence, is in `DeployedFolderNoticeView`.
- The four trail events.
- "Save Course Settings" stays as the name of the Undo step (Round 20), and `saveCourseSettings` as its key.
- HIG, File management, read live: "In general, avoid making people take an explicit action to save their work."

## Tests deleted, each about a removed control or notice
- `SaveEnablesTests`: `testTheTruthTable`, `testSaveWearsTheAccentOnlyWhenItCanBePressed`, `testTheHeldBackCases`. The rest stay; their shapes came out of the contract and are now `Tests/Goldens/course-settings-shapes.json`, and the fresh-open test compares the file.
- `ActsUseTheSavedSettingsTests`: `testANoticeOnlyWhenSomethingIsUnsaved`, `testTheTrailLineSaysWhetherTheDestinationDifferedByKindOnly`, `testTheAssistantIsToldTheSentenceOnBothPaths`, `testAPreviewEndingNeverTakesAwayADeploysSentence`.
- `SettingsSaveNoticeTests`: `testUnsavedSettingsInTheOtherWindowCount`, `testADeployOrASchedulingWithUnsavedSettingsSaysSo`, `testAPreviewStartedWithUnsavedSettingsSaysSo`.
- `TwoWindowSettingsTests`: the three Revert tests.
- `ExcludedItemsContractTests.testARevertCountsOnlyThisWindowsUnsavedExclusions`, `SubjectMenusHIGTests.testRevertSaysWhyItIsDimmedOnPlanning`.
- `CourseDetailStructureTests`: `testWhatASaveOnPlanningDoesIsTheContracts`, `testASaveOnPlanningThatFailsTakesTheTeacherToSettings`.
- `UnsavedSettingsNoticeLayoutTests` (whole class). Interface test `testCancelRevertsEdits`.

New: `testNoActSpeaksOfUnsavedSettings`, `testNothingInTheMenusSavesOrRevertsCourseSettings`.

## Tests
Seen red first, then green: `testAFolderTakenOffTheListAgainIsNeverMade`, `testARefusedChangeIsWrittenByTryAgain`, `testAChangeFinishedBehindAStopIsKeptAndWritten`, `testAStillTrueSentenceStaysAndNothingIsSaidTwice`. 
## After the independent review (01:33 to the hand-back, 2026-12-23)
- M1: a write that failed twice keeps the bottom row, with the alert's own title and Try Again, until the change is written. The alert is unchanged. Try Again also writes a field that still has the keyboard: a click does not take it away.
- M2: both alerts are on the course page (`CourseDetailContent`), so they come up with Planning showing. `testAWriteThatFailsWithPlanningShowingIsSaid` takes the place of the deleted `testASaveOnPlanningThatFailsTakesTheTeacherToSettings`.
- M3: the strip keeps a scheduled deploy's sentence only while the course still deploys there, and drops it at the Undo itself. `savingSettings.theStrip` says so since ec22c499f.
- LOW 1: setting the control back to what the file holds clears the row. LOW 2: Not Now with a change behind the stopped write shows Try Again. LOW 3: the button has a window test.
- `actsUseTheSavedSettings.why` and its rejected list were made true in ec22c499f. Left: "Open Course Settings, check them and save, then try again." lost its "and save" on 2026-12-23 (Round 43 ruling 48).
- After the re-review: when Put It Back itself fails, its sentence stays until the next change is written (`testThePutBacksOwnFailureIsNotTakenAwayAtOnce`, red in `986b-rr-red`); `whenAChangeIsWritten` in the contract says when Try Again shows (46937ef65).
- All seen red first by an assertion: `runs/986b-fix-red.mac-classes.log`, and the Try Again window test in `986b-fix-red2` (its first red was a wrong window title, not the missing button).

After the removal (01:28): 31 classes, 387 tests, no failure, among them the classes the brief names, `SaveEnablesTests` and `MenuBarTreeTests` (the menu golden); `build_help.py --check` has no failure. The two interface-test files were changed and compiled, not run. Two tests changed for a reason worth knowing: a change that fails is tried once more and then raises the alert, where Save wrote a sentence (`UndoCourseSettingsStepTests`); and Add Folder's test now puts the name in the list first, as the editor does, which this branch's own 38d6cb1b2 made necessary: it asks whether the name is still in the list before making the folder. The test passed on 986-a (`SheetWaitsInSightTests`). `FolderScaffoldTests.testARefusedAddFolderLeavesATrailLineInBothForms` was broken by the same commit and has the same change.
