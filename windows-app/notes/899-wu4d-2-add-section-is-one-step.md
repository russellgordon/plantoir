# Win-16 (#899, Windows copy of U4d-2): Add Section is one Undo step

Branch `issue/899-wu4d-2-add-section-is-one-step`, a STACK on Win-15's head `f328b71aa` (`origin/issue/899-wu4d-1-copy-a-page-is-one-step`), as the director's prompt named. No other branch merged in. Writer's start 17:06, hard stop 18:36.

## For PROGRESS

Windows, switch off, nothing a teacher sees. Add Section writes nothing until ONE step is made (`addSection`, made by the sheet, holds course, section the new number): the new section's folder one `createTree` from bytes planned in memory, each course-level page given keys a change planned from the bytes read at plan time, `section_numbers` and `num_sections` as `editJSON` (Save's planner); whole or absent; the `sectionAdded` trail line after the step only.

## Old path, kept or dropped

Today's `SectionAdder.AddSection` on Windows, in order, and what each became:

1. Refuses a section already listed: "Section N of CODE already exists." KEPT, before anything is planned.
2. Refuses a folder at the section's place: "A folder for section N … is already on disk. Move it aside first …". KEPT, before anything is planned.
3. `created` = now. KEPT (the public call); an internal overload takes it, as the mac's `created:` parameter.
4. `Directory.CreateDirectory(sectionDir)`. Now the step's `createTree`.
5. Lowest existing sibling section (listed numbers ascending, first folder on disk). KEPT.
6. Every folder of the sibling (all depths, hidden ones too). KEPT, as the tree's folders.
7. Every file of the sibling (all depths, hidden ones too): `.md` (extension, case ignored) read as text (`File.ReadAllText`), title replaced on `index.md`, `created` refreshed on the landing page and top-level per-section files, written UTF-8 without a byte-order mark; a page that cannot be read as text carried by its bytes; any other file by its bytes. KEPT, as the tree's files.
8. Landing page from the template only where the tree has no `index.md`. KEPT (path matched case ignored, as `File.Exists` did).
9. Each per-section folder made, its `index.md` from the template where the tree has none. KEPT.
10. Each per-section file from the template where the tree has none (unpublished for `Private Notes.md` and `Scratch Page.md`). KEPT. A per-section file whose folder is not in the tree: today's write threw `DirectoryNotFoundException` after the folder was made; now the same exception before anything is written.
11. The walk of course pages (`*.md`, every depth), passing over each LISTED section's folder only, so the new section's own pages were walked too (the folder was on disk and not yet listed): each page with per-section keys given the new pair; unreadable pages skipped; a page whose write failed skipped and not counted. KEPT: course-level pages planned from the bytes read (`WriteBytes(…, plannedFrom:)`), and the new section's own pages given keys in memory (`ExtendNewSectionPages`, the mac's `extendNewSectionPages`), both counted. A read-only page (today's write failed on it) is skipped and not counted, as before, by its attribute at plan time.
12. Settings: section numbers added, sorted, `SetSectionNumbers` (`section_numbers` and `num_sections`), then `config.Write` (this copy's changed keys merged over the file). KEPT, as Save's planner `PlanWrite` into the same step (the same merge), then `FinishWrite` (this copy is the file as it is then). A step not made puts this copy's settings back.
13. Trail line `sectionAdded`, today's words and counts (course-level plus the new section's own pages). KEPT, written after the step only.

Dropped: nothing. Changed by the one invariant: nothing is on disk until the step; a write that fails now refuses the whole add (step) where today a course-level page that failed to write was skipped (read-only pages still skipped, item 11).

The mac's note asked whether Windows' walk passed over the new folder: it did NOT (it excluded listed sections only, and the new one was not yet listed), so it matches the mac's `extendNewSectionPages`; test 4 pins it.

## What changed

- `Plantoir.Core/Models/SectionAdder.cs`: `AddSection(number, course)` calls the internal `AddSection(number, course, created, undo, door)`; the tree planned in memory (`PlannedTree`, `ReplicateSiblingSection`, `ReplicatedMarkdown`, `AddTemplates`, `ExtendNewSectionPages`); `PlanCourseLevelPages` (pure, returns `CourseLevelPlan`) replaces `ExtendCourseLevelPages`/`ExtendCourseLevelPagesCounting`; the seam `AfterThePlanIsRead`; ONE `UndoActionStep`; a refused or not-made step throws `SectionAddException` with the door's own sentence, which the Add Section dialog already shows in its warning slot (the dialog is unchanged). No writing call left (grep below).
- `Plantoir.Core/Models/CourseConfiguration.cs`: `ValuesForPuttingBack`, `PutValuesBack`, `FinishWrite` (internal, three lines).
- Tests: new `UndoAddSectionStepTests` (7); `UndoActionStepsOnWindowsTests`: `addSection` converted (`LayTheAddSectionCourse`, the mac's `recordTheAddSectionActions` fixture; `Run` adds section 2 at the recorded moment); `UndoWriterScanTests`: `SectionAdder.cs` entry (11, W8) REMOVED (no writing call left; a stale entry is red); `NamedGapLedger.cs`: `"addSection"` removed from the `UndoActionStepsOnWindows` row and `action-235` to `action-240` from the `UndoActionTraces` row (names checked present in `contracts/` by script); `SectionAdderTests.ExtendCourseLevelPages` (a test helper: plan, then write) used by `SectionCarryVisibilityTests` in place of the old writing function.
- No byte of what Windows writes changes (no change like Win-15's key order was needed).

## Runs

All in VM B, never the PC, never the suite; filter `vm-tools/guest/899-wu4d-2-classes.ps1` (own classes, every class that exercises Add Section: `SectionAdderTests`, `SectionAdderContractTests`, `FolderScaffoldContractTests`, `SectionCarryVisibilityTests`; plus `UndoActionStepsOnWindowsTests`, `UndoActionTraceContractTests`, `UndoTakeInTreeTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests` and every source-scan class).

- Red at `86cfc4119`, `UndoAddSectionStepTests` alone: 4 of 6 failed for the reasons meant (no step on the list; the section folder on disk at the seam; no refusal, the settings written; nothing to undo). `ANewSectionPageWithSectionKeysGetsThePairToo` and `TodaysErrorsComeBeforeAnyStep` green, as they pin what already held.
- Head `51c7f33a2` (the piece; these notes change no code): 1733 of 1733 passed, the replay of `addSection` and its traces `action-235` to `action-240` among them. (A first run there had run the tests-first commit because the sync to the VM failed silently, `PrlJob_GetRetCode`; it was synced again and checked by the run's `commit` line.)

## Must-fail rows

`vm-tools/guest/899-wu4d-2-mustfail.json`, 6 rows, each `old` found exactly once at the head; not run by me. (1) the section folder made before the step; (2) the settings written outside the step; (3) the trail line before the step; (4) a refused step leaves the in-memory settings changed; (5) a course-level page planned without the bytes it was read from; (6) the new section's own pages not given keys.

## Set aside

- A sibling section holding very large files: their bytes are held in memory until the step is made (today copied file to file). Reached by keeping videos inside a section folder.
- A FILE (not a folder) at the section's place: today `Directory.CreateDirectory` threw its own IOException; now the step is refused and the door's sentence shown. Reached only by making a file called `section2` by hand.
- Another window adds the same section between the plan and the step: refused, nothing changes, the door's sentence rather than "already on disk". Reached only by two windows adding one section at once.
- A course-level page locked by another program at the make (not read-only): the whole add is refused where today that page alone was skipped. Reached by a page held open exclusively during the add.
- A sibling holding a hidden file whose name the createTree listing rule passes over (`.DS_Store`): carried as today; what Undo does with it is the door's. Reached only by a copied Mac folder.

## Parked

None.

## Self-check

1. One invariant; files: `SectionAdder.cs`, `CourseConfiguration.cs` (three helpers), `UndoAddSectionStepTests.cs`, `UndoActionStepsOnWindowsTests.cs`, `UndoWriterScanTests.cs`, `NamedGapLedger.cs`, `ModelTests.cs` (helper), `SectionCarryVisibilityTests.cs` (call), these notes; `vm-tools/guest` must-fail and class files.
2. Tests-first commit `86cfc4119` compiles and was seen red in VM B (test 3b, `ACourseLevelPageChangedAfterThePlanIsNotWrittenOver`, was added with the piece, after the red run).
3. Own classes, every class that exercises Add Section, and every source-scan class, once in VM B; never the suite or the PC.
4. Must-fail rows written, each `old` unique; none run by me.
5. `grep -nE "File\.(Write|Copy|Delete|Move)|Directory\.(Create|Delete|Move)" SectionAdder.cs`: comments only (the scan strips comments).
6. Switch off, nothing offered, no word changes; no interim state; no timed waits.
