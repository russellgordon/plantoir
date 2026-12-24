# 217-b: a full disk says so when a course is imported (#595, ruling 217.4)

**Invariant: when the disk fills at any point of bringing a course in for reference, that course's line says the disk is full and what to do, and nothing of the course is left: no folder, no Undo step, no content kept by the Undo list. Any other failure keeps its own reason.**

HIG, Writing: "be clear about what someone can do to fix it" (the page the owner answered, question 4).

## What the packet assumed, and the code

- "Ask the error": three places had already thrown the number away. The copier's own error held only words; the claim of the hidden folder gave a sentence; the Undo list answered `couldNotRecordTheStep` with no cause (the packet's `couldNotStoreContent(ENOSPC)` never reached the importer). All three now carry it.
- The list keeps every file of a course it takes in. On NTFS, and on a Mac disk that is not APFS, that is a second whole copy, so the disk is as likely to fill there as in the copy. Both halves handle it.
- "Nothing half-made is left": a begin that failed while storing content left that content in the list until the next step was made. It now deletes it in the same hold (seen red: three files kept on the small disk). It does so whether the content or the step's own line did not fit. On the Mac this is every step made of ops (`beginOps`: imports, restores and the rest), not the plain `begin` for steps given as files, which leaves its content to the next prune; Windows has one `Begin`, so there it is every step.
- Windows' `RestoreSwap.SaysTheDiskIsFull` does not know the quota error (1295), and is asked by the restores too; the import has its own, `ReferenceImport.TheDiskIsFull`, and the restores are unchanged.
- `HeldFiles` (new on int/74) is about files in use and touches none of this.
- Issue #595's own text is about My progress; this piece is on it because page four put it there.

## What changed

- Contract: `importing.wording.diskIsFull`, `importing.whenTheDiskFills` (11 cases).
- Mac: `FullDisk.swift` (new), `ReferenceImporter`, `ReferenceImportWording`, `ReferenceStaging`, `ReferenceTreeCopier`, `ReferenceShelfStore.landAsOneStep`, `JournaledStep.theListHadNoRoom`, `JournaledWrite` (`perform(ops:)`, `beginOps`), one pattern in `ReferenceCopier`. Keep a Copy and the wizard say what they said.
- Windows, WRITTEN, NOT BUILT: `ReferenceImport`, `ReferenceStaging`, `UndoActionStep`, `UndoDoor`, `UndoJournal.DeleteUnneededContent`, `UndoSeams.OnceTheContentIsKept`. No app-project file changes: `SidebarPane.Reference.cs` calls `ImportCourses` as before.

## Proof on the Mac

`ReferenceImportDiskFullTests`: each test fills a 16 MB disk image of its own (Mac OS Extended), never the Mac's disk. Red first with `FullDisk` answering no and the new deletion out: "Media/film.mov could not be copied: No space left on device" and "The file couldn’t be saved.". 11 failures in 4 of the 6 tests; the claim test and the contract sentence test passed in that run, and must-fail rows 7 and 8 are what covers the claim (not run yet). Then green with the importing, copier, creation, lease and Undo step classes: 161 tests, 0 failed.

After the review: `testADiskFullAtTheStepsOwnLineLeavesNothingInTheList` fills the small disk as the begin line is written; seen red (the course's files left in the list), then green. `couldNotStartASegment` now carries the system's number.

## A Windows clerk must run

- App build.
- `ReferenceImportDiskFullTests` (new), `ReferenceImportTests`, `ReferenceCopierTests`, `ReferenceCreationTests`, `ReferenceShelfTests`, `ReferenceReplacerTests`, `ReferenceNameTakenTests`, `NewCourseClaimTests`, `RestoreWholeCourseContractTests`.
- For the change in `UndoDoor.Begin`: `UndoRecoveryTests` and every other class whose name begins with `Undo`.
- Must-fail rows 11 to 17 of `vm-tools/guest/217-b-mustfail.json`; rows 1 to 10 and 18 are the Mac's.

## Set aside

- The disk fills while a zip is being opened: it says the zip may be damaged.
- The disk fills in the last step of a replace, or as the old course is backed up: the replacer's own sentence, with no cause.
- The disk fills during Keep a Copy for Reference, or a course made in the wizard: today's words.
- The disk is so full that the list's own folder or the working folder's identifier cannot be made: "The file couldn’t be saved.".
