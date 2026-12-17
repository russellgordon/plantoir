# #949 E1c (Windows): the Edit menu, looked at

Writer started 03:11 on 2026-12-17; hard stop 04:51 (100 minutes). Base
`day16/win-line` 7860726c0 (E1b). Budget 90k: items 2 to 5 handed back unstarted.

## The look (VM A, own Debug build, a working folder of its own; window-only pictures in vm-tools/runs/949-e1c-look, not committed)

Driven by a throwaway UI test (never committed), a course UILOOK with one concept page "Seen 1":

- Nothing to undo: Undo and Redo plain and greyed, Ctrl+Z and Ctrl+Y shown. Right.
- **Wrong, fixed:** after Section ▸ Hide Pages… the menu still said plain greyed
  Undo. The menu's verbs run in plantoir-mcp (another process), so no lock is
  given back in this one and nothing judged the menu again until the window was
  next activated. Now `VerbsChanged` judges it again when the menu call ends
  (test first: `EditMenuWindowTests.AStepTheMenusServerMadeIsHeardWhenTheCallEnds`).
  Re-looked: "Undo Hide Pages" enabled.
- Edit ▸ Undo: the page published again, the menu then "Redo Hide Pages";
  Ctrl+Y hid it again, "Undo Hide Pages". Trail: "Undo Hide Pages", "Redo Hide Pages".
- Ctrl+Z in the Course name box after typing "X": the typing went, the page
  stayed hidden. One press, one undo.
- An unsaved Course name edit, focus tabbed out of the box, Ctrl+Z: the step
  was undone (page published), and the window went to the step's section, so
  the Course Settings view was no longer found by the look; whether the
  unsaved edit is still there when the course is selected again was NOT seen.
  Owed: one more look (select the course after the Undo, read the field).
- Not judged: the menu opened by UI Automation's Expand with the box focused
  showed the step's title, not plain "Undo"; Expand does not raise the opening
  draw (`MenuIsOpening` is reached by pointer or focus), so this says nothing
  about a teacher's click. Owed with a real click.

## Not done (unstarted, for the director)

2. Win-35's Obsidian question through `UndoObsidianHold` from Edit (Round 28
   number 4's words are in `UndoObsidianHold.DidNotCloseText`): not wired.
3. The four rows under `Reason949E1Judge`: still held.
4. E1a's LOW 1, L2 of `2026-12-17-review-1083-win.md`: not started.
5. Documentation 12 for the Edit menu: not written.

## Parked

None new.

## Set aside

None.
