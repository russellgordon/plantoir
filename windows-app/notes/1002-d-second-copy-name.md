# #1002 d: a second reference copy in one year is "ICS3U 2" (Windows)

Started 21:29 on 2026-12-23; stop at 23:59. **Written, not built.** The Mac half
and the contract are `mac-app/notes/mac-1002-d-second-copy-name.md`. Naming and
rule only: no door offers a second copy until 1002-e.

- `CourseConfiguration.ReferenceCopyNumber` reads `reference_copy_number`
  strictly. `MarkKeptForReference` writes it or REMOVES it, so every arrival
  that goes through it does.
- `ReferenceCourse.ShownCode` is the name a teacher reads ("ICS3U 2");
  `RealCode` is the code. Every sentence that already took `ShownCode` follows.
- `CopyNumberForAnArrival` gives the number. Names are compared whole, never
  code and number apart.
- Compared by the real code: the greeting's list, and `ReferenceCourse.Showing`
  (real code OR shown name) for an outside assistant's bare code. The
  assistant's own window asks `NamedForReference`, moved out of the window so a
  test can run it; "ICS3U" is the first copy's name while the first is there.
- `InOrder` sorts a group with `StrCmpLogicalW`, as File Explorer does.
- `list_courses` gives the real code, and `shown to the teacher as:` for a
  second copy only.
- A printed corner says the real code.

## The session briefing (fix round, 2026-12-23)

`McpInstructions.For` names each reference course in the MCP `instructions`, as
the contract's `theMCPSurface` says and the Mac does: folder, real code, year,
and "shown to the teacher as ICS3U 2" for a second copy. The words are the
Mac's (`AssistMCPServer.referenceCourseParagraph`); the contract gives the rule,
not the words. It stands right after the back-up sentence, not at the end of the
long text. Plantoir's own window gets the text without it (#241).

## Merged with #827's groups (int/64), 2026-12-23

- `CopyNumberForAnArrival` takes a `ReferenceShelf.Place`; the year form calls it.
- `ReferenceShelf.GroupsOf` sorts its courses itself (`CoursesInOrder`), and
  `ReferenceCourse.InOrder` uses the same `CompareNames`: one `StrCmpLogicalW`.
- `ReferenceShelfTests` reads `copyNumber`, `sentenceNames` and `expectFolders`.
- All four ledger lines the groups held open here are gone.
- Undo and Redo of an arrival keep the number:
  `ReferenceShelfTests.UndoAndRedoOfASecondCopyKeepItsNumber`.
