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

## Run

2026-12-24, through `xlock.sh`. Red first, with the sentences back in the sheet, the first year always left out and "from … to …" for one date: 43 failures in the two new tests. Then green over fifteen classes: 172 tests, 2 skipped (they take the front to press real keys), the one failure being the new `testTheClassDatesSheetsSecondStepIsRows`, which read a row's name where macOS gives its words as the value. Corrected, and its class and `ScheduleRulesContractTests` run again: 19 tests, 0 failures.

**No picture was taken**: `plantoir-shot.sh` answered "could not create image from window" six times. The second step is 560 by 276 points as macOS lays it out; nobody has looked at it.

Pictures were taken later: `vm-tools/runs/222-l-class-dates/`.

## Remember These Dates is greyed when nothing would change

The picture showed it live beside "so nothing would change." Rulings 222.12 and 223.19 and pages eight and nine neither say nor draw the button for this case, and it was live before this branch too, on both computers. The owner's rule of 2026-12-11 holds: what Plantoir knows would do nothing is greyed. Back and Cancel stay.

Apple's Buttons page, read live 2026-12-24, has no sentence of advice on unavailable buttons: it only lists "Unavailable" among the interaction states of a visionOS button. The nearest advice is on the Menus page: "An unavailable menu item often appears dimmed and doesn’t respond to interactions."

Red first (2 failures: the button's state, and the scan of the waiting sheets), then seven classes green: 119 tests, 0 failures.

When the sheet was opened by Change Class Dates… on another sheet, the greyed button no longer leads back to it with the same dates. Cancel closes, as it always did.

## Owed

- Help, `class-dates.md`, step 7: true as it is; the picture of the second step is to be taken again.
- Mac must-fail rows: 11 to 17, 20 and 21 of `vm-tools/guest/222-l-mustfail.json`.
