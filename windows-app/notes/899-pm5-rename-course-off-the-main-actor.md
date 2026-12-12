# #899 pm-5: Rename Course off the main actor (Mac)

Base: `origin/day12/integration-7` 7ef5a6525 with `origin/issue/899-pm4-schedules-written-from-any-thread` 73828f06d merged in (0163ac65c). Tests first: dae3de543. Code: a57fa2dd8.

## For PROGRESS

Rename Course plans and makes its step off the main actor; from Return until the course appears under its new code the course's sidebar line shows the typed code, greyed, with a small wheel ("Renaming the course"); the course is claimed under its old and new code, so every other act on it greys or is refused, and Quit waits.

## For documentation 12

What Windows' Rename Course must do to match:
- Plan (the folder move judged by its listing, the scheduled publishes read and planned off) and make the step off the UI thread; touch the course model only before and after.
- Before the first wait, claim the course under BOTH the old and the new code, in the same claim store the Rename folder uses (W8b-19a1), so every act that greys or refuses during a Rename folder does so during a Rename Course too, and the quit waits for it. Give the claim back however the rename ends; a refusal decided before planning (code cannot be used, a folder already at the new name, a reference course) takes none.
- The sidebar line keeps the typed code, greyed (not editable), with a small progress ring after it, until the course appears under its new code; nothing else in the window stops working.
- Contract keys added to `shared-rules.json` -> `undo.wording` (Russell's words, 2026-12-12 round 1):
  - `renameCourseUnderWay`: "{course} is being renamed right now. Try again once the rename has finished." (anything that still reaches the course, under either code)
  - `renameCourseUnderWayMenuReason`: "Available once the course rename has finished" (under every item the rename greys)
  - `renameCourseUnderWaySidebarRow`: "Renaming the course" (the ring's spoken name and tooltip)
  No Windows code or test reads them yet; no ledger row was needed (wording keys are read by name, not replayed).

## Runs

See "For the director" for the run lines (red at dae3de543, green at head).

## Must-fail lines

`windows-app/notes/899-pm5-rename-course-off-main-mustfail.json`, four rows, each `find` once at head (checked by script): (1) the step made on the main actor; (2) the claim under the old code only; (3) the claim not given back; (4) the row's wheel without the course's words.

## Claim kind

Reused the Rename folder claim (`CourseActivity.FolderRenameRecord`, new field `renamingCourseTo`): two records, one owner, swap begun from the start. A sibling kind would have meant re-teaching the forty-odd sites that grey or refuse during a Rename folder and a second quit wait; reusing it makes them hold at once, and only the words are chosen by kind.

## Set aside

- Return pressed twice in the same instant, before the first rename starts: the second is refused with the course's own sentence in an alert. Reached only by a double press within one frame; the alert is harmless.
- A course rename started while a quit is already waiting for a Rename folder's swap: it is not waited for by that quit. Reached by quitting during a folder rename and pressing Return in another course's field in that moment; a course could be half renamed.
- The same course code renamed at the same moment in two different working folders' windows: the lock-guarded set of codes is app-wide, so one ending clears the other's words early (the greying itself is per folder). Words only.

## Parked

- Four reasons drawn as static text still say the folder's words while a COURSE renames: the section menu's Copy a Page reason (SidebarView `renaming` Text), `whyTheStartOfYearGroupWaits`, `SectionDetailView.greyedReason`, and Course Settings' unsaved-changes line. The items grey correctly; should they say "Available once the course rename has finished"? (Each needs the working folder passed in; a small follow-on.)

## For the director

- contracts/ touched: both gates.
- The tests-first commit carries stubs (empty sentences, an ignored parameter, `rename` returning a nil task) so the red tests compile.
- Callers of `CourseRenamer.rename` and `WorkspaceModel.rename` in tests now await (`errorThrown(by:)` in `CourseRenameAwaiting.swift` replaces `XCTAssertThrowsError` there).

## Self-check

1. One invariant; files outside the brief: the test call sites made async, notes, documentation 09.
2. Tests-first commit dae3de543 compiles and was seen red (see Runs).
3. Own classes and the readers of changed files only, through xlock; no gate, no suite, no UI class.
4. Must-fail rows written, every find unique (4 of 4); none run by me.
5. House style: no GCD, no map/filter/reduce/$0 in my lines; MARK sections in new types.
6. undoJournalIsLive untouched; no link code; the teacher-visible change is the ruled one.
7. Contract rows are wording keys pinned by UndoSweepFindingsTests; no replay row.
8. Set aside filled.
