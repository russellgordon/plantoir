# #1071 D4c (Mac line): a section's first deploy undone

Started 02:18 on 2026-12-17, hard stop 04:18 (120 minutes). Branch `issue/1071-d4c-a-first-deploy-undone` from `origin/day16/mac-line` aa9235dec.
Tests first: 169ce3032 (`scripts/test_deploy_one_page.py`, seen RED against the base: 9 failing).

## Built: the toolchain half

- `deploy.sh --one-page <folder>` (with `--target netlify|cloudflare` only; `--to-folder` or no target refused, exit 1). No build looked for or asked for (`_REBUILD_FOR`, section and built-site checks skipped). The folder reaches deploy.py as one word through `set --` inside the container shell (the builds folder's name has a space), never in `opts`; the token only through the launcher's token file, as every deploy. bash 3.2 only; no CRLF file touched.
- `deploy.py --one-page <folder>` (`upload_one_page`): before anything about the built site; uploads to the website the section's record names by the same calls a deploy makes (`create_delta_deploy` + `_upload_required_files`; `deploy_to_cloudflare`), prints the one `PLANTOIR_DEPLOY_REPLACED:` line with the page's version as `after`. Netlify's upload is a DRAFT, so Plantoir can upload it before the list's lock and make it live inside by the existing restore (`makeLive`). Cloudflare Pages has no draft that can be made live later: its upload is live, so it belongs inside the swap. No site made, no published-pages record, the built site untouched.
- Contract case `app-rules.json -> launcherFlags.deployExtras["--one-page <folder>"]`; Windows held in `NamedGapLedger` (`Reason1071D4c`).

## Cut: the Swift half (budget)

What the next writer needs, found:
- The app makes the one page in the builds folder (index.html and 404.html, `<title>` and text the ruled sentence, Round 12), runs deploy.sh with the flag, reads the line (D1's parser), removes the folder.
- A host seam beside `UndoWebsiteHost.makeLive`: `standIn(destination:site:)` (fake in tests). Netlify: in `UndoMovePlaces.readAhead` when the op's before is null and the reading equals after, upload the draft and note its id; inside the lock the swap's `setExternal` with value null makes it live by `makeLive`. Cloudflare: upload in the swap.
- `UndoEventLine` gains `stoodIn` ({target: version}, contract `undo.deployStep.websiteOp`), written on the `undone` line (`UndoCheck` around line 2640, `ending`); the fold keeps it; `UndoCheck.websiteVerdict` (UndoOpKinds.swift about 1550) passes it; the plan's `op.valueBefore == .null` refusal (UndoCheck.swift about 308) goes; Redo rolls forward with `makeLive(after)` when live equals stoodIn.
- D6's `UndoWebsiteRecovery`: a cut-off Undo of a first deploy whose one page went live has no `undone` line yet, so recovery must read `stoodIn` from wherever the swap notes it first (a line before the upload, or the `undoing` line); say so to D6.

## Runs

- Python: test_deploy_one_page.py 27 of 27, test_deploy_says_what_it_replaced.py and test_deploy_non_interactive.py OK (plain python3; verify.sh not run).
- d4c-1: 8 of 8 classes (AppRulesContractTests, SharedRulesContractTests, DeployTokenTests, HeadlessDeployAnswersTests, ToolchainFingerprintTests, AssistWorkspaceTests, CloudflareDeployTests, UndoDeployStepTests).

## Must-fail rows

`windows-app/notes/1071-d4c-mustfail.json`, 5 rows (Python, key `python` in place of `classes`); not run here.

## Parked for Russell

- none.

## Set aside

- The one-page folder outside the builds folder (the container cannot see it): refused "No page to upload", exit 1; that line is in the deploy's output.
- Netlify keeps the draft if the Undo is then refused: an unseen draft on the site, deleted by Netlify's own 30-day rule. No line shows it.
