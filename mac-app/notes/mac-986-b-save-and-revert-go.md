# Mac #986 b: Save, Revert and the unsaved-settings notices go

Started 00:55 on 2026-12-23; hard stop 02:55. Base `issue/986-a-writes-as-it-changes` fd72e04a1. Contract commit b4b0aa00a, pushed first. The first writer stopped at the token budget; a second did the removal.

## Built
- The strip says Round 42 item 30's words, with the button Preview. When it shows is as before (H2 is held).
- `SettingsSaveNotice.showing(_:after:stillToCome:)`: a later write keeps a sentence that is still true, and nothing is said twice (`savingSettings.whenAChangeIsWritten.theStrip`). The trail line still carries the write's own notice.
- Try Again beside the sentence for a refused change (words already in the app, `RestoreWholeCourseWording.tryAgainButton`).
- `SettingsAutosave.writeWhatWasNotKept()` serves Try Again and Put It Back: a change finished behind a write that stopped is kept and written after Put It Back. After Not Now it goes with the next change, as before.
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
Seen red first, then green: `testAFolderTakenOffTheListAgainIsNeverMade`, `testARefusedChangeIsWrittenByTryAgain`, `testAChangeFinishedBehindAStopIsKeptAndWritten`, `testAStillTrueSentenceStaysAndNothingIsSaidTwice`. The Try Again button itself has no window test.

After the removal (01:28): 31 classes, 387 tests, no failure, among them the classes the brief names, `SaveEnablesTests` and `MenuBarTreeTests` (the menu golden); `build_help.py --check` has no failure. The two interface-test files were changed and compiled, not run. Two tests changed for a reason worth knowing: a change that fails is tried once more and then raises the alert, where Save wrote a sentence (`UndoCourseSettingsStepTests`); and Add Folder's test now puts the name in the list first, as the editor does, since 986-a makes the folder with the name (`SheetWaitsInSightTests`).
