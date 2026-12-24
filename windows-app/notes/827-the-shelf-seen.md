# The Reference Courses shelf seen, and a zip imported for reference (#827, #823), Windows

Started 00:34 on 2026-12-24; hard stop 04:34. Branch `issue/827-reference-shelf-seen-win` from `origin/dev`. No machine.

- **Written, not built:** nothing here has been compiled or run, the tests included.
- What was built, and why, is in `documentation/12-windows-app.md`: "Groups on the reference shelf: what a teacher sees" and "A backup or archive brought onto the shelf". Nothing under `contracts/` changed.
- The two pieces are on one branch because both land through `ReferenceCreation`, `SidebarPane.Reference.cs` and the same tests.
- Tests: `ReferenceGroupActionsTests`, `ReferenceZipSourceTests` (every names, size and zip case of the contract, each zip made for real), two doors and a restore's Undo in `ReferenceShelfTests`, a removed group's bands in `RemoveAndRestoreAskNothingTests`. Window tests: `ReferenceGroupsUiTests`, and additions to `ImportForReferenceUiTests` and `NewReferenceCourseUiTests` (a code typed a letter at a time, and the club box ticked, owed from the shelf's review).
- The four ledger entries under #823 and #827 are gone.
- Must-fail rows: `vm-tools/guest/827-seen-win-mustfail.json`.
- The course's Undo step says `newCourse`, as #823's first piece did. The mac's `newCourseForReference` stays in the ledger under its own entry.
