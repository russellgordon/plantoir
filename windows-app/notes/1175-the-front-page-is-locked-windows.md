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
- At Deploy (the review's M1): said once when the deploy has ended however it ended, or when the question has gone with nothing deployed. The deploy does not wait. `SectionDeployRun` keeps it until a page of THAT section shows it (W1 below).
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
- Another program holds the front page so that it cannot even be read (the review's W5): the contract's title names a class read from the page, and it has no words for a page with none, so nothing is said and nothing was changed.
- The assistant's question at Deploy was answered but its deploy never reached a section window: the message waits for the end of that section's next deploy or question, and is said then if it is still so.
- Two windows on one section: the message after a deploy asked for in one is put right from the other. The first window's server still remembers the refusal.
- Re-date, Roll Over and Get Ready stay silent: ruling 223.4, its own piece.
- For the owner: two rare things in the same moment, in the Publish or Hide sheet, on both platforms. A teacher publishes or hides one page, Obsidian or OneDrive saves that page at that same moment, and the section's front page is read-only (locked, on a Mac). She is told about the front page only. After Done, or after Try Again works, the sheet says "Published 1 page.", and she is never told that another program changed the page, nor that its version is beside it, as "Unit 1, Day 1 (kept by Undo)". Nothing is lost. An assistant says both.

## After the review of fcb2a31ac

| Finding | Now |
|---|---|
| W1, the message after a deploy could come up over another section, or be lost | The section's own page says it (`SayAFrontPageLeftBehindAsync`), as #728 and #870 do for what a deploy leaves: the page showing the section then, or the first to show it later. It is taken from the run only at its dialog's turn, and given back when the dialog was not shown |
| The Mac review's new L1, a kept message no longer true | Looked at again just before it is shown (`FrontPageIsStillBehind`): dropped when the hide was undone or another class was put there, and kept for the next look when the page cannot be read (N1). The Mac does so too since 07ca7dfe0 |
| W2, the menu's server remembered a refusal after Try Again had worked | The window tells it in the next call's `_meta` (`FrontPagesPutRightMetaKey`), as #1068's changes left part way are told |
| W3, no window test pressed the message's buttons | Two in `SectionVerbsUiTests`: Try Again, still read-only and then not; and Done |
| W4, H1's test asked only for a publish | Also pages and a unit already hidden |
| W5, a front page that cannot be read | Set aside, above |

## After the review of 50bbb092a

An assistant on Windows said another program's version after the front page. It now says it first, after what became of the page, then a blank line and the front page, as the contract and the Mac have it (`PlantoirTools.cs`, `WithTheFrontPage` around `Saying`). One test on each platform has both at once: `AnAssistantSaysAnotherProgramsChangeBeforeTheFrontPage` in `FrontPageStillShowsTests`, and the Mac's of the same name. Neither has been built or run.

## Proof

`vm-tools/guest/222-g-win-proof.json`, with 26 rows in `222-g-win-mustfail.json`; rows 23 and 24 are window rows, for a VM. `FrontPageStillShowsTests` runs the contract's five cases that are Windows' for a publish or a hide.

Joined beside a branch that adds a reported problem: `QuestionDialogScanTests` counts `reportsAProblem: true`, 11 since tree sixteen was joined.
