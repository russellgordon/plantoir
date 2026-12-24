# One red mark (rulings 221.2, 221.3, 221.16, packet 221-E)

- `StatusColour.symbolName` for `.blocking` is `RefusedEntry.symbolName`, the filled red circle with an exclamation mark, so every row and status line has it with no edit of its own. `filledSymbolName` adds ".fill" for the other two only: the mark is already filled, and "…fill.fill" draws nothing.
- A sheet still being filled in says a problem with `RefusedEntry.sentence`: red, no sign. 15 sentences in 12 sheets. `StatusLine` had no user left and is gone; its two places are still selectable.
- `AddSectionSheet.line(_:wornAs:)` takes the sign from the stop only. Nothing makes a caution there today (`SectionAdder.entryProblem` speaks only of numbers that cannot be added); the triangle is kept for one.
- `BuilderTroubleView`, `PlanStillOpenSummary`, `PlanNotPutBackSummary`: the bold sentence, then the paragraphs, no sign. The planning bar's banner keeps its triangle.
- No word changed. Contract, two sentences: `savingSettings.refusedEntry.notMarked` and `unitPlanning.share.stillOpenSheet.rule`.
- `SaveThatStoppedView` and `SectionVerbSheetLastStep` were not touched: 221-B replaces them with the system's alert. Until then they show the circle, because they ask `StatusColour` for its symbol.
- `NewCourseWizardView.swift`: three one-line changes, the sentences beside Create Course (about 1067 to 1076).
- Apple, read live 2026-12-24. Color: "Avoid relying solely on color to… communicate essential information" (the words say it; an outcome keeps its circle). Writing: an error message "as close to the problem as possible". Alerts: "Use a caution symbol sparingly."

## Windows (written, not built)

- Four places have `RefusedEntry.Mark`, the mark a refused box wears, in place of a plain red cross: `TaskProgressView` "Some destinations failed" and "Something went wrong" (twice), `PlanShareDialog.MakeEnded`.
- "Cancelled" (`TaskProgressView`, twice) is left as it is: its cross is orange, and stopping a task is not a problem. 221.16 is about the red sign.
- A clerk builds the app and runs: `RefusedEntryTests`, `QuestionDialogScanTests`, `StopQuestionsContractTests`, `ClosedForADeployTests`, `PlanShareDialogStepTests`, `PlanShareWindowContractTests`, `ContractTests`; window classes `RefusedEntryUiTests`, `PlanShareUiTests`, `StopByKeyboardUiTests`. One look at "Something went wrong" in light and dark: the mark is 14 across, beside the words.
- Must-fail rows: `vm-tools/guest/221-e-mustfail.json`, 1 to 8 Mac, 9 and 10 Windows.

## Seen, 2026-12-24, macOS 26, main Mac

- 374 tests of 21 classes green; every new or changed test seen red first.
- Pictures by `plantoir-shot.sh`, light and dark, in `vm-tools/runs/221-e-red-mark/` (`all.png` has the ten; the scratch test is beside them). Each view was put in a plain window by a scratch test, so the frame is not the sheet a teacher sees; the views are the app's own.
