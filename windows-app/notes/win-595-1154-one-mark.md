# Windows #595 and #1154: My progress in Course Settings, and the one mark

Started 22:01 on 2026-12-23; hard stop 01:21. From `origin/issue/595-my-progress-settings` b3b0e3cd6. Written, not built: no machine.

- Premise: Windows had no My progress settings at all, only the two readers; every refusing box was a plain caution or red line under the box, and the custom domain box went back.
- The rows and their rules are `SuccessCriteriaHeadingsList` (Core), one per page, so nothing typed can reach another course. `MyProgressSettingsView` draws them.
- `CustomDomainEntry` (Core) is what a domain's box holds while it is refused. It took the place of `_staysHalfTyped`: a domain half typed as Plantoir leaves the front stays, unmarked, by the same rule.
- `RefusedEntry` is the one mark. The circle and the exclamation mark are the glyphs of WinUI's InfoBar (F136, F13C), because the accepted drawing has a filled circle; WinUI's own validation icon is an outline.
- Held in `NamedGapLedger`: Roll Over's box (#957), a reference group's name (#827), tokens (#921).
- Add Section keeps the caution colour for a course being changed and for an Add that failed.
- Unit word sheet: the box is greyed while the rename runs, so it cannot be marked meanwhile (the Mac review's L3).

To look at on a machine: text beside the mark in a TextBox, the AutoSuggestBox and the NumberBox; the box inside its row (30 high in 32); light, dark and a contrast theme; a space typed in a heading.
