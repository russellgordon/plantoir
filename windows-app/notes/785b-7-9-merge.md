# 785b-7/9 merge of dev (with #873) into branch 9

Merge commit ba2e36730 (dev c233c6510 merged in). One conflict as expected: contracts/course-management.json, backups.restoreWholeCourse.wording; dev's "joins" kept, "keptFoldersTake" deleted. NamedGapLedger.cs: row Owed(RestoreWholeCourseWording, 873, ..., "keptFoldersTake") and const Reason873Shown removed.

## Runs
- Mac (xlock.sh, own derived data): NoBackupShowsASizeTests, RestoreWholeCourseContractTests, CourseManagementContractTests, SharedRulesContractTests, WholeCourseRestoreDoorTests: 133 tests, 0 failures. Per-class counts: 18, 7, 11, 67, 30 (xcodebuild order, not matched to class names).
- Windows (VM B, at ba2e36730, one run): NamedGapLedgerTests, RestoreWholeCourseContractTests, ReferenceImportTests, BackupsContractTests, SectionMenuServerTests: 184 passed, 0 failed, 0 skipped (the tool prints only the combined total).
- No reds.
