# The rewrite rule of rulings 234.3 to 234.5, and a folder that cannot be opened (#1070, piece P, Windows)

**Written on a machine that builds nothing: not built, not run.**

- `CurriculumConnectionForms.InABox` and `InFull` follow `in_a_box` and `in_full` in `scripts/test_folded_curriculum_connection.py` step for step. `NamesAConnection` is the handout's own test of the words; the words themselves go over as typed.
- The end mark is judged against the page's comments only, not its code: a line of code is on the website.
- `PagePaths.MarkdownPages` takes `folderNotOpened`. Only the change of a course's connections gives it; without it the walk passes over such a folder as before, for renames and everything else. An entry the system will not describe is told of as the folder it is in. An entry that is gone, or whose name Windows cannot open, is passed over.
- A folder that cannot be opened, and a page that cannot be read, is asked for again for the few seconds first (`MakeTryingAgain`), then thrown. The message is Course Settings' piece.

**Rejected.** A quick look for the opening text before the page is read into lines: it skipped every heading in the teacher's own words. A second walk for this change alone: two walks would come to find different pages.
