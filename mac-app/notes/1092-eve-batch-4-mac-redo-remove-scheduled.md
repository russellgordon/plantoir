# #1092 eve batch 4 (Mac): Redo Remove Course says the course's scheduled deploys

- Started 22:19; hard stop 23:49. Base 6d8594363 (batch 2's head).
- Riders from batch 2's review, b7424cbaa: test renamed to `testAPageThatCannotBeReadNowSaysItCouldNotBeChangedAndOneWhoseContentIsGoneSaysItsKeptFilesAreDeleted` (batch 2's must-fail rows 1 and 7 renamed with it; every row's `find` still matches once); `wordsForAFileNotTheTeachers` doc comment says `.contentMissing` is reached only by a Settings change's plain item.
- Tests first: three tests in `RemoveCourseAsksAboutObsidianTests`, plus `EditUndoCommandsModel.obsidianQuestionNow(for:)` returning today's words (the alert reads it). RED: 11 tests, 3 failures (one section and several get the plain question; a deploy set at the Redo is not named).
- The change: `obsidianQuestionNow(for:)` reads `ScheduledDeployCleanup.warningForConfirmation` at the Redo for the course (its folder name, the code) in its working folder (the course folder's grandparent), and asks `CourseRenamer.redoRemoveCourseObsidianQuestion(scheduledDeployWarning:)` when there is one; otherwise the plain Redo row. The ledger's `notYetSaidOnTheMac` is gone (it was this key alone); the key is in `ours` in its `{scheduledDeploys}` form.
- Green: RemoveCourseAsksAboutObsidianTests 11, UndoSweepFindingsTests 13, ScheduledDeployCleanupTests 39, UndoObsidianHoldTests 23, TheWordsApprovedOn1217Tests 27 (113 of 113).
- Must-fail rows (7, not run by the writer): `mac-app/notes/1092-eve-batch-4-mustfail.json`.
- No interface beyond the ruled sentence: the alert's title, buttons and Escape are unchanged.
