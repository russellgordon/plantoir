# 873-3b2: what the archive made first does not hold is kept, never removed with the copy set aside (#873, the mac's #909), 2026-12-07

Branch `issue/873-3b2-not-in-the-archive` from 3b1's pushed head 231c3fac0 (`origin/issue/873-3b1-what-was-replaced-is-kept`, used as it was). Brief `vm-tools/briefs/2026-12-07-873-3b2-what-the-archive-does-not-hold-is-kept.md`.

## For PROGRESS

- `RestoreSwap.ArchiveListing` (the mac's `ArchiveListing`): `Read(zip)` opens the zip with `ZipFile.OpenRead` and reads `ZipArchive.Entries` (the central directory; nothing unpacked); each file by its path inside the course (the first path part taken off) in composed form, with `ArchiveEntry(Size, RecordedUtc)` (`ZipArchiveEntry.Length`, `LastWriteTime.UtcDateTime`), and every folder those paths pass through; null when the zip cannot be read (missing, cut short, not a zip). `FileAt`, `HoldsAnything`.
- `RestoreSwap.HeldByTheArchive(inside, FileInfo, listing, archiveBegan)` (the mac's 1551): listed with the same size, recorded within `ZipTimeRoundingSeconds` (2) of the last write time, neither creation nor last write time at or after `archiveBegan`; UTC throughout.
- `RestoreSwap.WhatTheArchiveMayNotHold(aside, listing, archiveBegan, leftOutOnPurpose)` (the walk of the mac's 1371): a stack walk with `AttributesToSkip = 0` (hidden files judged the same way); `UndoLinks.Look` is the one "is this a link?" (never followed; picked as the link unless the listing holds anything at its path); a name in `LeftOutNamesKeptAtAnyDepth` picked whole and not looked inside (`IsLeftOutAndKeptAtAnyDepth`, for 3c); `LeftOutNamesMadeAgain`, or at or inside a `leftOutOnPurpose` folder (`UndoOp.PartInside`, the one "at or inside"), passed over; a file not held picked.
- `RestoreSwap.KeepInANotInTheArchiveFolderSayingWhich` (the mac's 1485; `KeepInANotInTheArchiveFolder` 1469 without the list, for 3c): the folder from 3b1's one place-finder (`UnusedPlaceInTheBackupsFolder`: `<CODE> not in the archive <stamp>`, then ` (2)`), each picked path moved by `CourseRestorer.MoveEntry` (a rename) to its path inside it; returns where (inside the working folder), whether everything moved, and which moved. Nothing picked: no folder made. Nothing reached it: not named.
- `FinishAfterTheCommit(staging, record, courses, hooks, liveArchive)`: the other branch, when the record does not keep what was replaced: the listing of the live restore's archive or `ArchiveNamed(record, courses)` (873-4c's settle passes none), `ParsedMoment(record.ArchiveBegan)`, the walk, the mover; anything not moved: `Finished(Tidied: false, …)`, nothing removed, the `done` record stays. `Restored.KeptWhatTheArchiveMayNotHoldAt` set (nothing on screen: `keptWhatTheArchiveMayNotHold` stays under `Reason873Shown` for 873-9).
- The record: `Restore(…, archiveBegan)` writes, in the `unpacking` record, `archiveBegan` (`RestoreRecord.MomentTextRoundedDown`: ticks cut to the millisecond) and `leftOutOnPurpose` (`CourseArchiver.PlantoirAddOnsIn`, absent when none), only when there is an archive. `RestoreRecord.ParsedMoment`.
- `CourseArchiver.PlantoirAddOnsIn` is internal and returns paths inside the course with `/`; `ZipFolder` and the record both call it: one rule.
- The door: `CourseRestorer.RestoreWholeCourse` takes `archiveBegan = DateTime.UtcNow` just before `ArchiveCourseWithoutRemoving` and passes it through `RestoreWholeCourseFrom` with the archive; an arrival passes neither.
- `NotInTheArchiveName` (`keptFolders.names.notInTheArchive`), `LeftOutNamesKeptAtAnyDepth`, `LeftOutNamesMadeAgain`, `ZipTimeRoundingSeconds`.
- Ledger: `RestoreWholeCourseFaultCases` row 19 out; `Reason873KeptFolders` removed (nothing else used it; no other reason sentence named the listing or the deeper names). Writer scan: `RestoreSwap.cs` 14 to 16 (the kept folder made, and each picked path's parent made in it).

## The replays

- `faultCases` 19: `deeperLeftOut` laid (each path written into the live course before the archive), `keptIn: notInTheArchive` checked (exactly those paths, by their content, under the folders named `ICS3U not in the archive` and a space). Lesson 4: the two other rows still held (`refused immediately before the swap`, the small backup) stop at their fault keys, before `keptIn` is read.
- `EveryNotInTheArchiveCase`, a theory over all 11 rows by name, each act after the mac's 220 to 300. Arrivals are made in the fixture's own folder, given creation and last write times an hour before the archive began, then moved in by a rename (`File.Move`, over `index.md` for the replaced row; `Directory.Move` for the folder). Windows' one difference, named in the test: `hiddenEditedAfterTheArchive` also gives `.internal` the Hidden attribute, since on Windows hidden is an attribute and not only a leading dot.
- The replay passes `archiveBegan` (the fixture's `ArchiveBegan`, its archive's start to the second) wherever it archives first.

## For documentation 12

- The listing rule: after a restore archived first, every file of the set-aside copy the archive's own listing (its central directory, `ZipArchive.Entries`) does not hold as it is now (same path in composed form, same size, recorded within two seconds, neither made nor changed at or after `archiveBegan`), and every `.git`, `node_modules`, `dist`, `build` or `out` below the top, is moved to `courses\_backups\<CODE>\<CODE> not in the archive <stamp>\` before the copy is removed; a move that fails removes nothing.
- The record's two fields: the `unpacking` record of a restore archived first carries `archiveBegan` (taken by the door just before the archive, rounded down to the millisecond) and `leftOutOnPurpose` (Plantoir's own add-on folders, by `CourseArchiver.PlantoirAddOnsIn`, the rule the archive follows).

## What was measured

VM A (Windows 11 ARM64 in Parallels, drive C: NTFS, time zone Eastern Standard Time, -05:00), 2026-12-07, the built `Plantoir.Core.dll` (`CourseArchiver.ZipFolder`) read back with `ZipFile.OpenRead`:

- A Windows-made archive records a file's last write time rounded DOWN to the even second, as local time: `index.md` last written 07:56:02.611Z recorded 07:56:02.000Z (0.611 s earlier); `.obsidian/app.json` the same (0.611 s earlier, a hidden-by-name file judged alike); a file set to 10:15:03.789Z recorded 10:15:02.000Z (1.789 s earlier). `LastWriteTime` reads back with this computer's offset (-05:00), so in UTC it matches. Sizes listed equal the files' (4 and 4). So a held file is always within 2 s, and never later than its own time.
- On NTFS, a file copied (`File.Copy`) is made anew (created 07:56:02.700Z) and keeps its last write time (2026-01-01 09:00Z); a file moved (`File.Move`, same volume) keeps both (2026-01-01 09:00Z). A drag in Explorer on one volume is a move; between volumes a copy. So an arrival by a move or a copy can carry a last write time older than the archive: the listing, not the clock, is what keeps it.

## Red lines (tests first)

Tests-first commit **dc9dbe46b** (compiles; the API shape only: the names, the lists, `ArchiveListing` returning nothing, `archiveBegan` passed and not used), VM A, `RestoreWholeCourseContractTests`: 13 failed of 73: `EveryFaultCase` row 19 (now laid, out of the ledger); `EveryNotInTheArchiveCase` for `archiveUnreadable`, `folderMovedInWithOldDates`, `replacedBySameSizeWithOldDates`, `editInPlaceAfterTheArchive`, `movedToTheTopWithOldDates`, `movedInWithOldDates`, `deeperLeftOutName`, `hiddenEditedAfterTheArchive`; `AFileOfTheSamePathAndTimesButAnotherSizeIsKept`; `TheRecordOfAnArchivedRestoreSaysWhenTheArchiveBeganAndWhatItLeftOut`; `TheListingOfAWindowsMadeArchiveNamesEachFileWithItsSize`; `WhenTheNotInTheArchiveFolderIsRefusedNothingOfTheCopyIsRemoved`. Green on 3b1's behaviour, as the brief expected: `nothing changed`, `deeperMadeAgainName`, `addOnLeftOutOnPurpose` (3b1 removed the copy with nothing kept); also `AnArchiveCutShortReadsAsNoListing` (the stub read nothing) and the two name facts (the names were in the API shape). `AFileMadeAsTheArchiveBeganIsKeptThoughTheListingMatchesIt` was added after the code (0f29d02db), for must-fail row 4 (below): no contract row turns on `archiveBegan` alone.

## Runs (VM A, once each)

On a2a6b20b3 (the code): `RestoreWholeCourseContractTests` 73/73, `RestoreRecordTests` 11/11, `CourseBackupTests` 15/15, `ArchiveRoundTripTests` 3/3, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78. On 0f29d02db (the archiveBegan fact): `RestoreWholeCourseContractTests` 74/74; app build (x64 Debug) succeeded. 194 of 194.

## Must-fail lines

`vm-tools/guest/873-3b2-mustfail.json`, ten rows; every `old` and `new` ASCII, each `old` once in `RestoreSwap.cs` at the head. Seen in my own run (each row alone on a temporary commit never pushed, the class run, the tree restored):

1 recorded-time check dropped: RED `replacedBySameSizeWithOldDates`. 2 size check dropped: RED `AFileOfTheSamePathAndTimesButAnotherSizeIsKept`. 3 listing ignored: RED `movedInWithOldDates`, `folderMovedInWithOldDates`, `movedToTheTopWithOldDates`, `archiveUnreadable`. 4 archiveBegan not compared (`AFileMadeAsTheArchiveBeganIsKeptThoughTheListingMatchesIt`): not seen (the VM answered "PrlJob_GetResult: Invalid argument"). 5 hidden passed over: RED `hiddenEditedAfterTheArchive`. 6 deeper left-out name passed over: RED row 19 and `deeperLeftOutName`. 7 made-again name kept: RED `deeperMadeAgainName`. Rows 8 (`addOnLeftOutOnPurpose`), 9 (`archiveUnreadable`), 10 (the refused-folder fact): not run by me; stopped by the director, for the clerk's proof. Note: `editInPlaceAfterTheArchive` is not the row archiveBegan turns red in this replay (its recorded time is a minute from the edit), hence row 4's own fact.

## Left for the next piece

Nothing of this brief. 3c calls `WhatTheArchiveMayNotHold`'s rule through `IsLeftOutAndKeptAtAnyDepth` and the mover `KeepInANotInTheArchiveFolderSayingWhich`; 873-4c calls `FinishAfterTheCommit` with no live archive (it reads `ArchiveNamed`).

## Parked questions

- A folder of the set-aside copy that cannot be listed (access denied to this account) is passed over by the walk, as the mac's walk passes it over; its files are then removed with the copy if the removal can clear the deny. Keep it whole instead? (A teacher reaches it by denying themselves List folder on a subfolder of the course before a restore.) Recommendation: keep it whole, as a later piece.

## Self-check

1. One invariant; nothing out of scope touched (no 3c walk of a section, no settle, no `writtenAfter`, no alert, no trail line, #912's seam untouched).
2. One function each: `ArchiveListing.Read` reads the listing; `HeldByTheArchive` judges held; `WhatTheArchiveMayNotHold` picks; `KeepInANotInTheArchiveFolderSayingWhich` moves; `CourseArchiver.PlantoirAddOnsIn` the add-ons left out on purpose; `UndoLinks.Look` is the one "is this a link?", `UndoOp.PartInside` the one "at or inside".
3. Every list, name and case read from the contract by key or name (`leftOutNamesKeptAtAnyDepth`, `leftOutNamesMadeAgain`, `names.notInTheArchive`, `notInTheArchiveCases`, `faultCases` 19); row 19 out of the ledger; `Reason873KeptFolders` gone, no reason sentence left naming what this taught.
4. The copy is never removed while anything picked is still in it: `WhenTheNotInTheArchiveFolderIsRefusedNothingOfTheCopyIsRemoved` (must-fail row 10).
5. The tests-first commit dc9dbe46b compiles; its 13 red tests named above.
6. Every must-fail `old` is ASCII and occurs exactly once at the head.
7. No run left going; VM A's lock was mine and is released; the VM is parked.
