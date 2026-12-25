# A backup that could not be saved (rulings 222.2 and 223.1; packet 222-H)

**In Get Ready for the Start of the Year, in Links to Hidden Pages and in Roll Over, a backup that could not be saved is said with the one ruled message and a Try Again that works.**

"ICS3U could not be backed up, so nothing was changed." "Make sure your working folder is available and has free space, then try again." On a Mac: Cancel, Try Again. On Windows: Try Again, Cancel. Contract: `course-management.json` → `backups.stoppedByTheBackup` (`places` holds the three).

## Premise check (tree da1f58d1f)

The packet's rows, names and assumptions all hold. What moved: Mac `AssistToolRunner` 5541, 5573, 5716 are 5642, 5674, 5817; `StartOfYearPreparation` 196 is 150; Windows `AssistWorkspace` 4095, 4277 are 4099, 4281. `shared-rules.json` 28183 is 28193, and 33000 is 33013. `assist-wording.json` has no note that gives the menu `startOfYearNeedsABackup` (now line 554); the comment that did was in the two apps' code.

## The Mac

- `Models/BackupStopped.swift` holds the words. `StoppedChange.init(_ stopped: BackupStopped)` puts them in the alert 221-B built, over the sheet, which keeps its ticks or its plan.
- Get Ready: `StartOfYearPreparation.Outcome.backupStopped`, `StartOfYearSheetModel.Stage.backupStopped`. Links to Hidden Pages: `Result.backupStopped`, `Stage.backupStopped`. Roll Over: `AssistToolOutcome.backupStopped`, from both places.
- **Try Again makes the backup again.** The three hold no copy after a failure, so `copyAlreadySaved` has nothing to give.
- A reason Plantoir names itself (a picture that cannot be read, a name with a backslash) keeps its own approved sentence under the ruled title, as the contract said already and Windows does. The runner keeps the reason in `backupProblems`, by course.
- An assistant's Get Ready keeps `startOfYearNeedsABackup`: it is a different method, so who asked decides, never the words. An assistant's Re-date and Roll Over still go on without a backup on a Mac: 223-A.
- 223-A adds its endings to `BackupStopped.NotDone` and uses `backupProblems` as it is.

## Apple's guidelines, read live 2026-12-24

- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why." The title does the first two; the sentence says what to do.
- Alerts, Buttons: "Always place the default button on the trailing side of a row" and "Cancel buttons are typically on the leading side of a row". Cancel, then Try Again.
- Alerts, Buttons: "Always use “Cancel” to title a button that cancels the alert’s action."
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The alert stands over the sheet; no second sheet opens.

## What Windows owes

`BackupStopped` and `SectionVerbDialog.ShowThatTheBackupStopped` exist already: use them. All paths are under `windows-app/`.

1. **Get Ready.** `Plantoir.Core/Assist/AssistWorkspace.StartOfYear.cs` 199 to 202: the `catch` has no name. Name the error. Asked from the app (`StartOfYearAskedFrom.TheApp`), the outcome carries `BackupStopped.For(course, NotDone.NothingChanged, error, …)` in a new property beside `SaveStopped` (50), with `CopyForTryAgain` null. Asked by an assistant, the sentence of `StartOfYearNeedsABackup` stays. Tell the two apart by who asked, not by the words. The trail's `(backupFailed)` stays for both.
2. `Plantoir/Views/StartOfYearDialog.cs` 330 to 331: the comparison with the assistant's sentence goes. Show the outcome as `ShowThatTheSaveStopped` (220) does, with the row when a file is in use, Try Again and Cancel. Line 139 shows where.
3. `Plantoir.Core/Assist/StartOfYear.cs` 255 and 288: `BackupFailed` and its key go; the contract's `startOfYear.wording.backupFailed` is gone.
4. **Links to Hidden Pages.** `Plantoir.Core/Assist/AssistWorkspace.LinksChecklist.cs` 319 (and its summary, 300): throw `RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error)`. `Plantoir/Views/LinksChecklistDialog.cs` 372: pass `refusal.BackupStopped` on as `SaveStopped` is, and show it as `ShowThatTheSaveStopped` (184) does, ticks kept. `AssistWorkspace.Menu.cs` 226 `NothingWasChangedForACopy` then has no caller: remove it.
5. **Roll Over.** `Plantoir.Core/Assist/AssistWorkspace.cs` 4099 and 4281: `RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error)`. The summary at 4269 names the old key. **Trap:** Re-date beside it says `NoDatesChanged`; Roll Over is `NothingChanged`. The two stops before (4097, 4280: the record of published pages held by another program) keep their words.
6. **`RollOverStoppedAt` at those two places.** The window reads it first (`SectionVerbDialog.cs` 1749), so set, it hides this message. When `RollOverLastStep.WhatStopped` names a record or a class page the rollover would change, keep that sheet: rulings 200 and 209.7, pinned by `RollOverLastStepTests.AFileNobodyMayReadStopsItAtTheCopy` and `AClassPageNobodyMayReadIsNamedAtTheCopy`. When it names nothing, leave `RollOverStoppedAt` out and say 223.1's message.
7. `Plantoir.Tests/QuestionDialogScanTests.cs`, `DrawnBy` (269): the table has a new row, `backupStoppedAChange`; draw it by `Views/SectionVerbDialog.cs`, `private void ShowThatTheBackupStopped(`. The two new dialog methods go where 438 lists that one.
8. Tests that hold the old words: `ARefusedCopyTests.TheStartOfTheYearIsNotDoneWhenItsCopyIsRefused`; `LinksChecklistRefusedCopyTests` (`Prefix`, 29); `RollOverFromTheMenuTests.WithNoCopyNothingIsRolledOver` (242). `BackupStoppedTests` should replay `places`.

Until then these Windows tests are red against the contract: the start of the year's wording keys (`StartOfYearTests`) and `NoMessageOfTheContractsTableHasASymbol`.

Classes for the clerk: `BackupStoppedTests`, `StartOfYearTests`, `StartOfYearSheetTests`, `LinksChecklistPublishContractTests`, `LinksChecklistRefusedCopyTests`, `ARefusedCopyTests`, `RollOverFromTheMenuTests`, `RollOverLastStepTests`, `QuestionDialogScanTests`, `AlertTitleFullStopTests`. Must fail: the old sentence back at each of the four; "no dates were changed" said of Roll Over; Try Again with no backup made; a page changed before the backup; an assistant given the app's message; the ticks lost.

Mac must-fail rows: `vm-tools/guest/222-h-mustfail.json`.
