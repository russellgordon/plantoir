# Try Again when another change is still being made (ruling 223.10; packet 223-H)

**A message that says "try again" because another change is still being made has a Try Again that keeps what was filled in.**

"The class could not be added because another change to ICS3U is still being made." "Wait a moment for it to finish, then try again." Re-date Classes and Make Room have their own first sentence. No word is new. Mac: Cancel, Try Again. Windows: Try Again, Cancel. Contract: `shared-rules.json` → `undo.savesOfSeveralPages.anotherChange`, 21 cases.

## Premise check (tree b024d5292)

The packet holds. The Mac's four refusals had moved to `AssistToolRunner` 5347, 5915, 7041 and 7450. 221-B's alert over the sheet and 223-A's Try Again for a class added at once are used as they are: the sheet's code did not change.

## What changed

- `SaveThatStopped.Change` answers the sentence for `madeRoom`, `reDated` and `added` on both platforms, and the callers hand over the stopped change. Roll Over keeps its words.
- The title and "Nothing was changed." are not said here.
- The teacher reads the course's own word, the model "class".
- Add Class while the Unit word is renamed is refused before a plan or a backup. It has the same message, for a copy of a class too. No backup was saved, so its Try Again makes one: the Mac lets go of the last change's (`copyOfTheLastMenuChange`), and Windows says `IsBeforeTheCopy`.
- Try Again plans again. A plan that differs from the one read, or was never read, is shown first. Nothing waits or tries by itself.
- On Windows the message is inside the dialog already open, so it needs no turn.

## Apple's guidelines, read live 2026-12-24

- Alerts, Best practices: "Encourage people to pay attention to your alerts by making certain that each one offers only essential information and useful actions." So Try Again, not Done alone.
- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why."
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack. Cancel buttons are typically on the leading side of a row or at the bottom of a stack." and "Always use “Cancel” to title a button that cancels the alert’s action."
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The message is an alert over the sheet, which keeps its choices.

## Must-fail rows

Mac, `guest/223-h-mustfail.json` (not run: the Mac half is written, but it has not been built, and its tests have been seen neither red nor green):

1 to 3. Done alone, for Add Class, Re-date Classes and Make Room.
4. "Nothing was changed." beside the sentence.
5. The title beside the sentence.
6. The sheet emptied behind the message.
7. Try Again counting an earlier change's backup.
8. Done alone during a Unit word rename.
9. A club reading "classes".

Windows, `guest/223-h-win-mustfail.json`, with `guest/223-h-win-proof.json`: written, not built, not run. 1 to 3 as above; 4 the title beside the sentence; 5 a copy refused at its plan with Done alone; 6 and 7 an earlier change's backup counted; 8 the model reading "meeting".

Rows 7 and 17 of `220-c-mustfail.json` and 16 and 22 of `1068-b2b-mustfail.json` name code this change removed. They were proved already.

## For the owner

- Several classes asked for at once by an assistant still read "The class could not be added": no words for several are ruled.

## Set aside

- A change stopped after its backup was saved uses that backup again at Try Again (the contract's one-copy rule), so the backup is from before the other change finished. Publish Pages is the same today.
