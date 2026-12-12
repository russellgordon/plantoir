# #899 U4d-78fix: two-true-records (Mac)

Branch `issue/899-u4d-78fix-two-true-records`, built on `origin/issue/899-u4d-6b-an-undo-that-moves-a-course-asks-obsidian-first` (4d9b62871), the top of the row chain. Fix round for the review `vm-tools/briefs/2026-12-12-899-u4d-7a-7b-8-review.md` (8's parked sign, 7b LOW 1, 7b LOW 2).

Commits: 66d498f1b tests first (invariant 1); 8515fe48b code (invariant 1); 811ffe923 tests first (invariant 2); d4324bcb6 code (invariant 2) with these notes, the must-fail file and documentation 09.

## For PROGRESS

Mac, switch off, nothing a teacher sees; activity record only.
1. An unfinished copy or import kept for reference is never called a new course: it keeps the import's words. Russell's words for the New Course and example leftovers are unchanged.
2. The record never credits Settings with what an Undo or a Redo of the Cloudflare Account ID did: the pane's line is written only for a change the teacher made in the box.

## For documentation 12

What Windows must do, once it copies U4c-7 and U4d-8 and U4d-7b:
- Sweep: a leftover whose staged settings are NOT kept for reference is a new course only when the staged folder's name equals the settings' `course_code` upper-cased (a New Course claims its staged folder by its code, upper-cased). Anything else (a reference copy's or import's folder is the code plus "-<year>" or "-REF", `ReferenceCourseRule.proposedFolderName`, or the name of the reference course it replaces) keeps the import's words. The `example_` test still comes first.
- Settings: the Account ID's trail line ("Settings ▸ Deploying — the Cloudflare Account ID was changed" and its two siblings) is written only from what the commit itself changed in the store (before = the value at the last commit, after = the value stored now), never by comparing with a value the pane remembered when it opened. A commit with nothing changed, including one after an Undo or a Redo the pane already shows, writes no line and starts no token check.
- No contract key added or changed; no Windows test reads anything here; no ledger row held.

## What changed

- `ReferenceStaging.kindOfLeftover`: an unmarked leftover is `.newCourse` only when `folderName == settings.courseCode.uppercased()`. The decision rests on the sign the review found; no copy of the "-<year>"/"-REF" pattern is written. The test builds its reference folder names with `ReferenceCourseRule.proposedFolderName` itself, so a change to that rule that ever produced the bare code would turn it red.
- `AppSettings.AccountIDChange`; `commitCloudflareAccountID()` returns it (`@discardableResult`), or nil when the store did not change.
- `DeployingSettingsView`: `accountIDWhenNoted` and its `onAppear` removed; `commitTheAccountID` notes only the change the commit returned (`noteTheChange(_:)`). The four commit moments are unchanged.
- Tests: `UnfinishedStagingTrailTests.testAnUnfinishedReferenceCopyIsNeverCalledANewCourse`; `UndoSettingsStepTests.testThePaneNotesOnlyWhatItsCommitChanged` (source) and `testACommitReportsOnlyWhatTheTeacherChanged` (behaviour). Documentation 09: "U4d-78fix: two-true-records".

## 7b LOW 2

Needs no code: the three tests added with 7b's code (`testAddThemRidesInTheAddFigureAddOnsStep`, `testAddThemWithNothingAddedIsAStepOfItsOwn`, `testTheSameChoicesOutsideSettingsAreSteps`) are green and pin behaviour that holds; 7b's must-fail row 5 shows the first can go red. Re-doing tests-first after the fact proves nothing more.

## Runs

- Tests first, invariant 1, 66d498f1b (`.dd/run-red1.log`): 7 tests, 4 failures, all in `testAnUnfinishedReferenceCopyIsNeverCalledANewCourse`: line 201 and 202 (XCTAssertFalse failed: "a new course that was not finished — ICS3U-2025" / "— SCH3U-REF" present), 203 (no plural import line), 208 ("("3") is not equal to ("2")").
- Tests first, invariant 2, 811ffe923 (`.dd/run-red2.log`): 12 tests, 3 failures, all in `testThePaneNotesOnlyWhatItsCommitChanged`: 190 "no remembered value to compare with", 191 "the line comes from the change the commit made", 195 "and from nothing else".
- `testACommitReportsOnlyWhatTheTeacherChanged` was written with the code (it calls the new return value, so it could not compile at the tests-first commit); must-fail row 2 shows it goes red.
- Head (`.dd/run-green.log`): `UnfinishedStagingTrailTests`, `UndoSettingsStepTests`, `CloudflareAccountInSettingsTests`, `StopQuestionTests`, `UndoWriterScanTests` (source readers of the three files changed), `CloudflareDeployTests`, `ReferenceImportTests`, `ReferenceReplacerTests`, `WorkLeaseLivenessTests`: 124 of 124 passed, 9 classes.

## Must-fail lines

`windows-app/notes/899-u4d-78fix-mustfail.json`, 2 rows, each `find` checked unique by script at the head: (1) the folder-name test dropped, every unmarked leftover a new course → `testAnUnfinishedReferenceCopyIsNeverCalledANewCourse`; (2) the commit reporting a change whoever moved the ID → `testACommitReportsOnlyWhatTheTeacherChanged`. Not run by the writer.

## Set aside

- A reference course a teacher renamed by hand to a bare course code (no live course of that code), then replaced by an import or copy that stopped part way: what it is, the replacement takes the replaced folder's name, which is then the bare code; how reached, an edited folder name plus a crash during Replace; what goes wrong, one record line calls it "a new course that was not finished".
- A New Course whose `course_code` in the settings differs from its claim by more than letter case (it cannot today: the claim is the stored code upper-cased): it would keep the import's words.
- The Account ID typed, then an Undo of an earlier ID step while the text is still in the box (already set aside in 7b): the typed text is replaced; no line is written for it, which is now true rather than a wrong line.

## Parked

None.

## For the director

- Nothing on screen changed (no `Text(`, `.alert` or wording change in the diff). No contracts/, so no gate for the contract.

## Self-check

1. Two invariants as the brief asks, each its own commits; files: `ReferenceStaging.swift`, `AppSettings.swift`, `DeployingSettingsView.swift`, the two test classes, notes, must-fail file, documentation 09.
2. Both tests-first commits compile and were seen red (lines above); the behavioural test of invariant 2 came with the code (said above).
3. Own classes and source-text readers only, once green; no gate, no whole suite, no UI class, nothing that took the screen.
4. Must-fail rows written, both `find` unique; none run by me.
5. House style: grep of my added Swift lines for `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0`: empty; MARK sections in the new struct.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change.
7. No contract row changed.
8. Set aside filled.
