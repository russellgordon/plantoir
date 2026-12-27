# #1002 d: an archived course opens on its sections (Windows)

Written 2026-12-27, by reading. **Written, not built: nothing here has been
compiled or run.** Cut from tree twenty-four with the Mac's contract commit
`3b04559fc` picked on top; nothing else under `contracts/` is changed.

**Premise, checked in the code.** Archived's course rows had nothing under them.
Remove Course zips the whole folder, `course_config.json` included, so the sections
are known without writing anything new.

**What is where.** `ArchivedCourseSections` (reads the zip, once, when the course
is opened), `SidebarPane.ArchivedSections` (the rows), `SidebarSelection.ArchivedSection`
and `SubjectMenuRules.Row.ArchivedSection` (no command), the page in
`MainWindow.ShowDetailForSelection`, the fold by the archive's file name.

**WinUI, read live** in the control's own source (microsoft-ui-xaml, release 1.7,
`TreeViewItem.cpp`, `TreeViewList.cpp`, `ViewModel.cpp`): with a bound list the
chevron is drawn when `HasUnrealizedChildren` is true or there are children;
Expanding is raised for an opened row with no children yet; rows added to an open
one are drawn. That this happens in the running app is what the window test is for.

**Owed.** The proof (`vm-tools/guest/1002-d-win-proof.json`), a review, Help (`archive.md`).

**After the review (still not built).** The kept-reading test now writes a second zip
that can be read; the window test asserts the closed row is not a leaf and opens it
with the Right arrow; the selection let go with a deleted archive is
`ArchivedShelf.IsAtOrUnder`; each row drawn says its own chevron
(`ShowTheChevronOf`), which no picture has shown yet. 15 must-fail rows.

## Set aside

- The working folder's drive is away when an archived course is opened: no sections until it is closed and opened again (as the Mac).
- An archive replaced by another file of the same name while Plantoir runs keeps the sections first read (as the Mac).

## For the owner

- The page of a section in an archived course says only "Archived 10 August 2026". Should it also say that it comes back with its course? (The Mac's question; one answer serves both.)
