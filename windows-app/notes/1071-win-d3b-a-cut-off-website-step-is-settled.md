# #1071 D3b (Windows): a cut-off Undo or Redo of a website step is settled through the host

Writer, 2026-12-18. Started 21:24, hard stop 23:04 (100 minutes). Base 9ed5934a8 (D4a2's head).
Brief: `vm-tools/briefs/2026-12-18-eve-win-D3b-a-cut-off-website-step-is-settled.md`.

## What landed
- `Plantoir.Core/Undo/UndoWebsiteRecovery.cs` (new), the mac's `UndoWebsiteRecovery` (less D4c2's stand-ins):
  `UseHost` (maker and diagnostic behind one lock), `CutOffWebsiteSteps` (in flight, readable,
  `UndoRecovery.MaySettle`, an `external` op on a `website:` target), `ScheduleKey`
  (`website settling#<folder>`), `SettleAsync` (schedule, watcher, leases, read ahead, the door's
  recovery through the places, refusal noted or forgotten in the journal's memory),
  `StartSettling` (one run per list, in a dictionary behind the lock; on a pool thread; a failure goes
  to the diagnostic; returns the task, which no product caller awaits), `EverySettlingNow` (tests).
  `UndoWebsiteAnswerWatcher` notes a host that did not answer (lock-guarded flag).
- `UndoRecoveryLeases.RecoverHolding` takes places; `RecoverHoldingAsync` reads each website ahead
  under the leases with the list free, then the door's recovery takes the lock.
- `UndoDoor`: after `Recover()` (the launch's recovery of each list, and every Edit-menu move's first
  recovery) and after `Begin`'s recovery (each action), outside the lock,
  `SettleCutOffWebsitesInTheBackground()`; a move's `UndoMovePlaces` hands on its `Base`.
- `UndoAtLaunch.UseTheAppsWebsiteHost` (public), called by `App.xaml.cs` before `Recover`: a new
  `UndoWebsiteHostOverHttps.ForTheApp()` for each settling, so a fresh credential read each time.
  `plantoir-mcp.exe` sets no host: its steps are settled by the app.

## Premise check, what differed
- There is no folder-opening recovery on Windows: `RecoverHolding`'s callers are the launch
  (`UndoForThisProcess.RecoverAtLaunch`) and `UndoLeaseTaking.Move`. A folder opened later is reached
  by the launch (every list) and by its first action or move.
- "In the background" does not await at close: the app does not await it; a process that exits
  mid-settling leaves the step in flight for the next launch (the case this piece settles).

## Not done
- The rider (a counting-factory test through the menu's `Move`): not written, budget.
