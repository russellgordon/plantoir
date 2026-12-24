# The last step of Roll Over…, and Re-date's table, on Windows (#957, #1118, #958)

Written on 2026-12-23 with no Windows machine: **written, not built**. Hard stop 03:18. From the Mac branch at a648aaf7e; `contracts/` is the Mac's, unchanged here, so the two branches merge as one tree.

**Invariant.** Before anything changes the teacher sees every change Roll Over will make, as rows; when it cannot finish, nothing was changed and the sheet says which record and the likely cause.

- Core: `ReDateTable`, `ReDateTableOrder`, `ReDatePlan.Tabulate`, `RollOverLastStep` (rows, records, Try Again's comparison), `PageTableLayout.ReDateColumns`, `PlanTableLayout.RowsAmong` and `MostTall`.
- Server: three `_meta` keys, from the menu only (`AssistToolAnswer.ReDateTableKey`, `OtherChangesKey`, `RollOverStoppedAtKey`).
- Dialog: `ShowEveryChange`, `ShowThatItStopped`, Back at the last step, the Class dates row. Re-date and Roll Over have the page dialogs' width at every step.
- Seven wording keys are gone with their members: `menuRollOverIntro`, `menuRollOverDates` and their club forms, `menuRollOverPlanKeepsTheWebsite`, `menuRollOverPlanSetsTheRecordAside`, `rollOverDomainPlan`.
- `pagesRunFrom` for one class said "1 class run from"; nothing had called it. It now says "1 class runs from", as the Mac does.

**Choices made here.**

- An older Netlify record that cannot leave the built website now stops the menu's rollover whole (the Mac's rule). It used to move the dates and keep the old website, which the last step would have made untrue. The assistants' rollover is as it was.
- A record nobody may read is met by the copy of the course, and shows the same sheet.
- The rows are drawn in `SectionVerbDialog.LabelledRows`. `issue/1002-f-questions-on-the-sheet-win` draws a question's facts in `FactsQuestionDialog`, which is a dialog of its own; its scan does not catch these rows.

**To look at on a screen.** The table's height with many pages and every row under it, at the smallest window; Back's place between Roll Over and Cancel; the red mark; the focus on the table when the last step appears.
