# #1071 D3a2 (Windows): Undo Deploy reaches the real Netlify and Cloudflare

Writer, 2026-12-18. Started 19:29, hard stop 20:59. Base D3a1's head 929e42120.
Brief: `vm-tools/briefs/2026-12-18-eve-win-D3a2-the-real-hosts.md`.

## What landed
- `Plantoir.Core/Undo/UndoWebsiteHostOverHttps.cs` (new), the mac's `UndoWebsiteHostOverHTTPS` and
  `UndoWebsiteSecrets` (`UndoWebsiteHost.swift` 644-1130):
  - Live: Netlify `GET /api/v1/sites/{site}` (`published_deploy.id`), Cloudflare
    `GET /client/v4/accounts/{a}/pages/projects/{p}` (`result.canonical_deployment.id`); 404 is nothing, an
    object with no live id is nothing, any other status, unreadable JSON or a Cloudflare answer with no
    `result` is no answer.
  - Roll-back: `POST .../sites/{site}/deploys/{v}/restore`, `POST .../projects/{p}/deployments/{v}/rollback`,
    body `{}`; true only on 2xx.
  - Every request: `Bearer` token, a 10-second `CancellationTokenSource` (`RequestLimit`, the mac's), and the
    app's one static `HttpClient` (immutable, no cookies, no redirects, its own timeout the same). Any
    exception is no answer or false, never thrown (D3a1's reviewer's note).
  - `Live`/`MakeLive` are the async call awaited synchronously, on the move's background thread (the
    menu's `Task.Run`); the in-lock fallback for a site never read ahead goes through the same limit.
  - `UndoWebsiteSecrets`: Credential Manager generic targets `containerized-quartz-netlify`,
    `containerized-quartz-cloudflare`, `containerized-quartz-cloudflare-account` (deploy.ps1 140-147), read
    by `CredReadW`/`CredFree` in this process (deploy.ps1's `ReadSecret`, copied); each read once per host,
    behind a lock. Account ID: Settings' `CloudflareAccountId` first, then the credential.
  - The token goes only into the Authorization header: no trail line, log, exception or child process.
- `EditUndoMenu.ForTheApp` passes `UndoWebsiteHostOverHttps.ForTheApp()`; `ForFolder` (the assistant
  window's choice) keeps it; `WebsiteHost` names the host a move uses (no host when none is given).

## Riders from D3a1's review
1. `WebsiteWords` and `HeadStep` each carry their own doc comment; `ReadBefore` has its own back.
2. Row 9 of `1071-wd3a1-mustfail.json` already appends `ready.Websites` after `ready.Whole` (its "new" as
   committed in 966ea40): nothing to re-aim.
3. `AfterUndoDeployTheRecordOffersNoDeploy` (the mac's `testAfterUndoDeployTheRecordOffersNoDeploy`) in
   `UndoDeployWebHostTests`: a deploy step with its fragment op; offered before, the fragment set aside and
   no offer after. Not copied: `testSuccessShowsNoAlertAndShowsTheSection` (window level, `sectionsShown`).
4. Row 1 was mis-aimed: with the plan's reading replaced, the swap's own re-read still refuses a website
   changed since with the same alert, so its test stayed green. What a teacher would see differ is an
   unknown "before" with a later deploy live: the "could not tell" alert instead of alert 1.
   `AnUnknownBeforeWithALaterDeployLiveIsChangedSince` checks exactly that; the row now names it.

## Tests
`UndoWebsiteHostOverHttpsTests` (16, new; `StandInHttpHost`, a `HttpMessageHandler`, answers: no request
leaves a test, no real credential is read). Classes run on vmb at e09705d0b:
UndoWebsiteHostOverHttpsTests, UndoDeployWebHostTests, UndoWriterScanTests, NamedGapLedgerTests: 44 passed,
1 skipped (pre-existing), of 45. Also EditUndoMenuTests, AssistUndoIsEditUndoTests, EditUndoSaysWhyTests,
UndoDeployOfferWiringTests: 50 of 50.
Must-fail rows: `vm-tools/guest/1071-wd3a2-mustfail.json`, 8.

## Set aside (very unlikely)
- A host answering a redirect: not followed, so no answer ("undo or redo refused", cannot tell now).
