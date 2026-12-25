# Tips: which one shows, and what is kept (#851), the mac's logic

Started 2026-12-25, 08:21; hard stop 10:51. Contract: `shared-rules.json` → `tips`. No view, popover, menu item or Settings control is here.

- `Models/Tips/PlantoirTip.swift`: the eight tips and their words.
- `TipRules.swift`: `tipsToShow(_:)`, the only place that decides; the first release; which runs show none. `--ui-test-show-tips` asks for tips in such a run.
- `TipsModel.swift`: the switch, what was seen, when, and what is showing, in `PlantoirDefaults` (so in `--state-dir`), with `showWhatIsDue`, `close`, `turnOff` and `showTipsAgain`.
- `TipsTrail.swift`: the four lines. `AppUpdates.noteIfThisIsANewVersion` records the first release before the version last launched is rewritten.

## TipKit draws, and decides nothing

- The contract needs Show Tips Again to clear what was seen while Plantoir is open. Apple's `Tips.resetDatastore()` "Must be called before" `Tips.configure(_:)` and is "primarily designed for testing" (read 2026-12-25), so TipKit's store cannot do it.
- So the rules and the store are ours. The view gives TipKit a tip only when it is in `TipsModel.showing`, and tells the model when it closes.

## For the piece that draws them

- One `TipsModel.shared` for every window. A view calls `showWhatIsDue(placesReady:)` with the tips whose place is on screen and usable, and draws `showing`.
- Not ruled, so not built; `testWhatIsNotRuledIsStillOwed` turns red when the contract gains an answer: the switch's words and pane, and turning it on (only `turnOff()` exists; its trail line has only the "off" half); where three tips appear (`placeOwed`); a feature already used.
- `showing` does not say which window a tip is in: with two windows on the same kind of page, both would draw it. The model has to know which window asked.
- `showing` does not know that a tip's place has gone (another tab, a closed window): close the tip then, or it is drawn again when the place comes back.
- A tip left open for 24 hours is replaced by the next with no "closed" line.
- After Show Tips Again a view has to ask again, for a tip to show at once.
- A window test that passes `--ui-test-show-tips` passes `--state-dir` too, or what it shows is written to the real preferences.
