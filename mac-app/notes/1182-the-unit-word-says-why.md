# The word for a unit says why it was not changed (rulings 225.2, 225.3 and the Mac half of 224.3; packet 225-A, #1182)

**Invariant: on a Mac, a rename of the word for a unit that changed nothing says which of three things stopped it (the backup, a full disk, the folder), over the Rename dialog, and Cancel leaves that dialog there with the word typed.**

| What stopped it | Title | Text |
|---|---|---|
| The disk is full, at the backup, the Undo list or a page | Nothing was renamed, because this Mac’s disk is full. | Make some room, then choose Try Again. |
| The backup, for any other reason | ICS3U could not be backed up, so nothing was renamed. | Make sure your working folder is available and has free space, then try again. |
| A place could not be written to | Nothing was renamed, because the working folder could not be written to. | Check that it is available, then try again. |

Buttons: Cancel, Try Again. Only "nothing was renamed" after a backup is new; it is ruled in 225.2.

## Premise check (tree 11d788380)

- The backup was caught in the sheet and said as the red line (`UnitWordRenameSheet.swift`, 285 to 293).
- A full disk at the list or a page said that the folder could not be written to (`UnitWordRenamer.swift`, 318 to 322).
- Cancel closed the sheet too (`UnitWordRenameSheet.swift`, 171).
- Already there, and used as it was: `StoppedChange` takes a `BackupStopped`; the alert is one for five sheets; Try Again calls `performRename`, which makes the backup afresh.

## The code

- `UnitWordRenamer.whyNothingWasRenamed` decides from the error, never its words. The Undo list says only that it could not take the step, so the step itself is asked (`theListHadNoRoom`). The answer goes to the sheet as data, `UnitWordRenameProblem.nothingRenamedBecause`.
- `StoppedChange.unitWordNotRenamed(course:backupStoppedBy:)` asks about a full disk first, then says the backup's own message. A picture that cannot be read keeps the sentence that names it.
- `leave:` does nothing in this sheet alone. The other sheets still close on Cancel.
- Not touched: a rename left part way (its line, and the course looked over again), the refusals under the box, the busy lines, the sheet's paragraphs (225-B).

## What Windows owes (225-C), from the contract commit 50f75595c

- `course-management.json`, `backups.stoppedByTheBackup`: the place `renameUnitWord` and the ending `nothingRenamed`.
- `shared-rules.json`, `renameUnitWord.problems`: the case `theBackup` with `diskIsFull` false, which says `stoppedByTheBackup`; and the front page as “index” in `aPageInUse.cases`.
- `problemMessages`, row `unitWordNotRenamed`, now names all of `problems`. Its id is the same, so Windows' table needs no change.

## Apple's guidelines, read live 2026-12-24

- Alerts: "As much as possible, describe what happened, the context in which it happened, and why." So there are three messages, not one.
- Alerts, Buttons: "Always use “Cancel” to title a button that cancels the alert’s action." It cancels the message, not the renaming.
- Sheets, Best practices: "If necessary, you can display the first sheet again after people dismiss the second one."
- Writing, Best practices: "display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it."

## Tests

`UndoUnitWordRenameStepTests` runs the contract's six Mac cases; the full Undo list is a small disk image really filled. `StoppedChangeAlertTests.testCancelGoesBackToTheRenameSheetWithItsWord` uses the real sheet and real keys. Must-fail rows: `vm-tools/guest/225-a-mustfail.json`.
