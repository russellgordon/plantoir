# #1071 D1: a deploy says what it replaced (Mac line, scripts)

Branch `issue/1071-d1-deploy-says-what-it-replaced`, base `origin/dev` ccb71d831. Tests first: 5ea099fa4. Piece: c15a63c90. Riders: 7df067a82 and 07ecaabc3 (sweep int16 item 3), 54c3285de (item 4).

## For PROGRESS

Every deploy leg that succeeds prints one machine line `PLANTOIR_DEPLOY_REPLACED: {json}` after its upload, beside `record_published_pages`: Netlify (site, before, beforeCreated, after), Cloudflare Pages (project, before, after), folder (before null, after null, kept, added). `deploy.sh --keep-replaced-in <dir>` keeps the folder leg's replaced and removed files. Nothing a teacher sees changed.

## For documentation 12

- Windows runs the same `scripts/deploy.py`, so its Netlify and Cloudflare legs print the line already. Its console drops it by the one rule (`transcriptStripping.machineLines`, `BuildMachineLines` / `TranscriptBuilder`); the new contract case (`machineLines.cases`, the `PLANTOIR_DEPLOY_REPLACED:` line, hidden) is replayed by Windows' contract tests with no Windows code change.
- Owed by Windows when it copies #1071 (`Reason899U7`): `deploy.ps1`'s folder leg must take `--keep-replaced-in <dir>` (PowerShell spelling to match its other flags), keep every file the copy replaces or removes in `<dir>` before the copy (and make every folder it removes), and print the folder line: `{"destination":"local_folder","before":null,"after":null,"kept":<dir or null>,"added":[files..., then folders deepest first]}`, `kept` null without the flag or when keeping failed (the deploy still goes ahead). Then D3a reads it.
- Contract keys added or changed: `shared-rules.json` → `transcriptStripping.machineLines.cases` (one row). Rider text only: `undo.deployOffer.note`, `undo.laterPieces.U6`, `activityTrail.mustRecord` → `undo offered to deploy`.`carries` (no name changed; the ledger's `Reason899U6` already says what was built and needed no change).

## The line, as built

- Netlify `before`/`beforeCreated`: `netlify_live_deploy`, its own `GET /sites/{site_id}` just before the manifest, reading `published_deploy.id` and `published_deploy.created_at`. Skipped (null) when this deploy made the site.
- Cloudflare `before`: `cloudflare_live_deployment`, `GET /accounts/{a}/pages/projects/{name}` → `canonical_deployment.id`, just before the upload. Skipped (null) when the project was just made again.
- Field names checked live on the test sites, 2026-12-13: Netlify Site has `published_deploy` with `id` and `created_at` (seen: `6afef483…`, `2026-11-19T13:07:15.063Z`); Cloudflare project has `canonical_deployment` and `latest_deployment` (canonical is what is served; latest is not used).
- Cloudflare `after`: from wrangler's machine-readable output. `deploy_to_cloudflare` sets `WRANGLER_OUTPUT_FILE_PATH` to a temp file and reads the `pages-deploy-detailed` (or `pages-deploy`) entry's `deployment_id`; the file is removed. Checked in wrangler 4.171.1's published source (`npm pack wrangler@4.171.1`: one `type: "pages-deploy-detailed"` with `deployment_id: deploymentResponse.id`; `WRANGLER_OUTPUT_FILE_PATH` read) and seen working with 4.158.0 against the test project (ids matched `canonical_deployment` after each upload). Fallback when no entry: the project's `canonical_deployment` after the upload.
- `"before":"unknown"` when the before-read call fails (any exception); the deploy goes on as today. D3a records such a leg so its Undo is refused.
- Folder leg: see "Premise found false" below.

## Premise found false (the brief's folder mechanism)

The brief said: add rsync's own `--backup --backup-dir=<dir>`. On this Mac `rsync` is `/usr/bin/rsync`, **openrsync** ("openrsync: protocol version 29, rsync version 2.6.9 compatible", macOS 26.7.3). Measured 2026-12-13 in the scratchpad: with `-a --delete --itemize-changes --backup --backup-dir=<kept>`, the replaced file was kept, but **`--delete` deleted nothing**: a removed page and a removed folder stayed in the destination, and no `*deleting` line was printed. Without `--backup` the same copy deleted both. So `--backup` would have left pages a teacher took down on the published folder. Built instead: with the flag, a `--dry-run` of the same copy is read first, every file it will replace (`>f` with any flag not `+`) or remove (`*deleting x`) is copied into `<dir>` (`cp -p`), every folder it will remove is made there, then the copy runs with exactly today's arguments. Itemize codes differ: openrsync `>f+++++++`/`cd+++++++` (nine characters), GNU rsync 3 `>f+++++++++`/`cd+++++++++` (eleven); openrsync `*deleting x`, GNU `*deleting   x`. The parser reads them by shape (`^>f\++$`, `^cd\++$`, `*deleting` then spaces), so both parse; GNU rsync was not run here (not installed).

## Hand proof of the roll-back calls (test sites only)

Sites: `ics3u-s1-2026-testing` on Netlify and on Cloudflare Pages (the verify-deploy ADA1O sites named in memory no longer exist; this one is the test site memory says "may be redeployed freely"). No scheduled deploy was registered (`launchctl list`: none). Script: `/private/tmp/claude-501/s/256255472429/scratchpad/proof/d1_rollback_proof.py` (tokens from the Keychain, never printed). Commands, token redacted:

```text wrap
Netlify:  GET  https://api.netlify.com/api/v1/sites/{site_id}                       -> published_deploy.id, .created_at
          POST https://api.netlify.com/api/v1/sites/{site_id}/deploys  {"files":{"/index.html":sha1}}; PUT /deploys/{id}/files/index.html   (deploy A, then B)
          POST https://api.netlify.com/api/v1/sites/{site_id}/deploys/{A}/restore   (Authorization: Bearer <redacted>)
          POST https://api.netlify.com/api/v1/sites/{site_id}/deploys/{B}/restore
          POST https://api.netlify.com/api/v1/sites/{site_id}/deploys/{original}/restore
Cloudflare: wrangler pages deploy <dir> --project-name=ics3u-s1-2026-testing --branch=main --commit-dirty=true  (CI=1, WRANGLER_OUTPUT_FILE_PATH set; A, then B)
          POST https://api.cloudflare.com/client/v4/accounts/<account>/pages/projects/ics3u-s1-2026-testing/deployments/{A}/rollback
          POST .../deployments/{B}/rollback
          POST .../deployments/{original}/rollback
```

Results:

```text wrap
netlify deploy A: before=6afef483be51b3c427c64c33 after=6b1ea4fb9a5c17d9b10e6684 state=ready
netlify deploy B: before=6b1ea4fb9a5c17d9b10e6684 after=6b1ea4febb3b1aa626593f85 state=ready
serves B: True
POST /sites/{site_id}/deploys/6b1ea4fb9a5c17d9b10e6684/restore -> id=6b1ea4fb9a5c17d9b10e6684 state=ready
after roll back, published_deploy.id == A: True | serves A: True
after roll forward, published_deploy.id == B: True | serves B: True
left as it began: published_deploy.id == original: True | front page same bytes as before: True
cloudflare deploy A: exit=0 before=5146d7e8-abbc-49a6-91f0-7527dcacf6ed after(wrangler output file)=655c3c92-d427-41ef-8f29-572c52f95418 canonical now=655c3c92-…
cloudflare deploy B: exit=0 before=655c3c92-… after(wrangler output file)=b604c43f-a8fd-473e-a132-c5440c484900 canonical now=b604c43f-…
serves B: True
POST .../deployments/655c3c92-…/rollback -> success=True
after roll back, canonical == A: True | serves A: True
after roll forward, canonical == B: True | serves B: True
left as it began: canonical == original: True | front page same bytes as before: True
```

Both calls do what the design rests on. Notes: (1) the Netlify roll back restored a deploy 24 days old (the original, 2026-11-19), so 30-day keeping held there. (2) Cloudflare's production address showed each change within about 10 seconds. (3) A first Cloudflare run fetched with Python's urllib and never saw the change (it kept reading the older page for 60 seconds) though `canonical_deployment` had changed; curl saw each change within 10 seconds, so the proof fetches with curl. Not investigated further (edge caching, #763's subject). (4) A probe script crashed once after a Cloudflare deploy, leaving the test project on a probe page for about a minute; it was rolled back to the original at once (canonical checked equal). Each test site ends as it began.

## Runs

- `python3 scripts/test_deploy_says_what_it_replaced.py`: at 5ea099fa4, 9 failures and 2 errors (every success test "AssertionError: 0 != 1 : exactly one line per successful leg"; `AttributeError` for `deploy.DEPLOY_REPLACED_MARKER` and `deploy_to_cloudflare` returning nothing); the two failed-upload tests and the contract-row test pass at red by nature. At head: 14 of 14 OK.
- Neighbours, all OK at head: every `scripts/test_deploy*.py`, `test_launcher*.py` and every test naming `deploy.sh`/`deploy.py` (`test_coverage_tab.py` exit 77, not run: no frontmatter on this Mac's Python). `python3 scripts/test_make_undo_traces.py`: 39 OK.
- Mac: `CoverageMapsBuiltTests` (replays `machineLines.cases` through `BuildMarkerLine.isMachineLine` and `ScriptRunner`'s transcript) and `SharedRulesContractTests`: 73 of 73 passed at c15a63c90's contract (run through `xlock.sh`).
- Windows pre-check (VM A): at 3171fff50 `PRECHECK FAIL 2`: `test_coverage_tab.py` (`test_a_folder_publish_copies_public_alone`: every `rsync -a` line in `deploy.sh` must name `"${PUBLIC_DIR_HOST}/" "${TARGET_DIR}/"`; the dry run named its function's arguments; skipped on this Mac, exit 77, no frontmatter) and the known VM-only `test_deploy_sh_destination.py`. Fixed in 80c7fe176 (the dry run names the globals). At 80c7fe176: `PRECHECK FAIL 1`, only `test_deploy_sh_destination.py` (`test_a_cloudflare_course_with_no_target_deploys_to_cloudflare`), which fails in a VM on `dev` too (STANDING-PROCESS 2).

## Must-fail lines

`windows-app/notes/1071-d1-mustfail.json`, 8 rows, every `find` exactly once at head (checked by script). Rows: Netlify before read after the upload (1), line printed before the upload (2), kept folder written without the flag (3), added list missing folders (4), prefix missing from the contract's machine-line cases (5), Cloudflare before not read (6), a before-read failure stopping the deploy (7), wrangler's output file not read (8). `classes` is the Python file for every row.

## Set aside

- A host that changes which version is live between the before-read and the upload finishing (another deploy at the same instant from elsewhere): the later Undo finds it changed since and refuses (D4a).
- A folder deploy whose keeping fails part way (a full disk): the line says `"kept":null` and the deploy goes on; files kept before the failure stay in the app's hidden place until D3a prunes it.
- A folder destination changed by another program between the dry run and the copy: what is kept may miss that one file.

## Parked

- none.

## For the director

- The first deploy to a folder (no `section<N>` folder before) lists the files and folders rsync added, not the `section<N>` folder itself, which `deploy.sh` makes with `mkdir -p` before the copy. D4b ("the first deploy's files are simply taken away") may want that folder named too; one line if so.
- `--keep-replaced-in` is not in `deploy.sh`'s usage text: it is the app's, and a teacher typing it gains nothing. Say if the usage should list it.
- Sweep int16 item 3's low (the case name "a redo offers by the same rule") was left as it is: renaming a case name means the Mac replay and the ledger move together; text only was asked.
- Verify-deploy's ADA1O test sites named in memory are gone from both accounts; `ics3u-s1-2026-testing` (and `exc2o-s1-2026-testing`) remain. The memory line may want updating.

## Self-check

1. One invariant; files: `scripts/deploy.py`, `deploy.sh`, the new test, `contracts/shared-rules.json` (one case row; rider text), documentation 07 and 09, notes. No Windows code.
2. Tests-first commit 5ea099fa4 compiles (Python) and was seen red (lines above).
3. Own tests only; no gate, no whole suite, no UI class.
4. Must-fail rows written (8), every `find` unique; none run by me.
5. House style: no Swift changed.
6. No teacher-visible change; no link code; no interim state (the line is printed always; nothing reads it until D3a).
7. Contract row replayed by the Mac (`CoverageMapsBuiltTests`) and by Windows' contract tests under the one rule; no ledger row needed (no Windows gap: the rule is generic).
8. Set aside filled.
9. The line appears exactly once per successful leg (every success test asserts one), never on failure (both failed-upload tests), never with `before` read after the upload (row 1 and the test's fake, whose live deploy changes only when the upload finishes).
