# Tips read from the pages, on Windows (#1194, piece PW)

Contract: `shared-rules.json` → `tips.subjectTips.usedInPages`, and `file-formats.json` → `pagesAsTheyCame`. Written on a Mac, not built there.

- `Models/PagesAsTheyCame.cs`: the digest and the record. The byte-order mark and the line ends are settled on the bytes, then decoded strictly.
- `Models/PageUses.cs`: what a page holds, by tip, and `IsUsed`, which reads the pages of a working folder. Small readers beside it: `CodeRunnerBlocks`, `VideoAddresses`. `FigureFenceScan.Block` now also gives its info string and its lines.
- A tip with `WaitsFor` has no reader. The piece that finishes its feature adds a row to `PageUses.Readers`; `EveryTipReadFromPagesHasAReaderOnceItsFeatureIsThere` is red until it does.
- `Models/PagesAsTheyCameInAStep.cs`: the record renewed in the step that changes a page. Used by Add Section, the unit word, a folder's rename, Make Room (and so Duplicate Class) and Copy a Page.
- `TipsModel.ShowWhatIsDueAsync` takes a function, not a value: the window is asked again after each reading. Reading is off the asker's thread, never under `_gate`, one at a time.
- `ReadThePagesAgainAsync` is called when a window comes to the front, not at each activation inside it.

## The Mac must match

- A reading that began before Show Tips Again says nothing after it: compare when counting began.
- A window with no working folder has nothing to read: the tip comes.
- Copy a Page asks the SOURCE course's record, about the source's bytes, and adds the digest of the bytes written to the DESTINATION's record.
- A record that cannot be read just now, is read-only, or is online only is left as it is, and the change to the pages is made all the same.
- Make Room: a renamed class is compared with its text under its old name. The blank class put where a renamed one stood is not that class changed.
- Add Section always writes the record, after the settings and before the folder. The Mac's `addSection` recording in `undo-action-steps.json` names it.

## The form of the curriculum connections

`CurriculumConnectionChange` (#1070) adds no digest: it is outside Undo, and a record changed there would grey Undo of an earlier Add Section or rename for good. `PagesAsTheyCame.IsAsItCame` reads a page in either form instead (`pagesAsTheyCame.eitherForm`), and folded with a `%%` note left under the box, as a page of a course that starts folded came (`CurriculumConnectionForms.FoldedWithHiddenNotesLeftOut`).

## Tests

`PagesAsTheyCameContractTests`, `PageUsesContractTests`, `PagesAsTheyCameRenewalTests`, `TipsReadFromPagesTests`, and one test in `UndoRolloverStepTests`. Must-fail rows: `vm-tools/guest/1194-pw-win-mustfail.json`. There is no row for an assistant's page not counting: nothing on a page says who typed it, so there is no line to break.
