# The word for a unit: the backup's own message, and "index" (rulings 225.2 and 225.12; packet 225-C, #1182), Windows

**Invariant:** on Windows, a backup that could not be made before the word for a unit is changed says so in a message of its own, and a front page in use is called “index” there.

**Written, not built, not run.** The contract is 225-A's commit 50f75595c; nothing in it is changed here.

## Premise check (at 2aefe8655)

- `UnitWordRenamer.Rename` caught a full disk and a held page at the backup. Any other failure went on as it was, and the Rename dialog said it as the red line.
- `PageInUse` took its name from `SaveThatStopped.PageName`, which says "Front page".
- Already there, and used as it was: `CourseSettingsView` shows any `OwnMessage` in place of the Rename dialog, with Try Again and Cancel, and Cancel goes back with the word still there. Only a comment changed in that file.

## What changed

- `BackupStopped.NotDone.NothingRenamed`: "nothing was renamed".
- `UnitWordRenamer.Rename`: after the full disk and a page in use, every other failure of the backup is `BackupStopped.For(…).AsQuestion`, carried as `OwnMessage`. No line is added to the activity record: the backup has written its own.
- `PageInUse`: `SaveThatStopped.PageName` still decides whether the file is a page a teacher sees; the name said is the file's own without `.md`. "Front page" stays in every other message (ruling 221.6).

## Tests the contract commit turned red

- `BackupStoppedTests`: `EveryWordIsTheContracts` (the new ending) and `EachPlaceSaysTheRuledMessage` (the new place, now made to fail for real, its two buttons checked too).
- `UndoUnitWordRenameStepTests`: `AFullDiskIsSaidWhereverItFilled` (the backup, disk not full) and `AHeldPageIsNamedAsObsidianShowsItWithItsProgram` (“index”).
- Not red: `SameWordsAsTheMacTests` reads `help/controls.json` and Mac source this does not touch; `ContractTests` reads none of the changed keys; the `problemMessages` row keeps its id (`QuestionDialogScanTests`, its reason brought up to date).

Red from the code here, not the contract: `ARefusedCopyTests.TheUnitWordIsNotRenamedWhenItsCopyIsRefused` expected the store's sentence.

New: `AHeldFileThatIsNoPageSaysTheBackupsOwnMessage` runs the contract's five held files through this rename; `APageHeldBeforeAnythingIsWrittenIsNamed` really holds the front page too.

## Guidance, read live 2026-12-24

- Microsoft, Dialog controls, General guidelines: "Clearly identify the issue or the user's objective in the first line of the dialog's text." and "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button."
- Apple, Writing, error messages: "display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it."

## Proof

`vm-tools/guest/225-c-win-proof.json`, rows in `225-c-win-mustfail.json`. Row 7 of `224-f-win-mustfail.json` no longer finds its text here; row 6 of the new file replaces it.

## Set aside for the owner, not built

- A held file that is no page, met as the pages are renamed and not at the backup, keeps today's line (filed already).
