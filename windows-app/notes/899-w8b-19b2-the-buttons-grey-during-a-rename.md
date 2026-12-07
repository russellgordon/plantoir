# W8b-19b2: Save, Preview, Deploy and the assistant's Restore Section grey during a rename (#899, Windows #949)

Branch `issue/899-w8b-19b2-the-buttons-grey-during-a-rename`, stacked on 19b1 (96926483f, which already holds `origin/dev`). Tests first 3cf85ebb1; code 84d346efc.

## For PROGRESS

While a Rename folder's claim (19a1) holds a course, in every window, four buttons are disabled before the click and come back when the claim ends, each view following `CourseActivity.FolderRenameChanged` (19b1's notice) on its own `DispatcherQueue`, never a poll:

1. **Course Settings' Save**: `SettingsSaveState.Decide(configuration, accountId, renamingAFolder)` answers Save disabled; `State.Sentence` is a destination problem's sentence first (as the brief rules), else, with an unsaved change, `SpecialNames.RenameFolderUnderWayMenuReason` (`undo.wording.renameFolderUnderWayMenuReason`, pinned by key in 19b1). Shown in Save's own status line (`SaveStatus`). The menu's Save follows (`SettingsMaySave = settings?.SaveIsEnabled`). The trail's "held back" line is written only for a destination check, not for the rename. Mac: `CourseDetailView` `maySave: … && !course.isRenamingAFolder`, `CourseSettingsView` "saveWaitsForTheRename". `Save_Click`'s refusal stays as the backstop.
2. **Preview and Deploy**: new `Plantoir.Core/Models/SectionButtons.cs`, extracted from `RefreshChrome`: `GreyedReason(notReady, renaming)` (the mac's `greyedReason`: readiness first, then the rename), `Preview(...)` (running: always enabled, the mac's `previewButtonIsEnabled`), `Deploy(...)` (the mac's `deployButtonIsEnabled`, a rename counted with the copy). Reason as tooltip and `AutomationProperties.HelpText`, where #473's `notReady` already went; the build-elsewhere sentence comes after. The Section menu reads the buttons.
3. **The assistant window's Restore Section N…**: `AssistSectionRestore.WaitsForARename(courseCode, coursesDirectory)` (the mac's `waitsForARename`); `AssistWindow.RefreshRestoreButton` sets `IsEnabled`. No reason shown there, as on the mac. 19a3's click refusal stays. This closes 19a3 review 1, LOW 3 (the confirmation no longer opens first).
4. **The refresh**: `CourseSettingsView` subscribes with its Account ID listener (Loaded, let go on the real Unloaded); `SectionDetailView` in `OnLoaded`, let go in `OnUnloaded` (and so in `LetGoAsTheWindowCloses`); `AssistWindow` in its constructor, let go on `Closed`.

## Not done: the director's addition

The backup pane's and archived pane's Restore… buttons and All Backups' Restore… (the mac's `MainWindowView` 193 and 214, `AllBackupsView` 229) are NOT greyed by this piece: stopped at the budget, as the director allowed. Where they live on Windows: `MainWindow.ShowBackupPane` (`Sidebar.RestoreWaits`), the archived `EmptyState` in `ShowDetailForSelection` (no `actionEnabled` passed), and `SidebarPane`'s All Backups `restoreItem`. The mac shows no reason on any of the three.

## HIG and Microsoft lines followed (read 2026-12-06)

- Microsoft Learn, Buttons: "Make sure the purpose and state of a button are clear to the user." Followed: the standard disabled state of `Button`; never hidden.
- Microsoft Learn, Basic accessibility information: "When more explanation is required, provide that extra detail through" `AutomationProperties.HelpText`; "An accessible description provides supplemental information about a UI element". Followed: Preview's and Deploy's reason is their `HelpText`, as #473's was.
- Microsoft Learn, Tooltips: no guidance on a disabled control found; the existing tooltip surface is reused, nothing new.
- Apple HIG, Buttons and Feedback: the pages could not be read as text (JavaScript-rendered; the fetch returned the title only). Not quoted; the mac's own lines were copied instead.

## Must-fail lines

`vm-tools/guest/899-w8b-19b2-mustfail.json`, five rows, each `old` occurring once at 84d346efc (checked by script): Save left enabled during a claim; the rename asked before `notReady`; Preview disabled while running during a rename; the assistant rule ignoring the claim; the section view's subscription removed. Each goes red in `FolderRenameButtonsTests`.

## Runs

VM A, one session.

- Red, at 3cf85ebb1, `FolderRenameButtonsTests`: 8 failed of 10 (`SaveIsDisabledWithTheMenuReasonWhileAClaimHoldsAndComesBackAfter`, `TheGreyedReasonIsTheFoldersReadinessFirstThenTheRename`, `PreviewAndDeploySayTheRenameAfterNotReadyAndBeforeTheBuildElsewhere`, `PreviewStaysEnabledWhileAPreviewRunsDuringARename`, `TheAssistantsRestoreWaitsForARenameOfItsCourseOnly`, and the three `EachViewSubscribesToTheChangeNoticeAndLetsGo` rows). The two that passed check no-reason-without-a-change and the destination problem's order, which held before.
- Green, at 84d346efc: app build succeeded (`774-app-build.ps1`); the 12 named classes 207 passed of 207.

## For the director

Parked: Mac order differs from the brief's: the mac's `CourseSettingsView` says the rename BEFORE the destination's "held back" sentence (only a save refusal comes first); this piece follows the brief (destination first). A teacher reaches it by moving the destination to a missing folder, leaving it unsaved, and renaming a folder in another window.

## Self-check

1. One invariant; nothing out of scope touched (no menu, spinner, contract, ledger row or UI class).
2. Each button copies its mac line, named above.
3. The reason by key (`SpecialNames.RenameFolderUnderWayMenuReason`); one function per button (`SettingsSaveState.Decide`, `SectionButtons.Preview`, `SectionButtons.Deploy`, `AssistSectionRestore.WaitsForARename`).
4. Standard disabled state, visible; reason where the button already says why (Save's status line; Preview/Deploy tooltip and `HelpText`); no invisible control, no confirmation.
5. The refresh follows `FolderRenameChanged`; no poll; each subscription let go.
6. The tests-first commit 3cf85ebb1 compiles (it ran); red 8 of 10, named above.
7. Every must-fail row's `old` occurs exactly once at 84d346efc.
8. 19a3 review 1, LOW 3: done.
9. No run left going; VM A's lock was mine and is released; VM A parked.
