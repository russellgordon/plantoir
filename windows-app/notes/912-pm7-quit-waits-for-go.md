# #912 pm-7: Quit waits for Go to finish, then quits (Mac)

Brief: `vm-tools/briefs/2026-12-12-pm-7-quit-waits-for-go.md`. Branch `issue/912-pm7-quit-waits-for-go`, base `origin/dev` 4c9d8a990.

## Premise checks

1. Confirmed. At 4c9d8a990 `AppDelegate.waitForWorkUnderWay` awaited only `ToolchainReadiness.waitForAllCopies` and `CourseActivity.waitForEveryFolderRenameSwap`; `quitWaitsForWorkUnderWay` took only tools copying and a rename swap. Go (`StartOfYearPreparation.carryOut`, async) was not held: a quit after Go's copy was saved ended the app mid-write (red test 2 saw the page still visible when the quit went on).
2. Yes, it asks. `CourseArchiver.backUpCourse` calls `CourseActivity.beginCopy`, so while Go's safety copy is being saved `QuitConfirmation.workUnderWay()` answers "saving a copy of ICS3U" and the quit asks (Cancel / Quit Anyway). The question is unchanged. The wait is built for the part after the copy: Go registers itself only once the copy has been saved (`beginStartOfYearRun`, then `defer { endStartOfYearRun() }`), so Quit Anyway during the copy still stops the copy as the question promises, and after it nothing is asked and the quit waits.
3. The brief's third premise is NOT true: the assistant's and an outside assistant's `prepare_for_start_of_year` (`AssistToolRunner.prepareForStartOfYear`, about line 3135) does not go through `carryOut`; it saves its own copy through `savingACopy` and writes through `StartOfYearPlanner.apply` itself. It is not covered by this piece. Parked below.

## For PROGRESS

#912 pm-7 (Mac): a quit that goes ahead while Go is carrying out the start-of-year changes waits for Go to finish, by event, then quits; nothing is asked or shown. Mac gate only (no `contracts/`).

## For documentation 12

Windows C already built (`StartOfYearGoing.cs`, `StartOfYearCloseTests.cs` on `day12/integration-6`, read and not changed). Difference found: the Mac counts a Go only from the moment its safety copy is saved, because a quit during the copy already asks about the copy (Quit Anyway stops it). If the Windows close during Go's copy does not ask, Windows waits from the press; that difference is the question parked below, not a change to make.

## Runs

- Tests first, commit 66cf12d3d, `StartOfYearTests` red (32 tests, 3 failures):
  - `StartOfYearTests.swift:734: testAQuitDuringGoDecidesToWait : XCTAssertTrue failed - the quit does not wait for Go`
  - `StartOfYearTests.swift:769: testAQuitDuringGoWaitsUntilGoHasFinished : XCTAssertEqual failed: ("0") is not equal to ("1") - the quit is not waiting for Go`
  - `StartOfYearTests.swift:773: ... ("Optional(...PageVisibilityAnswer.visible)") is not equal to ("Optional(...hidden)") - the quit went on before Go had written`
- Head: `StartOfYearTests`, `UndoRenameFolderStepTests`, `BackupTests` 100 of 100; source-text readers `AppUpdatesStartTests`, `PreviewBuildRecordTests`, `SectionDetailStructureTests`, `ToolchainFingerprintTests` 45 of 45. 145 of 145.

## Must-fail lines

`windows-app/notes/912-pm7-quit-waits-for-go-mustfail.json`, 3 rows (Go left out of the decision; Go's wait left out of `waitForWorkUnderWay`; the run's ending `defer` removed, judged by `testAGoRefusedAfterItsCopyLeavesNoRunToWaitFor`). Every `find` checked unique by script. None run by the writer.

## Parked

- Assistant's start-of-year changes: when the assistant (or an outside assistant) makes a section ready for the start of the year and the teacher quits while it writes, should the quit wait for it too, as it now does for Go? Today it does not.
- Quit during Go's safety copy asks "saving a copy of ICS3U" (Cancel / Quit Anyway) and Quit Anyway stops the copy, so Go never writes; after the copy, nothing is asked and the quit waits. Keep it that way?

## Set aside

- Go pressed in the instant after a quit has gone ahead but before its wait begins: the teacher presses Go and Quit together; Go could begin writing after the quit decided not to wait, and the app would end part way through (pages in draft, undo not held; the backup is already saved).
- A Go that never ends (a preview stop that never returns): the teacher quits while the preview's stop hangs; the quit would wait as long as Go does, as it does for a rename.

## For the director

No `contracts/`, no `scripts/`: Mac gate only, no Windows pre-check. One production hook added: `carryOut(..., whenTheCopyIsSaved:)`, default does nothing; tests hold Go there.

## Self-check

1. One invariant; files changed: `AppDelegate.swift`, `CourseActivity.swift` (the registry, beside the rename's), `StartOfYearPreparation.swift`, `StartOfYearTests.swift`, these notes and the JSON.
2. Tests-first commit compiles and was seen red (lines above).
3. Own classes only, green once; no gate, suite or UI class.
4. Must-fail rows in the JSON, every `find` unique; none run.
5. House style grep empty; MARK sections in the new test helper type.
6. No interim state, no link code, nothing a teacher sees changes (the sheet's wheel turns as before).
7. No contract rows touched.
8. Set aside filled.
