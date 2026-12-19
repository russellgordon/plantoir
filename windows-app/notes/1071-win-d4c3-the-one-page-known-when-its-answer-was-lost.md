# #1071 D4c3 (Windows): the one page is known even when the host's answer was lost

Writer, 2026-12-19. Started 00:56, hard stop 02:16 (80 minutes). Base 2f0445d5b (D4c2's head).
Brief: `vm-tools/briefs/2026-12-19-win-D4c3-the-one-page-is-known-when-its-answer-was-lost.md`. Tests first: 080a4be13 (red in VM B: did not compile, no `UndoOnePage.CloudflareMessage`, `UndoWebsiteHostOverHttps.OnePageVersion`, `UndoProcessTree.LineWhenTheLimitsAre`).

## What landed
- Seam: `IUndoWebsiteHost.OnePageLive` / `OnePageLiveAsync` (default nothing), passed through the read-ahead host and the answer watcher; the real host reads Cloudflare's project and takes `canonical_deployment.id` only when `deployment_trigger.metadata.commit_message`, trimmed, equals `UndoOnePage.CloudflareMessage` ("Plantoir one page", the mac's and `deploy.py`'s constant) whole (`UndoWebsiteHostOverHttps.OnePageVersion`).
- A lost upload answer (`UndoMovePlaces.TheOnePageLiveAfterAnUnansweredUpload`, the mac's `theOnePageLiveAfterAnUnansweredUpload`, stricter: by the message): the one page by its message is recorded as if the answer had come (second `undoing` and `undone` carry `stoodIn`); still the first deploy, or the host not answering, the existing host alert, list kept; anything else is noted as read and the swap (`UndoSwap`, the website leg of a first deploy only) answers changed since.
- Recovery and the background settling (`UndoWebsiteRecovery.OnePagesLiveByTheirMessageAsync`, the mac's `onePagesLiveByTheirMessage`): a cut-off Cloudflare first-deploy step whose lines name no page asks the host first, before the lock; Netlify is never asked.
- Riders: `SetLimits`' result is checked; not taken is the support-log line "Undo could not make the upload end with Plantoir." and the upload goes on. Tests: the Job Object wait with a grandchild holding no pipe; a second round; a Netlify draft named but never live.

## Tests
Classes: UndoFirstDeployStandInTests, UndoWebsiteRecoveryTests, UndoDeployWebHostTests, UndoDeployStepTests, UndoRedoGreyedChangedSinceTests, UndoNewWebsiteAfterRollOverTests, UndoWebsiteHostOverHttpsTests. VM B at 1064fbe51: the seven classes, 124 of 124 earlier at c03d8389b with only the job-wait test red (its stub's quoting; rewritten with script files), then UndoFirstDeployStandInTests 27 of 27; the x64 app, the tests and the UI tests built. Must-fail rows: `vm-tools/guest/1071-wd4c3-mustfail.json`, 11, not run here.

## Set aside (very unlikely)
- A teacher's own Cloudflare deployment whose message is exactly "Plantoir one page": read as Plantoir's page (as on the mac).
