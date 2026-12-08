# #873 review R-b fixes (Windows)

Branch `issue/873-R-b-fixes` from `origin/issue/873-R10w-another-computer-check-again` (c37d336fd). Review: `vm-tools/briefs/2026-12-08-873-R-b-review.md`.

## What changed, per finding

- M1: `WholeCourseRestoreUiTests.TheSetAsideAlertHasOkTheDefaultAndShowInFileExplorer` and `ShowInFileExplorerRevealsTheSetAsideFolder` are `[UiFact]`.
- M2: `RestoreSettleTests.ASecondReadingThatSaysSomethingNewAddsToWhatTheFirstKept`: a swapping record settled at the first reading (didNotFinish), then a set-aside staging folder made, then a second reading; the take holds both sentences and the one folder. 9c's must-fail row 1 now breaks `Keep` after its guard (`_settledHere.Clear()` before the add) and names this test.
- M3: the ledger hold for `safetyCopyBlockedByAnOpenFileAssistant` is owed by #1069 (open, v2.0.0), not #873. Nothing else changed in the ledger. The contract's "Windows says these" clause is left for the director (no `contracts/` change by a Windows writer).
- L1: `RestoreSettleTests.ReloadComposesTheReadingAsTheUnitRowsDo` (source) pins `WorkspaceViewModel.Reload`'s composition to the test copy `ReadAsReloadDoes`; noted in 9c's notes.
- L2: after File > Reload Courses, `ARestoreThatDidNotFinishIsSaidOnceWhenPlantoirOpensTheFolder` opens Course > Rename (a later act through the same queue), checks that the dialog that opens is that question and not the alert, closes it, and only then checks that no dialog is open.
- L3: by-hand rows for the clerk written into 9c's notes (set-aside folder joining an alert on screen; another computer's restore joining one).
- L4: not fixed; review question 1, parked below.
- Known red `MenuSectionRestoreClickTests` 262: the scan reads `ShowWhenTheSlotIsFree`'s body and `TheSlotIsFree`'s, as the review gave it.

## Russell's ruling: two set-aside folders shown together

- `UnfinishedRestoreAlert.RevealGroups(folders)` (Core): more than one folder, all in one parent (compared without case) gives one group of all, in the order kept; otherwise one group per folder (today's behaviour).
- `SidebarPane.RevealSetAsideFolders`: a group of more than one goes to `FolderActions.ShowTogetherInFileExplorer` (one window, all selected, `SHOpenFolderAndSelectItems` with `SHParseDisplayName` and `ILFindLastID`); a group of one to `FolderActions.ShowInFileExplorer` as before. If the shell refuses, each is shown alone, as before.
- The DEBUG seam records the together case as one line, `reveal together`, a tab, the folders joined by tabs; no test opens Explorer.
- Tests: `RestoreSettleTests.TwoSetAsideFoldersOfOneCourseAreShownTogetherInOneWindow`, `SetAsideFoldersInDifferentParentsAreEachShownAlone`, `OneSetAsideFolderIsShownAlone`, `ShowInFileExplorerShowsAGroupTogetherAndOneAlone` (source); UI (VM only, `[UiFact]`): `WholeCourseRestoreUiTests.ShowInFileExplorerShowsTwoSetAsideFoldersTogetherInOneWindow`.

## Must-fail rows: `vm-tools/guest/873-R-b-mustfail.json`

1. Grouping off (`Count > 99`): `TwoSetAsideFoldersOfOneCourseAreShownTogetherInOneWindow` red (and the UI row).
2. Parents not compared: `SetAsideFoldersInDifferentParentsAreEachShownAlone` red.
3. The view drops the together call: `ShowInFileExplorerShowsAGroupTogetherAndOneAlone` red (and the UI row).
4. Reload keeps no folders (two-argument `Keep`): `ReloadComposesTheReadingAsTheUnitRowsDo` red.

Plus 9c's row 1, rewritten (M2). R3w's row 1 still applies (its line is kept as it was).

## Runs

VM B, `vm-tools/guest/873-R-b-classes.ps1`, once per commit.

- Tests first 6b08b31ca: unit and UI test projects built; the app build stopped on the Visual C++ runtime (#965), before compiling, at both commits until `refetch-runtime.ps1` was run in the VM. RED as expected: `RestoreSettleTests.TwoSetAsideFoldersOfOneCourseAreShownTogetherInOneWindow` (80 of 81); `RestoreWholeCourseContractTests` 135 of 135, `NamedGapLedgerTests` 8 of 8, `MenuSectionRestoreClickTests` 11 of 11 (the known red row now green).
- Head 76868b9aa, after the refetch: app Debug and Release build 0, UI test build 0. `RestoreWholeCourseContractTests` 135 of 135, `RestoreSettleTests` 81 of 81, `NamedGapLedgerTests` 8 of 8, `MenuSectionRestoreClickTests` 11 of 11.
- UI rows (`WholeCourseRestoreUiTests`, including the new together row and the L2 change) not run by the writer: VM-only, for the clerk.

## Parked (one line each, not built)

- Three or more set-aside folders where only some share a parent: today each is shown alone (the together window only when ALL share one parent). Should the ones that share a parent be grouped and the rest shown alone?
- Review question 1 (L4): a second unfinished restore found while the "A restore did not finish" message is just opening is shown as its own message straight after the first, not added to it. All right?
