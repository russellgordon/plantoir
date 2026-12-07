# 785b-6d (#785): the reference doors read a small backup as a whole course, pictures included

Branch `issue/785b-6d-the-reference-doors-read-a-small-backup-as-whole`, base 7a58e41a3 (6c). Tests first eeb146bb6, implementation 4a4baec2e. `contracts/` touched (`backups.sharedMedia.restoreRule`): both gates, batch B. Merge of `origin/dev` before the last run: already up to date.

## For PROGRESS

- One way to find a backup's store: `SharedMediaStore.forBackup(at:)`, the `courses` folder three folders above the zip (`<courses>/_backups/<CODE>/<zip>`). A zip from elsewhere gets a store that holds nothing it lists: the "none found" case, no special path.
- One filling: 6a's closure body moved into `SharedMediaStore.putPicturesBack(unpackedAt:intoCourseAt:currentCourseFolderURL:backupFileName:holding:)` (list, `beginRestore`, `holding` gets the restore at once so the caller's `defer` ends it, fill when `canBeRestored`, returns the paths not put back). `WholeCourseRestore`'s `putMediaBack` closure now calls it; behaviour unchanged (CourseRestorerStagedTests, WholeCourseRestoreDoorTests, RestoreRecoveryTests green).
- Import for Reference: `ReferenceZipSource.openNow`, after the one-course-folder check, calls `ReferenceZipSource.putPicturesBack(from:openedInto:courseFolderURL:)`: the same filling with `currentCourseFolderURL: nil`, `end()` in one `defer`, then `refuseUnlessItsMediaWasPutBack`. A whole zip passes untouched (no store asked or made). None found: opened folder removed, refused with `mediaNotPutBack`. List unreadable: refused with `listUnreadable`'s contract sentence. Any other failure of the fill (a folder that cannot be made): the zip's existing "could not be opened" sentence, so no path or system words reach the teacher. Some missing: goes ahead; `fill` writes the trail's count.
- Replace and settle: `ReferenceReplacer.namesABackupHolds(atPath:)` (beside `zipListing`): the zip's names, plus, when the listing holds `.plantoir-backup.json`, every listed picture the backup's store holds (`pathsNotHeld(by:)`), named `<zip's top folder>/<list path>`; an unreadable list is "could not be read". `checking` and `backupThatHolds` call it; `zipListing(` is now called in sources only inside it. `compare` unchanged.
- Contract `restoreRule`: one sentence naming the two reference doors. Doc 09 "Small backups": one bullet.
- The settle had a test seam (`ReferenceReplacer.sweepLeftovers(inCoursesDirectory:)`), so it is pinned by `testTheSettleFindsASmallBackupThatHoldsTheOldCopy`, not a source scan.

## For documentation 12

Windows' reference import (#823) and reference replace (#826), with its settle of an unfinished replace, read a small backup by the same rule as a restore: one store per working folder, the `courses` folder three levels above the zip. Import puts the pictures back into the opened course (none found: refused with `mediaNotPutBack`, nothing brought in; some missing: goes ahead, trail count only). The replace's check and the settle count a listed picture as in the backup only when the store holds it, checked against its checksum, named under the zip's own top folder. Grep: no Windows test reads `restoreRule` (only two 785b notes mention it).

## Every reading door (search by how a zip from `_backups` flows into an unpack or a listing)

Searched for the programs that read a zip (`/usr/bin/ditto`, `unzip`, `zipinfo`, `tar`) across `mac-app/QuartzTeachers`: seven files.
- `WholeCourseRestore` / `RestoreSwap`: whole-course restore (6a, 6b).
- `CourseRestorer` (section and Archived restores, `unpack`) and `OneSectionRestore.readFacts`: 6c.
- `ReferenceZipSource.openNow`: Import for Reference (this piece).
- `ReferenceReplacer` `checking` and `backupThatHolds`: replace check and settle (this piece).
- `SharedMediaStore` itself (its list from inside a zip).
- `BackupSizes` (piece 7) reads file sizes only, no zip program. No door outside the brief writer's list found.

## Must-fail lines

