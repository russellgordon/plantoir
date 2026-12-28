# The same kind of problem wears the same mark, on Windows (ruling 278; #1029)

Written, not built: no machine. The contract (`shared-rules.json` → `problemMarks`) and the Mac's half are `mac-app/notes/d27-II-consistent-marks.md`. The only words that change are the list's two sentences (ruling 279).

## Changed

- **278.1.** `DeployTokenRows`: a saved token that is refused is red after the red circle; one that ends soon, or is past its end date, keeps the triangle. `DeployTokenPanel.NeedsAttention` was one answer for both and is now `SavedTokenIsRefused` and `SavedTokenEnds`. `StatusColour.Say` draws no circle, and the line also says good news, so the circle is a part of the line's own row, shown only while the token is refused. The account bar, the getting-ready bar and the assistant were red already.
- **278.2.** `ScheduledPublishOutcome.IsAFailure` puts each kind on one side; a kind on neither throws. The section's bar is `Error` or `Warning` by it, and the sign follows. The list's row has `StoppedDeployFailed` and draws the circle instead of the triangle. Its id and which mark wins are as they were. Its hover text and Narrator's words are one sentence for each shape (ruling 279, `SectionRowMarkWording.Stopped`), the contract's `sidebarRowMarks.words.deployFailed` and `.deployNotStarted`.
- **278.4.** `TaskProgressView`: the line is SemiBold, whole (it is at 0.7 otherwise) and in the ordinary colour when a task went wrong, "Some destinations failed" too. It is one text for every state, so it is made plain again wherever its words are set.
- **273.3.** After Links to Hidden Pages, each "changed since" and "left alone" line is a line of its own with the triangle. `Reply` gives them apart (`LinksChecklistSaid`), and both doors draw them with `LinksChecklistDialog.WhatWasSaid`. A press that is refused altogether says one plain sentence, as on the Mac.
- **278.3 and 278.5** were right already: `DeployedFolderNotice` is Informational; `ChangeLeftPartWayNotice` has the triangle.

## The circle in a contrast theme

One shape in one colour: the exclamation mark is cut out (fill rule even and odd), and `WearOnARow` clears the colour, so the circle has the row's own, also while the row is selected. The bar's proportions were tried first in a drawing of 12 by 12 pixels, where the mark nearly closed up, so this one's cut is wider.

## Read 2026-12-27

- Apple, Accessibility, Vision (read live that day for the first half): "Convey information with more than color alone."
- Microsoft, Contrast themes, List items with colored text (live): "**ListViewItem** sets **Foreground** for state transitions, and nested **TextBlock** elements should inherit that value. Explicit `Foreground` settings break this inheritance chain."

## Narrator

Beside words the circle is not listed (`RefusedEntry.Mark` is Raw) and the words are heard. In the list the row's help text says whether the deploy failed or was not started. A bar for a failed deploy is announced by InfoBar as an error, which it is.
