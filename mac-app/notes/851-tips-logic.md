# Tips: which one shows, and what is kept (#851), the mac's logic

Started 2026-12-25, 08:21; hard stop 10:51. Contract: `shared-rules.json` → `tips`. The views, the switch and the menu item are in `851-tips-views.md`.

- `Models/Tips/PlantoirTip.swift`: the eight tips and their words.
- `TipRules.swift`: `tipToShow(_:)` and `tipToFollow`, the only places that decide; the first release; which runs show none. `--ui-test-show-tips` asks for tips in such a run.
- `TipsModel.swift`: what was seen and used, when, and what is showing, in `PlantoirDefaults` (so in `--state-dir`). It reads the switch from `AppSettings.tipsAreOn`.
- `TipsTrail.swift`: the four lines. `AppUpdates.noteIfThisIsANewVersion` records the first release before the version last launched is rewritten.

## TipKit draws, and decides nothing

- The contract needs Show Tips Again to clear what was seen while Plantoir is open. Apple's `Tips.resetDatastore()` "Must be called before" `Tips.configure(_:)` and is "primarily designed for testing" (read 2026-12-25), so TipKit's store cannot do it.
- So the rules and the store are ours. The view gives TipKit a tip only when it is in `TipsModel.showing`, and tells the model when it closes.

## What was left to the views

Settled in `851-tips-views.md`: which window a tip is in, a place that goes, a tip left open for a day, and asking again.
