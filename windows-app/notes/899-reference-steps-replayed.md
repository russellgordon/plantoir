# The four reference-course steps are replayed on Windows (#899, #823; the doors of #826)

Written 2026-12-24 without a machine: written, not built. On top of `issue/824-reference-copy-lets-go-of-plans-win`.

**Invariant.** Each of the four recorded reference-course steps (`newCourseForReference`, `keepACopyForReference`, `importForReference`, `importForReferenceSecondCourse`) is made by Windows' own action on the Mac's fixture and matches it, so nothing about them is held by name.

**Product.** One parameter only: `moment` goes from the internal `ReferenceCopier.KeepACopy` through `MakeIntoAReferenceCourse` to `ReleaseSiteMarkers`. Nobody but a test gives it, so what a teacher gets is unchanged. It is local time, so the replay does not depend on the computer's time zone.

**Replay** (`UndoActionStepsOnWindowsTests`).

- The wizard's course: `ReferenceCreation.Prepare`, the files setup would write, `ReferenceCreation.Finish`.
- Keep a Copy: at 2025-09-01 08:00.
- Import: a trace holds one step, so each course is imported by itself there. `OneImportOfTwoCoursesIsTheTwoRecordedStepsInOrder` imports both at once and matches both steps, in order.

**One difference, in spelling only, by reading.** In the folder made, `course_config.json` and `.obsidian/app.json` are written `"key": value` on Windows and `"key" : value` on the Mac. `WindowsOwnJsonInTheFolderMade` names those two files for these four steps only. Their whole JSON must be equal, every member and value; every other file must be equal to the byte. The folder's hash therefore differs from the Mac's: `MeasuredStates` works out the Mac's hash from the recorded folder and puts Windows' own in its place in the traces, after the folder has been checked file by file. No other step's comparison changed.

**Ledger.** The four names, action-205 to action-228 and `Reason899U4c` are gone.

**Locked pages.** A reference course's pages are locked, so a trace's delete by hand (action-223) unlocks first, and the test folders are unlocked before they are removed.

**For the clerk.** `UndoActionStepsOnWindowsTests UndoActionTraceContractTests NamedGapLedgerTests ReferenceShelfTests ReferenceCreationTests ReferenceCopierTests ReferenceImportTests UndoTakeInTreeTests UndoWriterScanTests`. Must-fail rows: `vm-tools/guest/899-reference-steps-mustfail.json`.
