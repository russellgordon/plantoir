# #912 W8b (Windows): a restore says which pictures it could not put back, and the unpacker's own words reach only the trail

## Base

`origin/issue/912-w8a-a-small-backups-pictures-are-back-before-anything-moves` at 54b1a6801. Branch `issue/912-w8b-a-restore-says-which-pictures-it-could-not-put-back`.

Commits: tests first 4148014a7 (seams only in the product: `RestoreWholeCourseWording.PicturesNotPutBack` and `OnePictureNotPutBack` returning "", `RestoreSwap.ReasonWhenTheUnpackerFails` "", `UnpackerSaid`, `WhatAFailedUnpackSays` saying today's words; the ledger rows go), product 7f53781fa.

## Mac files copied

- `mac-app/QuartzTeachers/Models/WholeCourseRestore.swift` 476 to 482 (`noteLeftAsItWas`: `.unpackerFailed` with `detail:`), 535 to 549 (`sentenceForWhatWasKept`).
- `RestoreWholeCourseWording.swift` 266 to 293 (`picturesNotPutBack(paths:)`, the singular, `pathInsideMedia`).
- `RestoreSwap.swift` 248 to 260 (`reasonWhenTheUnpackerFails`, `Failure.unpackerFailed`), 1840 to 1866 (`unpack`: full disk first, then the unpacker's words kept for the trail), 1879 to 1882 (`wordsForTheTrail`).
- Tests: `RestoreWholeCourseContractTests.swift` 565 to 585; `WholeCourseRestoreDoorTests.swift` 646 to 717 (up to the alert); `CourseRestorerStagedTests.swift` 826 to 836; `CourseRestorerTests.swift` 121 to 145.

## HIG

Read Apple's HIG "Alerts" and "Writing" (the pages' JSON, 2026-12-11). Followed: "be complete and specific, without being verbose" (Alerts): the alert names each picture by its path inside Media, nothing more; "Choose simple, plain language ... avoiding jargon" and "Avoid robotic error messages" (Writing): the system's words for an unreadable zip ("End of Central Directory record could not be found.") are replaced by the contract's plain reason. Nothing new was built: both sentences and the reason are the contract's, approved; no button, alert, control or question was added or removed.

## Every error that reaches the alert

Whole course (`CourseRestorer.RestoreWholeCourseFrom`, every whole-course door: Restore from Backup..., Restore Whole Course, Get Ready's Restore Course through `SidebarPane.RestoreWholeCourse`, the Archived whole course):

- An unpack that fails for any reason but a full disk (not a zip, a cut-short download, an entry that would land outside the folder, a file that cannot be written while unpacking): `ArchiveUnreadable(ReasonWhenTheUnpackerFails)`, "The archive could not be opened: it is damaged or incomplete". The trail line `course restore left as it was` carries the zip's name and the unpacker's own words in brackets.
- A full disk while unpacking: `DiskFilledWhileUnpacking`, said as `ranOutOfSpace`, as today.
- `PayloadIn`'s "it does not contain ..." and `ReadTheSettings`' "its course settings could not be read": Plantoir's own reasons, unchanged.
- A small backup none of whose pictures could be found: W6's `MediaNotPutBack`, unchanged (W8a).
- The engine's own failures (`RestoreSwap.Failure`): unchanged.
- A restore that worked: the restored alert (`restoredTitle`) with `WhatWasKept`, whose last sentence is now `onePictureNotPutBack` or `picturesNotPutBack` when pictures were not put back; shown for that sentence alone when nothing was kept.

Sections (Restore Section N, the assistant window's section restore through `AssistSectionRestore`, an Archived section through `Extract`): the same `ArchiveUnreadable(ReasonWhenTheUnpackerFails)` for any failed unpack but a full disk, which still says `ArchiveUnreadable` with the system's words for the disk-full code (W9 owns that). No trail line, as before.

## Where Windows differs

- The unpacker's words are `ZipFile`'s exception message (an `InvalidDataException` for a file that is not a zip), not `ditto`'s standard error; they carry no path for a bad zip, but are dropped from the alert all the same.
- No app log: the section doors' unpacker words are dropped (the Mac's 6c logs nothing for them either; see Parked).
- The words travel in the exception's `Data` under `RestoreSwap.UnpackerSaid` instead of an enum case's payload.

## Runs

- VM B (`winvm.sh` lock, wake, sync; `guest/912-w8a-full-fetch.ps1` on 54b1a6801 first: `FULL-FETCH-EXIT 0`, `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`).
- Tests-first 4148014a7 built: `guest/912-w8b-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors. Not run red by the writer (the clerk's).
- Product 7f53781fa, one run: `RestoreWholeCourseContractTests`, `WholeCourseRestoreSmallBackupTests`, `SectionRestoreTests`, `SectionSwapTests`, `MenuSectionRestoreTests`, `OneSectionRestoreContractTests`, `RestoreTrailTests`, `RestoreKillTests`, `RestoreSettleTests`, `KeptCopiesTests`, `WholeCourseRestoreInTheBackgroundTests`, the `AssistSectionRestore.` classes (`FolderRenameShownTests`, `AssistantRefusesDuringARenameTests`, `UndoRestoreSetAsideSectionTests`, `FolderRenameButtonsTests`, with `SectionRestoreTests`, `SectionSwapTests`, `OneSectionRestoreContractTests` above), `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`: **475 of 475**, 0 skipped. No test class asserts the literal "could not be opened"; the ones that assert `ArchiveUnreadable` (`RestoreWholeCourseContractTests`, `SectionSwapTests`) are in the run.
- `UndoWriterScanTests` asked for no new writer. VM B parked (back to snapshot 02) and unlocked.

## Must-fail rows

`vm-tools/guest/912-w8b-mustfail.json`, ASCII, each `old` found exactly once (counted: 1, 1, 1, 1, 1, 1). Not run by the writer.

- R1 `WhatWasKept` leaves the pictures' sentence out: `WhatWasKeptSaysThePicturesLast`, `ARestoreWithAPictureMissingSaysWhichOne`.
- R2 one picture said with the plural sentence: `ThePicturesNotPutBackAreTheContractsSentences`, `ARestoreWithAPictureMissingSaysWhichOne`.
- R3 `Media/` left on each path: `ThePicturesNotPutBackAreTheContractsSentences`.
- R4 the unpack says the system's words again: `AnUnreadableBackupIsNotNamedByTheUnpackersWords`, `SectionRestoreTests.ASectionRestoreOfAnUnreadableBackupSaysItIsDamaged` (also the `EveryReasonCase` unpacker row).
- R5 the words not passed to the trail line: `AnUnreadableBackupIsNotNamedByTheUnpackersWords`.
- R6 a missing picture's path written to the trail beside the count: `ARestoreWithAPictureMissingSaysWhichOne` (and W8a's `SomePicturesMissingGoAheadAndAreHandedBack`).

Test 3 (`AllPicturesPutBackSaysNothingAboutPictures`) is a guard, green on the base.

## For documentation 12

- A whole-course restore's restored alert ends with `onePictureNotPutBack` or `picturesNotPutBack` (each path inside Media, quoted, joined by `JoinedWithAnd`) and is shown for that alone.
- Every unpack goes through `RestoreSwap.WhatAFailedUnpackSays`: a full disk first, else `ArchiveUnreadable(ReasonWhenTheUnpackerFails)` with the unpacker's words under `Data[RestoreSwap.UnpackerSaid]`.
- Only `RestoreWholeCourseFrom` reads those words, as the `detail` of `course restore left as it was`; nothing a teacher reads holds them.

## Set aside

None.

## Parked

- The section doors write no trail line when they do not go ahead, so their unpacker words are dropped; the Mac keeps them nowhere either (6c), and Windows has no app log to put them in.

## For the director

Every sentence a teacher can now see, word for word:

- "A picture from the backup could not be found, so it was not put back in the Media folder: "unit 2/graph.png"." (one picture; the path inside Media)
- "Some pictures from the backup could not be found, so they were not put back in the Media folder: "diagram.png", "unit 2/graph.png" and "c.png"." (several)
- "The archive could not be opened: it is damaged or incomplete" (any unpack that fails but for a full disk, at every unpacking door)

## Self-check

1. Tests-first commit built in VM B (after the full runtime fetch) before the push. 2. Both sentences pinned against the contract by key (`ThePicturesNotPutBackAreTheContractsSentences`, `WhatWasKeptSaysThePicturesLast`), the reason by the `reasonCases` row; the three ledger rows and `Reason912SmallBackupRestore` gone. 3. `git grep -n "ReasonWithoutStagingPaths(error)" -- windows-app/Plantoir.Core/Models/RestoreSwap.cs`: inside the unpack only in the full-disk branch of `WhatAFailedUnpackSays` (a full disk stays as each door says it). 4. `git diff --stat` on `contracts/` and `mac-app/`: empty. 5. Must-fail rows ASCII, each `old` once. 6. No picture's name on the trail (test 6); no interim sentence; edge cases only in "Set aside".
