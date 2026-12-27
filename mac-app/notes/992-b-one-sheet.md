# Mac #992 b: a share of unit plans is one sheet

Base `origin/dev` 9bc4db260, night of 2026-12-26. Contract: `contracts/shared-rules.json` → `unitPlanning.share.oneSheet`, `openShareLists.continueButton`, `wordsForTheTables`. Full account: `documentation/09-mac-app.md`, "The run" and "Before EVERY share".

HIG, read live 2026-12-26:

- Sheets: "Display only one sheet at a time from the main interface." "If something people do within a sheet results in another sheet appearing, close the first sheet before displaying the new one." "Present a sheet in a reasonable default size."
- Keyboards: "In general, don't repurpose standard keyboard shortcuts for custom actions." Command-Right Arrow and Command-F are in its table; Option-Command with an arrow is not.
- Alerts: "If you want to encourage people to read an alert and not just automatically press Return to dismiss it, avoid making any button the default button."

What is where:

- `PlanShareSheet` draws the step that `PlanShareSheetStep.of` works out from the running launcher. Nothing stores the step. A line of output clears `runner.isAwaitingInput` for a moment, so a step can go and come back: what is typed is in `PlanShareRunner.typedAnswer`, what is moved in `ScriptRunner.planShareTables`.
- The step uses `isPuttingBack` (the teacher stopped the share), never `theSharePutsBack`: a share that first puts back an earlier one prints `puttingBack` and then asks its questions.
- `TaskProgressView` was split: "Why might this take a while?", the details row and the stop question are in `TaskPanelParts.swift`; the deploy's panel and the new course's look as they did and hold nothing of a share.
- The key monitor in the search field is gone. ⌘F, ⌥⌘← and ⌥⌘→ are Edit menu commands (`PlanShareCommands`), grey unless the files step is in the window with the keys.
- "Checking the plans…" shows until the launcher says more, and only while nothing is being stopped.

Try Again starts the same choice with the same options and the teacher's moves. A username or password is asked for again: it is never kept.

After the review of 2026-12-27:

- Why a share failed is read from the sentences the launcher prints, never from `PLANTOIR_PLAN_REFUSED:`: the transcript hides machine lines, and `deploy.sh` prints no such line for `stillSharing`. `cloudflareSaidNo` stays without a reason in the sheet: its sentence points to words "above", which only the details have.
- The order matters: a share that did reach the website (`notProtectedYet`) first, then a refusal, then Cloudflare out of reach, then `FailureExplainer`, whose words for a saved token that could not be checked are about a section's deploy.
- A run that was cancelled, or put back, ends as `PlanShareOutcome.nothingToTell`: the closing sheet draws nothing and says nothing to VoiceOver.
- A share that could not start because another program has the course says only that, over whatever an earlier run left in the sheet; Try Again is then for what was pressed last.
