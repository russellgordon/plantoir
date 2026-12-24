# One red mark (rulings 221.2, 221.3, 221.16, packet 221-E)

- `StatusColour.symbolName` for `.blocking` is `RefusedEntry.symbolName`, the filled red circle with an exclamation mark, so every row and status line has it with no edit of its own. `filledSymbolName` adds ".fill" for the other two only: the mark is already filled, and "…fill.fill" draws nothing.
- A sheet still being filled in says a problem with `RefusedEntry.sentence`: red, no sign. 15 sentences in 12 sheets. `StatusLine` had no user left and is gone; its two places are still selectable.
- `AddSectionSheet.line(_:wornAs:)` takes the sign from the stop only. Nothing makes a caution there today (`SectionAdder.entryProblem` speaks only of numbers that cannot be added); the triangle is kept for one.
- `BuilderTroubleView`, `PlanStillOpenSummary`, `PlanNotPutBackSummary`: the bold sentence, then the paragraphs, no sign. The planning bar's banner keeps its triangle.
- No word changed. Contract, two sentences: `savingSettings.refusedEntry.notMarked` and `unitPlanning.share.stillOpenSheet.rule`.
- `SaveThatStoppedView` and `SectionVerbSheetLastStep` were not touched: 221-B replaces them with the system's alert. Until then they show the circle, because they ask `StatusColour` for its symbol.
- `NewCourseWizardView.swift`: three one-line changes, the sentences beside Create Course (about 1067 to 1076).
- Apple, read live 2026-12-24. Color: "Avoid relying solely on color to… communicate essential information" (the words say it; an outcome keeps its circle). Writing: an error message "as close to the problem as possible". Alerts: "Use a caution symbol sparingly."

## Windows: not on this branch

The Windows half is on `issue/219-one-red-mark-windows` (written, not built; its notes and must-fail rows, `vm-tools/guest/221-e-win-mustfail.json`, go with it). It waits for the owner's answer to page eight, question 8. The contract's sentence about rows and status lines names the Mac only. That branch still owes:

- The recorded answer cited in its comments, tests and commit, and the contract's sentence widened to Windows if the answer is the same mark.
- The deploy's list of destinations: `TaskProgressView.xaml.cs` 487 still draws a failed one as "✗ Cloudflare Pages" (review, W2). What it becomes is the owner's.
- A change of theme: the mark in `TaskProgressView` is made once, in the constructor, so after light goes to dark it keeps the old theme's colours. Make it inside `OutcomeWentWrong` (W3).
- `EverySignInADialogIsCounted` does not count `RefusedEntry.Mark(`; with it, `PlanShareDialog` becomes 3 (W4).

## Seen, 2026-12-24, macOS 26, main Mac

- 374 tests of 21 classes green; every new or changed test seen red first.
- Pictures by `plantoir-shot.sh`, light and dark, in `vm-tools/runs/221-e-red-mark/` (`all.png` has the ten; the scratch test is beside them). Each view was put in a plain window by a scratch test, so the frame is not the sheet a teacher sees; the views are the app's own.
