# The subject tips show, and use is read from the pages (#1194, pieces VM and PM), the mac

2026-12-30. Contract: `shared-rules.json` → `tips.subjectTips` (`place`, `usedInPages`), `file-formats.json` → `pagesAsTheyCame`. Rulings 235.3, 235.5 and 237.

## Where they show

- `.subjectTipPlace(in:)` (`TipPlace.swift`) at Open in Obsidian on the section's toolbar, beside the handout tip's place, and at Language and region in a course's settings.
- `SubjectTips.tipWithItsControlHere` says which tip the control is the place of; `tipWithItsPlaceReady` whether it may come. Choosing French ends the second and not the first, so what follows the tip opens where it was.
- `TipPlace` takes no tip where the course has none. Another course's tip in the same place: the old place goes first, and a tip there goes with it.
- French is noticed in the picker's own binding (`CourseSettingsView.chosenLocale`), so an Undo that brings French back is not use, and in New Course once the course is made.

## Used, read from the pages

- `PageUses`: what a page holds, by tip, and `isUsed`. Its readers: `FigureFenceScan` (which now also gives a block's info string and lines), `CodeRunnerBlocks`, `VideoAddresses`, `ModelEmbeds`, `MarkdownCode`. A tip that waits for its feature has none; `testEveryTipReadFromPagesHasAReaderOnceItsFeatureIsThere` is red until the piece that takes `waitsFor` off adds it.
- `PagesAsTheyCame`: the digest and the record.
- `TipsModel.askNow`: when the tip due is read from pages, the pages are read off the main thread, one reading at a time, and everything is asked again. `readThePagesAgain` runs when a window comes to the front.
- `Tips.countingBegan`: set at the first launch of a version with tips, and by Show Tips Again. A reading begun before Show Tips Again says nothing after it.

## Owed

The record is READ here, and the mac does not yet RENEW it when Plantoir itself changes the text of a page that is as it came (Add Section, the unit word, a folder's rename, Make Room, Copy a Page, the form of the curriculum connections). Windows does (`PagesAsTheyCameInAStep`). Until then such a page counts as the teacher's, and its tip may stay away.
