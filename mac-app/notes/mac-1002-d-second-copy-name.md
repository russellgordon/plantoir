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
| `AssistToolRunner.referenceCoursesShowing` | matches the real code OR the shown name |
| `ClaudeCodeLauncher.referenceCoursesToMention` | matches the real code, so both copies are mentioned |
| `ReferenceCourseRule.courseInTheWay` | the shown name: the rule itself |
| `ReferenceShelfStore.move`, `SetSchoolYearSheet` | pass the shown name to the rule: refused only where the same name stands |
| `KeepACopyForReferenceSheet` (rule and folder name), `ReferenceCopier.keepACopy` | the source is a course being taught, so it is the code |
| `CopyPageSheet` order | localised standard compare: 10 after 9 |
| `WorkspaceModel.filteredCourses` | did not look at it; now does |

Two readers built the name from `course_code` on the disk
(`CourseRestorer.keptForReferenceOnDisk`, `ReferenceLock.frozenCourseOnDisk`)
and one from the live settings (`CourseRestorer`, one-section restore): all
three now add the number.

Seen red with the naming, the numbering and the order as they were (every new
test but the clearing one and the assistant's mention, whose code was already
in), then green: 291 tests in 15 classes. `referenceCoursesShowing` has no
test of its own for a second copy.
