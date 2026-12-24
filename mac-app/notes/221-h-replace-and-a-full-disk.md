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

## After the review (2026-12-24, 15:44): how `zip`'s reason is known

The review's MEDIUM was that `zip`'s error output went to a file on the full disk. Seen with the real `zip`, it was worse: **`zip` prints what stopped it on its ordinary output, and nothing on its error output**, which was the only one asked. So a full disk met by `zip` was never told, whatever room was left. `CourseArchiver` had the same fault (its output was thrown away), so what the backup leaves out, zipped after it, was not told either.

- `ProgramPipes.readToTheEnd` reads both pipes while the program runs, on the one thread, by `poll`. Nothing goes through a file. `SharedMediaStore.run` and both of `CourseArchiver`'s zips use it.
- `FullDisk.isWhatZipPrinted` reads only the line `zip I/O error: …`: `zip`'s own prefix, then the system's text for the error number. It is the number in words: `zip` calls no `setlocale`, and French settings gave the same English line. A refused folder gives "Permission denied" there; a file's name is never on it.
- **Free space was tried and cannot be used.** `zip` removes its part-made file before it ends: 7,970,816 bytes free before, 7,974,912 after, and status 14 only says that a write failed.
- The backup's list is read back (`unzip -p`) through the same pipes, so a disk with no room left no longer makes a good backup read as one that is not complete.

The real `zip`, on an 8 MB APFS image filled to the last byte, the old way's file on that image too (one run; image detached and removed):

    filled with 6934528 bytes
    through a file: status 14 read:
    ProgramPipes: status 14 output: zip I/O error: No space left on device
    zip error: Output file write failure (write error on zip file)
     errors: 0 bytes

A running app's temporary folder cannot be moved (`TMPDIR` is not asked), so the tests have the working folder on the small image; nothing is written to the temporary folder any more.

Tests added: `testARealZipThatMeetsAFullDiskSaysSo` and `testARealZipOfWhatTheBackupLeavesOutSaysTheDiskIsFull` (both seen red first), `testAnUndoListWithNoRoomLeavesTheOldCourseAsItWas` and the `.zipWritten` point (green at once: the code was right), `testLongOutputAndLongErrorsAreBothReadWhole`. Then green on the merged tree: 234 tests in thirteen classes, the twelve above and `UndoRemoveCourseStepTests`, none skipped. The new must-fail rows were not run.

## Windows: written, not built

A clerk builds the app and runs, in `Plantoir.Tests`: `ReferenceImportDiskFullTests`, `ReferenceReplacerTests`, `ReferenceImportTests`, `ReferenceNameTakenTests`, `QuestionDialogScanTests`, `SharedMediaWriterTests`, `LinksChecklistRefusedCopyTests`, `ARefusedCopyTests`, `BackupDoorTests`, `UndoTakeInTreeTests`, `UndoPutBackGuardTests`; then `ImportForReferenceUiTests` in `Plantoir.UiTests`. Must-fail rows: `vm-tools/guest/221-h-mustfail.json`, 1 to 8 and 16 to 18 Mac, 9 to 15 Windows.

## Set aside

- Keep a Copy for Reference and the wizard, with Replace answered, keep the words they have.
- An old course that cannot be put back at once keeps its own sentence, whatever the reason.
- A backup finished before the swap failed stays in Backups, as after every other reason.
- `zip` stopped by this account's share being full (`EDQUOT`) is not told as a full disk: the contract's rule for what a program prints knows only "No space left on device".
- "Could not write the archive: ", which a removal shows, still ends with nothing when `zip` is stopped (its reason is on the other output). Its words were not changed.
- What a zip leaves out is named to `zip` before its output is read: hundreds of those files vanishing in that moment could stop it.
- Pictures already put in the backups' store are left to the sweep.
- After OK, Windows shows the main window; the Mac shows the sheet with its choices.
- Windows does not count this account's share being full (1295) as a full disk when a rename is refused for it, though a copy does.
- Not of this piece, seen on the Mac while writing the tests: a course replaced by one exactly the same changes nothing and is said as imported, and the new one's hidden folder is still there when the import ends. Not looked into further.
