# Try Again when another change is still being made (ruling 223.10; packet 223-H)

**A message that says "try again" because another change is still being made has a Try Again that keeps what was filled in.**

"The class could not be added because another change to ICS3U is still being made." "Wait a moment for it to finish, then try again." Re-date Classes and Make Room have their own first sentence. Several classes are “The classes” (rulings 220.2 and 220.3). Mac: Cancel, Try Again. Windows: Try Again, Cancel. Contract: `shared-rules.json` → `undo.savesOfSeveralPages.anotherChange`, 24 cases.

## Premise check (tree b024d5292)

The packet holds. The Mac's four refusals had moved to `AssistToolRunner` 5347, 5915, 7041 and 7450. 221-B's alert over the sheet and 223-A's Try Again for a class added at once are used as they are: the sheet's code did not change.

## What changed

- `SaveThatStopped.Change` answers the sentence for `madeRoom`, `reDated` and `added` on both platforms, and the callers hand over the stopped change. Roll Over keeps its words.
- The title and "Nothing was changed." are not said here.
- The teacher reads the course's own word, the model "class".
- Add Class while the Unit word is renamed is refused before a plan or a backup. It has the same message, for a copy of a class too. It says how many were asked for, from the call's `days`.
- Try Again after another change always saves a backup afresh, for the menus' changes, the links checklist and Get Ready alike. The stopped attempt's was saved before the other change finished, so restoring it would take that change out.
- **After any number of refused tries, one backup belongs to the change.** The new one takes the place of the old one, which is deleted once the new one is saved, before the five newest are counted, and never when the new one could not be saved. One shared place deletes it: `CourseArchiver.backUpCourse` (Mac, `copyToReplace`) and `CourseArchiver.BackUpCourse` (Windows, `replacing`). A changed plan shown first replaces it too. Contract: `theCopyOfTheCourse`, 3 cases.
- Windows' menus save their backups in a server that deletes none, so its answer names the old one and the app deletes it as the call ends.
- Try Again plans again. A plan that differs from the one read, or was never read, is shown first. Nothing waits or tries by itself.
- On Windows the message is inside the dialog already open, so it needs no turn.

## Apple's guidelines, read live 2026-12-24

- Alerts, Best practices: "Encourage people to pay attention to your alerts by making certain that each one offers only essential information and useful actions." So Try Again, not Done alone.
- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why."
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack. Cancel buttons are typically on the leading side of a row or at the bottom of a stack." and "Always use “Cancel” to title a button that cancels the alert’s action."
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The message is an alert over the sheet, which keeps its choices.

## Must-fail rows

Mac, `guest/223-h-mustfail.json` (rows 1 to 5 and 8 to 11 red on 2026-12-25; 6, 7 and 12 to 21 rewritten since, not run yet):

1 to 3. Done alone, for Add Class, Re-date Classes and Make Room.
4. "Nothing was changed." beside the sentence.
5. The title beside the sentence.
6. The sheet emptied behind the message.
7. Try Again counting an earlier change's backup, after a Unit word rename.
8. Done alone during a Unit word rename.
9. A club reading "classes".
10. Several classes said as one.
11. The count written as 1 during a Unit word rename.
12 to 14. The stopped attempt's backup used again: the menus, the links checklist, Get Ready.
15. No refused try's backup deleted, in all three places.
16 to 18. The old backup left: the links checklist, Get Ready, the menus.
19. The old backup counted among the five, so an earlier one goes.
20. The old backup forgotten when the new one could not be saved.
21. A changed plan forgetting the backup to replace.

Windows, `guest/223-h-win-mustfail.json`, with `guest/223-h-win-proof.json`: written, not built, not run.

Rows 7 and 17 of `220-c-mustfail.json` and 16 and 22 of `1068-b2b-mustfail.json` name code this change removed. They were proved already.

## Set aside

- The old backup cannot be deleted (a locked file, no permission), or something still needs it at that moment. It stays. A menu's goes later with the ones past the five; Get Ready's stays until the teacher deletes it. The contract does not say what else to do.
- Get Ready's plan changes while its backup is being saved. The plan is shown again, and the next Go saves another backup; the first stays. It was so before.
- Windows: the menus' server stops answering after it has saved the new backup. The app is not told of the old one, which goes later with the ones past the five.
