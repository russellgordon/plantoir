# 223-L: after "was not imported", the import is there again (ruling 223.18)

Written, not built. Branch `issue/595-back-to-the-import`, from `int/74-fifteenth-window` at d01b11612.

## Premise check

- `SidebarPane.Reference.cs` `ImportFrom`: the message, then `return`. Holds. The Mac already shows its choices again.
- The message's words do not change.

## What changed

- `ImportFrom` goes round again after OK, with the same sheet: ticks and years are its own controls, so they are as the teacher left them. Most of the diff is indentation (`git diff -w`).
- Read again at each press: the names on disk, the shelf, and the question about the taken name. The old answer is not kept.
- A zip's opened folder is removed by `ImportFromAZip` when `ImportFrom` ends, so it is still there for the second Import. `_zipIsBeingCopied` is false between the two, so a window closed then removes it at once.
- A course imported twice: not reachable. Replace is asked only of a sheet holding one course, so no finished course stands beside the one that stopped. No code for it.
- Contract: `whenTheDiskFills.withReplace.rule` said this of a Mac only. It now says it of both. No wording key changed, and the Mac's code owes nothing.

## For the clerk

- Build the app, Plantoir.Tests and Plantoir.UiTests.
- `QuestionDialogScanTests`, `ReferenceImportDiskFullTests`, `ReferenceZipSourceTests`, `ReferenceNameTakenTests`, `DialogTitleScanTests`, `ContractTests`.
- In the window, in a VM only: `ReferenceNameTakenUiTests`. `AfterAFullDiskTheImportIsThereAgain` really fills the disk for a moment, with one file it removes again.
- Must-fail rows: `vm-tools/guest/223-l-mustfail.json` (1 to 4 by source, 5 and 6 in the window). Row 1 takes the place of row 15 of `221-h-mustfail.json`, whose line is gone.
