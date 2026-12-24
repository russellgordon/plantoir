# 222-L: Class Dates in rows (#886; rulings 222.12 and 223.19)

Started 2026-12-24, 18:26. Branch `issue/886-class-dates-in-rows`, from `int/74-fifteenth-window` c5743ca92.

**Before the dates are remembered, the teacher checks them in rows, the same rows on both computers.**

## Premise check

- `RememberTimetablePlan.description` served the sheet and an assistant's plan and card. Holds: only the sheet changed.
- On Windows `ClassDatesDialogWords.Plan` served the dialog alone; the assistant there has its own sentence (`PlantoirTools`). The work file said it served both.
- When nothing would change, both computers said one sentence and no plan. No ruling changes it, so it stays, with no rows.

HIG, Sheets, read live: "The Back button lets people navigate to a previous step in a multi-step flow". It also says to avoid Cancel, Done and Back together; the ruling drew all three, so they stay. Lists and tables: "the row-based format is especially well suited to making text easy to scan and read."

## What changed

- **Contract.** `schedule-rules.json`, `rowsBeforeRemembering`: the labels, the forms and ten cases.
- **Mac.** `RememberTimetablePlan.rowsToCheck` and `.alreadyRecorded(noun:)`; `SectionScheduleSheet.confirmation(of:)` draws them with `FactsQuestionFacts`, as the other sheets draw facts.
- The sheet's second step no longer ends "They are kept inside the course folder…": the line under the title says it already, and the ruled drawing does not have it.

## Read from the rulings, not drawn

- One old date is "1 date remembered on …", as today's sentence has "the 1 date".

## Owed

- Help, `class-dates.md`, step 7: true as it is; the picture of the second step is to be taken again.
- Mac must-fail rows: 11 to 17 of `vm-tools/guest/222-l-mustfail.json`.
