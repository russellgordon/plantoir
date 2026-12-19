# #1071 D4b (Windows): deploy.ps1 takes `--one-page <folder>`

Started 19:42 on 2026-12-18; hard stop 20:57 (75 minutes). Branch `issue/949-d4b-deploy-ps1-takes-one-page`, base 52bc7e991. Tests first: 955a236f4.

## What landed

- `deploy.ps1` takes `--one-page <folder>` and `--one-page=<folder>` (the `switch -regex` idiom of its other flags) and, in its native run, hands deploy.py `--one-page <folder>` as one argument, after `--team`.
- Refused right after the parse, as deploy.sh 1905-1912 does, exit 1, nothing uploaded: with `--to-folder` or with no `--target`, "--one-page goes to a website: give it with --target netlify or --target cloudflare. Nothing was uploaded."; a folder with no `index.html` (a file), "No page to upload at <folder>. Nothing was uploaded." The words are deploy.sh's letter for letter without its picture, as every other line of this script drops it (its "Missing value" and "Unknown option" lines).
- Skipped for the one page, deploy.sh's three skips (2753, 2782, 2801): the build look-up (`Invoke-BuildFirstWhenAsked`, so no build and no "built again" trail line), "Section directory not found" and the wait for the built site. Nothing else changes: the multi-destination legs are never reached (a `--target` is required), the folder leg is never reached (`--to-folder` is refused), `--keep-replaced-in` is never passed to deploy.py (deploy.ps1 never passes it; it is the folder leg's), and deploy.ps1 itself writes no published-pages record, stamp or fragment on the website path: deploy.py's one-page path, shared and merged, records nothing.
- Kept, as the Mac keeps it: the lease (`Stop-WhileThisSectionDeploys`, deploy.ps1 815; deploy.sh skips only the stop QUESTION at 2753's build look-up, not its lease), the reference-course refusal and "Course folder not found".
- deploy.py runs natively on Windows (no container), so the contract's "a folder the container sees" is any folder on this computer. A relative folder is read from the working folder, which is deploy.py's working folder too.
- Three marked blocks for the tests: `Deploy flags` (the parse, the two refusals and the target check), `Built site looked for`, `Native deploy run`.
- Ledger: `Reason1071D4c` and its `DeployLauncherExtras` row are gone; `PublishAndLauncherContractTests`' deployExtras replay now checks `--one-page` is parsed.

## Tests

New `DeployTakesOnePageTests` (8 tests, powershell.exe, the lifted blocks with stand-ins for the runtime, the build, the trail line and the published-pages record; a `.cmd` stands in for python and deploy.py):
the folder handed to deploy.py with the target and nothing built, trailed, recorded or kept (Netlify and Cloudflare); deploy.py's line passed through unchanged; an ordinary deploy still asks for its build and passes no `--one-page`; both spellings; `--to-folder` refused; no `--target` refused; no `index.html` refused; no built site looked for.

Run with it: `PublishAndLauncherContractTests`, `NamedGapLedgerTests`, `ContractTests`, `DeployFolderLegSaysWhatItReplacedTests`, `LauncherRulesContractTests`.

## Must-fail rows

`vm-tools/guest/1071-wd4b-mustfail.json`, 7 rows, each `old` found exactly once (checked by script): flag not passed (1), build run anyway (2), built site looked for (3), `--to-folder` accepted (4), no target accepted (5), missing `index.html` accepted (6), the refusal's words changed (7).

## Files changed outside windows-app/

- `deploy.ps1`.

## Set aside

- none.

## Runs

- VM B, a5f0e6037, the six classes (`DeployTakesOnePageTests`, `PublishAndLauncherContractTests`, `NamedGapLedgerTests`, `ContractTests`, `DeployFolderLegSaysWhatItReplacedTests`, `LauncherRulesContractTests`): 90 passed of 90. RED at 955a236f4 left to the clerk (the markers do not exist there, so every test fails its marker assert).
