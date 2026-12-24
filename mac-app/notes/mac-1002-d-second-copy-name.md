# #1002 d: a second reference copy in one year is "ICS3U 2" (Mac)

Started 13:52 on 2026-12-23. Ruling: Round 42 item 6. Naming and rule only: no
door offers a second copy until 1002-e.

HIG read live, 2026-12-23. Sidebars: "To help keep labels short, omit
unnecessary words." File management: it has no sentence about a taken name, so
the Finder's own numbering is followed, as ruled.

- The number is `reference_copy_number` in `course_config.json`; `course_code`
  stays the real code. `Course.displayCode` adds it, so it reaches every place
  that already showed that name.
- The rule compares NAMES (`ICS3U 2`), which is the code and the number
  together. A course code may hold a space, so a course whose real code is
  "ICS3U 2" counts as that name too: two rows never read the same.
- `makeIntoAReferenceCourse` writes or CLEARS the number on every arrival.
  1002-e passes `ReferenceCourseRule.copyNumberForAnArrival(ofCode:in:among:)`,
  asked before the landing, together with the folder's own free name.
- Rejected: the number inside `course_code` (the site would be titled
  "ICS3U 2"); reading it from the folder's `-2` (a folder can be `-2` for other
  reasons, for one a first copy made while another window held the name).

## `displayCode` used as a key or a file name

Read every use on 7eb114a4c. None makes a file name or a path. Compared:

| Where | What was done |
|---|---|
| `AssistToolRunner.referenceCoursesShowing` | matches `Course.realCode` OR the shown name |
| `ClaudeCodeLauncher.referenceCoursesToMention` | matches `Course.realCode`, so both copies are mentioned |
| `AssistToolRunner` `list_courses`, `referenceCourseBriefingLines` | not a key, but labelled a course code: now `realCode`, with the shown name beside it for a second copy |
| `ReferenceCourseRule.courseInTheWay` | the shown name: the rule itself |
| `ReferenceShelfStore.move`, `SetSchoolYearSheet` | pass the shown name to the rule: refused only where the same name stands |
| `KeepACopyForReferenceSheet` (rule and folder name), `ReferenceCopier.keepACopy` | the source is a course being taught, so it is the code |
| `CopyPageSheet` order | localised standard compare: 10 after 9 |
| `WorkspaceModel.filteredCourses` | did not look at it; now does |

Two readers built the name from `course_code` on the disk
(`CourseRestorer.keptForReferenceOnDisk`, `ReferenceLock.frozenCourseOnDisk`)
and one from the live settings (`CourseRestorer`, one-section restore): all
three now add the number.

First round seen red with the naming, the numbering and the order as they were,
then green: 291 tests in 15 classes.

## After the review (2026-12-23, afternoon)

- `Course.realCode` is the one spelling of "the real code": trimmed, the folder
  when none is recorded, never the number.
- `scripts/reference_course.py` `display_code` adds the number: `deploy.py`'s
  and `share_plan.py`'s refusals are sentences a teacher reads. `deploy.sh` and
  `deploy.ps1` refuse before `deploy.py` runs and still say the real code
  ("ICS3U"): seen only from a terminal, and left as they are. The site's
  title and the printed corner (`build_site.displayed_course_code`) do not.
- Waits for Russell, not built (older than this branch): Restore never asks the
  shelf rule, so a removed course can come back beside another of its name.

## What Windows must copy (all in `windows-app/`)

1. `Models/CourseConfiguration.cs`: `reference_copy_number`, a JSON whole
   number of 2 or more, else none; never coerced. Writing none removes the key.
   Run `copyNumber.shownCases` (9).
2. `Models/ReferenceCourse.cs` `ShownCode`: add " N" for a reference course.
   Titles, sheets, refusals, `NameWithYear`,
   `CourseRestorer.ReadsAsKeptForReference` and `ReferenceCourseUpkeep` follow.
   Beside it, one real-code function (`Course.realCode` here).
3. `ShelfTrouble` compares the WHOLE shown name; pass the shown name in. Add
   the smallest-free-number function. Run `copyNumber.givenCases` (8; the
   eighth fails a build that compares code and number apart).
4. `ReferenceCopier.MakeIntoAReferenceCourse`: a copy number argument, written,
   or the key REMOVED, on every arrival (`ReferenceCopier` 95,
   `ReferenceImport` 376).
5. Compare the REAL code in `Assist/ReferenceCoursesToMention.cs` 50 to 55
   (`listCases` row 11 goes red until then; the case builder must read
   `copyNumber`), in `Assist/AssistWorkspace.cs` 266 to 269 (real code OR shown
   name) and in `Views/AssistWindow.xaml.cs` 648 to 651 (the same). The last
   two have no contract row: write a test each, the first as
   `testABareCodeNamesBothCopiesAndTheShownNameOnlyItsOwn`.
6. `Views/SidebarPane.Reference.cs` 74 sorts ordinally: numbers by value, then
   the folder (`groups.orderCases`, `expectFolders`).
7. `Models/Workspace.cs` 174 `Filter`: match `ShownCode` as well. The new
   `sidebarFilter` case goes red until then; its fourth course needs
   `courseCode`, `keptForReference` and `copyNumber` written by the test.
8. `Models/PrintCorners.cs` `DisplayedCode` stays WITHOUT the number (correct
   its comment); `Views/CourseSettingsView.xaml.cs` 1882 passes the real code.
9. `Plantoir.Mcp/PlantoirTools.cs` 92: `course code:` prints the real code, and
   a second copy has the next line `  shown to the teacher as: ICS3U 2`. The
   session briefing's line ends `, shown to the teacher as ICS3U 2`.
10. `ReferenceCourseTests.ACodeIsUniqueWithinOneSchoolYearGroup` must read
    `copyNumber` on the shelf and the placing, and `expectSentenceNames`. The
    made-group case and the two new `moveCases` are #827's: name the first in
    `NamedGapLedger` `ShelfCodeCases`.
11. Nothing to copy: Keep Both and Replace (1002-e, 3c), and the shared Python.
