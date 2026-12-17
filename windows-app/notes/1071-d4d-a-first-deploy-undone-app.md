# #1071 D4d (Mac line): a section's first deploy undone, the app's half

Started 02:36 on 2026-12-17, hard stop 04:36 (120 minutes). Branch `issue/1071-d4d-a-first-deploy-undone-app` from `origin/day16/mac-line` bf5c148b7. Tests first: 689f96a30.

## Built
- `UndoOnePage`: index.html and 404.html, title and text "This class website is not available right now." (Round 12 R2), made in the working folder's builds folder, removed once uploaded.
- `UndoWebsiteHost.standIn(destination:site:page:)` (default nil; tests use `StandInWebsiteHost`); the real host runs `deploy.sh <course> <section> --non-interactive --target netlify|cloudflare [--account] --one-page <folder>` and reads `after` from the `PLANTOIR_DEPLOY_REPLACED:` line, capped at `standInSeconds` (120).
- Netlify: the draft is uploaded in `readAhead(step, standingIn:)` (before the list's lock) and named on the `undoing` line; the swap's write of null makes it live by `makeLive`. Cloudflare Pages: uploaded in the swap (live), named on a second `undoing` line written at the upload (does not follow in the table of moves, so moves nothing).
- `stoodIn` on `undone` (`JournaledWrite.finish(stoodIn:)`), kept by the fold (`UndoStepRecord.stoodIn`); `websiteVerdict` passes it; `websiteState` judges a first deploy's op `.before` when live equals it; the plan's null-before refusal is gone; Redo expects stoodIn; `UndoWebsiteRecovery` loads stoodIn from cut-off steps' lines.
- Contract: `undoJournal.eventKeys.stoodIn`, `undo.stoodInCases` (4); Windows held in NamedGapLedger (comment, Reason1071D4d).

## Runs
- d4d-3/d4d-4: UndoFirstDeployStandInTests, UndoDeployWebHostTests, UndoDeployFolderAndFirstTests, UndoWebsiteOpFormatTests, UndoDeployStepTests, UndoJournalContractTests, SharedRulesContractTests, UndoWriterScanTests: 8 of 8.

## Must-fail rows
`windows-app/notes/1071-d4d-mustfail.json`, 8 rows; not run here.

## Set aside
- A Redo greyed reading (menu) of a first deploy uses the fold's stoodIn through the plan's own seq; no separate greying work done.
- A second Undo after a Redo uploads a fresh page rather than reusing the earlier stoodIn: one more unseen deploy on the host. No line shows it.
- The launcher run past 120 s is ended and counts as not answering (the second alert); the support log shows only the refusal.
