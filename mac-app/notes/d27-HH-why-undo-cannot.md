# Mac: the question before a group's archives are deleted for good says why (#1002, rulings 272, 274.3 and 277)

WRITTEN, NOT BUILT (2026-12-27): only `swiftc -parse`; no test here has been run. The words are `course-management.json` -> `deletingForGood`; a Mac has one of its three reasons, a drive with no Trash.

Where: `ArchivesToDeleteForGood.questionTitle` and `.questionMessage` (they replace `name`), read by the one alert in `SidebarView`. The buttons, their order, Escape, the plain Delete and the look (no triangle, ruling 221.4) are untouched.

HIG, Alerts, read 2026-12-27: "You need to help people quickly understand the situation, so be complete and specific, without being verbose. As much as possible, describe what happened, the context in which it happened, and why."

One archive and one backup later (277.1 is open): the `items.count == 1` branch of `questionMessage` for an archive, and the backup alert's one `Text` in `SidebarView`. A Mac has one reason, so nothing has to be carried to either.

Classes to run: DeleteArchivedGroupTests, UndoDeleteArchiveStepTests, UndoDeleteBackupStepTests, WorkingFolderSelectionTests, AlertLookTests, BackupProblemTitleTests, UserFacingLabelWordsTests, UndoWriterScanTests.

Must-fail rows: `d27-HH-mustfail.json` (6, each `find` checked to occur once; none run).
