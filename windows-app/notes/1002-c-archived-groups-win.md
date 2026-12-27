# #1002 c: a removed group in Archived, and its restore (Windows)

Written 2026-12-27, by reading. **Written, not built: nothing here has been
compiled or run.** Cut from the Mac's contract commit `d0a32b29b`; nothing under
`contracts/` is changed, and every row of `referenceCourses.groups.archived` has
code meant to meet it.

**Premise, checked in the code.** Remove Group zips each course into
`courses/_backups/<FOLDER>/` and writes `archivedGroups` (archive name to the
group's id and name) in the same step. Archived was one flat list that read none
of it, and a course restored from there went to its school year.

**What is where.** `ArchivedShelf` (the rows), `CourseRestorer.RestoreGroup`
(the restore), `ReferenceShelfStore.PlanGroupArrival` (the shelf's file),
`UndoStepLease.Of` (Undo and Redo hold the courses brought back),
`SidebarPane.ArchivedGroups` (row, menu, Restore) and `MainWindow` (the page).
The unpack, the checks and the held place were lifted out of the one course's
restore, in `CourseRestorer.cs`, and are shared.

**WinUI guidance read** (learn.microsoft.com, Tree view): "Use a TreeView when
items have nested list items, and if it is important to illustrate the
hierarchical relationship of items to their peers and nodes"; "if you show a file
system hierarchy, you could use folder icons for the parent notes and file icons
for the leaf nodes."

**Owed.** The proof (`vm-tools/guest/1002-c-win-proof.json`). On both platforms:
an archived course opening to show its sections (ruling 79, first half), in
neither the contract nor the Mac's piece; and Help (`archive.md`,
`right-click-menus.md`, `reference-groups.md`).

**The Mac since `d0a32b29b`:** documentation and tests only, to `a2dd1f418`.

**After the review (2026-12-27, still not built).** The order the step writes its
ops in is asserted as it is (the shelf's file, the archives' moves, the folders);
a refusal of one course's folder now leaves its line in the trail; six must-fail
rows added, 17 in all.

## Set aside

- A teacher makes a new group with the same name before restoring the old one: two groups of one name.
- Two courses of a restored group both open in Obsidian when Undo is chosen: the question names the first only (as the Mac).
- A removed group that had no courses is not in Archived; only Undo brings it back (the contract's own rule).
- Another window on the same folder shows its old Archived list until it next reads the folder, as after one course's restore.
- In a window with no folds remembered yet, the first fold recorded lists only the courses as open, so Reference Courses is folded at the next launch (there before this piece).

## For the owner

- A group's page in Archived says the same line as an archived course's page, with Restore as its one button.
- After Restore the group is the selected row, not one of its courses.
- A group in Archived has no Delete Archive; each course inside it has its own.
