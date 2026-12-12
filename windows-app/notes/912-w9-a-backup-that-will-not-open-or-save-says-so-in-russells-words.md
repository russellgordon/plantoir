# #912 W9 (Windows): a backup that will not open, or a Back Up Now that fails, says so in Russell's approved words

## Base

`origin/issue/912-w8b-a-restore-says-which-pictures-it-could-not-put-back` at c976d0e59. Branch `issue/912-w9-a-backup-that-will-not-open-or-save-says-so-in-russells-words`.

Commits: tests first ae7b0ce8e (seams only in the product: `CourseRestorer.BackupWillNotUnpack` declared but not thrown, `RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle` / `BackupCouldNotBeOpened` empty, `AlertForARefusedRestore` and `CourseArchiver.AlertForAFailedBackUpNow` saying today's words, `IsAPlainBackUpFailure` false, `RestoreSwap.WhatAFailedUnpackSays` given the course code; the ledger's MP2 row and `Reason912BackupWillNotUnpack` go), product a85b93f3a, then these notes, then the sweep's eight LOWs (last commit, prose only).

## Mac files copied

- `mac-app/QuartzTeachers/Models/CourseRestorer.swift` 15 to 80 (`Problem.backupWillNotUnpack`, its description the archive's sentence), 1455 to 1470 (`problemWhenTheUnpackerFails`: full disk first, then `backupWillNotUnpack`).
- `WholeCourseRestore.swift` 597 to 610 (`.unpackerFailed` to `.backupWillNotUnpack`).
- `WorkspaceModel.swift` 3025 to 3040 and 3315 to 3350 (both catches, `saysTheBackupWillNotUnpack`: by case, never words), 2540 to 2560 (`backUp`).
- `CourseArchiver.swift` 435 to 490 (`sentenceForAFailedBackUp`, `isAPlainBackUpFailure`, `alertForAFailedBackUpNow`); `SharedMedia/SharedMediaTrail.swift` 15 to 17 (`backupCouldNotBeSavedLine`).
- Tests translated: `RestoreWholeCourseContractTests.swift` 678 to 695; `WholeCourseRestoreDoorTests.swift` 689 to 717; `OneSectionRestoreOrderTests.swift` 236 to 260; `CourseRestorerStagedTests.swift` 801 to 824; `BackUpNowCouldNotBeSavedTests.swift` 78 to 150.

## HIG

Read Apple's HIG "Alerts" and "Writing" (the pages' JSON, 2026-12-12). Followed: "Write a title that clearly and succinctly describes the situation" and "be complete and specific, without being verbose" (Alerts): each title now says what happened ("This backup could not be opened.", "The backup could not be saved.") instead of only "Could not restore ICS3U" over a reason; "Avoid explaining alert buttons" (Alerts): the one OK button stays and is not mentioned; "be clear about what someone can do to fix it" and "Choose simple, plain language ... avoiding jargon" (Writing): Russell's messages say the course was not changed and what to try, and the system's words for a failed zip go to the trail only. No button, alert, control, key or question was added or removed; only the title and message of the existing alert change. Both pairs are Russell's approved words, from the contract by key.

## Nothing moved before the throw

