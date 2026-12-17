# #1071 D4a: Undo Deploy puts a Netlify or Cloudflare website back (Mac line)

Started 01:20 on 2026-12-17, hard stop 03:20. Branch `issue/1071-d4a-undo-deploy-website` from `origin/day16/mac-line` d4f3b7cd5 (holds D3a). Tests first: b24eae90e (compiling, seen RED: 15 of 15 tests fail at label d4a-red).

## What landed

- `UndoWebsiteHost` (new file `Models/Undo/UndoWebsiteHost.swift`): the one seam. It reads the live version (`live`) and makes a version live by the host's own roll-back (`makeLive`). Netlify uses `GET /sites/{id}` and `POST /sites/{id}/deploys/{v}/restore`; Cloudflare Pages uses `GET /accounts/{a}/pages/projects/{p}` (`canonical_deployment`) and `POST …/deployments/{v}/rollback`. The calls are D1's, proven by hand there. `UndoWebsitePlace` sets a `website:` target through the host, and `UndoMovePlaces` routes `website:` targets to the host and every other target to the base places. `UndoWebsiteHostOverHTTPS` is the real host: its tokens come from the Keychain items Settings ▸ Deploying keeps, asked of `/usr/bin/security` as `deploy.sh` does, and are never logged. The Cloudflare Account ID comes from Settings, or from the Keychain when Settings has none. A test uses `FakeWebsiteHost`; no test reaches a real host.
- `UndoExternalPlaces.readWebsite(_:expecting:)`: a website is read on the site its op names. By default it answers `.cannotTell`, so the menu's own judging never reads a host: a website op is offered, and the move finds the truth.
- `UndoCheck.plan`: a `website` op is judged by D2's pure verdicts (`UndoDeployStep.undoVerdict` / `redoVerdict`) after the live version is read. If the host did not answer, the refusal is `cannotTellNow` and the list is kept. If the site changed since, or `before` is "unknown", or the site is gone, the refusal is `changedSince` and the list is cleared (ruling 13). A first deploy (`before` null) is refused as `notReadable`, so the item is greyed plain until D4b. The website legs are put FIRST in the swap, in the step's op order both ways (`undo.deployStep.order`).
- The swap reads each website again just before it is set. If the host does not answer then, the refusal is `cannotTellNow`. If the roll-back is turned down, the refusal is `couldNotWrite`. Either way the swap's existing reverse rolls any leg already rolled back the other way, so the course and the list stand as they were.
- `EditUndoWording.websiteWords`: the two alerts, built from `UndoDeployStep.words` by `UndoDeployStep.alertWords`, with the Next line as a separate paragraph. Alert 1 is Undo only. Alert 2 has Undo's or Redo's words and names the first leg that was not put back. Nothing is said for a Redo found changed since (Round 12 R1: it is greyed beforehand, D5); it gets the trail line only.
- Showing the result: `UndoMenuJudgedAnswer.actionKey`. For a `deploySection` step the model calls `showSection`, and `WorkspaceModel.showTheResult(section:)` selects that section, so its " — Edited" is the visible result. No alert on success, and no confirmation. U6a's no-offer guard on `deploySection` is kept.
- The app's Edit ▸ Undo move passes `UndoMovePlaces(website: UndoWebsiteHostOverHTTPS(…))`. The move is `@concurrent` (`undoNewestAndRederive`), so the host is called off the main actor, inside the list's move, as every other op of the step is. The lock is held for the time the host takes to answer; each request has URLRequest's own 30-second limit. No timed waits and no GCD: the answer is handed over through an `NSCondition`.

## Where the brief was changed, and why (the prompt's overrides)

- There is one mode and no mode seam (Round 25). Edit ▸ Undo reaches Undo Deploy directly.
- Redo's failure words are ruled (Round 12, already in the contract from D2), so there is no `redoDeployFailureWords`. Test 11 checks Redo's alert words, and that Redo found changed since shows nothing.
- The alert's "Edit ▸ Undo Deploy Section 1" is kept as ruled, though the menu now reads "Undo Deploy". This stays parked (D2's question).
- Test 10 checks U6a's own answer (`UndoWebsite.answer` over the record) after Undo Deploy: the fragment is set aside, so the answer is `noOffer`.

## HIG, read live 2026-12-17

- Undo and redo: "**Show the results of an undo or redo.** Sometimes, the most recent action that people want to undo affects content or an area that’s no longer visible. In cases like this, it’s crucial to highlight the result of each undo and redo to keep people from thinking that the action had no effect." Followed: the section is selected after the move.
- Alerts: "**Avoid displaying alerts for common, undoable actions, even when they’re destructive.**" and "**Avoid using an alert merely to provide information.**" Followed: success shows no alert, and nothing asks for confirmation first. The two alerts appear only when the Undo did not happen.

## Runs

- d4a-red: UndoDeployWebHostTests 15 of 15 failing at b24eae90e.
- d4a-2: UndoDeployWebHostTests (15), UndoDeployStepTests, UndoWebsiteOpFormatTests, EditUndoCommandsTests, UndoDeployOfferWiringTests, UndoMenuAnswerTests, AssistUndoIsEditUndoTests, UndoJournalCoreTests, UndoJournalContractTests, UndoOpKindsTests, UndoMenuFrontFolderTests, UndoWriterScanTests: 12 of 12 classes passed.

## Must-fail rows

`windows-app/notes/1071-d4a-mustfail.json`, 10 rows, each `find` exactly once at head, not run here. They cover: the roll-back planned without reading the live version first (1); alert 1 not clearing the list (2); alert 2 clearing the list (3); the course changed when the host turns the roll-back down (4); a word changed in the alerts (5, 6); a Redo found changed since showing an alert (7); a rolled leg not set back (8); an alert on success (9); the section not shown (10).

## Windows

There is no contract change: D2's `undo.deployStep` already says all of this, and no new case is replayed, so nothing goes in NamedGapLedger. Windows copies it under `Reason899U7` when it catches up.

## Parked for Russell

- none new (D2's question on the alert's last line still stands).

## Set aside (Round 30: the log line that would show each)

- The website changes between the plan's reading and the swap's reading. The swap refuses it as changed since, and the trail's "undo or redo refused" line shows it.
- Two legs, where the second fails and setting the first back fails too. This is the journal's `failed`/`interrupted` line (the swap's `notPutBack`).
- A slow host (up to 30 seconds per request) holds the list's lock. Another Plantoir change in that moment waits two seconds and is then refused with Round 15's sentence; the trail's refusal line shows it.
- A first deploy (`before` null) is greyed plain until D4b builds its one-page version. No line shows it.
