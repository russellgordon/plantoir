# 785b-5b0 (#785): a locked picture is kept and put back

Branch `issue/785b-5b0-a-locked-picture-is-kept-and-put-back`, base b81b47e78 (6d). Tests first 42912727e (compiles, red), implementation in the commit after it. `contracts/course-management.json` touched (`restoreWholeCourse.wording.onePictureNotPutBack` and the `joins` text): both gates, batch B.

## For PROGRESS

- `SharedMediaFiles.copy` clears the lock flags `uchg` and `uappnd` on a clone that carries either, keeping every other flag (`SharedMediaFiles.clearFlags`: `openat`, `fstat`, then `fchflags`; it cleared every flag until the L1 fix below) before the xattr and mode steps; if the flags cannot be cleared the copy is removed and the copy fails. The `fcopyfile(COPYFILE_DATA)` fallback carries no flags, so nothing is added there. One place: the backup's `keep` and the restore's `fill` both copy through it.
- `CourseRestorer.problemWhenTheUnpackerFails(said:courseCode:)` (new seam, used by `CourseRestorer.unpack`, which now reads `ditto`'s standard error before waiting): a full disk (`RestoreSwap.saysTheDiskIsFull`) is `courseRanOutOfSpace`, which says `RestoreWholeCourseWording.ranOutOfSpace`; anything else is `archiveUnreadable(reasonWhenTheUnpackerFails)` as before. `ditto`'s words go to `AppLog.restore` (new `Logger` category "restore"), course code public, the words `privacy: .private`. No trail event.
- L1: `ImportCoursesForReferenceSheet.zipTrailLine` is "a zip was not read for reference — <real file name> — <sentence shown>".
- L3: `RestoreWholeCourseWording.picturesNotPutBack(paths:)` says one picture in the singular, from the new contract key.
- L4: `testImportingASmallBackupBringsItsPictures` takes `SharedMediaLock.exclusiveIfFree` on the store's lock after `openNow`.
- 6d's replace tests now lock the reference course while it already holds `Media/diagram.png` (asserted locked), no workaround.

## What the whole zip does with a locked picture (measured, macOS 26, this Mac)

A course whose `Media/a.png` carried `uchg`: `zip -r -q -X` then `ditto -x -k` (the whole backup and the whole restore) put `a.png` back with no flags (`ls -lO`: `-`). `zip -X` stores no BSD flags. So the small restore matches it: every copy is unlocked. `testASmallBackupOfALockedCourseIsKeptAndPutBack` measures both side by side on every run (the real `CourseArchiver.backingUp` beside the small backup) and asserts the restored pictures' flags are equal and 0. Also measured with a C program: `fclonefileat` of a locked file gives flags 0x2 (`uchg`); `fchflags(fd, 0)` on an `O_RDONLY` descriptor of the clone succeeds and the clone then unlinks; `fcopyfile(COPYFILE_DATA)` gives flags 0.

## The one sentence added (L3)

HIG "Writing" read live 2026-12-07 (developer.apple.com, writing.json): "Be clear. Choose words that are easily understood and convey the right thing. Check each word to be sure it needs to be there." Word for word, contract `restoreWholeCourse.wording.onePictureNotPutBack`:

"A picture from the backup could not be found, so it was not put back in the Media folder: {PICTURE}."

e.g. `A picture from the backup could not be found, so it was not put back in the Media folder: "unit 2/graph.png".` Two or more keep `picturesNotPutBack` unchanged. No mechanism word (the contract test bars THE MODEL line 4's words in it too).

## Tests

- New, `SharedMediaStoreTests`: `testASmallBackupOfALockedCourseIsKeptAndPutBack` (written, listed in `_backups/ICS3U`, store holds every picture unlocked, no `.incoming-`, restores both pictures byte for byte, flags as the whole zip's), `testARestoreFillsFromALockedLiveCourse` (store emptied, live course locked: both pictures from the course, unlocked, no `.incoming-` in the payload), `testTheStoresTemporaryFilesAreRemovableAfterAFailure` (a damaged copy in a locked course: a tidying store leaves no `.incoming-`; a crashing one leaves one, unlocked and removable).
- New, `CourseRestorerStagedTests`: full disk says `ranOutOfSpace`; any other failure says the fixed reason (guard, green on the base); a source check that the seam writes `AppLog.restore` with `privacy: .private` and no `ActivityTrail`.
- New, `ReferenceImportTests`: `testARefusedZipsTrailLineNamesItsRealFile`.
- Changed: `RestoreWholeCourseContractTests` (one picture against `onePictureNotPutBack`, two against `picturesNotPutBack`), `WholeCourseRestoreDoorTests.testTheRestoredAlertNamesThePicturesNotPutBack` (one picture missing, so the singular key; run here because the sentence it reads changed), `ReferenceReplacerTests.replaceWithASmallBackup`, `ReferenceCreationTests` (L4).

## Runs

- Red, tests first (`.dd/run-red.log`): 263 tests, 25 failures, every one a new or changed assertion (the L4 pin is green on the base, as expected: the release was already right; F6 proves it can go red).
- Final (`.dd/run-impl.log`): 263 tests, 0 failures. CourseRestorerStagedTests 30, OneSectionRestoreTests 28, ReferenceCreationTests 14, ReferenceImportTests 33, ReferenceReplacerTests 22, RestoreWholeCourseContractTests 8, SharedMediaContractTests 19, SharedMediaStoreTests 31, SharedRulesContractTests 67, WholeCourseRestoreDoorTests 11.

## Must-fail

`785b-5b0-mustfail.log`: F1 (copy keeps the flag), F2 (no disk-full check), F3 (no log line), F4 (trail without the name), F5 (plural for one), F6 (import keeps the store) all RED, 6 of 6.

## Nothing locked left on this Mac

`SharedMediaStoreTests.tearDownWithError` now runs `ReferenceLock.clearLock(at:)` over the test's whole folder before removing it; `ReferenceReplacerTests` and `ReferenceCreationTests` already clear their root in tear-down. Checked after the red, final and both must-fail runs: `find $(getconf DARWIN_USER_TEMP_DIR) -flags +uchg -newer .dd/run-red.log` finds 0 files. (65 older locked files from other classes' runs, dated September to November, are there; not touched.)

## For #912 (Windows)

NTFS has no `uchg`; Windows' reference lock is the read-only attribute (`Plantoir.Core/Models/ReferenceLock.cs` 164). Its store, when built, must leave every copy it makes without that attribute, whatever the source carried, and match its own whole-zip restore; whether its copy call carries the attribute is to be measured there.

## Parked

- If `fchflags` fails on a clone the store just made (not met on APFS for the owner), the copy is reported failed and its removal may fail too, leaving one unfinished copy the sweep cannot remove.

## For the director

Sentences a teacher can see: one new, `onePictureNotPutBack` (above), in place of the plural for exactly one missing picture. A section restore on a full disk now shows the existing `ranOutOfSpace` sentence ("ICS3U was left as it was, because the disk it is on ran out of room while the backup was being opened.") instead of "The archive could not be opened: it is damaged or incomplete". No trail event added; one trail line changed (L1, the real zip name added).

Self-check: 1 yes (tests-first 42912727e compiles and is red, lines in `.dd/run-red.log`); 2 yes (one fix in `SharedMediaFiles.copy`, both `keep` and `fill` through it); 3 yes (whole zip measured, restored pictures unlocked, matched and asserted per run); 4 yes (L1 to L4 and the full-disk fix done; L2 to `AppLog` only); 5 yes (house-style grep over added Swift lines: no `DispatchQueue`, `map`, `filter`, `reduce`, `$0`, sleep; new extensions have `// MARK: -`); 6 yes (no new trail event, no Windows code, no edge case built; one parked); 7 yes (nothing locked left, checked).

## Review 1, L1 and L2 (2026-12-07)

- **L1, a filesystem-compressed picture.** `SharedMediaFiles.clearFlags` set every flag to 0, which also cleared `UF_COMPRESSED` (0x20) on the store's clone; such a clone then reads as 0 bytes, so the re-hash refused the small backup (`storeCopyDidNotMatch`). Reviewer's C-style measurement, kept: a 75,001-byte file written with `ditto --hfsCompression`, cloned with `fclonefileat`; the clone's flags read 0x20; after setting them to 0, flags 0 and size 0. Fix: `fstat` the copy, and when it carries `UF_IMMUTABLE` or `UF_APPEND`, write its flags back with only those two cleared; every other flag stays. A copy with neither is not touched.
- Test: `SharedMediaStoreTests.testACompressedPictureIsKeptWholeAndPutBack`, unlocked and locked. Two 75,000-byte pictures (1,000 random bytes repeated 75 times) are rewritten with `ditto --hfsCompression` and asserted to carry `UF_COMPRESSED`, locked ones too (measured on this Mac: a single short pattern repeated did NOT compress, flags 0, which is why the picture is built that way). The small backup is written, each store copy holds the original bytes and no lock flag, and a restore puts both pictures back intact from the store and again from the live course with the store emptied.
- Red first (c80558935, `.dd/run-l1-red.log`): `locked false` and `locked true` both refused with `storeCopyDidNotMatch`. Green with the fix (`.dd/run-l1-green.log`): SharedMediaStoreTests 32, SharedMediaContractTests 19, CourseRestorerStagedTests 30, ReferenceReplacerTests 22, UndoWriterScanTests 6; 109 tests, 0 failures. The existing locked-picture tests stay green. `UndoWriterScanTests` count unchanged (still one `fchflags`). Nothing locked left: `find $(getconf DARWIN_USER_TEMP_DIR) -flags +uchg -newer .dd/run-l1-red.log` finds 0.
- **L2, the wrong `errno`.** `copy` now keeps the failing call's `errno` across the unlink that follows (both the flag-clearing failure and the `fcopyfile` failure), and `clearFlags` keeps it across its own `close`, so `keep`'s `couldNotSave` words describe what failed. No test: clearing a lock flag on a clone the store has just made, as its owner on APFS, was not made to fail without a new seam.
- For #912 (Windows): if its store ever takes attributes off a copy, it takes off only the read-only lock, never the compressed attribute or any other.
