# On Windows an outcome that went wrong wears the red circle (ruling 222.8)

Written 2026-12-24 with no machine: **written, not built**. Base: int/74 at 879e1af7b.

**Invariant: on Windows an outcome line that went wrong wears the red circle with an exclamation mark.**

**Premise, on today's tree.** The revert 467ee298d is in the tree, so all four places drew the plain red cross: `TaskProgressView.xaml.cs` ("Some destinations failed", and "Something went wrong" twice) and `PlanShareDialog.MakeEnded`. The scan already counts `RefusedEntry.Mark(`. Nothing was already so.

- The revert is reverted, and the lines cite 222.8.
- `OutcomeWentWrong` makes the mark afresh each time, so a failure after a change from light to dark has the new colours, as its words do. An outcome already on screen when the theme changes keeps the colours it was drawn in, words and mark alike, as before.
- `QuestionDialogScanTests`: `PlanShareDialog` draws 3 signs.
- Contract, `savingSettings.refusedEntry.notMarked`: the last sentence now says Windows' status line has the circle, and that its list of places is not settled. The Mac has nothing to copy.

**Not built, a question with the owner** (question 6 of the work file): the "✗" in the list of places a deploy goes to (`RenderDestinationChecklist`). 222.8's words and drawing are only the line "Something went wrong".

Read live: Apple, Color ("Avoid relying solely on color to ... communicate essential information"); Microsoft, InfoBar ("Icons and color should not be the only UI components signifying meaning"). The words stay beside the mark.

**For the clerk.** Build the app and the tests. Classes: `RefusedEntryTests`, `QuestionDialogScanTests`, `ContractTests`. Rows: `vm-tools/guest/222-a-mustfail.json`, 1 to 9.

**After the review (A1).** `RefusedEntry.Mark` draws its circle and its exclamation mark in InfoBar's own two brushes, `InfoBarErrorSeverityIconBackground` and `InfoBarErrorSeverityIconForeground`. Read in Microsoft's `InfoBar_themeresources.xaml`: in light and dark they are the two brushes used before; in High Contrast they are the highlight colour and its text colour, where the old two were one colour and the mark was a plain disc. The mark in a refused box is put right with it. Its outline and its sentence keep the red they had.

**To look at on a screen:** a deploy that fails, in light, in dark and in High Contrast; a refused box in High Contrast.
