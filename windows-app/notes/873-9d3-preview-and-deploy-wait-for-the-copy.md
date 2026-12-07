# 873-9d3: while this app saves a copy of a course, that course's Preview and Deploy are greyed and every way in waits, as the mac does (Russell's rulings 6 and 7), 2026-12-07

Branch `issue/873-9d3-preview-and-deploy-wait-for-the-copy`, stacked on `origin/issue/873-9d2-one-lease-file-held-while-any-holder-holds` at a9ed21872. Tests first: 4eab04bf1 (built and run red in VM A before it was pushed). Product: 2d11da084, then the head named in the hand-back (these notes). No `contracts/` change, no mac change.

## Built

- `SectionButtons.Preview` and `Deploy` take `copying`: Preview disabled while copying unless a preview runs (Stop Preview stays live); Deploy disabled while copying. `Tip` and `HelpText` are not touched by it (ruling 7: no reason is added; `GreyedReason` unchanged).
- `SectionDetailView.CourseIsBeingCopied` (579): the one fact, 9d1's mark `SidebarPane.IsZipping(folder, code)` for this section's course only. `RefreshChrome` passes it to both buttons (621). The Section menu's Preview, Preview at Last Viewed and Deploy… (and Ctrl+Shift+P, Ctrl+Shift+D) read the buttons (`PreviewButtonIsEnabled`, `DeployButtonIsEnabled`), and Rebuild Preview follows `PreviewButtonEnabled`, so nothing else changed there.
- The redraw: the view subscribes to 9d1's `SidebarPane.CopyMarkChanged` on Loaded (386 to 387) and lets go on Unloaded (427), as it does `FolderRenameChanged`; `OnCopyMarkChanged` (569) re-applies `RefreshChrome` on the view's own thread. It raises nothing else (9d1 already raises `ApplyMenuEnablement` at both ends).
- Every way in, each before anything is stopped:
  - `PressPreviewAsync` (1981): after the Stop Preview line, returns saying nothing.
  - `DeployAsync` (2937): after `DeployIsUnderWay`, before the rename refusal: "Cannot Deploy Yet" with `AssistWording.CourseIsBeingCopied(code)`, returned as the outcome.
  - `StartDeployForAutomationAsync` (1835 to 1843): the assistant's deploy hands back `AssistWording.CourseIsBeingCopied(code)`, no dialog; `DeployWillBeRefused` (2699) now says true while copying, so the assistant's runner neither asks about later classes nor stops the preview first (the mac's `deployWillBeRefused`).
  - `RunTheAutomatedStart` (1667) and `RebuildPreviewAsync` (1775): `AssistWording.CourseIsBeingCopied(code)` handed back, no dialog, before the rename refusal and before any stop.
- Another program's `Copying` lease keeps its existing refusal (`AnotherProgramStandsInTheWay`); not read by the buttons (the mac's `isBeingCopied` reads this program's own mark only, `contracts/file-formats.json` 1617).

## Mac places copied (origin/dev 953673769)

- `WorkspaceModel.swift` 2446 to 2451 `isBeingCopied` → `SectionDetailView.CourseIsBeingCopied` (`SidebarPane.IsZipping`).
- `SectionDetailView.swift` 405 to 411 `previewButtonIsEnabled` → `SectionButtons.Preview` (`running` first, then `!copying`).
- `SectionDetailView.swift` 415 to 428, 578 to 589 (588) `deployButtonIsEnabled`/`deployIsAvailable` → `SectionButtons.Deploy` (`!copying`).
- `SectionDetailView.swift` 866, 894 (`.disabled`) → `RefreshChrome`'s `IsEnabled` from the two looks.
- `SectionDetailView.swift` 867, 895 to 900, `greyedReason` 519 to 535, `deployHelp` 497 to 513 (a copy adds no reason) → `Tip`/`HelpText` unchanged; `GreyedReason` unchanged.
- `SectionDetailView.swift` 945 to 959, `SubjectMenuRules.swift` 364 to 368, `SubjectMenus.swift` 400 to 409, 423 to 425, 444 to 452, `SectionDetailVerbs.swift` 99, 109 → the menu reads the buttons (`MainWindow.Menus.cs` `PreviewButtonEnabled`/`DeployButtonEnabled`), no change.
- `SectionDetailView.swift` 2009, 2020 to 2025 (the menu asks again) → `PressPreview`/`PressDeploy` read the buttons, no change.
- `SectionDetailView.swift` 2462 to 2464 → `PressPreviewAsync` 1981.
- `SectionDetailView.swift` 2897, 2977 to 2980, alert 1125 → `DeployAsync` 2937.
- `SectionDetailVerbs.swift` 569 `deployWillBeRefused` → `DeployWillBeRefused` 2699.
- `AssistSiteWork.swift` 155 (rebuild) → `RebuildPreviewAsync` 1775; 271 (deploy) → `StartDeployForAutomationAsync` 1841; `AssistToolRunner.swift` 2794 → `RunTheAutomatedStart` 1667. The menu's Rebuild Preview keeps `CourseIsBeingCopiedFromTheMenu` (`AssistToolRunner.cs` 268 to 272), untouched.

## Red lines (tests first, 4eab04bf1, VM A)

`CopyGreysPreviewAndDeployTests` 7 of 9 failed: `CopyingGreysPreviewAndDeployWithTheOrdinaryTips`, `RefreshChromePassesTheOneCopyFactToBothButtons`, `TheViewHearsTheCopyMarkAndLetsGoOfIt`, `PreviewsPressReturnsSayingNothingAfterTheStopLine`, `DeploySaysCannotDeployYetWithTheCopySentenceBeforeTheRename`, and both rows of `TheAssistantsPreviewAndRebuildAnswerTheCopyWithNoDialogBeforeAnythingIsStopped`. Green at the stub, as expected: `ARunningPreviewStaysLiveAsStopPreviewWhileCopying`, `NotCopyingChangesNothing`.

The UI test `WholeCourseRestoreUiTests.WhileTheArchiveIsMadeTheCoursesPreviewAndDeployAreGreyedAndAnotherCoursesAreNot` was not seen red, and cannot be: the whole-course restore holds the course's `Building` lease for its whole run (`CourseRestorer.cs` 311), so `IsBuildingElsewhere` already greys both buttons during its archive (with the "being built" tip). It guards the look (greyed for the course, enabled for another course, enabled after) but cannot tell the copy fact from the lease; the unit pins are what turn red. No test seam holds Back Up Now or the one-section restore, where the copy fact alone greys.

## Runs

VM A, once each, at 2d11da084 (both builds: the UI run builds the app, the unit runs the tests): UI WholeCourseRestoreUiTests 6/6 (the new test included). Unit: CopyGreysPreviewAndDeployTests 9/9, FolderRenameButtonsTests 18/18, FolderRenameRefusalTests 25/25, PreviewStartRecordTests 19/19, SubjectMenusContractTests 3/3, RestoreWholeCourseContractTests 126/126, NamedGapLedgerTests 8/8, UndoWriterScanTests 5/5, UndoOpKindsContractTests 78/78. 291 of 291.

## Must-fail lines

`vm-tools/guest/873-9d3-mustfail.json`, five rows, ASCII, each `old` once at the head. Not run by the writer.

1. `SectionButtons.Preview` ignores `copying`: `CopyGreysPreviewAndDeployTests.CopyingGreysPreviewAndDeployWithTheOrdinaryTips`.
2. `SectionButtons.Deploy` ignores `copying`: the same test, at its Deploy assertion.
3. `RefreshChrome` passes `false`: `RefreshChromePassesTheOneCopyFactToBothButtons` (a unit pin, not the UI row: see above, the UI test cannot see it).
4. The subscription to `CopyMarkChanged` removed: `TheViewHearsTheCopyMarkAndLetsGoOfIt` (the UI test's released check reselects the section after the restore, so it cannot see this either).
5. `DeployAsync`'s copy refusal removed: `DeploySaysCannotDeployYetWithTheCopySentenceBeforeTheRename`.

## For documentation 12

While this app saves a copy of a course (Back Up Now, or a restore's archive), every section of that course has Preview and Deploy greyed, in the toolbar and the Section menu, with their ordinary tooltips; a running preview can still be stopped.
A press that gets through does what the mac's does: Preview does nothing, Deploy says "Cannot Deploy Yet" with the copy sentence, and the assistant's preview, rebuild and deploy hand that sentence back with no dialog; both come back in every open window when the copy is saved, by the copy mark's event.

## Parked

- The "released without a click elsewhere" check in the UI test is not reachable through the whole-course restore: the restore selects the course row when it ends. Proving the redraw on screen needs a held Back Up Now or one-section restore (a new Debug seam). Build one?

## Self-check

1. One invariant; nothing on screen the mac does not show at the same moment; no words added (the copy sentence and "Cannot Deploy Yet" already existed); tooltips unchanged (ruling 7).
2. One copy fact (`IsZipping`, 9d1's mark, read through `CourseIsBeingCopied`) and one event (`CopyMarkChanged`); for this section's course only; Stop Preview stays live.
3. Every way in answers as the mac's does, before anything is stopped; the assistant's deploy skips the later-classes question and keeps the preview.
4. Tests-first commit compiled and ran red in VM A; red tests named; must-fail `old`s ASCII and once each; no timed wait (an event).
5. No run left going; only VM A's lock, named for this piece, taken and given back; VM parked.
