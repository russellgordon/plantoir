# 873-9d1f: an alert waits its turn, and quitting asks, while a copy is being saved (review 3d's two MEDIUMs and LOW 1), 2026-12-07

Branch `issue/873-9d1f-an-alert-waits-and-quitting-asks-during-the-copy`, stacked on `origin/issue/873-9d3-preview-and-deploy-wait-for-the-copy` at b5bf8f0ca. Tests first: d475d78b6 (built and run in VM A before it was pushed). Product: c553a9eba, then the head named in the hand-back (these notes). No `contracts/` change, no mac change, no new words.

## Built

1. MEDIUM 1. The whole-course door's one `catch` (`SidebarPane.RestoreWholeCourse`) now calls `ShowError(..., waitForTheSlot: true)`. Every refusal (before the archive, after it, just before the swap) and every failure is a `RestoreException` or other exception caught there, so all of them wait for a dialog the teacher opened during the archive and are shown once. The door's other alert (what was kept) already waited. The one-section restore already did this.
2. MEDIUM 2. `SidebarPane.CopiesBeingSaved()` (beside `_zipping`, `SidebarPane.Menus.cs`): the count of copies this app is saving (Back Up Now, the one-section restore, the whole-course restore's archive), under the lock. `AskBeforeQuittingThroughWork` (`MainWindow.xaml.cs`) reads `CourseActivity.UnderWay() with { CopiesBeingSaved = SidebarPane.CopiesBeingSaved() }`. The question's title, message, buttons and default are the ones `QuitConfirmation` already has for a copy ("A copy of a course is still being saved"; Quit Anyway, Cancel, no default, Escape keeps working), which the contract's quit cases (`copiesBeingSaved`) already run. The remark in `QuitConfirmation.cs` that said the count is always zero is corrected; `CourseActivity.UnderWay` says the window adds the copies.
3. LOW 1. The Debug test hold keeps one watcher per held archive (`HeldReleaseWatchers`, a set under its own lock; each continuation removes its own). Only reached through `HoldTheArchiveForTestsUntil`, which only the Debug block of `App.xaml.cs` calls; the teacher's path is unchanged.
4. Re-checked at the head (after 9d2, 9d3): the door at `SidebarPane.xaml.cs` 2089 to 2145 has two `ShowError` calls, both waiting; `MainWindow.xaml.cs` reads `UnderWay()` once for the quit question.

## Mac places copied (origin/dev)

- `mac-app/QuartzTeachers/Models/QuitConfirmation.swift` 335 (`copies: CourseActivity.activeCopies`) and 378 to 385 (a copy being zipped is asked about) → `SidebarPane.CopiesBeingSaved()` into the quit question.
- `mac-app/QuartzTeachers/Models/CourseActivity.swift` 178 to 179 (`activeCopies`), 376 and 385 to 392 (a copy added and removed) → `_zipping`'s add and remove.

## Tests

- `WholeCourseRestoreInTheBackgroundTests.EveryAlertTheDoorShowsWaitsForTheSlot` (red at d475d78b6).
- `WholeCourseRestoreInTheBackgroundTests.TwoArchivesHeldAtOnceAreEachReleased`: two holds, a garbage collection, one release file, both released. Green at the tests-first commit too: the collection did not take the first watcher in that run, so it guards the fix rather than proving the old fault.
- `QuitConfirmationTests.QuittingAsksWhileThisAppSavesACopyOfACourse`: the window passes the count, the count reads `_zipping` under its lock, the old remark is gone, and one copy asks for the teacher's quit and never for Windows'. Not run at the tests-first commit (first run at c553a9eba).

## Runs (VM A, once each, at c553a9eba)

WholeCourseRestoreInTheBackgroundTests 11/11, QuitConfirmationTests 6/6, QuestionDialogScanTests 16/16, NamedGapLedgerTests 8/8, UndoWriterScanTests 5/5. DialogTitleScanTests 6/7: `EveryDialogIsCounted` fails because `Views/SectionDetailView.xaml.cs` makes 18 dialogs and the census says 17. This piece adds no dialog (its diff touches no `ContentDialog`); the 18th is in the base, 9d3's "Cannot Deploy Yet" while a copy is saved, which did not run this class. Carrier: the director (a census line for 9d3). UI: WholeCourseRestoreUiTests 6/6, AllBackupsUiTests 3/3.

## Must-fail lines

`vm-tools/guest/873-9d1f-mustfail.json`, three rows, ASCII, each `old` once at the head. Not run by the writer.

1. `waitForTheSlot` taken out of the door's catch: `EveryAlertTheDoorShowsWaitsForTheSlot`.
2. The quit question handed 0 copies again (`MainWindow.xaml.cs`): `QuittingAsksWhileThisAppSavesACopyOfACourse`.
3. `CopiesBeingSaved()` returns 0: the same test.

## Parked (one line each, for Russell)

1. The update check's "what is under way" (`App.xaml.cs` 226, `QuitConfirmation.WhatIsUnderWay(CourseActivity.UnderWay())`) still does not count a copy being saved. Should installing a new version wait for, or name, a copy of a course being saved, as quitting now does?

## For documentation 12

Quitting (closing the last window) while Plantoir is saving a copy of a course (Back Up Now, restoring one section, or the archive made before restoring a whole course) asks first, "A copy of a course is still being saved", as on the mac. A whole-course restore's failure or refusal waits for any dialog opened during its archive to close, then is shown.