Full lines in `785b-6d-mustfail.log`; each built, run, restored by `git checkout`. 4 of 4 RED.
- M1 (`openNow` skips the fill): `ReferenceCreationTests.swift:1003` (picture nil), `:1005` (list left beside the course).
- M2 (fill even when `canBeRestored` false): `ReferenceCreationTests.swift:1028` (opened, not refused), `:1032` (opened folder left).
- M3 (every listed picture added without `pathsNotHeld`): `ReferenceReplacerTests.swift:1108` (nil, not `backupIsIncomplete`), `:1109`, `:1111`.
- M4 (`backupThatHolds` calls `zipListing`): `ReferenceReplacerTests.swift:1136` (0 outcomes), `:1137`, `:1138`.

## Runs

- Red, tests-first eeb146bb6 (`.dd/run-red.log`, then `.dd/run-red2.log` after the replace fixture was corrected, see Left for the next piece): `testImportingASmallBackupBringsItsPictures` (`ReferenceCreationTests.swift:1003` "The picture did not come in with the course.", `:1005`), `testImportingASmallBackupWithNoPicturesFoundIsRefused` (`:1028` opened, `:1032`), `testAReplaceTrustsASmallBackupThatHoldsEveryPicture` (`ReferenceReplacerTests.swift:1100` "backupIsIncomplete", `:1101`), `testTheSettleFindsASmallBackupThatHoldsTheOldCopy` (`:1136`, `:1137`, `:1138`). Guards green on the base: `testImportingAWholeZipIsAsToday`, `testAReplaceRefusesASmallBackupWhosePictureIsNotHeld`.
- Final, 4a4baec2e (`.dd/run-impl.log`): 325 tests, 0 failures. Classes: ReferenceCreationTests, ReferenceReplacerTests, ReferenceImportTests, ReferenceShelfTests, SharedMediaContractTests, SharedMediaStoreTests, UndoWriterScanTests, BackupTests, QuestionKeysTests, UndoRenameFolderStepTests, CourseRestorerStagedTests, RestoreRecoveryTests, RestoreWholeCourseContractTests, RestoreDuringAFolderRenameTests, StartOfYearRestoreOfferTests, UndoRestoreSetAsideRestoreTests, WholeCourseRestoreDoorTests (every class naming `ReferenceZipSource`, `ReferenceReplacer`, `WholeCourseRestore` or `putMediaBack`). `UndoWriterScanTests` counts unchanged (no new writing call in `ReferenceZipSource.swift`; the writes are the store's).

## Left for the next piece

- **For 5b (found here, measured):** writing a small backup of a LOCKED reference course fails. With the course's `Media/diagram.png` locked by `ReferenceLock.lock`, `writeSmallBackup` threw and the replace refused with `couldNotBackUp` (`.dd/run-red.log`, `ReferenceReplacerTests.swift:1097`); with the picture unlocked, it succeeded. So when 5b makes the copy before a reference replace small, every replace of a reference course with pictures would be refused unless the store's copy drops the lock (immutable) flag. The replace tests here add the picture after the lock, and say so.

## Parked

- A small backup carried to another working folder (or a zip renamed or moved out of `_backups/<CODE>/`) and imported for reference finds no pictures and is refused with `mediaNotPutBack`; is that right? (Reached by copying a backup zip by hand.)

## For the director

Sentences a teacher can see: none new, none changed. One existing sentence is newly shown at a new place: Import for Reference of a small backup none of whose pictures can be found shows `backups.sharedMedia.wording.mediaNotPutBack`, word for word as the restore shows it, e.g. "The pictures in the backup of ICS3U-2025 made December 6, 2026 at 10:15 AM were not put back, so nothing was changed." (the backup named by `{CODE}` and `{WHEN}` through `BackupItem`'s reading, no file name). `listUnreadable` likewise can now appear there.

HIG: "Writing" read live 2026-12-07 ("Choose simple, plain language … avoiding jargon"; "Check each word to be sure it needs to be there"): the sentence names no mechanism and fits an import as well as a restore ("nothing was changed" holds: nothing is brought in).

Self-check: 1 yes (tests-first compiles, red lines quoted, two guards named); 2 yes (`forBackup(at:)` the one way for both doors; `zipListing(` called in sources only inside `namesABackupHolds`); 3 yes (no new sentence; the refusal is `mediaNotPutBack`'s; the trail carries `fill`'s count only); 4 yes (seven files, all matched); 5 yes (house-style grep over added lines empty; `SmallReferenceBackupFixture` has MARK sections, extensions marked); 6 yes (nothing new on screen, no Windows code, no edge case built).
