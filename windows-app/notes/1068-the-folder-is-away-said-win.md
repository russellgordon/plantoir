# A command chosen while the working folder is away: said (#1068, ruling 225.5)

**Invariant:** when the working folder, or a folder the course needs, is away and a command could not be greyed beforehand, Windows says what the Mac now says, by the same contract keys, and does nothing else.

Written on the Mac, **not built and no test run**. Built against the Mac half at `391785f2a` (`issue/1068-the-folder-is-away-said`), with the Windows greying at `d271a40e1` merged in. The rule is `contracts/shared-rules.json` → `aCommandWhileTheFolderIsAway`.

## Premise, checked in the code

- The greying (225-E) is at the base. No command asked the disk when it was pressed.
- `LastWorkingFolder.WhyItCannotBeReopened` already tells a drive that is not connected from a folder that is gone.
- An empty folder made untrue sentences: `ChoosePages` turned a failed read into "no hidden pages", Get Ready's error was thrown away, Dismiss took the line away unanswered.

## What it does

- One door, `WorkingFolderDoor` (Core), one for each window (`MainWindow.TheFolderIsAway.cs`). It asks the disk off the window's thread, says the message, and on Try Again asks again.
- Asked by the menu bar and its keys (`Invoke`), row menus (`Selecting`), and each button that needs the folder. Preview, Back Up Now and what needs no folder never ask.
- The message goes through `DialogGate.ShowInTurnAsync`, and the command goes on after `WhenFreeAsync`, once the message has left the window (the Mac review's M2). That holds for Rebuild Preview too. Windows has no Undo Last Change item in the Section menu; Edit ▸ Undo goes the same way.
- When the folder goes under a command: an empty list, no class dates, no first class, a plan, or a write that changed nothing asks again before anything is said of the course. In the Section menu's open dialog it is a step of that dialog, and Try Again keeps what was chosen.
- Deploy (M1): it stops when the hide of the unticked classes was stopped by the folder, by the backup or by the saving. Read then, an empty folder shows no class, so reading the pages again cannot tell.
- Edit ▸ Undo and Redo ask only when nothing moved (L1), and judge the step again before Try Again moves it (L2).
- Dismiss and Review… leave the hidden pages' line in place while the folder is away.
- A backup, whole or small, looks for the course before it makes any folder. It used to make a folder that was moved anew, empty.

## The fix round, 2026-12-25

Findings W1 to W8 of `vm-tools/briefs/2026-12-25-review-225-f.md`; the Mac's fix round (`372d98920`) is merged in. Written, not built.

- **W1.** Deploy keeps the ticked classes only once it goes ahead, as the Mac does. Kept before the hide, their record made the moved folder anew, empty, and the deploy went on. With every class ticked nothing is hidden, so the folder is asked for by itself. The record's Undo step now comes after the hide's, so Edit ▸ Undo offers "Undo Keep Later Classes" first.
- **W2.** Get Ready and Pages Hidden from Students ask again at their last button, before the copy, and say it in the dialog that is up. Try Again there uses the copy an earlier press saved.
- **W3.** Undo and Redo ask for the folder only when the item could be chosen.
- **W4.** A backup or a page that could not be saved at Deploy has its own message with Try Again and Cancel (`HideStoppedAtDeployDialog`, which ruling 225.10's half had already; the two were one dialog twice, and the join kept one, with one loop, `ClassesDatedLater.HideUntilAnswered`, that also asks for the folder), in place of a sentence with Done.
- **W6** stays as it is: known and small.
- **Found by the window tests in a virtual machine:** the Edit menu read the folder's Undo list whenever the window came to the front, and `UndoLists.ForWorkingFolder` made `courses\.internal\folder-id` for it, so a moved folder stood there again, empty, and nothing was said. It now makes nothing in a folder that is not there. The Mac reads with `existingJournal`, which never makes one.

## Guidance, read live 2026-12-25

- Microsoft, Dialog controls: "There can only be one ContentDialog open per window at a time." "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." "All dialogs should contain at least one safe action button to close the dialog."
- Microsoft, Writing style, Error messages: "telling the user what went wrong to the best of your ability, by telling them what will happen next, and by providing a realistic solution they can accomplish."

## Set aside, not built

- A working folder in the Recycle Bin: it says "It can’t be found." (for the owner, in the Mac half's review).
- A folder that may not be read: the command goes on and says its own sentence.
- An empty folder of the same name in its place.
- New Course, Copy a Page, Schedule Deploy, Class Dates and the unit word's Rename, once their dialog is open, keep their own failure message.
- The hidden pages' line can go by itself when a folder was moved, not when a drive is away.
- Other writers that make missing folders, an Undo step among them, could make a gone folder anew in the moment after the door is asked.

## What to prove

`vm-tools/guest/225-g-win-proof.json`: `CommandWhileTheFolderIsAwayTests`, the scans whose lines changed, and in a virtual machine `FolderMovedAwayUiTests` (four presses, on a drive letter of its own). 26 must-fail rows; 15, 16, 18 and 19 press the window. The first build is also the first compile.

Not pressed, read from the source only: Get Ready and Pages Hidden from Students (their last button too), the Try Again at Deploy, Review…, Planning, the share buttons, Course Settings, the coverage map, and the pages of a backup and an archive.
