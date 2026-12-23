# 3c-3: groups on the reference shelf, the file and the rules (#827, core), Windows

Started 15:27 on 2026-12-23; hard stop 18:06. Branch `issue/827-a-groups-core-win` from `origin/dev` 7eb114a4c. VM A.

- Premise checked: `referenceCourses.groups` and `referenceShelf` hold the cases the brief counts; nothing under `contracts/` changed. No interface, so no HIG page applies.
- What was built is in `documentation/12-windows-app.md`, "Groups on the reference shelf: the file, the rules and the steps".
- Remove Group: one Windows step can hold several courses, so it was built and is undone and redone with two courses in the tests.
- Left: Restore from Backup when its course is gone (`UndoRestoreBackupStep`), and 3c-1's landing, which joins when both are merged.
- The ledger keeps `newCourseForReference`, `keepACopyForReference` and `importForReference` (and action-205 to action-228): the two that are built are pinned by `ReferenceShelfTests`, not yet by the mac's recording.