- Restore… (`CourseRestorer.RestoreWholeCourse`, `SidebarPane.RestoreWholeCourse`, Get Ready's Restore Course through it): `RestoreSwap.RestoreWholeCourseFrom` unpacks at `RestoreSwap.cs` 532 (`UnpackBesideTheCourses`) into the staging folder beside the courses; the record says `swapping` and the first move happens only after (`WriteRecord`, about 571, then the swap). The unpack's `BackupWillNotUnpack` reaches the last `catch` (about 588), which removes the staging and keeps its kind; nothing of the course moved. The archive made before it (the safety copy) is a copy; the course stays in place (test 2: the course byte for byte as it was).
- Restore Section N (`MenuSectionRestore.Run`): the safety copy (`CourseArchiver.SafetyCopyBeforeRestoring`, a zip) first, then `CourseRestorer.RestoreSectionFromTheMenu`, whose `staging.Unpack` (`CourseRestorer.cs` about 609, `UnpackBesideTheCourses`) runs "BEFORE anything in the course moves"; the first move is in `SwapSectionHoldingTheList`, after the naming and folder checks of the unpacked copy (test 3: the course's files byte for byte as they were).

## Back Up Now only reads the course

`CourseArchiver.BackUpCourse` (`CourseArchiver.cs` 50 to 56) calls `Archive` (321 to 348): `Directory.CreateDirectory` of `courses\_backups\<CODE>`, then `ZipFolder` reads the course folder and writes the zip under `_backups` ("A failure never leaves a partial zip behind"), then `PruneBackups`, which deletes only the assistant's and the Section menu's own backups. Nothing writes inside the course folder, so every failure leaves the course as it was (test 6). The whole zip never uses the picture store, so every failure Back Up Now meets today is the plain one.

## Where Windows differs

- The cases are told apart by exception type (`CourseRestorer.BackupWillNotUnpack`, a `RestoreException`; `SharedMediaProblem.Case`) instead of an enum case.
- A full disk while unpacking is `RestoreSwap.DiskFilledWhileUnpacking`, whose message is now `ranOutOfSpace` for the code `UnpackBesideTheCourses` was given; the whole course still turns it into `Failure.NoSpace` (the same sentence). So the assistant window's section restore also says `ranOutOfSpace` for a full disk, as the Mac's `problemWhenTheUnpackerFails` does for every section route (`SectionSwapTests` updated).
- No app log: the Mac logs the unpacker's words privately for a section door; Windows drops them there (W8b's parked line).
- The trail line is written through `ActivityTrail.Note(..., course, 0)`, the course put in front by `Place`, so `BackupCouldNotBeSavedLine` carries no course of its own; the line reads the same.
- The alert keeps the course code (`item.CourseCode`); Windows has no display code apart from it.

## Runs

- VM B (`winvm.sh` lock, wake, sync). `guest/912-w8a-full-fetch.ps1` on ae7b0ce8e first: `FULL-FETCH-EXIT 0`, `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests-first ae7b0ce8e built: `guest/912-w9-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors (the first try ended with `PrlJob_GetRetCode: Invalid argument` before the script ran; the second ran). Not run red by the writer (the clerk's).
- Product a85b93f3a, first run: 421 of 423; two older tests took the old shape (`BackupProblemTitleTests.TheSidebarUsesThem` looked for `BackingUp(` in the sidebar, which now calls `AlertForAFailedBackUpNow`; `RestoreWholeCourseContractTests.AnUnpackThatFailsNamesNoStagingFolder` took the exact type `RestoreException`). Fixed in 73c1a26db (tests only).
- Product head 73c1a26db, one run: `RestoreWholeCourseContractTests`, `WholeCourseRestoreSmallBackupTests`, `SectionRestoreTests`, `SectionSwapTests`, `MenuSectionRestoreTests`, `MenuSectionRestoreClickTests`, `OneSectionRestoreContractTests`, `BackUpNowCouldNotBeSavedTests`, `BackupProblemTitleTests`, `BackupsContractTests`, `SharedMediaWordingContractTests`, `KeptCopiesTests`, `CourseBeingCopiedTests`, the assistant-window classes (`FolderRenameShownTests`, `AssistantRefusesDuringARenameTests`, `UndoRestoreSetAsideSectionTests`, `FolderRenameButtonsTests`), the rest of `git grep -l` for "could not be opened", `BackingUp(`, `ArchiveUnreadable`, `RanOutOfSpace` (`DeployedFolderShowsTests`, `UndoRenameFolderStepTests`), `RestoreTrailTests`, `ActivityTrailWiringTests`, `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`: **423 of 423**, 0 skipped.
- `UndoWriterScanTests` asked for no new writer. VM B parked (back to its dev snapshot, suspended) and unlocked.

## Must-fail rows

`vm-tools/guest/912-w9-mustfail.json`, ASCII, each `old` found exactly once (counted at 73c1a26db: 1, 1, 1, 1, 1, 1). Not run by the writer.

- R1 the restore alert gives `Restoring(code)` for `BackupWillNotUnpack`: `WholeCourseRestoreSmallBackupTests.ARestoreOfABackupThatWillNotUnpackSaysItCouldNotBeOpened`, `MenuSectionRestoreTests.RestoreSectionNOfABackupThatWillNotUnpackSaysItCouldNotBeOpened`.
- R2 Restore Section N's last catch keeps `new Result(refusedTitle, error.Message, ...)`: `MenuSectionRestoreTests.RestoreSectionNOfABackupThatWillNotUnpackSaysItCouldNotBeOpened`.
- R3 "choose" to "pick" in the C# `BackupCouldNotBeOpened`: `RestoreWholeCourseContractTests.BackupCouldNotBeOpenedIsRussellsWords`.
- R4 a full disk gives `BackupWillNotUnpack`: `SectionRestoreTests.AFullDiskOnTheUnpackerIsStillTheDiskRunningOutOfRoom` (also `SectionSwapTests.ADiskThatFillsWhileUnpackingASectionSaysTheDiskRanOutOfRoom`, `RestoreWholeCourseContractTests.ADiskThatFillsWhileUnpackingSaysRanOutOfSpace`).
- R5 `AlertForAFailedBackUpNow` gives `BackingUp(code)` for a plain failure: `BackUpNowCouldNotBeSavedTests.APlainFailureSaysTheApprovedPairAndChangesNothing`.
- R6 `IsAPlainBackUpFailure` true for every store case: `BackUpNowCouldNotBeSavedTests.ThePlainFailuresAreCouldNotSaveAndAnyOtherError`.

Test 5 (`SectionSwapTests.TheAssistantsSectionRestoreOfABackupThatWillNotUnpackStillSaysTheArchivesSentence`) is a guard, green on the base after W8b. Existing tests that took the exact type `RestoreException` for an unreadable backup now take `BackupWillNotUnpack` (`SectionRestoreTests.ASectionRestoreOfAnUnreadableBackupSaysItIsDamaged`, `WholeCourseRestoreSmallBackupTests.AnUnreadableBackupIsNotNamedByTheUnpackersWords`) or any `RestoreException` (`SectionRestoreTests.AnUnreadableCopyLeavesTheSectionExactlyAsItIs`).

## For documentation 12

- `RestoreSwap.WhatAFailedUnpackSays(error, courseCode)` is the one place that makes `CourseRestorer.BackupWillNotUnpack` (message: the archive's sentence with the fixed reason); a full disk is `DiskFilledWhileUnpacking` saying `ranOutOfSpace` at every unpacking door.
- `RestoreWholeCourseWording.AlertForARefusedRestore(code, error)` gives the title and message for a refused restore at Restore… (Get Ready's Restore Course included) and Restore Section N: Russell's pair for `BackupWillNotUnpack`, else `BackupProblemTitle.Restoring(code)` over the error's message.
- `CourseArchiver.AlertForAFailedBackUpNow(code, error)` writes `backup could not be saved` ("{CODE} · could not save a backup: {words}") for an error that is not the store's, then gives the approved pair for a plain failure (`IsAPlainBackUpFailure`: `CouldNotSave` or any non-store error), else `BackingUp(code)` over the problem's sentence.

## The sweep's LOWs (last commit, prose only)

All eight from `2026-12-11-night11-1-sweep.md`: doc 12's two "For #912" bullets (785b-5b and 785b-6b) and its 785b-8 "once per line of text"; doc 09's "No backup shows a size" (the store's own accounting; its lines carry counts); `help/outline.json` (no "its size"); the comment on `ReferenceImportWording.size(_:)` (no trail line uses it; the zip's room check and Copy a Page do). Under `contracts/` (listed as asked): `contracts/README.md` 650 (`pruneCases` 5, `sizeCases` removed) and 2146 (the `sizeCases` sentence replaced by a note that it was removed); `course-management.json` 2611 `knownLimits` (the first "counted by its logical size" dropped); `toolchain.json` 68 wrangler `why` (the publishing path was re-measured on 2026-12-11; the one failure is Cloudflare's, the same on 4.156.0). The `ReferenceImportWording.swift` comment is under `mac-app/` (comment only), so the self-check's `mac-app/` diff is not empty for that one line.

## Set aside

- An Archived SECTION whose unpack meets a full disk: `Extract` passes the section folder's name ("section2") as the code, so the alert reads "section2 was left as it was, because the disk it is on ran out of room while the backup was being opened." How a teacher reaches it: restoring an archived section onto a disk with almost no room left. If never handled: the sentence names the section folder instead of the course; nothing is lost and the meaning is clear.

## Parked

None.

## For the director

Every sentence a teacher can now see, word for word:

- Restore… (Restore from Backup…'s whole course, Get Ready's Restore Course) and Restore Section N, a backup that will not unpack: title "This backup could not be opened." over "Your course has not been changed. The backup file is damaged or incomplete, which can happen when a sync service such as iCloud Drive or OneDrive has not finished downloading it. Wait a few minutes and try again, or choose another backup."
- Back Up Now, a plain failure (every failure today): title "The backup could not be saved." over "Your course has not been changed. This can happen when the working folder is busy syncing or cannot be reached. Try again in a moment. If it happens again, check that the working folder is available."
- Every section unpack (Restore Section N, the assistant window's section restore, an Archived section), a full disk: "ICS3U was left as it was, because the disk it is on ran out of room while the backup was being opened." under "Could not restore ICS3U" at the Backups doors (the system's words before).
- Unchanged: the assistant window's section restore and an Archived section of a backup that will not unpack still say "The archive could not be opened: it is damaged or incomplete".

## Self-check

1. Tests-first commit built in VM B (after the full runtime fetch, which runs `fetch-runtime.ps1` whole) before the push. 2. `git grep -n "new CourseRestorer.BackupWillNotUnpack"`: one place (`RestoreSwap.cs`); one function gives each alert; no `.Message.Contains` or string compare decides a case (type checks only). 3. `git diff --stat` on `contracts/` and `mac-app/` empty in the product commits; the LOW commit touches three `contracts/` files and one `mac-app/` comment, as the director asked. 4. Must-fail rows ASCII, each `old` once. 5. Both pairs pinned against the contract by key (`BackupCouldNotBeOpenedIsRussellsWords`, `SharedMediaWordingContractTests`), plus the literals; the MP2 ledger row and the trail row's "backup could not be saved" gone. 6. No interim sentence; the one edge case only in "Set aside".
