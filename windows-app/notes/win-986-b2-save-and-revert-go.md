# Windows #986 b2: Save and Revert go

Started 02:01 on 2026-12-23; hard stop 03:31. Branch `issue/986-b-save-and-revert-go-win`, on the Windows 986-a head with the Mac's `issue/986-b-save-and-revert-go` (e9b1562ca) merged in. The Mac decided every case.

## Built
- Core: `SettingsStrip` (the strip as facts); in `SettingsAutosave`, `HasSomethingToTryAgain`, `WriteWhatWasNotWritten` and the outcome `LeftAsItStopped` (Not Now), after which what waited is kept for Try Again; `ScheduledRun.AfterAWrite` gives facts where `WhatASaveSays` gave sentences.
- The page: the strip and the row with Try Again are two rows; alerts and rows go to the course's page on screen (`CourseSettingsOnScreen`, the same helper, in the same place, as in `issue/986-e-deploy-folder-win`).
- Off the window's thread: the deploys set for later and the app's settings file, and the other windows' copies (`RereadIfNothingUnsavedAsync`). Another window's page is drawn again when its copy was read.
- Must-fail row 4 of 986-a now has a test that sees it: each write is handed its own setting alone.

## Removed
- Save, Revert, Ctrl+S, both menu items, `SettingsSaveState`, the unsaved-settings sentences and the bar that showed them, four trail events, `PlanningTab.AfterASave`, the Revert count.
- Kept: `saveCourseSettings`, the Undo step's key and name.
- `CourseConfiguration.SaveCourseSettings` is now called by tests only (it builds their steps).

## Tests deleted, each about a removed control or notice
- `CourseSettingsSaveTests.ADestinationProblemHoldsSaveBackOnlyWhenTheEditMovesWhereTheCoursePublishes`; the rest of that class is `CourseSettingsShapesTests`, on the Mac's golden shapes.
- `FolderRenameButtonsTests`: `SaveIsDisabledWithTheMenuReasonWhileAClaimHoldsAndComesBackAfter`, `WithNoUnsavedChangeSaveSaysNoReasonDuringARename`, `TheRenameReasonComesBeforeADestinationProblemsSentence`.
- `ActsUseTheSavedSettingsTests.TheTrailLineNamesKindsNeverPaths`, `PlanningTabTests.EverySaveOnPlanningCaseHolds`, `CourseSettingsHeldFileTests.ARevertOnAHeldFileSaysNothingWasRevertedAndWhy`.
- `CourseSettingsSaveUiTests`, the whole class.

## Left
- `PublishingChoiceView` still looks at the deploy folder on the window's thread on this branch; `issue/986-e-deploy-folder-win` moves it off.
- The Preview button greys at the press that finds no preview, not the moment the last one stops: Windows has no notice for a preview ending.

## Proof (VM B, 2026-12-23)
- Red: `5345a68ce`, 11 of 52 failed, each by an assertion. Green: `8f31d1da0`, 483 passed, 1 skipped, over the piece's own classes.
- Window tests: 10 different ones passed, over `8f31d1da0` and `432aa11d0` (only two window-test files differ between them). In the first run two rename ones failed: the name's field had the keyboard, so the page rightly held the change; they now press Return.
- The must-fail rows (`vm-tools/guest/win-986-b2-mustfail.json`, 14) have not been run.

## Set aside
- A write that fails after the teacher has gone to a section shows no alert; the trail has the line, and the course's page tries again when next opened.
- Going back to a page after Not Now tries what waited again, as on the Mac.
