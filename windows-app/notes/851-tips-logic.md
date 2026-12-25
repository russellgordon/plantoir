# Tips on Windows: the logic (#851), no view yet

`Plantoir.Core/Models/Tips.cs` answers `contracts/shared-rules.json` → `tips`; `TipsContractTests` plays every case of it.

- `TipRules`: the words, which tip shows now (`ToShow`), the first release. Plain functions.
- `TipsModel`: what the app asks and tells: `ToShow(places ready)`, `Shown`, `Closed`, `TurnedOffInSettings`, `ShowTipsAgain`. It writes the four trail lines.
- Kept in `AppSettings`: `TipsAreOn` and `TipsKept`. A run with `--state-dir` keeps its own.
- `AppSettings.NoteThisLaunch` settles the first release and only then writes the version launched. `App.xaml.cs` calls it, after the "app updated" line has read the version before.

## What the view piece must do

- Make one `TipsModel` for the app, with the running version from `AppUpdates.Spell` and `heldForThisRun` true for a run made by a test or for pictures that did not ask for tips.
- Call `ToShow`, put the tips on screen and call `Shown`, in one turn of the window's thread.
- Take a tip off the screen when tips are turned off; ask `ToShow` again after Show Tips Again.
- When the switch gets its pane it becomes a Settings step (`undo.settingsSteps.steps`): `TurnedOffInSettings` then goes through `AppSettings`' one writer of steps, and does not write `TipsAreOn` itself.
- Take a tip away, and call `Closed`, when its place goes too: another tab, a closed window.
- Call `Closed` once, and only for a tip that is showing. It writes a trail line every time; the Mac's writes none for a tip that is not showing.
- Decide which runs are held: nothing on Windows does yet. Owed: the rule, the test argument that asks for tips, and a test like the Mac's `testOnlyARunMadeByATestOrForPicturesIsHeld`.
- "Revise pages with an assistant" is not ready until #903: its words name "Set Up an Assistant…", which Windows does not have yet.
- Show Tips Again also writes `TipsAreOn`. Once the switch is a Settings step, `undo.settingsSteps.rule` makes the step the only writer of its key: square the two then, on both platforms.

## Not ruled, not built

`TipsOwed` names each one. `WhatIsNotRuledIsStillMarkedOwed` goes red when the contract stops marking it owed.

- Whether a feature already used still gets its tip.
- The switch's words and pane, and what turning it on again does. So there is no "on" method and no "on" trail line.
- Where the handout tip appears.
