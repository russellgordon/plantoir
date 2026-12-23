# 3c-3: groups on the reference shelf, the file and the rules (#827, core), Windows

Started 15:27 on 2026-12-23; hard stop 18:06. Branch `issue/827-a-groups-core-win` from `origin/dev` 7eb114a4c. VM A.

- Premise checked: `referenceCourses.groups` and `referenceShelf` hold the cases the brief counts; nothing under `contracts/` changed. No interface, so no HIG page applies.
- What was built is in `documentation/12-windows-app.md`, "Groups on the reference shelf: the file, the rules and the steps".
- Remove Group: one Windows step can hold several courses, so it was built and is undone and redone with two courses in the tests.
- Left: Restore from Backup when its course is gone (`UndoRestoreBackupStep`), and 3c-1's landing, which joins when both are merged.
- The ledger keeps `newCourseForReference`, `keepACopyForReference` and `importForReference` (and action-205 to action-228): the two that are built are pinned by `ReferenceShelfTests`, not yet by the mac's recording.
- Proof, VM A. Red at 108943ad3: `ReferenceShelfTests` 18 of 19 failed (the words had no stub). Green with its neighbours, the mac's recorded steps and action-175 to action-204 among them: 596 of 599 at 6e7f8f60c; the two failures were the new tests' own reading of the trail, and then their asking for the file's bytes back after an Undo: a member an Undo puts back may stand after the others, by the member rule (`opKinds.editJSON`), so they now ask for the same values. At c97bdb746 `ReferenceShelfTests` passed, 19 of 19. Window tests with `Reference` in their names, at 23072a6f5: 11 of 12. The one failure, `ImportForReferenceUiTests`, compares the import sheet with the contract's `explanation`, which already names backups and archives: a sentence held for #823's zips, red on `dev` too by its text. With that one line left out (a probe, not pushed) it passed, so an import lands, is filed and is locked as before.
