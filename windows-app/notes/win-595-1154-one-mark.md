# Windows #595 and #1154: My progress in Course Settings, and the one mark

Started 22:01 on 2026-12-23; hard stop 01:21. From `origin/issue/595-my-progress-settings` b3b0e3cd6. Written, not built: no machine.

- Premise: Windows had no My progress settings at all, only the two readers; every refusing box was a plain caution or red line under the box, and the custom domain box went back.
- The rows and their rules are `SuccessCriteriaHeadingsList` (Core), one per page, so nothing typed can reach another course. `MyProgressSettingsView` draws them.
- `CustomDomainEntry` (Core) is what a domain's box holds while it is refused. It took the place of `_staysHalfTyped`: a domain half typed as Plantoir leaves the front stays, unmarked, by the same rule.
- `RefusedEntry` is the one mark. The circle and the exclamation mark are the glyphs of WinUI's InfoBar (F136, F13C), because the accepted drawing has a filled circle; WinUI's own validation icon is an outline.
- Held in `NamedGapLedger`: a reference group's name (#827), tokens (#921). Roll Over's box wears the mark since `fix/sweep-64-65`.
- Add Section keeps the caution colour for a course being changed and for an Add that failed.
- Unit word sheet: the box is greyed while the rename runs, so it cannot be marked meanwhile (the Mac review's L3).

To look at on a machine: text beside the mark in a TextBox, the AutoSuggestBox and the NumberBox; the box inside its row (30 high in 32); light, dark and a contrast theme; a space typed in a heading.

## Fix round after the review (written, not built)

- `RoomForTheMark` (Core) takes a box's own trailing room once, when its inner parts are found; until then its spacing is left alone. A box made in code has no standard spacing before it is on the screen.
- Add Section's number box is 200 wide: −, +, the ✕ and the mark take about 135.
- The reason is the help text of the box inside an AutoSuggestBox or a NumberBox too, and the sentences' panel is shown before a sentence is announced.
- A failed Rename Unit Word gives the keyboard back to the word. The My progress switch shows what section 1 has, as the contract says.
- `RefusedEntryUiTests` looks for the drawn sign (raw view, id `refusedEntryMark`) and measures the words beside it.
- Not built: the sign before a sentence no other entry would put right (`refusedEntry.notMarked`): both rename sheets, Keep a Copy, an Add Section that failed. No box is wrongly marked.
- Not covered by a test: the form drawn again with a row open; a domain marked, then another section chosen.

## The window reds of 2026-12-24 (written, not built)

- Add Section's number box emptied (its ✕) is no entry: no mark, no sentence, Add Section greyed (`entryProblems`, ""). It said “0” isn't a section number.
- A window test must not wait with `WaitAnsweringDialogs` while the sheet it is about is up: that closes the sheet.
- A click in Course Settings goes through `DrivenApp.ShowInCourseSettings`, which scrolls to it first.
