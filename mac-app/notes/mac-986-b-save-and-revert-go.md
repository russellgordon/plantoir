# Mac #986 b: Save, Revert and the unsaved-settings notices go

Started 00:55 on 2026-12-23; hard stop 02:55. Base `issue/986-a-writes-as-it-changes` fd72e04a1. Contract commit b4b0aa00a, pushed first. PART DONE: stopped at the token budget.

## Built
- The strip says Round 42 item 30's words, with the button Preview. When it shows is as before (H2 is held).
- `SettingsSaveNotice.showing(_:after:stillToCome:)`: a later write keeps a sentence that is still true, and nothing is said twice (`savingSettings.whenAChangeIsWritten.theStrip`). The trail line still carries the write's own notice.
- Try Again beside the sentence for a refused change (words already in the app, `RestoreWholeCourseWording.tryAgainButton`).
- `SettingsAutosave.writeWhatWasNotKept()` serves Try Again and Put It Back: a change finished behind a write that stopped is kept and written after Put It Back. After Not Now it goes with the next change, as before.
- A folder that could not be made is forgotten once its name has left the list.
- "It happens straight away." alone in the two rename explanations.

## Left, all of it removal
- The Save row and what only it uses in `CourseSettingsView.swift` (`save`, `saveNow`, `writeSettings(only: nil)`, `saveButton`, `didJustSave`, `saveWait`, the held-back lines, `revertToFile`, `performSettingsMenuItem`), `SaveEnablement.swift`, `CourseDetailTabs.planningCommands` and `afterASave`, the two Course menu items and their situation keys.
- Every unsaved-settings notice in `SectionDetailView`, `SectionDetailVerbs`, `ScheduleDeploySheet`, `AssistSiteWork`, `SectionRuns`, `SettingsSaveNotice`, `SpecialNames`, and `UnsavedSettingsNoticeView` with its test. Lesson to keep from it: no `fixedSize` on a band's sentence.
- The four trail events: `settings save held back`, `preview started with unsaved settings`, `deploy used the saved settings`, `exclusions reverted`.
- The tests that press Save or Revert; `documentation/09` and `12`; Help (`course-settings`, `printing`, `second-curriculum`, `controls.json`, `menu-paths.json`, `outline.json`).
- HIG pages (File management, The menu bar, Feedback) were NOT read live here: the interface built was only ruled words and an existing button. Read them before the Save row and the menu items go.
- The contract no longer holds the retired keys, so these were run and are red until the removal, each on a retired key: `SaveEnablesTests` (7), `ActsUseTheSavedSettingsTests` (1), `SubjectMenuRulesTests` (2), `ExcludedItemsContractTests` (1), `PlanningTabTests` (1).

## Tests
Seen red first, then green: `testAFolderTakenOffTheListAgainIsNeverMade`, `testARefusedChangeIsWrittenByTryAgain`, `testAChangeFinishedBehindAStopIsKeptAndWritten`, `testAStillTrueSentenceStaysAndNothingIsSaidTwice`. The Try Again button itself has no window test.
