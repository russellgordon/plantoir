# Win-34 (#899): an unfinished New Course or example course is named as one when it is tidied away

Started 20:38, hard stop 21:43. VM B only (lock win-34). Base 02ede60b8 (origin/dev 0f0045574 plus Win-38; holds Win-12's example staging and Win-26).

- Premise: holds. `ReferenceStaging.SweepLeftovers` is the sweep; New Course and Install Example Course stage under `.plantoir-importing-` (`NewCourseCreator`, `ExampleClaimPrefix` "example_"); a second New Course claimed as "ICS3U 2" writes `course_code` "ICS3U 2", so its folder still equals its code. Nothing on Windows reads `carries` or `why`: no ledger row. The lease is not asked.
- Old path, kept in order: list children with the unfiltered enumeration; exact prefix only; skip this app's claims; skip a live lease (a dead one removed on the way); unlock then remove; collect what went. Only new: the kind is read before the removal; `SweepLeftovers` is `SweepLeftoversNamingEach` with the kinds left out; `SweptTrailLine` unchanged.
- Kind (`KindOfLeftover`, the mac's `kindOfLeftover`): `example_` claim is the example; readable settings with `KeptForReference` false (strict) and folder name == `course_code` upper-cased is a new course; anything else (kept, a `ProposedFolderName` year or -REF name, a replaced course's name, unreadable or no settings) is an import.
- Words, letter for letter from the mac's `ReferenceStaging.trailLines(for:)`: "tidied away a new course that was not finished — <CODE>"; "tidied away the example course, which was not finished"; imports keep today's Windows line in one line. `ReferenceCourseUpkeep` writes each under the unchanged event `UnfinishedImportForReferenceTidiedAway`. Bytes: nothing written but the trail.
- Tests first 42d910760, seen RED in VM B (5 of 7 failed; the import and unreadable rows are today's behaviour). The new class first cleared the in-app claims and broke `NewCourseClaimTests` running alongside; b0430892e leaves them alone.
- Classes at b0430892e in VM B: 127 of 127 (UnfinishedStagingTrailTests, NewCourseClaimTests, ReferenceCopierTests, ReferenceImportTests, UndoActionStepsOnWindowsTests, UndoNewCourseStepTests, UndoWriterScanTests, ActivityTrailWiringTests).
- Must-fail rows: `windows-app/notes/899-win-34-mustfail.json`, 4 rows, not run by the writer.
- INTERIM-OK: no shadow, no switch.

## Parked
- none

## Set aside
- A teacher's own folder named `.plantoir-importing-…`: swept as an import, as today.
- A staged New Course whose `course_config.json` is held open by another program when the folder is read: reads as an import, so the line says "unfinished import" for a new course; the folder is still removed.
