# No change without its backup (rulings 223.2 and 224.G4; packet 223-A)

**On a Mac, Publish Pages, Hide Pages, Re-date Classes, Make Room, Add Class, Duplicate and an assistant's curriculum mentions change nothing when the backup saved first could not be made, and say so.** An assistant's Roll Over stops too; the menu's did already.

The titles, "ICS3U could not be backed up, so …":

| Change | Ending |
|---|---|
| Publish Pages, Hide Pages, Publish Class for a Date, an assistant's Roll Over | nothing was changed |
| Re-date Classes | no dates were changed |
| Make Room | nothing was moved |
| Add Class | no pages were created |
| Duplicate, from the menu and from an assistant | nothing was copied |
| Curriculum mentions (an assistant only) | the page was not changed |

Under each: "Make sure your working folder is available and has free space, then try again." From the menu, Cancel and Try Again, in 222-H's alert over the sheet. An assistant reads the same two sentences. No new words.

## Premise check (tree 470044627)

The packet's assumptions hold, but for one. Every caller went on after a failed backup; the menu's Duplicate threw the answer away.

- **Try Again on a class added at once would only have closed the sheet.** The packet did not know it: `SectionDetailView.tryAgain` tried again with no plan only after a save that stopped. A class added as the next one, or in a new unit, has no plan. It now goes by whether there is a plan (`SectionVerbSheetModel.hasNoPlanToTryAgain`).
- Publish Class for a Date uses the same code as Publish Pages, so it stops too.

## The code

- `AssistToolRunner.refusedWithoutABackup` is the one refusal; it replaces `menuRolloverRefusedWithoutACopy`. Each caller stops straight after the backup fails, before the plan is worked out again, the preview is stopped or a page is touched.
- `BackupStopped.NotDone` has the contract's six endings.
- A backup made earlier in the same conversation, or by the attempt that Try Again repeats, still counts: neither is a failure. After a failed backup, Try Again makes one afresh.
- Not touched: class dates and How I Teach from an assistant (224-E).

## Apple's guidelines, read live 2026-12-24

- Feedback, Best practices: "Show people when a command can’t be carried out and help them understand why."
- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why."
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack. Cancel buttons are typically on the leading side of a row or at the bottom of a stack."
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The alert stands over the sheet; no second sheet opens.

## What Windows owes

Contract: `course-management.json` → `backups.stoppedByTheBackup.places` has nine more rows. Windows stops for all of them already, with these endings, except:

1. **An assistant's Roll Over** says "no dates were changed" (`windows-app/Plantoir.Core/Assist/AssistWorkspace.cs`, `ApplyReDate`, the last `throw` of the backup's `catch`). It should be `NotDone.NothingChanged` when `isARollover`. It sits beside 222-H's item 5.
2. `BackupStoppedTests` should replay `places`, leaving out the row whose `appliesOn` is the Mac alone. Until item 1 is in, `rollOverFromAnAssistant` is red there.

## For the owner

- Follow-up 6 of ruling 224's work file is still open: an assistant duplicating a class on a PC says "so nothing was moved". The contract's row for it is the Mac's alone until he answers.

## Set aside

- At Deploy's question about later classes, unticked classes are hidden first. If that backup fails, nothing is hidden or deployed, and the sheet says the two sentences itself, with one button and no Try Again. A page that could not be saved is said the same way there today.
- An assistant's Roll Over where every date is right already saves no backup at all, so there is none to fail.
- The record of which website a section deploys to cannot be read (its permissions were changed): the backup cannot hold it, so an assistant's Roll Over now stops at the backup, as the menu's did. The advice, free space, is then not the cause. "I could not read the file that records which website…" is still said when the conversation has its backup already.
- A teacher deletes the conversation's backup while the chat is open: later changes in it still count that backup.

## Tests

`NoChangeWithoutItsBackupTests` (17 ways of asking for the changes; each stopped, then made), `BackupStoppedTests`, `StoppedChangeAlertTests.testAddClassKeepsItsChoiceWhenTheBackupStopsIt`. 222-H's review, low 1: Roll Over's Try Again is now tested as the app does it.

On the second Mac: red before the code (all 17 ways), then at e6a2d857c every class that makes one of these changes, 1142 tests, 0 failures.

Must-fail rows: `vm-tools/guest/223-a-mustfail.json`, 17, not run. Rows 3 and 4 of `222-h-mustfail.json` name code that is gone; rows 17 and 9 here stand in for them.
