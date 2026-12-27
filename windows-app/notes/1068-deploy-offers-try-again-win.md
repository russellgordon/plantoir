**When a class unticked at Deploy could not be hidden, the deploy waits: Try Again hides the same classes and goes on with the deploy, and Cancel ends both with nothing hidden and nothing deployed. And nothing said at Deploy says "ticked" of a class the teacher unticked.**

# #1068 on Windows: Deploy offers Try Again (rulings 225.10 and 226.1; packet 225-L)

Branch `issue/1068-deploy-offers-try-again-win`, from `issue/1068-another-programs-version-is-said-win` (8ab73d47e) with `issue/1068-deploy-offers-try-again` (contract 18db086d4, head 1cba3a7b5) merged in. WRITTEN, NOT BUILT: nothing was compiled or run.

**The merge.** One conflict, `contracts/README.md`: the Deploy branch's case counts, "Run on both.", and the Windows rows of the other branch, all kept.

## Premise check (at 8ab73d47e)

`Plantoir/Views/SectionDetailView.xaml.cs`, `AskAboutClassesDatedLaterAsync`, about lines 3153 to 3187:

- the ticked were recorded as kept BEFORE the hide, so a hide that failed left them kept;
- a hide stopped by the backup, a page or another change was one dialog titled "Deploy classes dated later?", with the hide's sentences and only Done, and the deploy was dropped;
- the title said "The pages you ticked were not hidden." of classes the teacher had unticked.

Already there and used as it is: the table for a hide left part way (224-B), the message about another program's version, `SaveStopped` and `BackupStopped` as questions, the copy Try Again uses, `_deployRun.IsAsking` from the question to the last answer, and the line written once, after the hide.

## Built

- `ClassesDatedLater.HideUntilAnswered`: the loop. A stop with nothing changed is asked about; anything else goes back to the window as before. A null answer (no verbs) asks nothing and says what it said.
- `HideStoppedAtDeployDialog`: Hide Pages' own message and rows, with Try Again and Cancel.
- `LaterClassesKept.KeepAtDeploy` is now after the hide. On the Undo list, the step that keeps the ticked is therefore above the hide.
- The words: `WhatWasAsked.IsUntickedAtDeploy`, set in the window's server. The server is a program of its own, so the window says it in the call's `_meta`, as it says Try Again. No tool's schema changes.
- `theDayAsked`: Windows looks at the pages it was asked to hide, never at a day, so a Try Again after midnight is judged as the first try was.

## Guidance (Microsoft, Dialog controls, read 2026-12-25)

https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/dialogs-and-flyouts/dialogs

- Order of the buttons: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." (General guidelines)
- Its turn: "There can only be one ContentDialog open per window at a time." (Show the dialog)
- Cancel is the CloseButton, so Escape is Cancel: "The user presses the ESC button on the keyboard." (CloseButton)
- The title: "Make sure that the title relates directly to the button choices." (General guidelines)

## Found on the way

`QuestionDialogScanTests.AQuestionKeepsItsPictureAndAProblemHasNone` counted 8 bodies that report a problem, and the base has 9 (`AnotherProgramChangedAPageDialog` was not counted), so by reading it is red at 8ab73d47e. It is 10 here.

## Set aside (not built)

- A class unticked, then renamed or changed by hand before Try Again.
- A front page that could not follow the hide at Deploy.
- The window closed while the hide itself is running.

## Fix round, 2026-12-25 (`2026-12-25-review-225-k.md`), written, not built

- M1: one class unticked, with a page it links to, is titled "Plantoir could not finish hiding “Unit 3, Day 1”." over the same table (226.1, 224.G3; the contract's changed title case). `OnePageAlone` is untouched, so the table stays.
- W1: must-fail rows 12 and 19 did not compile (CS8510); they now use a pattern no arm above covers and nothing matches.
- L1: Try Again after the table at Deploy, its pages put back by another window, says unticked at a second stop. The deploy is over, so a preview follows, as after Hide Pages.
- L2: `TheKeepingIsAboveTheHideOnTheUndoList`.
- J1, the join with 223-H, is not here.

## Owed: a clerk's run

`vm-tools/guest/225-l-win-proof.json`, with the rows of `225-l-win-mustfail.json`. The two window tests are new and have never run.
