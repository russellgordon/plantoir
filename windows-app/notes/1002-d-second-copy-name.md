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

## Found, not built

Windows' MCP instructions (`McpInstructions.Text`) are fixed text and name no
reference course, though the contract's `theMCPSurface` says the session
briefing names each one. Older than this piece. So item 9's briefing line
("shown to the teacher as ICS3U 2") has nowhere to go here yet; `list_courses`
says it.

## Owed when `issue/827-a-groups-core-win` is merged with this

- `ReferenceCourse.cs`: 827 changes `Shelved`, `Shelf` and `ShelfTrouble`.
  `CopyNumberForAnArrival` must then take a place, made groups included.
- `ReferenceShelfTests` builds its courses from `code` alone: it must read
  `copyNumber` (the two new `moveCases`, `sentenceNames`) and `expectFolders`.
- `ReferenceShelf.GroupsOf` keeps the order it is given: use the order here, and
  one `StrCmpLogicalW` instead of two.
- Close two ledger entries: "a second copy into a made group with a second
  copy" and, in `CopyNumberGivenCases`, "in a made group".
- Undo and Redo of an arrival keep the number: the Mac tests it, and on Windows
  an arrival is not a step on Edit > Undo in this tree.
