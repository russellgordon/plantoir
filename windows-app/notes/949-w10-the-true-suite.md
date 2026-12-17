# #949 W10 (Windows): the fourteen failures the PC's first true suite found

Started 03:37, hard stop 04:22. Base c87659ce4 (`day16/win-line`), branch `issue/949-w10-the-true-suite`.
All fourteen reproduced in VM B on the base (15 failed rows, SiteHealthRepair's theory counting twice).

## Each, decided
The test's own folder (a course with no working folder's `courses` above it, which no teacher has; the mac's f0b3e8451):
- ObsidianFigureAddOnsTests: EveryVaultCase, ASecondPassChangesNoByteAndWritesNoLine, AStoppedPassIsReplacedByTheNext,
  WithoutTheDenyTheReadOnlyCaseWrites (`RunTheVaultCase` and `NewCourse` now make `<folder>\courses\<code>`).
- CourseRenamerTests.RenameUpdatesConfigAndMovesDirectory (the temp folder is now a working folder's `courses`).
- HowITeachSettingsRowTests.EveryCaseIsPressedAsTheContractSays (and the race test beside it).
- SiteHealthRepairTests.ARepairReportsOneResultPerFindingNeverOnePerCheckName, both cases (`MakeCourse("results")`
  made `coursesresults\ICS3U`; each copy is now its own working folder).
- LinksChecklistShowingTests.ABuildNotWatchedShowsOnlyAFreshOfferWithSomethingNew (the answer's record is a step;
  refused, it costs only the record, by design, so the offer stayed).
- DateTextTests.TimetableMemory_RoundTripsUnderABuddhistCalendar: no course folder at all. Made, the round trip
  passes under th-TH, so the calendar is not at fault.

Out of date by a ruling or a change, expectation kept, input moved:
- PreviewHeldActivityLinesTests.AnAssistantsRebuildWritesTheHeldLinesOnlyWhenItsStepIsMade and
  ReDateTests.SyncingIsOneStepUnderWindowsOwnKey: an outside assistant's change makes no step since W1
  (Round 27 number 3); the step is their subject, so the built-in assistant (`AssistSurface.LocalWindow`) makes it.
  Probe (not committed): under the outside surface the rebuild still writes both held lines, and the sync still
  writes both pages, with no step. A teacher meets nothing wrong.
- DoorCourseHoldTests.ASessionsBackupIsToldApartFromTheWindows: since #1083 a delete that deleted nothing writes only
  what failed or was already gone (and `WritesATrailLine` writes none for a kept-only delete). The test's outcome now
  has one deleted backup, as every delete that writes a line has.

The product (rules a new file broke):
- `UndoMenuAnswer.NounOf` read `course_config.json` with `File.ReadAllText`, past the one reader: while a build or an
  editor held the file the Edit menu fell back to "class" for a course with its own class word. Now through
  `CourseConfiguration.ReadBytes` (the one line; BOM read as before).
- `ActivityTrail.MomentOf` (#1083's trim) passed the invariant culture, but on the next line, so the rule's walk
  could not see it. A teacher saw nothing; the culture is now on the reading line.

Must-fail: `949-w10-mustfail.json`, 2 rows, not run by the writer.

## Classes run in VM B
The ten failing classes plus UndoMenuAnswerCasesTests and TrailTrimTests: 168 passed, 0 failed.

## Reading for more
Product sources: no other read of the settings past the one reader (StreamReader/OpenRead/FileStream forms too),
and no other culture-bound date form (ToShortDateString, `:d`, Convert.ToDateTime): none. Test classes changed since
99c72bc0a (EditMenuWindowTests: in-memory courses only) and refusal tests with a course outside a working folder
(ActsUseTheSavedSettings, PlanningAssets, PlanningTab, SharedMediaWalk): none passes for the wrong reason.

## Set aside
- A delete of several backups where none went, some failed and some were kept: the line names only the failures,
  not what was kept (the mac's `trailLine` does the same). Reach: a held backup and a locked one chosen together.
  Log line: the `backups deleted` line itself, which shows the failures.
