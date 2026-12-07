# 785b-5b (#785): every copy Plantoir makes on its own keeps its pictures once, through one door

Branch `issue/785b-5b-plantoirs-own-copies-keep-pictures-once`, base 38a83e195 (5b-0, the whole stack). Tests first 657269486 (compiles, red), implementation 8b056be3b. `git merge origin/dev` before the last run: already up to date, no merge commit. `contracts/course-management.json` touched (`backups.mediaIsAlwaysIncludedWhy`, `backups.sharedMedia.note`): both gates, batch B.

## For PROGRESS

- `BackupOccasion.keepsPicturesOnce` (false only for `.teacherPressedBackUp`); read by the door alone.
- `CourseArchiver.backingUp` (both door functions reach it) names the copy through `backupName(code:stamp:for:inFolder:)` (maker's piece, then `SharedMediaStore.smallBackupEnding` for a small copy; the `-2` counter before both, through `unusedBackupName`) and branches: whole is today's `zipping`, unchanged; small is the new `@concurrent private static keepingPicturesOnce`, which calls `writeKeepingPicturesOnce` (sets `lastZipRanOnTheMainThread`, makes `SharedMediaStore(coursesDirectoryURL:)`, `writeSmallBackup(... rules: archiveRules(forFolderAt:))`, returns `written.zipURL`). `backUpCourse` keeps `beginCopy`/`endCopy` and pruning around both, unchanged.
- A refused copy throws the store's `Problem` (contract words), nothing published, no whole-zip fall-back; no caller changed.
- `WorkspaceModel` about 2493 (owned here): the pressed Back Up's failure now shows `CourseArchiver.sentenceForAFailedBackUp`: a `SharedMediaStore.Problem` as it is, anything else (`zip`'s words, which can name a file under `courses/_backups/`) on the trail as `backup could not be saved` ("ICS3U · could not save a backup: <words>") and the existing `backups.sharedMedia.wording.couldNotSave` on screen. No new sentence.
- `AssistToolRunner.savingACopy`'s trail line records `sizeOnDisk(of: backupURL)`, which for a small copy is the pages zip; the store's own `backup kept its Media files once` line records the pictures added. Left as it is (what a backup's size is for a teacher is piece 7).
- Contract: `mediaIsAlwaysIncluded` stays `true`; `mediaIsAlwaysIncludedWhy` is the final description (pressed Back Up whole; every other copy keeps each picture once and its restore puts them back; the REJECTED lighter backup kept); `sharedMedia.note`'s "NOTHING writes a small backup until 785b" replaced by what the door does now. `SharedMediaStore`'s type comment and doc 09 "Small backups" say the same; doc 09's "For 785b: never fall back" bullet is history in one clause.
- Tests changed because the behaviour changed, not worked round: `BackupTests.testACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp` (name form now ends `_shared-media`; still listed, described and kept as the pressed Back Up); `StartOfYearRestoreOfferTests.testStoppedPartWayCasesAsTheContractSays` (expected `{backup}` now built through `BackupItem.nameAsShown`, as the product already does since 5a-2: the product was right, the expectation used the raw file name); `UndoWriterScanTests` `SharedMediaFiles.swift` 2 -> 3, the third being 5b-0's `fchflags` (5b-0 did not run this class; the door here adds no writing call).
- Brief's sketch name `_menu-section2` corrected to the real `.menu(.classes)` piece `_classes-section2`.

## For documentation 12

- #912 owed items 3 and 11: Windows' backup door writes every copy but the pressed Back Up small, off the UI thread, with the same name rule (maker's piece, then `_shared-media`, the `-2` counter before both); a refused one publishes nothing and is handled by each action as a failed copy is today; no whole-zip fall-back. A failed pressed Back Up shows `couldNotSave`, the program's words to the trail.
- Grep: `grep -rn "mediaIsAlwaysIncluded\|sharedMedia.note" windows-app/` finds nothing outside notes; no Windows test reads either.
- Correction owed in doc 12 about 2738: "#785's first piece (... ; nothing on the mac calls it yet)" is no longer true: since 785b-5b the mac's door writes every automatic copy small.

## Pre-flight (a post-flight after the reorder)

Run after the code, with the read doors' and callers' classes: CourseRestorerStagedTests, WholeCourseRestoreDoorTests, RestoreWholeCourseContractTests, OneSectionRestoreTests, AssistSectionRestoreTests, CourseRestorerTests, ReferenceCreationTests, ReferenceReplacerTests, ReferenceImportTests, StartOfYearTests, StartOfYearRestoreOfferTests, UnitWordRenamerTests, CoursePageCopyTests. Result: no read door refused or mis-read a product caller's small copy (no `mediaNotPutBack`, no reference check finding Media missing). The one failure was the offer test's expectation naming the raw file name (above), a test defect; the product sentence already hid the ending.

## Must-fail lines

Full lines in `785b-5b-mustfail.log`. 5 of 5 RED.
- M1 (`keepsPicturesOnce` true for the pressed Back Up): `CourseArchiverTests.swift:168, 170, 172 testThePressedBackUpIsAWholeZip` (small name, no picture in the zip, store made).
- M2 (false for `.beforeAnAction`): `:190, 195, 199, 206, 209 testEveryOtherOccasionWritesASmallBackup` on `beforeAnAction` only.
- M3 (ending before the maker's piece): `:228, 233 testTwoCopiesInOneSecondTakeTheCounter` ("..._shared-media_classes-section2.zip"), `:236, 237` (`BackupItem.from` nil).
- M4 (`keepingPicturesOnce` `@MainActor` in place of `@concurrent`: dropping `@concurrent` alone would still run off main, its caller being `@concurrent`): `AssistBackupOffTheMainActorTests.swift:113, 132, 151, 345` (`lastZipRanOnTheMainThread` true).
- M5 (a refused small copy falls through to `zipping`): `:248, 257 testARefusedCopyThrowsTheStoresSentenceAndPublishesNothing` (copied; a zip published).
M1, M3, M4 in one build (different tests), M2 and M5 in another; each restored from a saved copy, `cmp` equal.

## Runs

- Red, tests first 657269486 (`.dd/run-red.log`; CourseArchiverTests, AssistBackupOffTheMainActorTests, CourseManagementContractTests): 40 tests, 29 failures, every one a new assertion: `CourseArchiverTests.swift:190 ... beforeAnAction: ICS3U_backup_2026-12-07_..zip` (not small, all three occasions), `:195` zip holds Media, `:199` store 0 not 1, `:209` not small; `:228/:233` whole names; `:248` "a course the store refuses was copied"; `:271` "Could not write the archive..." not `couldNotSave`; `:298/:299` WorkspaceModel shows the error's words; `AssistBackupOffTheMainActorTests.swift:123` not small; `CourseManagementContractTests.swift:697/698` "Until piece 785b moves". Guard green on the base: `testThePressedBackUpIsAWholeZip`. The off-main pin of the small path (`:122`) was red on the base only on the name; its thread assertion is a guard until M4 proves it.
- Final (8b056be3b): run 1 (`.dd/run-final-1.log`) 12 classes, 221 tests, 0 failures (plus one throwaway measuring test, removed, never committed); run 2 (`.dd/run-final-2.log`) 13 classes, 252 tests, 0 failures. 473 tests, 0 failures.

## Left for the next piece

- 7: the trail's bytes for a small copy (`savingACopy`) are the pages zip only; what a backup's size is, is piece 7.
- 8: pruning now removes small assistant and menu copies; the store is swept by 8.

## Parked

- None new. (The 6d parked question on a small backup carried to another working folder stands.)

## For the director

Actions whose saved copy is now small: the assistant's copy before its first change in a conversation (and its `back_up_course` tool), the Section and Classes menus' copy before each change, and the copies saved before getting a course ready for a new year, renaming the unit word, replacing a reference course and Copy a Page. Whole: only the Back Up the teacher presses (and the setup wizard's own zip, not this door).

Measured on this Mac (scratch course in the temp folder, never a working folder): ICS4U with 200 pages and 300 incompressible pictures, 487 MB of Media: whole copy (pressed Back Up) 487,043,410 bytes in 7.69 s; first small copy 48,136 bytes zip in 1.32 s (pictures cloned into the store, APFS); a second small copy 48,137 bytes in 1.01 s (store already holds every picture).

Sentences a teacher can see: none new. The pressed Back Up's failure now shows the existing `couldNotSave` ("The backup could not be saved. Try again.") in place of "Could not write the archive: <zip's words>".

Self-check: 1 yes (tests first compiles, through two seams that kept today's behaviour, and red, lines above; guard named); 2 yes (`writeSmallBackup(` called only in `CourseArchiver.swift` 402; `zipping(` callers unchanged: 171, 267, 358); 3 yes (pressed Back Up name built as before, `zipping` untouched; `git diff 38a83e195` on the callers' files is empty, `WorkspaceModel` 2493 the one owned site); 4 yes (post-flight above); 5 yes (grep for "until 785b", "785b moves", "nothing calls it" in contracts, doc 09 and sources finds only an unrelated `toolchain.json` line); 6 yes (house-style grep over added Swift lines empty; MARK sections stand in the touched types); 7 yes (nothing new on screen, no Windows code, no edge case built).
