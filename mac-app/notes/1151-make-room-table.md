# #1151: Make Room for Classes… shows its plan as a table

**Invariant: every page Make Room for Classes… would add, rename or give another day is exactly one row of one sortable table, under the name it has now, and a page it would leave alone has none; what Make Room then does is what the rows say.**

Rulings 200 (3a), 209.9 and 209.10. Contract: `class-planning.json` → `insertion.table`, words in `assist-wording.json` (`menuMakeRoomNewPage`, `menuMakeRoomBecomes`, `menuMakeRoomLinks`, `menuMakeRoomLinksOneLink`).

- **One table, two uses.** `ReDateTable` gained the kind of its last column (Mac `lastColumn`, Windows `SaysWhatChanges`): Why for Re-date and Roll Over, What changes here. An empty note draws no line under the table.
- **A renamed page is in the plan twice**, in the renames and, under its new name, in the moves. The table joins the two into one row.
- **Date now is empty for a new page** (ruling 200's drawing 3a) and "no date" for a page that is there without one. The later sketch had "no date" for both.
- **The sheet does not say "The new pages start hidden…"**: the drawing has no such line, and each new page's row says it. The assistant's card is unchanged.
- **No room for the classes is an answer, not a plan, on the menu**: OK alone, no Make Room button. Windows had it so already; the Mac offered a button that did nothing.
- **Windows' plan held an undated page's new date as its old one** (`DateMove.From`), so the card too said it moved from the day it was moving to. It is null now, as on the Mac.
- **The sheet opens 640 wide for Make Room, not 560**, at every stage. At 560 the last column was 136 points and "new, and unpublished until you write it" needs 231; the four columns and the space between them do not fit in 560 at any division. REJECTED: wrapping the words, which makes the rows uneven.
- **On Windows** Page gives 30 to What changes, which is 254 at the smallest window.
- REJECTED: reading the rows out of the card's text, which stops at ten pages.

Tests: `MakeRoomTableTests` on both platforms, and on Windows the window test `SectionVerbsUiTests.MakeRoomShowsItsPlanAsATable_ThenDoesIt`. Must-fail rows: `vm-tools/guest/1151-mustfail.json`.
