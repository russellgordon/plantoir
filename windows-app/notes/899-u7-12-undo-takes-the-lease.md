# #899 u7-12: an Undo or Redo takes the lease its step names, and is greyed while someone else holds it (Mac)

Started 02:00 on 2026-12-16; hard stop 03:30 (brief: 90 minutes; the run's 04:40 stop is later). Branch `issue/899-u7-12-undo-takes-the-lease` from u7-18's head (60ece9f90), same worktree. `origin/dev` is already in the base.

## Premise check (at 60ece9f90)

- `holds` is recorded (`UndoStep.holds`, `JournaledStep` init default `section`); nothing took it on Undo (`UndoCheck.move` takes only the list's lock). TRUE.
- `holdCases` existed nowhere. TRUE: added as `undo.holdCases`.
- The leases: `WorkLeaseRegistry` derives this process's lease files from `CourseActivity` and `PreviewLeases` (`reconcile`); other programs are read through `WorkLeaseFiles.heldElsewhere`. CHANGED from the brief's picture: a Rename Course or Rename folder holds no lease file at all; it is a `CourseActivity.activeFolderRenames` record (pm-5), and the in-app assistant is `AssistActivity`. So "what holds a step" reads this copy's records (`UndoHoldsInThisCopy.now()`, main actor) and the other programs' lease files; the Undo's own take goes through the one registry (`CourseActivity.beginUndoMove` -> `reconcile`, a `build` lease of the section or course-wide, as a whole-course restore takes its course).
- `UndoAvailability` had no held case and `availability(_:)` had no caller (the menu is u7-13's): gained `heldElsewhere(UndoStepRecord)`, and `availability` now takes `inThisCopy:` (no one-argument form left to forget it).
- u7-11 is in the base: the judging and the look after taking run off the main actor (`@concurrent`), never waiting for the list's lock on it.
- u7-22 and u7-23: the race backstop answers with today's `anotherChangeIsUnderWay` outcome, whose words u7-22 settled; no new sentence. The greyed reason beside the item is u7-13's (the rename's and restore's existing reasons, `CourseActivity.structuralHoldReason`, already say what holds a course).

## For PROGRESS

u7-12: Undo and Redo hold their step's section (or course) while they run, and are greyed while a preview, deploy, assistant, rename or restore holds it.

## For documentation 12

Contract: `shared-rules.json` -> `undo.holdCases` (16 rows, new; `holdCasesHow`): 12 availability rows (`step`, `held`, `available`) and 4 move rows (`move`, `changedByHand`, `heldOnlyAfterTheMenu`, `whileItRuns`, `ends`, `afterwards`). Windows' copy: an Undo or Redo writes a build lease of the step's section (course-wide for a `course` step) while it runs and removes it however it ends; the menu answer is a held case (greyed, the step's title) while any other live program's lease holding the section, or the app's own preview, build, deploy, working assistant, restore, rename or Undo of it, holds it; a lease taken after the menu answer is answered as "another change is under way". Held on Windows: `NamedGapLedger.UndoHoldCases` under `Reason899U7_12`, every row by name; `UndoHoldCasesTests.EveryHoldCaseIsHeldByName` keeps the names in step.

## Runs

- Tests first (8d01e53fb), `UndoHoldsTheLeaseTests`, RED, 5 of 6 failing (the stubs hold nothing):
  - `testACourseStepsUndoHoldsTheWholeCourse: XCTAssertEqual failed: ("[false]") is not equal to ("[true]")`
  - `testDuringAnUndoABuildOfTheSameSectionIsToldItIsHeld: XCTAssertEqual failed: ("[false]") is not equal to ("[true]")`
  - `testEveryHoldCaseAnswersAsTheContractSays: 'a section step while another program previews its section is not available': step(...)` (and every other not-available row)
  - `testEveryHoldCaseMoveTakesAndLetsGoOfTheLease: 'an undo holds its section while it runs and lets it go when done': while it ran another program saw [false]`, ..., `'a lease taken between the menu and the choice is refused as another change, and let go': ended undone`
  - `testThisCopysPreviewOfTheSectionHoldsItAndASiblingsDoesNot: XCTAssertFalse failed`
- Head: UndoHoldsTheLeaseTests 6, UndoWriterScanTests 7, WorkLeaseDecliningTests 35, PreviewWhileDeployingTests 15, CourseRenameGreyedReasonsTests 2, UndoOpKindsTests 39, UndoJournalContractTests 21, UndoReachOpenRecentTests 7: 8 of 8 classes, 132 tests, 0 failures.
- `python3 scripts/test_make_undo_traces.py`: OK.
- Windows: not run here; the new C# test and ledger rows are owed to the Windows run.

## Must-fail lines

`windows-app/notes/899-u7-12-mustfail.json`, 9 rows, each `find` exactly once (checked by script): Undo ignores a held section lease; course step checks only one section; lease not released after the backstop refusal; lease not released after the move refuses; other section wrongly blocks; no-course step blocked; no lease taken while it runs; `holds: course` read as the section; this copy's own work never holds. Not run by the writer.

## Set aside

- Two programs choosing Undo of steps of one section at the same moment: each takes, looks again and finds the other, so both are told another change is under way; reached by two copies of Plantoir open on one folder; nothing worse than a second try.
- A step whose `holds` is absent but names a course (only an older or another writer could make one): read as the whole course, the stricter answer; reached by a list written by another version; Undo greyed a little more often.
- The step undone differs from the step judged (a new step made between the look and the move): the move takes the newest step's own answer; reached only by a change landing in the same instant; the lease held is the judged step's.

## Parked

- "You have the in-app assistant open on Section 1 but it is not doing anything, and you choose Edit > Undo for a change in Section 1. Recommended (built so): Undo is available, and is greyed only while the assistant is actually changing pages; otherwise its own "undo that" could never run." Also: "Claude Code is open on ICS3U (it holds the whole course for the conversation), so every Undo of an ICS3U change is greyed until you close it. Recommended: keep it so, as the brief says."

## For the director

- Both gates owed (contracts/ touched). The Windows suite owes `UndoHoldCasesTests` and `NamedGapLedgerTests`.
- `UndoLeaseTaking.move` is the entry u7-13's menu should call (and pass `UndoHoldsInThisCopy.now()` to `availability`).

## Self-check

1. One invariant; files: UndoStepLease.swift (new), UndoFold.swift, UndoCheck.swift, CourseActivity.swift, WorkLeaseRegistry.swift, the test, the contract, the ledger and its names test, notes, documentation 09. Yes.
2. Tests-first commit compiles, seen red (above). Yes.
3. Own classes only, once green; no gate, no suite, no UI class. Yes.
4. Must-fail rows written, every `find` unique, none run. Yes.
5. House style grep empty; MARK sections present. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. Every new row in the Mac's replay and held on Windows by exact name (checked by script). Yes.
8. Set aside filled.
