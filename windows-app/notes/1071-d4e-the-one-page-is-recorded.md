# #1071 D4e (Mac line): the one page is recorded

Started 03:04 on 2026-12-17, hard stop 04:24 (80 minutes). Branch `issue/1071-d4e-the-one-page-is-recorded` from `origin/day16/mac-line` eae1d1e2e. Tests first: fa95df8bf (Swift), c362ac89a (Python).

## Closed (review of D4d, MEDIUM 1 and LOWs 1 to 4; review of D4c, L1 and L2)
- MEDIUM 1 (a): the launcher's run is never abandoned. No cap: the app waits until the launcher has exited and every part of it that holds its output (the container's upload under `docker exec`) has let go, so the page's folder is removed only after the upload can no longer read it. `standInSeconds` is gone.
- MEDIUM 1 (b): a Cloudflare upload that gave no version: the website is read again under the section's lease; a version other than the deploy's is the one page, named on the line at the upload and on `undone`.
- MEDIUM 1 (c): `deploy.py` gives the one page `--commit-message=Plantoir one page` (`UndoOnePage.cloudflareMessage`); recovery of a cut-off Cloudflare Undo whose lines name no page asks the host (`onePageLive`) and knows a live deployment with that message as the one page.
- LOW 1: the launcher's "❌" line is written to the support log ("Undo met an error uploading the one page (<destination>). <refusal>"), any path cut off.
- LOW 2: a lost line at the upload is logged ("Undo met an error naming the one page at its upload: <kind>. The undone line names it instead.").
- LOW 3: the output is read on one path only (`readDataToEndOfFile` on a thread of its own, the writing end closed after launch), handed on with the exit status once both are in.
- LOW 4: Netlify's draft is awaited without holding a thread (`standInAhead`, a continuation).
- D4c L1, L2: a failed wrangler run says "❌ The page could not be uploaded to Cloudflare."; Netlify's id is checked before any file is sent.

## Runs
- d4e-2 (10 classes passed; the stand-in class hung on a readability-handler reader, stopped) and d4e-3 (the output now read once on a thread of its own, the writing end closed after launch): UndoFirstDeployStandInTests, UndoDeployWebHostTests, UndoDeployFolderAndFirstTests, UndoWebsiteOpFormatTests, UndoDeployStepTests, UndoWriterScanTests, CloudflareDeployTests, CloudflareProjectRemadeReportTests, AssistScenarioTests, ScheduledDeployAsSetNowTests, RollOverFromTheMenuTests, UndoRolloverStepTests, SectionPublishStateTests, RolloverWebsiteTests: 14 of 14. Python: test_deploy_one_page, test_deploy_cloudflare_project, test_deploy_says_what_it_replaced, test_netlify_paths: OK.

## Owed
- `deploy.py` was touched: the real publish check is owed (Cloudflare one page with its message, Netlify draft).

## Must-fail rows
`windows-app/notes/1071-d4e-mustfail.json`, 4 rows; not run here. The Python rows were checked by hand: the two new tests and the changed one fail on D4d's `deploy.py` (2 failures, 1 error) and pass on this one.

## Set aside
- A launcher that never ends (Docker hung for good): the section stays under its lease until Plantoir quits; Undo stays greyed meanwhile. No support-log line would show it.
- Plantoir stopped mid-upload on Netlify: the draft was never made live; nothing visible.
