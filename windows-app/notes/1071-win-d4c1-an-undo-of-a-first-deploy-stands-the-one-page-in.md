# #1071 D4c1 (Windows): an Undo of a section's first deploy stands the one page in

Writer, 2026-12-19. Started 00:00, hard stop 02:00 (120 minutes). Base db5ebdd3c (`origin/int/49-deploy-folder-and-recovery`).
Brief: `vm-tools/briefs/2026-12-18-eve-win-D4c1-an-undo-of-a-first-deploy-stands-the-one-page-in.md`. Tests first: 75ae7fa84.

## What landed
- `Plantoir.Core/Undo/UndoOnePage.cs` (new):
  - `UndoOnePage` (the mac's): index.html and 404.html, title and text "This class website is not available right now." (Round 12 R2), in the working folder's builds folder (`BuildOutputLocation.BuildsRootFor`, under `%LOCALAPPDATA%`), named `.one-page-<course>-section<N>-<guid>`.
  - `UndoStandIns` (the mac's, less D4c2's recording): first deploys, Netlify drafts, what the move made, under one lock.
  - `UndoOnePageLauncher`: runs `powershell.exe ... -File <working folder>\deploy.ps1 <CODE> <N> --non-interactive --target netlify|cloudflare [--account <id>] --one-page <folder>` (the folder trimmed of any trailing separator, for PowerShell 5.1). It reads `after` from the `PLANTOIR_DEPLOY_REPLACED:` line for the site, and sends the "❌" line (or deploy.ps1's own "... Nothing was uploaded." line) to the support log as "Undo met an error uploading the one page", cut before any path. No token is passed. deploy.py's one-page path gives Cloudflare its "Plantoir one page" commit message (`scripts/deploy.py` 1502, 1532), so deploy.ps1 needs no flag for it.
  - `UndoProcessTree`: a Job Object with a completion port. The launcher is held in it at once; the host returns only after its output has been read to the end (every process holding it has let go) AND the job's active-process count reaches zero. No cap and no timed wait.
- `IUndoWebsiteHost.StandIn` / `StandInAheadAsync`: default members that make nothing (so `UndoNoWebsiteHost` and every fake make nothing); `UndoWebsiteReadAheadHost` passes both on.
- `UndoMovePlaces`: `ReadAheadAsync(step, standingIn)` notes each first deploy. When undoing on Netlify with the site still showing the deploy, it uploads the draft there. `Write` of null on a website goes to `StandIn`: on Netlify the draft is made live by `MakeLive`; on Cloudflare the page is uploaded in the swap (live at once) and the reading noted. The page's folder is removed after the host returns. `StoodIn(target)` is there for D4c2.
- `UndoCheck.Plan`: the null-before refusal is gone. A first deploy's op is judged by D1b's rows: live equals after means it can be undone; any other version is changed since.
- `EditUndoMenu.Move`: `ReadAheadAsync(step, standingIn: backward)`.
- `UndoWebsiteHostOverHttps`: `StandIn` through its launcher (`ForTheApp` passes deploy.ps1's; null in tests uploads nothing). `StandInAheadAsync` runs it on a long-running thread of its own.

## Premise differences
- On Windows the swap does not run under the list's lock: it runs after the `undoing` line, under the step's lease (`UndoDoor` 715-796). "Before the lock" therefore means before the door's move (the read-ahead), and "inside" means in the swap. The tests judge this by the step's state at the upload (not in flight for Netlify's draft, in flight for Cloudflare's upload), not by the lock probe.
- `UndoDeployWebHostTests.AFirstDeployIsNotUndoneYet` asserted the refusal that this piece removes, so the test is removed and replaced by the new class.

## Points (a), (b), (c)
- (a) No new host is made. The one page is uploaded through the move's own host (`UndoMovePlaces`' `_website`, through the read-ahead host). D5b's Redo verdict is untouched; its `stoodIn` is still null, and `UndoMovePlaces.StoodIn` is ready for D4c2 to pass.
- (b) D5a's greying holds no rule for a first deploy: a null `beforeCreated` skips the 30-day line (`UndoDeployGreying` 88), and offline or no token apply as for any leg. The greyed rule and the move agree; nothing changed.
- (c) D3b's settling reads only steps cut off in flight (`UndoWebsiteRecovery.CutOffWebsiteSteps`), so the stood-in site of a finished Undo is never read by it (test `AFinishedUndoOfAFirstDeployIsNotSettledAgain`). A cut-off Undo whose one page went live would be read by the recovery as Neither, which settles as interrupted, changed by hand. Knowing it is the one page needs the recorded `stoodIn` (D4c2's recovery); not built here.

## Tests
`UndoFirstDeployStandInTests` (11, new). RED at 75ae7fa84 (the refusal kept): 5 of 10 failed. `FakeWebsiteHost` gains `StandInVersion` (null by default, so it makes nothing), `PagesUploaded`, `AtEveryStandIn`, and `StandInsWhileTheLockWasHeld`.
VM B at b43157662: UndoFirstDeployStandInTests, UndoDeployWebHostTests, UndoWebsiteHostOverHttpsTests, UndoDeployStepTests, UndoWriterScanTests, NamedGapLedgerTests, DeployTakesOnePageTests, UndoDeployGreyedTests, UndoWebsiteRecoveryTests, EditUndoMenuTests: 123 passed, 1 skipped (pre-existing), of 124. The x64 app built (exit 0).
Must-fail rows: `vm-tools/guest/1071-wd4c1-mustfail.json`, 9; not run here.

## Set aside (very unlikely; the mac's)
- Netlify keeps the draft when the Undo is then refused: an unseen draft, deleted by Netlify's 30-day rule. No line shows it.
- A launcher that never ends (a hung upload): the section stays under its lease until Plantoir quits. No support-log line shows it.
- Plantoir stopped mid-upload on Netlify: the draft never made live; nothing visible.
