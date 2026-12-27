# Mac: an archived group is deleted whole (#1002, ruling 269.2)

WRITTEN, NOT BUILT (2026-12-27): no test here has been run. The rule is `shared-rules.json` -> `referenceCourses.groups.archived.delete`; the account is `documentation/09-mac-app.md`, "An archived group is deleted whole".

HIG, read 2026-12-27:
- Alerts, Best practices: "Avoid displaying alerts for common, undoable actions, even when they're destructive." So nothing is asked.
- Alerts: "Use the destructive style to identify a button that performs a destructive action people didn't deliberately choose." So the no-Trash question's Delete stays plain.
- Feedback: "For example, the Finder doesn't warn people every time they throw away a file because deleting the file is the expected result."
- Menus: "Append an ellipsis to a menu item's label when the action requires more information before it can complete." So the title has none.
- Undo and redo: "Help people predict the results of undo and redo as much as possible." So Undo Delete Archive, one step.

Classes to run: DeleteArchivedGroupTests (new), RestoreGroupTests, RemoveGroupTests, UndoDeleteArchiveStepTests, UndoDeleteBackupStepTests, UndoWriterScanTests, SubjectMenuRulesTests, SidebarDeleteKeyTests, SidebarMinusButtonTests, SidebarRowInTheListTests, BackupProblemTitleTests, CommandWhileTheFolderIsAwayTests, RowMenusLeaveOutTests, AlertLookTests, WorkingFolderSelectionTests, MenuBarTreeTests, UnitWordRenameHoldsTests, ArchivedCourseSectionsTests, ArchivedShelfTests, BackupSpaceTests.

Must-fail rows: `d27-N-mustfail.json` (12, each `find` checked to occur once; none run). `testTheGroupComesBackAfterAnotherGroupWasRenamedToo` has no row: no one product line breaks it, since `ReferenceShelfStore.planWrite` records the whole file when a member cannot be moved exactly.
