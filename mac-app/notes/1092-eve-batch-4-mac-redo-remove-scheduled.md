# #1092 eve batch 4 (Mac): Redo Remove Course says the course's scheduled deploys

- Started 22:19; hard stop 23:49. Base 6d8594363 (batch 2's head).
- Riders from batch 2's review, b7424cbaa: test renamed to `testAPageThatCannotBeReadNowSaysItCouldNotBeChangedAndOneWhoseContentIsGoneSaysItsKeptFilesAreDeleted` (batch 2's must-fail rows 1 and 7 renamed with it; every row's `find` still matches once); `wordsForAFileNotTheTeachers` doc comment says `.contentMissing` is reached only by a Settings change's plain item.
- Tests first: three tests in `RemoveCourseAsksAboutObsidianTests`, plus `EditUndoCommandsModel.obsidianQuestionNow(for:)` returning today's words (the alert reads it). RED: 11 tests, 3 failures (one section and several get the plain question; a deploy set at the Redo is not named).
