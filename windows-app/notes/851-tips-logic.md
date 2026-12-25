# Tips on Windows: the logic (#851)

`Plantoir.Core/Models/Tips.cs` answers `contracts/shared-rules.json` → `tips`; `TipsContractTests` plays every case of it. What draws them: `851-tips-views.md`.

- `TipRules`: the words, which tip shows now (`ToShow`), which follows one that has gone (`ToFollow`), the first release, which runs are held (`IsHeld`). Plain functions.
- The subject tips are a list of their own, `SubjectTips.All`: `1194-lw-subject-tips.md`.
- `TipsModel`, one per run: the one tip showing and its window. A tip comes by `ShowWhatIsDue` or straight after another, and stays until `Close`, its feature's `Used`, tips off, or Show Tips Again. `Close` is told how it went (`TipWentBy`). It writes the trail lines; a tip that is not showing leaves none.
- `Used(id)` notes that a feature was used, tips on or off, once, and closes the tip about it if that is showing.
- The switch is a Settings step (`undo.settingsSteps.steps`, key `tipsAreOn`): `AppSettings.ChangeTipsAreOnAsync` is its only writer, for `TurnAsync` and for Show Tips Again alike. Show Tips Again makes a step only when tips were off; Undo of it turns them off and brings back nothing forgotten.
- `AppSettings.TipsAreOnChanged` is raised by a change here, an Undo and a Redo.
- Kept in `AppSettings`: `TipsAreOn` and `TipsKept` (replaced whole). A run with `--state-dir` keeps its own.
- `AppSettings.NoteThisLaunch` settles the first release and only then writes the version launched. `App.xaml.cs` calls it, after the "app updated" line has read the version before.
