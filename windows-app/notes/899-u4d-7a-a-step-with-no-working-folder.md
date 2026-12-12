# #899 U4d-7a: a step with no working folder (Mac)

Base: 6y's pushed head `origin/issue/899-u4d-6y-rename-course-is-recorded` (cc79646ee), the top of the chain (the director's order; the brief named 6b's). `origin/dev` (1a9a99139) was already in it and had not moved at hand-back, so there is no merge commit.

## For PROGRESS

`JournaledStep(maker:)` makes a step with no working folder: `external` ops alone, its begin with no `course`, `section`, `holds` or `workingFolder`, read, undone, redone and recovered as any other step. Anything that names a path planned into it is refused at `make()` (`JournaledStepError.aStepWithNoWorkingFolderNamesAPath`), nothing written, in every mode. 7b's Settings changes use it. Riders from row 6's review: documentation 09's U4d-6 paragraph no longer says the Undo of a rename is refused (6x settled it); documentation 07's table and a `ScheduledDeployCleanup` comment name `CourseRenamer.planScheduledPublishesOff` instead of the removed `sectionsWithAScheduledPublish`; `CourseRenamer`'s MARK order (its nested `PlannedSchedules` under Types, `renameCourseAction` under Stored properties).

## For documentation 12

What Windows must build (unbuilt; it is needed by Windows' copy of 7b):

- A step planner made with no course, no section and no working folder, holding only `external` ops. Its draft goes to the door with no working folder and no folder path, so the begin has no `workingFolder` member and no folder identity file is read or written.
- Planning a file write, a move, a folder or a recompute into it is a programming error, refused before anything is written or recorded, live and in shadow alike (never written plainly).
- With the switch off, a list that cannot be written still sets every value, with one "could not record" trail line, as for every step.
- Undo, Redo and recovery need nothing new if Windows' list already answers a step that names no path without a folder (the stack case below passes there).

Contract: no key added or changed. `undo.stackCases` → "U2, external: a preference set through the app, undone and redone, with no working folder" already holds the list's side on both platforms. No ledger row.

## Runs

- Tests first, 70463b107 (`UndoNoFolderStepTests` alone, 5 tests, 11 failures): `UndoNoFolderStepTests.swift:114 testAPreferenceStepIsOneStepWithNoCourseAndNoWorkingFolder : failed: caught error: "couldNotRecordTheStep"`; `:138 testAPreferenceStepIsUndoneAndRedoneWithNoFolder : failed: caught error: "couldNotRecordTheStep"`; `:173 testAFileWriteInAStepWithNoFolderIsRefusedAndNothingIsWritten : XCTAssertEqual failed: ("Optional(...couldNotRecordTheStep)") is not equal to ("Optional(...aStepWithNoWorkingFolderNamesAPath)")`, and `:182` the store said "after" (shadow wrote the step plainly); `:192 testRecoverySettlesANoFolderStepFromTheStore : XCTAssertEqual failed: ("0") is not equal to ("1") - the step is left in flight`. `testInShadowAListThatCannotBeWrittenStillSetsThePreference` was green already (shadow went to `makeWithoutARecord` through the old guard); it pins that the new path keeps it.
- At the head, once: `UndoNoFolderStepTests`, `UndoNoCourseStepTests`, `UndoJournalCoreTests`, `UndoJournalContractTests`, `UndoStoppedStepTests`, `UndoRolloverStepTests` (the recovery class with externals), `UndoWriterScanTests` (reads `JournaledStep.swift`), `CourseRenamerTests` (MARK move): 120 of 120, `** TEST SUCCEEDED **`.
- `UndoRecovery` needed no change: it reaches the root through `UndoCheck.root`, which answers a step that names no path without a folder (test 4: killed after `begin`, failed with the old value; killed before `applied`, done with the new).

## Must-fail lines

`windows-app/notes/899-u4d-7a-mustfail.json`, 3 rows, all on `JournaledStep.swift`, class `UndoNoFolderStepTests`, every `find` exactly once at the head (script): 1 `makeAsOps`' folder guard as it was (test 1); 2 the path refusal dropped (test 3); 3 a placeholder working folder in the begin (test 1). Every row of `899-u4d-6`, `6x` and `6y`'s must-fail files still finds its text exactly once (script). Not run by me.

## Set aside

- Two windows changing the same preference in one instant: the second step finds the value changed since its plan and refuses (as two editJSON steps do); the second window's change is not made. (Brief.)
- `UndoRecovery.tidyClosedSteps` skips a closed step with no working folder on every pass (it asks for a folder to tidy staged files in, and an externals-only step has none), so it never marks such a step tidied; reached only by an externals-only step closed `interrupted`; the cost is one dictionary look-up per pass, nothing is left on disk.

## Parked

None.

## For the director

- No contract change, so no window F gate is owed by this piece; Mac gate only.
- The path refusal is a thrown error, not a precondition, so the tests can pin it; its `errorDescription` is the generic one the other unsayable cases share (no new sentence).

## Self-check

1. One invariant; files: `JournaledStep.swift`, the new test class, documentation 09 (U4d-7a and the U4d-6 rider), documentation 07 and `ScheduledDeployCleanup.swift` (rider), `CourseRenamer.swift` (MARK rider), these notes, the must-fail JSON.
2. Tests-first commit 70463b107 compiles and was seen red (above).
3. Own classes and the source-text reader only, once green; no gate, no whole suite, no UI class, nothing launched.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: the grep is empty for my lines; MARK sections in the new class.
6. Switch off, nothing offered, no interim state, no link code, nothing a teacher sees.
7. No contract row added or changed; nothing to hold.
8. Set aside filled.
9. One making path: `makeAsOps` takes the no-folder step itself; no second copy.
10. No identity file or folder path for a no-folder step: the begin has no `workingFolder` (test 1), no folder is asked for at Undo or Redo (test 2: `resolveRoot` called 0 times).
