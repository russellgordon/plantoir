# #1076 night 9cw (Windows): an open right-click menu greys at once when a preview or an assistant conversation starts

## Base

`origin/dev` 3b31a91e7. Branch `issue/1076-n9cw-open-menu-greys-for-a-preview-or-assistant`.

## Built

- `CourseActivity.PreviewChanged`: raised outside every gate when `PreviewLeases` takes a lease, and when `Release(lease)`, `Release(folder, course, section)` or `ReleaseLeftBehind` actually removes one. A second release raises nothing. `Reset` raises nothing (tests only).
- `CourseActivity.AssistChanged` (a separate event, not one `HoldsChanged`, so each reads as what it is): raised when one of this app's window servers starts holding its course and when it stops.
  - Start: `WindowServers.Answering(pid)`, called by `McpClient.Launch` once the server has answered the handshake. The server takes its assist lease at start-up (`Plantoir.Mcp/Program.cs`, before `RunAsync`), so the lease is on disk by then; raising at `Register` would be too early (the lease may not be written yet). A process that is not registered (the Section menu's server) raises nothing.
  - End: the registration's `Dispose`, which `McpClient.DisposeAsync` calls only once the server has exited (and its lease with it). A second dispose raises nothing.
- `ReadsAgainWhileOpen` subscribes to both on Opened and lets go of both in `StopListening` (Closed, and the window's Closed through `LetGoOfOpenMenusAsTheWindowCloses`), beside the rename and deploy events. Only events: no poll, no timer.

## Tests first, red

Commit f67459778 (`OpenMenuFollowsTheCourseTests`, the two events and `WindowServers.Answering` declared but not raised or listened to):

1. `StartingOrEndingAPreviewIsAnEvent` (red: never raised).
2. `TheAssistantStartingOrStoppingHoldingTheCourseIsAnEvent` (red: never raised).
3. `TheHelperAlsoListensToAPreviewAndTheAssistant` (red: no subscription, no `Answering` call).

The UI case `OpenMenuGreysForAPreviewUiTests` is not written: see Parked.

## Runs

VM A, `win-proof.sh vma n9cw-1076` at ce61a041b (writer's own run; the clerk's proof stands): RED-CHECK 3 failed of 8 at f67459778, exactly the three new tests; CLASSES 1176 passed of 1176 across 85 classes (the five named plus every source-scan class). The proof's BUILD-APP-EXIT 1 is the VM's runtime manifest check (#965, no `nodeVcRuntime` in the parked runtime), not this change: `dotnet msbuild Plantoir/Plantoir.csproj -t:Compile` at ce61a041b in VM A compiled the app with no errors.

## Must-fail rows

`vm-tools/guest/n9cw-mustfail.json`, three rows, each `old` found exactly once at the branch head (checked by script): R1 the lease release raises nothing (test 1), R2 the menu not subscribed to `PreviewChanged` (test 3), R3 `StopListening` leaves `AssistChanged` subscribed (test 3).

## HIG

Menus (read live, 2026-12-12): "Show people when a menu item is unavailable." "An unavailable menu item often appears dimmed and doesn't respond to interactions." The open menu's items now dim the moment a preview or this app's assistant takes the course, rather than only when the menu is next opened. No new control, nothing invisible.

## For documentation 12

Nothing a teacher reads changes: no new words, no new control.

## Set aside

- Another program's assistant (a Claude or Codex session) taking the course while a menu is open: read from disk (`IsAssisting`), no event in this process; one would need a file watcher. A teacher reaches it by opening a menu, then starting a conversation in Claude or Codex. What goes wrong: the item stays bright until the menu is closed and opened again; pressed, it still refuses with the reason. Recommended: leave it.

## Parked

- The UI case (a course menu open, a preview of it starts, Add Section greys) was not written inside the 50-minute budget: a preview in the VM needs the container toolchain, and holding a menu open while the preview starts needs a UI-test hook the harness does not have. Ask: write it as its own piece, or rest on tests 1 to 3?
- Every window's menu bar listens to the rename and deploy events but not to these two; outside this invariant (right-click menus only). Ask: should the menu bar follow a preview and the assistant too?

## Self-check

One invariant; events only, no poll or timer; subscribe and unsubscribe at exactly the existing two events' places; no `rm` with a wildcard; no `git stash`.
