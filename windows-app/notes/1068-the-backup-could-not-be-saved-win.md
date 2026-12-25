# A backup that could not be saved: the Windows half (rulings 222.2 and 223.1; packet 222-H)

**On a PC, in Get Ready, in Links to Hidden Pages and in Roll Over, a backup that could not be saved is said with the one ruled message and a Try Again that works.** Written 2026-12-24 on the tree's 470044627 (contract and Mac half). No machine: written, not built.

## Premise check

All eight places were as the Mac's note says; lines had moved (`AssistWorkspace.cs` 4125 and 4307, `StartOfYearDialog.cs` 333, `QuestionDialogScanTests` `DrawnBy`). Nothing that joined tonight had done any of it.

## The eight items

1. Get Ready: the error is named. The app's outcome carries `StartOfYearOutcome.BackupStopped`; an assistant keeps `StartOfYearNeedsABackup`. Told apart by `from`.
2. `StartOfYearDialog.ShowThatTheBackupStopped`, in the sheet that is up. The comparison with the assistant's sentence is gone.
3. `StartOfYearWording.BackupFailed` and its key are gone.
4. Links to Hidden Pages: `RefusalForACopyThatStopped`, shown by `LinksChecklistDialog.ShowThatTheBackupStopped`, ticks kept. `NothingWasChangedForACopy` is gone.
5. Roll Over, both places: `NothingChanged`. The published-pages record keeps its words at both.
6. `RollOverStoppedAt` stays set when a record or a class page is named, and the refusal's text under it is the new message (the review's point 4). Naming nothing, it is null and the window shows the message.
7. `QuestionDialogScanTests`: `backupStoppedAChange`, the two new methods, eight drawings that report a problem.
8. The tests that held the old words say the new ones; `BackupStoppedTests.EachPlaceSaysTheRuledMessage` replays `places`.

## Try Again

- No failed copy is remembered (`MenuCopy` forgets first; `CopyForTryAgain` is null), so each Try Again saves one.
- Get Ready plans again first; a changed section shows its list as it stands now. That dialog waits its turn (`showInTurn`, `DialogGate.ShowInTurnAsync`); it could be lost before. The message itself opens no dialog.
- In Get Ready, a working folder still away at Try Again keeps the same message up, and one gone at the first Go says it (the review's MEDIUM: either ended Plantoir).
- Roll Over's goes through its own Try Again (#958), so a website or a domain changed meanwhile shows its step. This holds for a page that could not be saved too.

## Red against the contract, green by this change

`StartOfYearTests` (the wording keys) and `QuestionDialogScanTests.NoMessageOfTheContractsTableHasASymbol`.

Also red on the tree since B2c, by reading, and put right here: `SubjectMenuLayoutTests.TheFinishedGetReadySheetHasNoUndoButton` found `SecondaryButtonText = ""`, which takes a button away. It now refuses only a button given a name.

## Microsoft's guidance, read live 2026-12-24

Dialog controls (learn.microsoft.com/windows/apps/develop/ui/controls/dialogs-and-flyouts/dialogs):

- General guidelines: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Try Again, then Cancel.
- General guidelines: "Clearly identify the issue or the user's objective in the first line of the dialog's text."
- Show the dialog: "There can only be one ContentDialog open per window at a time." So the sheet that is up says it.

## Owed

`vm-tools/guest/222-h-win-proof.json` (31 classes, two window classes, 17 must-fail rows; row 15 is a window row). An assistant's Roll Over still says "no dates were changed": 223-A's line.

## Set aside

- None.
