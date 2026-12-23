# #1127, Mac half: a step with no course holds every course it removes

Branch `issue/1127-a-step-holds-every-course-it-removes`, from f572e0a06. Contract commit 0df939c66 (contracts only).

- `UndoStepLease.of` gives a list. A step with a course names one lease, as before; a step with no course names the whole course of every `courses/<name>` its `removeTree` ops take out, read from the ops, so nothing new is written in the step.
- Taken all or none by `UndoLeaseTaking.move`; asked by `UndoJournal.availability`; held by launch recovery and a website's recovery through `UndoRecoveryLeases.leasesOfWhatItMayMove`.
- An Undo of such a step locks every reference course it brings back, off the main actor, before the leases are let go (`ReferenceCourseUpkeep.lockCoursesBroughtBack`). A step with a course is still locked by `lockAfterAnUndoOrRedo`.
- Not built: Obsidian on Redo (parked for Russell) and Remove Group itself (#1002-b). Nothing in the app makes such a step yet; the tests build it with `JournaledStep` and `CourseArchiver`.
- Must-fail rows: `vm-tools/guest/mac-1127-mustfail.json`.
