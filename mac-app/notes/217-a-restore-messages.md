**Invariant: a restore from Archived is silent when there is nothing to know; when a folder was kept apart, or a folder stands in the way, one alert says so in words that are true of Archived, and one of its buttons shows that folder.**

# 217-a: what a restore from Archived tells the teacher (#1162)

Started 2026-12-24 11:31 EST. Branch `issue/1162-restore-messages`, from
`origin/int/74-fifteenth-window` (0f573b797). Rulings 217.2 and 217.3, words
copied from the ruling into the contract, first commit.

## What landed

| Ruling | Mac | Windows (written, not built) |
|---|---|---|
| 217.2 a folder Archived leaves out | `WorkspaceModel.sayWhatArchivedLeftOut`, `OneSectionRestoreWording.fromArchivedLeftOutKept` | `FromArchived.LeftOutOfTheSection`, `SidebarPane.SayWhatArchivedLeftOut` |
| 217.3 a folder in the way | `CourseRestorer.Problem.folderInTheWay`, `WorkspaceModel.sayAFolderIsInTheWay` | `CourseRestorer.FolderInTheWayException`, its catch in `RestoreFromTheArchive` |
| 217.3 the activity record | `DidNotGoAhead.folderInTheWay` | the same name |

Contract: `restoreOneSection.wording` (`fromArchivedTitle`,
`fromArchivedLeftOutKeptOne`, `fromArchivedLeftOutKeptMany`),
`restoreWholeCourse.wording` (`folderInTheWayTitle`, `folderInTheWay`),
`fromArchivedCases` 3, `fromArchivedSectionCases` 5. The words of a restore
from a backup are unchanged.

## To know

- **The packet said to set the Mac's message after `select`; it is set before.**
  `select` reads the folder again, and that reading may say what an earlier
  restore left. It adds to an alert already showing and keeps its folders; a
  message set after it would replace what it said. The course's own message is
  set there for the same reason.
- `folderInTheWayTitle` is a second key with the same words as
  `earlierRestoreNotTidiedTitle`; both platforms fill both from one function.
- `leftOutFolders` had no "never" to correct. The "shown nothing" sentences were
  in `fromArchivedSectionWhy` and the trail's `section restore kept files`; both
  are corrected.
- Premise changed since the packet: `RestoreFromArchivedOverACourseTests` on
  both platforms now pinned that nothing is shown for a kept folder, and the
  Mac's `CourseRestorerTests` pinned the system's reason too. All three changed
  with the ruling. The Windows test
  `AFolderThatIsNotAListedCourseIsRefusedInWordsThatAreTrue` is gone: the
  contract's new row replays the same case.
- **`origin/int/73-fourteenth-window` is merged in** (three commits, all #1162):
  the four Windows tests corrected after VM C's run, and both writer scans'
  counts for the restore. They were not on `int/74`, so `UndoWriterScanTests` was
  red there. The Mac's scan was then red once more for `UndoCheck.swift`, 14 calls
  where the list said 15: #1160 (62e7da875) took one out. The number is corrected.
- HIG read live, Alerts: "describe what happened, the context in which it
  happened, and why"; "Avoid using OK as the default button title unless the
  alert is purely informational"; "Always place the default button on the
  trailing side of a row". Both alerts are informational: OK is the default.
- No new write into a working folder.

## Set aside, one line each, not built

- A FILE, not a folder, has the course's name: the Mac still gives the system's
  reason; Windows goes on to the step, which fails in its own words.
- The folder in the way belongs to a course under Reference Courses: the words
  are true, but renaming it by hand is not what the teacher should do.

## Help

No sentence became untrue. Owed to the Help writer: the two lines for `archive`
in the ruling's work file, and `help/MOVING.md` 246 to point at 217.2.

## For the clerk (Windows)

App build, then: RestoreFromArchivedOverACourseTests,
RestoreWholeCourseContractTests, OneSectionRestoreContractTests,
SectionRestoreTests, MenuSectionRestoreTests, RestoreSettleTests,
RestoreTrailTests, UndoRestoreFromArchivedStepTests,
RemoveAndRestoreAskNothingTests, BackgroundFinishFolderTests,
FolderRenameRefusalTests, DialogTitleScanTests, ConfirmationFolderGuardTests,
UndoWriterScanTests. Must-fail: rows 7 to 11 of `217-a-mustfail.json`.

## What was run

- Mac, main Mac, own classes only, before the product changed: 3 tests red, the
  three that hold the two rulings (`testEveryFromArchivedCase`,
  `testEveryFromArchivedSectionCase`,
  `testACourseWillNotRestoreOverAFolderThatIsNotListed`).
- After it, with `int/73` and `int/74` merged in: 276 tests in 13 classes, 1
  failure, the `UndoCheck.swift` count above; `UndoWriterScanTests` run again
  after the correction, 0 failures.
- `help/build_help.py --check`: 0 failures.
- Not run: the whole suite, any window test, the must-fail rows, anything on
  Windows. Neither alert has been looked at on screen.
