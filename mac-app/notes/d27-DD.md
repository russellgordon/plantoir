# Ruling 273.1 on both computers: the line that says a finished sheet failed has no mark

Written 2026-12-27. **Not built and not run**, on either computer. Rows: `d27-DD-mustfail.json`; for Windows `vm-tools/guest/d27-273-result-lines-win-proof.json`.

- **The unit plans' sheet.** `PlanShareFailureSummary` (Mac) and `PlanShareDialog.MakeEnded` (Windows): the bold sentence alone, or the reason alone when there is no such sentence. A run that worked keeps its green tick.
- **New Course.** "Something went wrong" is drawn by `TaskProgressView`, which a section's window shows too for a preview and a deploy. Whoever shows the panel says where it stands: `isInASheet: true` in `NewCourseWizardView`, `IsInADialog = true` in `NewCourseDialog`. Unsaid, it is a window, and the mark stays.
- **A new course that could not start** has one sentence and nothing else, so that is its last line, and it has no mark in the sheet or dialog either.
- Not changed: the words, their red in New Course, and the marks inside Show Details.

HIG, Alerts, macOS, read live 2026-12-27: "macOS automatically displays your app icon in an alert, but you can supply an alternative icon or symbol."; "Use a caution symbol sparingly."
