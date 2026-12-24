**The invariant.** When Replace stops because the disk is full, a message of its own says so and that the old course is as it was, wherever in the replace the disk filled: the copy, the backup or the swap.

# Replace, and a full disk (#595; ruling 221.11)

Started 2026-12-24, 15:08. Branch `issue/595-replace-and-a-full-disk`, from `int/74-fifteenth-window` 06d636dd3.

HIG, Alerts, read live: say what happened, the context in which it happened, and why; one OK for a message that only informs; the caution symbol sparingly.

## Is the old course as it was?

Read first, then tested at each place: every file the same, still locked, no Undo step, nothing of the new course left.

- **The copy.** Yes. The old course is not touched.
- **The backup.** Yes. The part-made zip, the copy of its list and the pending list go. One leftover mended on the Mac: a list written part of the way (`SharedMediaStore.writeWhole`) left its hidden file. No test reaches that line: there is no seam in the middle of one write.
- **The swap.** Yes. The list refuses before anything moves, or the renames are reversed.

## How the reason is carried

As data, never read from a sentence.

- **Mac.** `ReferenceReplacer.Problem` has `diskIsFull` on `couldNotBackUp` and `couldNotReplace`; `SharedMediaStore.Problem.couldNotSave` has it from the system's number, from the error inside, or from what `zip` printed, read once where `zip` ended (the rule `RestoreSwap.saysTheDiskIsFull` already was). `FullDisk` asks them. The importer's outcome is `notReplacedTheDiskIsFull`.
- **Windows.** `NotReplaced.DiskIsFull`; `SharedMediaProblem.CouldNotSave` keeps its cause when it is a full disk; `ReferenceImport.TheDiskIsFull` asks them; the outcome is `TheDiskFilledForAReplace`. The swap called a rename refused for want of room, as the old course is taken out, a file in use: it now says could not write.

## For the merge

221-B adds rows to the same lists. Mine are the last of each: `ProblemMessage` in `AlertLook.swift`, `problemMessages.messages`, `DrawnBy` in `QuestionDialogScanTests.cs`. Keep both.

## Run

2026-12-24, through `xlock.sh`. Red first, with the reason not carried from the backup, `zip` or the swap: `ReferenceImportDiskFullTests` (backup, swap), `ReferenceReplacerTests.testEverySequenceCase` (the three full-disk cases), `SharedMediaStoreTests.testAFullDiskIsCarriedBesideTheWords`, `ReferenceNameIsTakenTests.testAReplaceStoppedByAFullDiskHasAMessageOfItsOwn` (the real sheet and its alert). In that run the swap and sheet tests also failed for faults of their own, since mended (a path spelled two ways, two identical courses, the question's panel read for the message), so their red shows less. Then green, 206 tests in twelve classes: those four, `UndoReplaceReferenceStepTests`, `ReferenceImportTests`, `AlertLookTests`, `AlertIconShownTests`, `SharedMediaContractTests`, `BackUpNowCouldNotBeSavedTests`, `CourseArchiverTests`, `ContractTextShapeTests`. Help's check has 0 failures. The must-fail rows were not run.

Not tested on the Mac: the Undo list itself running out of room during a replace (`theDiskFilled`'s first branch). A plain import has that test, on a small disk image; Windows' `AListWithNoRoomLeavesTheOldCourseAsItWas` covers a replace.

## Windows: written, not built

A clerk builds the app and runs, in `Plantoir.Tests`: `ReferenceImportDiskFullTests`, `ReferenceReplacerTests`, `ReferenceImportTests`, `ReferenceNameTakenTests`, `QuestionDialogScanTests`, `SharedMediaWriterTests`, `LinksChecklistRefusedCopyTests`, `ARefusedCopyTests`, `BackupDoorTests`, `UndoTakeInTreeTests`, `UndoPutBackGuardTests`; then `ImportForReferenceUiTests` in `Plantoir.UiTests`. Must-fail rows: `vm-tools/guest/221-h-mustfail.json`, 1 to 8 Mac, 9 to 15 Windows.

## Set aside

- Keep a Copy for Reference and the wizard, with Replace answered, keep the words they have.
- An old course that cannot be put back at once keeps its own sentence, whatever the reason.
- A backup finished before the swap failed stays in Backups, as after every other reason.
- A disk that fills just as the finished backup is read back is still said as a backup that is not complete.
- Pictures already put in the backups' store are left to the sweep.
- After OK, Windows shows the main window; the Mac shows the sheet with its choices.
- Windows does not count this account's share being full (1295) as a full disk when a rename is refused for it, though a copy does.
- Not of this piece, seen on the Mac while writing the tests: a course replaced by one exactly the same changes nothing and is said as imported, and the new one's hidden folder is still there when the import ends. Not looked into further.
