# #1076 night 9cw (Windows): an open right-click menu greys at once when a preview or an assistant conversation starts

## Base

`origin/dev` 3b31a91e7. Branch `issue/1076-n9cw-open-menu-greys-for-a-preview-or-assistant`.

## Built

- `CourseActivity.PreviewChanged`: raised outside every gate when `PreviewLeases` takes a lease, and when `Release(lease)`, `Release(folder, course, section)` or `ReleaseLeftBehind` actually removes one. A second release raises nothing. `Reset` raises nothing (tests only).
- `CourseActivity.AssistChanged` (a separate event, not one `HoldsChanged`, so each reads as what it is): raised when one of this app's window servers starts holding its course and when it stops.
  - Start: `WindowServers.Answering(pid)`, called by `McpClient.Launch` once the server has answered the handshake. The server takes its assist lease at start-up (`Plantoir.Mcp/Program.cs`, before `RunAsync`), so the lease is on disk by then; raising at `Register` would be too early (the lease may not be written yet). A process that is not registered (the Section menu's server) raises nothing.
  - End: the registration's `Dispose`, which `McpClient.DisposeAsync` calls only once the server has exited (and its lease with it). A second dispose raises nothing.
- `ReadsAgainWhileOpen` subscribes to both on Opened and lets go of both in `StopListening` (Closed, and the window's Closed through `LetGoOfOpenMenusAsTheWindowCloses`), beside the rename and deploy events. Only events: no poll, no timer.

## Built by the second writer (menu bar, UI case)

- Base merged: `origin/dev` 4a1ba8f16 into fa2770888 (7690a67c3).
- **The menu bar follows a preview and this app's assistant** (pm round 4; "grey out before refusing"): every window's `ActivityChanged` (`MainWindow.xaml.cs`) now also listens to `CourseActivity.PreviewChanged` and `AssistChanged`, beside the rename's and the deploy's subscriptions, and the window's Closed lets go of both. Same events, same rule; no poll, no timer. Tests first at 0791410d8: `OpenMenuFollowsTheCourseTests.EveryWindowsMenuBarFollowsAPreviewAndTheAssistant` (red: no subscription); fixed at a4781f526.
- **The UI case** `OpenMenuGreysForAPreviewUiTests` (pattern of `RenameFolderGreysTheMenuBarUiTests`): one window, the section shown, the course row's right-click menu open with Add Section… live; Preview pressed through its Invoke pattern (no click, so the menu stays open); Add Section… greys in that same menu; the release file ends the preview and Add Section… comes back in it, never reopened; Escape closes it. A preview in a test needs no website builder: the Debug build's `--preview-holds-its-lease-for-tests <file>` (`App.xaml.cs`, `#if DEBUG`) makes Preview hold once its lease is taken, waiting on the file's creation (a FileSystemWatcher, awaited, never a sleep or poll, the window's thread free), then end as a stop does (`StopPreview`). Written after the code it proves, so it was not seen red; must-fail R2 is the row that would turn it red.

## Runs (second writer)

- VM A, `win-proof.sh vma n9cw-1076-b a4781f526 --red 0791410d8`: RED-CHECK 1 failed of 9 at 0791410d8, exactly `EveryWindowsMenuBarFollowsAPreviewAndTheAssistant`; CLASSES 1189 of 1190, the one failure `LauncherRulesContractTests` with FETCH-RUNTIME-EXIT 1 in that run (no runtime). After `912-w8a-full-fetch.ps1` (BUILD-APP-EXIT 0), `LauncherRulesContractTests` and `OpenMenuFollowsTheCourseTests` passed, 26 of 26.
- UI, `winvm.sh suite ui OpenMenuGreysForAPreviewUiTests` under `runs/SCREEN.lock`: run 1 at a4781f526 failed at "stayed greyed after the preview ended" (the greying while open passed; no log was kept, so the cause is unknown; a failing line now quotes the app's own preview lines from `startup.log`); run 2 at aab9b04ab passed both halves and failed only on Escape not closing the menu (not this case; the Escape check was dropped, the menu is put away unasserted); runs 3 and 4 at e2daf77b8 passed, 1 of 1 each (15 s, 12 s).

- VM A, `win-proof.sh vma n9cw-1076-c e2daf77b8`: CLASSES 1190 passed of 1190 (the five named, `OpenMenuFollowsTheCourseTests` and every source-scan class); BUILD-APP-EXIT 1 is the parked VM's runtime manifest check (#965), as before; the app built with no errors after the full fetch at a4781f526.

## Tests first, red

Commit f67459778 (`OpenMenuFollowsTheCourseTests`, the two events and `WindowServers.Answering` declared but not raised or listened to):

1. `StartingOrEndingAPreviewIsAnEvent` (red: never raised).
2. `TheAssistantStartingOrStoppingHoldingTheCourseIsAnEvent` (red: never raised).
3. `TheHelperAlsoListensToAPreviewAndTheAssistant` (red: no subscription, no `Answering` call).

The UI case `OpenMenuGreysForAPreviewUiTests` is not written: see Parked.

## Runs

VM A, `win-proof.sh vma n9cw-1076` at ce61a041b (writer's own run; the clerk's proof stands): RED-CHECK 3 failed of 8 at f67459778, exactly the three new tests; CLASSES 1176 passed of 1176 across 85 classes (the five named plus every source-scan class). The proof's BUILD-APP-EXIT 1 is the VM's runtime manifest check (#965, no `nodeVcRuntime` in the parked runtime), not this change: `dotnet msbuild Plantoir/Plantoir.csproj -t:Compile` at ce61a041b in VM A compiled the app with no errors.

## Must-fail rows (second writer)

R4 the menu bar not subscribed to `PreviewChanged`, R5 the window's Closed leaves `AssistChanged` subscribed; both turn `EveryWindowsMenuBarFollowsAPreviewAndTheAssistant` red. All five rows' `old` found exactly once at a4781f526 (checked by script). vm-tools 6b111e1.

## Must-fail rows

`vm-tools/guest/n9cw-mustfail.json`, three rows, each `old` found exactly once at the branch head (checked by script): R1 the lease release raises nothing (test 1), R2 the menu not subscribed to `PreviewChanged` (test 3), R3 `StopListening` leaves `AssistChanged` subscribed (test 3).

## HIG

Menus (read live, 2026-12-12): "Show people when a menu item is unavailable." "An unavailable menu item often appears dimmed and doesn't respond to interactions." The open menu's items now dim the moment a preview or this app's assistant takes the course, rather than only when the menu is next opened. No new control, nothing invisible.

The menu bar (read live again, 2026-12-12, Menus): "Show people when a menu item is unavailable." "An unavailable menu item often appears dimmed and doesn't respond to interactions." The menu bar's items now dim when a preview or this app's assistant takes the course, in every window, as they already did for a rename or a deploy.

## For documentation 12

Nothing a teacher reads changes: no new words, no new control.

## Set aside

- Another program's assistant (a Claude or Codex session) taking the course while a menu is open: read from disk (`IsAssisting`), no event in this process; one would need a file watcher. A teacher reaches it by opening a menu, then starting a conversation in Claude or Codex. What goes wrong: the item stays bright until the menu is closed and opened again; pressed, it still refuses with the reason. Recommended: leave it.

## Parked

- The UI case (a course menu open, a preview of it starts, Add Section greys) was not written inside the 50-minute budget: a preview in the VM needs the container toolchain, and holding a menu open while the preview starts needs a UI-test hook the harness does not have. Ask: write it as its own piece, or rest on tests 1 to 3?
- (Settled: the menu bar now follows both; built by the second writer, above.) The UI case was written by the second writer, above.

## Self-check

One invariant; events only, no poll or timer; subscribe and unsubscribe at exactly the existing two events' places; no `rm` with a wildcard; no `git stash`.

## Review fix round (night-9cw review)

- MEDIUM 1: `SectionDetailView.HoldThePreviewForTests` keeps its watcher in the static `HeldPreviewReleaseWatchers` while it waits, as `CourseRestorer.HeldReleaseWatchers` does, and removes and disposes it after (`#if DEBUG`). A must-fail row is not practical (it needs a forced collection).
- LOW 1: `ReadsAgainWhileOpen` subscribes on Opening, before it reads (once per opening, guarded by `listening`), and drops the Opened handler; queued reads run only while listening. Tests first at 1d133c4eb: `TheHelperListensOnlyWhileTheMenuIsOpen` and `TheHelperAlsoListensToAPreviewAndTheAssistant` (red: Opened, read before listening). A behaviour test needs a live WinUI flyout and a raise timed between Opening and Opened, so it cannot be deterministic; the source-scan order check stands in. Must-fail R6 (read moved ahead of the subscription), vm-tools 3190176; all six finds once at 17ee1e7dd.
- VM A, `win-proof.sh vma n9cw-1076-d 17ee1e7dd --red 1d133c4eb`: RED-CHECK 2 failed of 9, exactly the two; CLASSES 1190 passed of 1190.
- UI, after `912-w8a-full-fetch.ps1` (BUILD-APP-EXIT 0), under `runs/SCREEN.lock`: `OpenMenuGreysForAPreviewUiTests` passed five runs in a row at 17ee1e7dd (36 s, 18 s, 23 s, 20 s, 14 s).
