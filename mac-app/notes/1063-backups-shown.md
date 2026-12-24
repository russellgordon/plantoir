# #1063 and #1145: what a teacher is shown about backups (Mac half and contract)

- Started 21:35 on 2026-12-23, on `issue/1145-keep-five-holds`, with `origin/dev` 83fd02fd9 merged in.
- Rulings 192, 194 and 200; words from `2026-12-23-page8-FACTS.md` section A and `2026-12-23-page9-FACTS.md` parts three and four.
- HIG read live 2026-12-23. Lists and tables: "Keep item text succinct so row content is comfortable to read." Buttons: "Append a trailing ellipsis to the title when a push button opens another window, view, or app."; "consider starting the label with a verb".

## What was there already

- Lows C1 and C2 of the #1063 review: done in cc61d925a (contract `neverRemoved`; `BackupSpaceHoldsTests.testTheAssistantsRestoreHoldsItsBackupWhenTheWindowCloses`, "not held from the press").
- Page eight decision 4 (pictures held as Delete Backup holds them): `BackupSpaceHoldsTests.testARemovedBackupsPicturesAreHeldAsDeleteBackupHoldsThem`.

## What was built

- Page eight decision 2, Help's sentence; decision 5, the activity record's line, written only by a pass that would have moved a backup.
- One backup's pane as three rows (`BackupItem.paneRows`), All Backups' Kept column with no paragraph, Show All Backups… in Settings > Backups, the one-sentence warning.
- Help's table list has a Kept line made only of the column's own accepted words.
- `WorkspaceModel.readTheBackupsAgain` no longer names `BackupSpace`: `NoBackupShowsASizeTests` was red on this branch before this work.
- Tests seen red first with stubs in place of the product code, then green. Must-fail rows: `vm-tools/guest/mac-1063-shown-mustfail.json`, 8, not run. Row 16 of `mac-3k-3-mustfail.json` followed #1145's change.
- Looked at in a scratch build with its own state folder: the pane (the assistant's, the teacher's), All Backups, Settings > Backups over the limit and with no backups (grey), the button pressed, and the one alert.

## The five sentences found untrue

1 to 3 are gone (rows and the column replace them); 4 is Help's accepted sentence; 5 is the accepted warning. None is left.

## When #1002 f merges

`FactsQuestionFacts` there draws the colon after each label, so the pane gets it too. `RestoreWholeCourseWording.confirmRows` builds the same first two rows: let one read the other.

## What Windows must copy

Contract: `course-management.json` > `backups.howLongItStays` (new), `backups.spaceLimit.pane.over` and `.showAllBackups`, the four `kept` values of `zipNames.cases` (red there until copied, through `KeptDescriptionFor`); `shared-rules.json` > the trail line `backups moved to the Trash for space`.

1. `MainWindow.xaml.cs` `ShowBackupPane`: the three rows in place of its paragraph.
2. `SidebarPane.ShowAllBackups`: a Kept column with the short values, and no sentence under the table.
3. `KeptDescriptionFor`: the full values; a short twin for the column.
4. With Windows' half of #1063, not begun: the Backups pane's warning, and Show All Backups… opening the All Backups window for the folder counted, grey with no folder open or no backups.
5. The pass's "could not tell" line, saying Recycle Bin, only when something would otherwise have moved.
