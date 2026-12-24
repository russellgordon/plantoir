Invariant: with the keyboard on a row that has a tick, a tick or its removal is told to Narrator by the row itself, once, as it happens; a teacher without Narrator sees and does exactly what they did before.

# #777 on Windows: Narrator is told that a row was ticked

- Written, not built, on `origin/int/74-fifteenth-window` d795897f6. Hard stop 60 minutes from 10:09, 2026-12-24.
- The pattern is Toggle, on the row (`Views/TickRow.cs`). Read live, Microsoft Learn, "ListItem Control Type": "If the list item is checkable and the action does not perform a selection state change, the Toggle control pattern must be implemented", with the toggle state's property-changed event. No notification and no live region beside it: that would speak the change twice.
- The list's item peer takes its patterns from the row's peer (WinUI source, `ItemAutomationPeer::GetPatternCore`). That the event reaches a listener as one event per press is what `SpaceOnARowTellsItsNewStateOnce` measures; it is not proven until a clerk runs it.
- Shared, as ruled 2026-11-13: `TickTable`'s rows are the same `TickRow`, so Publish Pages…, Hide Pages… and the later-classes question tell it too. Start of Year has no tick column in `TickTable`; not touched.
- The spoken name on the Problems tab is in the ruled order (`SectionProblemsWording.SpokenName`). The record holds no page title, so the title is the last part of the page's place.
- `ItemStatus` ("ticked" / "not ticked") stays: it carries the ruled words when a teacher arrives on a row.
- `SectionDetailView` is not touched.

## Owed
- Clerk: build the app and tests; `SectionProblemsSourceTests`, `SectionProblemsContractTests`; window classes `ProblemsTabUiTests`, `PageTablesUiTests`, `LaterClassesAtDeployUiTests`, `FixWithButtonsUiTests`; rows in `vm-tools/guest/777-win-mustfail.json`. Look at one picture of the Problems tab: the rows must look as before (a derived row asks for `DefaultListViewItemStyle` by name).
- **The owner listens himself before the release, with #778.** #777 stays open until then. To hear: (1) on a Problems row press Space twice: the new state, once each time; (2) whether Narrator's own word for a toggle ("checked", "on") will do for the ruled "ticked" / "not ticked", since a toggle's word is Narrator's to choose, and whether it repeats the row's name; (3) arrive on a row: is the state said twice (toggle, then status); (4) press Space with the keyboard on the box itself: said once.
