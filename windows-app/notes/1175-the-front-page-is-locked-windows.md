# #1175, packet 222-G: the front page could not follow, the Windows half

Written, not built. No Windows machine was used: nothing here has been compiled or run, and no must-fail row has been run.

**Invariant:** when pages were published or hidden and the front page could not follow because it is locked (read-only on Windows), the teacher is told which class it still shows and how to put it right, and Try Again changes the front page only.

Contract: `class-planning.json`, `sectionIndexPointer.whenItCannotFollow`, as corrected after the Mac's review (24698bc69).

## Premise check: Windows before this

Line numbers are those of f41c17f47.

| Where | What it did |
|---|---|
| `AssistWorkspace.cs` 2700, `ApplyIndexChange` | An empty `catch`: silent. Everything below ends here |
| `AssistWorkspace.cs` 2158 `Apply`, 2481 `ApplyWholeUnit` | The Undo step re-derives the front page after the pages; a failure is swallowed again in `UndoActionStep` and `UndoSectionFrontPage` |
| `PlantoirTools.cs` 2371, `publish_class_on` | Said "The section's front page now shows ..." from the PLAN, though the page was never written |
| `MainWindow.Verbs.cs` 115, the hide at Deploy | Silent |

Already there and used, not rebuilt: the standard dialog with its label row, the Read-only steps (`SaveThatStopped`), the likely cause (`TodaysClassOnTheFrontPage`), the way facts cross from the menu's server, and Undo of the change putting the front page back.

## What was built

- `FrontPageStillShows`: the contract's words, for the dialog and for an assistant. The steps are `SaveThatStopped`'s, now shared rather than repeated.
- `AssistWorkspace.FrontPage.cs`: how the page followed, tried once more after the step for its cause; Try Again; and the front pages this conversation was refused, each with the class it still showed. Only those are tried when asked again. A front page nobody was refused is left alone, whatever class it shows (the review's H1).
- An assistant: its own answer, a blank line, then the front page, told alike to the model and the teacher.
- The Section menu's dialog: the message comes over the change's own answer, in the dialog already open. Done and Escape go on to that answer.
- At Deploy (the review's M1): said once over the window when the deploy has ended however it ended, or when the question has gone with nothing deployed. The deploy does not wait. `SectionDeployRun` keeps it, since the view goes when the teacher clicks another section.
- An outside assistant's own undo takes a late front page back with its pages.
- "now shows" is said only when the page does.

Microsoft's guidance, read live on 2026-12-24 (learn.microsoft.com, Windows apps, "Dialog controls"): "Clearly identify the issue or the user's objective in the first line of the dialog's text."; "The safe, nondestructive action should appear as the rightmost button." So the title names the class, and Try Again is left of Done, as `buttonOrder.windows` has it.

## For the owner: not decided here

| Question | Where Windows would change |
|---|---|
| The sentences for ONE page are derived, not ruled | `FrontPageStillShows.cs`, the four `One...` constants |
| Asked again after unlocking, the answer is only "already been published" and its like | `PlantoirTools.cs`, `EverythingIsAsAsked` |
| Whether a deploy waits for the front page to be put right | `SectionDetailView.xaml.cs`, `AskAboutClassesDatedLaterAsync` |
| Publish Pages again from the menu, after Done, still says "already published" at its plan | `PlantoirTools.cs`, `PlanWithNothingToDo` |

**One difference from the Mac.** On Windows, Publish Class for a Date in the menu ends at its plan when the class is published already. The contract gives that command the "asked again" rule, so after a refusal its plan is the title alone, to be agreed to, and Go then changes the front page. The Mac shows its ordinary plan there.

## Set aside, not built

- The disk is full at the front page alone.
- No class is left visible.
- Only the page's date is behind.
- Published again from the menu after Done (above).
- An older class chosen by hand: left alone, by H1.
- Another program holds the front page so that it cannot even be read: which class it shows is unknown, so nothing is said.
- After Try Again has worked from the menu, the same older class is put back by hand, then a class already published is asked for by its date: that window's server still remembers the refusal and offers the front page again.
- The assistant's question at Deploy was answered but its deploy never reached a section window, or the window opened another working folder while it deployed: the message is dropped at that section's next question.
- Re-date, Roll Over and Get Ready stay silent: ruling 223.4, its own piece.

## Proof

`vm-tools/guest/222-g-win-proof.json`, with 16 rows in `222-g-win-mustfail.json`. `FrontPageStillShowsTests` runs the contract's five cases that are Windows' for a publish or a hide.

Joined beside a branch that adds a reported problem: `QuestionDialogScanTests` counts `reportsAProblem: true`, 10 here.
