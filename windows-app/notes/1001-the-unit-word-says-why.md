# The word for a unit says why it was not changed (224-F, #1182, #1001), Windows

**Invariant:** when the word for a unit could not be changed because the disk is full or, on a PC, because a page is in use, the message says which, and Cancel on a PC goes back to the Rename dialog with the word still there.

**Written, not built, not run.** Rulings 224.3 and 224.G5. The contract is the first commit, for both platforms: `shared-rules.json`, `specialNames.renameUnitWord.problems`, `aFullDisk` and `aPageInUse`.

## What Windows does

- `UnitWordRenamer` decides from the error, never from its words, and carries the message as data (`UnitWordRenameProblem.OwnMessage`). A full disk: at the backup, the rename's own record, the Undo list and a page. A page in use: as the pages are read, at the backup, and as they are renamed.
- The packet names only the last of those three places for a page. A page another program holds whole is met at the first, a linking page at the second, so the invariant needs them.
- A page in use is asked again first for as long as the backup asks (`HeldFiles.Pauses`). It is named by the name it still has, without `.md`. "In use by" is there only when Windows names one program that is not Plantoir.
- "In use" is said only when Windows said so or a holder is found: a drive that is gone keeps its line.
- `OpenRenameUnitWordDialog`: one dialog at a time, so the Rename dialog closes for the message. Try Again renames from the message, which shows the Rename dialog's own "looking over" line while it runs. Cancel, or a failure that has only a line, shows the same Rename dialog again, so the word is still in it.
- Both dialogs are shown through `DialogGate.ShowInTurnAsync`, so neither is refused because the one before is still closing.
- For the clerk: a line met from Try Again must still be seen in the Rename dialog when it comes back (a late `TextChanged` would hide it).
- For the clerk: press Space on Rename…, then Escape: the keyboard is back on Rename…. The same after a full disk, Cancel, Cancel.
- Not touched: the refusals under the box, Rename for a folder, the dialog's three paragraphs.

## What the Mac owes (the full disk only; a page in use is Windows only)

After 222-H and 223-E, whose files it shares:

1. `UnitWordRenameWording.swift`: `aFullDisk.title.mac` and `aFullDisk.sentence`.
2. `UnitWordRenamer.swift` (about 291 to 334): ask `FullDisk.isTheReason(for:)` at a page. At the Undo list it answers no: the rename goes through `SpecialFolderRenamer.make(step)`, a plain `step.make()`, which throws `JournaledStepError.couldNotRecordTheStep`. Catch that `where step.theListHadNoRoom`, as `ReferenceShelfStore.swift` 949 does (`NoRoomToRecordTheStep` comes only from there and from `makeTryingAgain()`). Carry the answer as data.
3. The backup is caught in the sheet, not the renamer: `UnitWordRenameSheet.swift` (about 285 to 308) asks the same there.
4. `StoppedChangeAlert.swift`: `unitWordNotRenamed()` with the full disk's title and sentence, buttons Cancel and Try Again.
5. `problemMessages.messages`, row `unitWordNotRenamed`: its `says` names only `recordNotWritten`. `AlertLookTests` walks it as one path, so `aFullDisk` goes in with the Mac's own change, in that test's form.
6. Tests: `UndoUnitWordRenameStepTests` (run `aFullDisk.cases`, leaving out `onlyOn: windows`), `StoppedChangeAlertTests`, `AlertLookTests`, `SharedRulesContractTests`.

## Microsoft's guidance (read live, 2026-12-24)

- Dialog controls, General guidelines: "Clearly identify the issue or the user's objective in the first line of the dialog's text." The title says what was not done and why. "Don't repeat the title with slightly different wording." The text says only what to do.
- Same section: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Try Again, then Cancel, as the app's other stopped messages.
- Same section: "Don't use dialogs for errors that are contextual to a specific place on the page, such as validation errors". So the refusals of a word stay under the box.
- Dialog controls, Show the dialog: "There can only be one ContentDialog open per window at a time." So the Rename dialog closes first.
- Writing style, Error messages: "Be ready to lend a hand by telling the user what went wrong to the best of your ability, by telling them what will happen next, and by providing a realistic solution they can accomplish."

## Proof

`vm-tools/guest/224-f-win-proof.json`, rows in `224-f-win-mustfail.json`. The really full disk (`UnitWordRenameFullDiskUiTests`) is for a VM only, never the PC.

## Set aside for the owner, not built

- A held file that is not a page (the course's settings) keeps today's line.
- A section's front page would be named "Front page" in the title.
- A backup that fails for another cause is still the red line in the Rename dialog.
- Help, "If it does not work" on the unit word page, says neither cause: words and a review are owed.
