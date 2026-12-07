# 785b-2 (#785, F2): the Media walk refuses, by name, before the store is touched

Branch `issue/785b-2-the-walk-refuses-before-the-store-is-touched`, stacked on
piece 1 (`origin/issue/785b-1-a-first-sight-is-never-in-the-future`, 458dad6c0).
Touches `contracts/`: both gates, batch gate A.

## For PROGRESS

- `SharedMediaStore.writeSmallBackup` walks the course's Media folder FIRST,
  after the name and `nameAlreadyTaken` checks and before
  `createStoreFolders()`, the course's backups folder and the shared lock.
  Hashing stays under the lock (step 2). The doc comment's numbered order
  gains step 0.
- `walkMedia(inCourseAt:namesLeftOut:refusingNamesTheListCannotCarry:)`,
  passed through `walk`. With it on, every KEPT child (after `namesLeftOut`,
  after the "leads nowhere" skip, a folder or a regular file) is judged by
  `SharedMediaList.isSafeMediaPath(childPath)`; a refusal throws the new
  `Problem.mediaNameCannotBeKept(String)` with the path inside Media as
  listed. The writer passes true; `checksumsOfMedia` (the restore's search)
  passes false and keeps `try?`.
- The new case's words: "<path> has a name a backup cannot keep, because it
  holds a backslash, so no backup was saved. Rename it, then try again."
  (piece 3 moves it into the contract).
- The entry limit (`mediaHasTooManyEntries`) is unchanged in code; it now
  comes before anything is written because the walk does. No new test for it
  or for loops (by reading: same walk, earlier call).
- The read-back decode in `zipPages` (`zipFailed("the list inside the zip
  could not be read back")`) stays as a guard; after this piece no known
  name reaches it.
- Tests (SharedMediaStoreTests, MARK "Refused before the store is touched
  (785b-2)"): file `Media/back\slash.png`, folder `Media/a\b/c.png` refused
  as `Media/a\b`, a backslash before a combining mark (`Media/\\\u{0301}x.png`,
  added for M3), each in a fresh working folder (no store made, nothing in
  `_backups/ICS3U`) and in a second working folder whose store already holds
  MPM2D's backup (the whole `_backups` tree, names and bytes, identical);
  `testTheRestoresSearchOfTheCourseStillReadsEveryName`; and
  `testABackupWhoseListCouldNotBeReadIsNeverPublished` gains
  `storeEntryCount == 0`.

## For documentation 12

#912's writer (owed items 3, 10, 11) walks the Media folder first and refuses
before the store, its folders or the course's backups folder are touched: a
file or folder whose path the list's own path rule refuses (file-formats.json
→ `sharedMediaStore`; a backslash in a name) is refused naming that path, and
more than 200,000 entries is refused, both before anything is copied. The
restore's search of a course's current Media does not apply the name rule.
`grep -rn "writeRule" windows-app/`: no match, so no Windows test reads it.
(F5, a course folder that cannot be listed, is parked: see below.)

## Must-fail lines

`windows-app/notes/785b-2-mustfail.log` (each sabotage built, run, failing
lines kept, source restored byte for byte by the script).

- M1 walk after `createStoreFolders()`: RED, 3 failures, "no store was made"
  in the file, folder and combining-mark tests.
- M2 name check removed: RED, 19 failures (`zipFailed` instead of the case,
  store made, `_backups` tree changed, `storeEntryCount` 1).
- M3 hand-written `name.contains("\\")` instead of `isSafeMediaPath(childPath)`:
  RED, 6 failures, all in the combining-mark test (added for this). Judging the NAME through
  `isSafeMediaPath("Media/" + name)` is the same rule part by part, so
  nothing fails and nothing should.
- M4 `checksumsOfMedia` passes true: RED, 2 failures (nil; `[]` not the path).
- M5 not run: F5 parked.

## Runs

- Tests first, on the base (piece 1 + tests): `run-red.log`, 21 tests, 9
  failures, e.g. "the refusal names Media/back\slash.png: Could not write the
  backup: the list inside the zip could not be read back", "no store was
  made", the `_backups` tree differed (".shared-media/files/2c/…"), and
  `storeEntryCount` "("1") is not equal to ("0")". The tests-first commit
  compiles by matching the refusal's words (`localizedDescription` contains
  the path followed by a space), not by naming the case; the code commit adds
  the exact case check.
- Green (`run-final.log`, after merging `origin/dev`: already up to date at
  a45cb9b9d, so no merge commit): SharedMediaStoreTests 22, SharedMediaContractTests,
  UndoWriterScanTests, SharedRulesContractTests, RestoreRecoveryTests,
  CourseManagementContractTests: 140 tests, 0 failures.

## Left for the next piece

- Piece 3 moves `mediaNameCannotBeKept`'s sentence into the contract.
- What a caller does after the refusal: Russell's question 1 (piece 5b),
  answered 2026-12-06 as "handled as a failed backup is today".

## Parked

- F5 (a course folder that cannot be listed is read as "no Media folder"):
  not built, per the ANSWERS of 2026-12-06 (no work for cases outside an
  ordinary course). A teacher reaches it only by removing read permission
  from a course folder in Finder or Terminal; the whole zip of such a folder
  does not fail: it succeeds with an archive that holds only the folder
  entry (measured by review 1; corrected in 785b-3's fix). Build it, and the
  same guard for the whole zip?

## For the director

Self-check: 1 tests-first d5dc9c983 compiles (words, not the case), red 9;
2 one rule: `grep 'ascii: "\\'` in Models/SharedMedia/ finds only
SharedMediaList.swift:251; 3 the walk is step 0, before `createStoreFolders()`
(SharedMediaStore.swift `// 0.` then the lock); 4 `checksumsOfMedia` passes
false, test green; 5 UndoWriterScanTests green at 36 (no writing call added);
6 style grep empty, no new type; 7 contract `writeRule` and doc 09 say the
same; no Windows code changed (notes only); 8 no caller, no fallback, nothing
a teacher sees; F5 parked, not built.
