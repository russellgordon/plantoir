# 222-L, Windows: Class Dates in rows (#886; rulings 222.12 and 223.19)

**Written, not built.** The Mac's half and the reading of the rulings: `mac-app/notes/222-l-class-dates-in-rows.md`.

**Before the dates are remembered, the teacher checks them in rows, the same rows on both computers.**

## What changed

- `ClassDatesDialogWords.Rows` and `.AlreadyRecorded` take the place of `.Plan` and `.Found`, which only the dialog used.
- `SectionScheduleDialog`: the rows are drawn by `FactsQuestionDialog.TheFacts` (now `internal`) where the plan's sentences were. `Say` is the one way a sentence is shown, and it takes the rows away. The box that scrolls holds both, so a long list of refused lines still leaves the buttons on screen.
- Remember These Dates is greyed when nothing would change, and follows the source box. Cancel stays.
- One dialog, and its buttons' order, as they were. How dates are read, and the title, are not touched.
- Branch `issue/554-schedule-a-deploy-in-rows` makes `TheFacts` internal too: the two edits of that line and its comment meet when both merge. Keep that branch's lines.

## For the clerk

- `Plantoir.Tests`: `ScheduleRulesContractTests`, `ClubNounTests`, `ContractTests`, `SectionScheduleCalendarTests`, `UndoClassDatesStepTests`, `QuestionDialogScanTests`, `DialogFirstFocusTests`, `DefaultButtonScanTests`, `PlaceholderFieldNamesSourceTests`.
- `Plantoir.UiTests`: `ClassDatesPressesUiTests`, `DialogsAtTheSmallestWindowUiTests`.
- Must-fail rows 1 to 10, 18, 19 and 22 of `vm-tools/guest/222-l-mustfail.json` (11 to 17, 20 and 21 are the Mac's).
