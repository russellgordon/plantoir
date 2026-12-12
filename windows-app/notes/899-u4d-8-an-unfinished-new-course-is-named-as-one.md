# #899 U4d-8: an-unfinished-new-course-is-named-as-one (Mac)

Branch `issue/899-u4d-8-an-unfinished-new-course-is-named-as-one`, built on `origin/issue/899-u4d-7b-a-settings-change-is-one-step` (846644cbf, as the director named). `origin/dev` is already inside it, so no merge commit was needed.

Commits: 5651cfd26 tests first; then the piece with these notes, the must-fail file and documentation 09.

## For PROGRESS

Mac, switch off, nothing a teacher sees. The leftover sweep names what each staged folder was on the activity record (Russell, Q-L1, 2026-12-12): "tidied away a new course that was not finished — <CODE>", "tidied away the example course, which was not finished", and an import's leftover in today's words. It removes exactly what it removed before. Contract: `shared-rules.json` → `activityTrail.mustRecord` "unfinished import for reference tidied away", `carries` and `why`.

## For documentation 12

What Windows must do, once it copies U4c-7 (New Course and Install Example Course staged under `.plantoir-importing-…`):
- In its sweep (`ReferenceStaging.cs`), read each folder's kind BEFORE removing it: a claim name beginning `example_` is the example course; a staged `course_config.json` whose `kept_for_reference` is not strictly `true` (read as its own `IsKeptForReference` reads it) is a new course; anything else (kept for reference, or no settings readable) is an import. The lease is not asked: it names a process, not the action.
- Trail, all under the unchanged event "unfinished import for reference tidied away": one line per new course, "tidied away a new course that was not finished — <CODE>"; one line per example leftover, "tidied away the example course, which was not finished" (never the claim's name); and one line for all imports together in today's words ("tidied away an unfinished import left behind by an earlier run — <name>", plural "unfinished imports" with names joined by ", ").
- Contract keys changed: `activityTrail.mustRecord` entry "unfinished import for reference tidied away": `carries` is now "which course an unfinished import, New Course or Install Example Course was going to be, and which of the three it was"; `why` gained one sentence. The sentences themselves live in Swift beside `trailLine` (`ReferenceStaging.trailLines(for:)`), since the contract keeps no trail sentences for this event; `UnfinishedStagingTrailTests` pins them.
- Nothing on Windows reads `carries` or `why` of this entry (grep of `windows-app/Plantoir.Tests` for the event name and the old carries text: no hits; only `Plantoir.Core` names the event), so no ledger row is held. Windows' New Course does not stage today (`NewCourseCreator.cs` claims nothing), so nothing there changes until it copies U4c-7.

## What changed

- `ReferenceStaging.swift`: `LeftoverKind`, `SweptLeftover`; `sweepLeftoversNamingEach` (the sweep, with each folder's kind read before removal); `sweepLeftovers` now returns its names (same folders removed, existing callers unchanged); `kindOfLeftover(at:folderName:)`; `trailLines(for:)`.
- `NewCourseCreator.swift`: `exampleClaimPrefix` ("example_"), used by `claimForTheExample` and the sweep.
- `WorkspaceModel.swift` `reloadCourses`: one `ActivityTrail.note` per line.
- `contracts/shared-rules.json`: `carries` and `why` as above.
- Tests: new `UnfinishedStagingTrailTests` (6). Documentation 09: "U4d-8: an-unfinished-new-course-is-named-as-one".

## Runs

- Tests first, 5651cfd26 (`.dd/run-red.log`): 6 tests, 11 failures in 4. Test 1 (lines 102 and 103: no "tidied away a new course that was not finished — HIST1O", and "unfinished import" present), test 2 (116, 117: no example line, and `example_1a2b3c4d` named), test 4 (149, 150, 151 and 154 "("1") is not equal to ("3")"), test 6 (195 carries "which course an unfinished import was going to be", 200 and 203 why). Green at that commit, as they pin what already held: test 3 (import words) and test 5 (live lease left).
- Head: `UnfinishedStagingTrailTests`, `ReferenceImportTests` (holds `ReferenceImportLeaseEdgeTests`, an extension of it), `ReferenceReplacerTests`, `WorkLeaseLivenessTests`, `ActivityTrailWiringTests`, `UndoWriterScanTests`, and the readers of `WorkspaceModel.swift` and `NewCourseCreator.swift` as source text (`BackupProblemTitleTests`, `BackupTests`, `CourseArchiverTests`, `NoBackupShowsASizeTests`, `ObsidianNeverClosedUnaskedTests`, `PreferencesSeamTripwireTests`, `PrintablePagesTests`, `SectionRunsTests`, `WorkingFolderReachTests`, `NewCourseTrailTests`): 201 of 201 passed, 16 classes.
- No undo rows touched, so `make_undo_traces.py` not needed.

## Must-fail lines

`windows-app/notes/899-u4d-8-mustfail.json`, 2 rows, each `find` checked unique by script at the head: (1) the kind ignored, every leftover an import → `testALeftoverNewCourseIsNamedAsOne`; (2) the `example_` test dropped → `testALeftoverExampleCourseIsNamedAsTheExample` (the example named as a new course called `example_1a2b3c4d`). Not run by the writer.

## Set aside

- Two unfinished new courses swept at once: what it is, two windows each making one when the Mac lost power; how reached, as said; what goes wrong, nothing: two lines, one per course, in the ruled words, rather than one plural line.
- A staged New Course whose `course_config.json` was never written (power lost in the first instant of setup): the sweep cannot tell it from an import's and uses today's import words; how reached, a power cut in that instant; what goes wrong, one record line calls it an import.

## Parked

- A copy or an import of a course for reference that stopped part way (quit, crash, power cut) holds the source course's settings, not yet marked as kept for reference (the mark is written last, `ReferenceCopier` 431), so the activity record would call it "a new course that was not finished — ICS3U-2025". Should it? (Telling them apart would need the staged folder to carry what made it; the brief rules out adding a line to the lease.)

## For the director

- Nothing on screen changed; only the activity record's words (self-check 10: the diff's only `Text(` hits are the test's `trailText()`; no `.alert`, no `ReferenceWording`).

## Self-check

1. One invariant; files changed: `ReferenceStaging.swift`, `NewCourseCreator.swift` (the shared prefix constant), `WorkspaceModel.swift`, `contracts/shared-rules.json`, the new test class, notes, must-fail file, documentation 09. No scan entry change needed (`UndoWriterScanTests` green).
2. Tests-first commit 5651cfd26 compiles, seen red (lines quoted above).
3. Own classes and readers only, once green, 201 of 201; no gate, no whole suite, no UI class, nothing that took the screen.
4. Must-fail rows written, both `find` unique; none run by me.
5. House style: no `DispatchQueue`, `map`, `filter`, `reduce`, `$0` in my lines; MARK sections in the new types.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change.
7. The changed contract row is read by the Mac test 6; nothing on Windows reads it, so nothing is held.
8. Set aside filled. 9. The sweep removes exactly what it removed at the base (tests 4 and 5; `WorkLeaseLivenessTests`, `ReferenceImportTests` green). 10. Only the record's words changed.
