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

## The record, when Plantoir changes a page

- `PagesAsTheyCameInAStep`: the new digest goes into the same step as the page. Used by `SectionAdder`, `UnitWordRenamer`, `SpecialFolderRenamer.apply`, `ClassInsertionPlanner` (Make Room, Duplicate Class) and `CoursePageCopier`.
- Not by `CurriculumConnectionChange`: it is outside Undo, and a record changed there would grey Undo of an earlier Add Section or rename for good. `PagesAsTheyCame.isAsItCame` reads a page in either form instead (`pagesAsTheyCame.eitherForm`), and folded with a `%%` note left under the box, as a page of a course that starts folded came (`CurriculumConnectionPage.foldedIntoABox(hiddenNotesStayOut:)`).
- A record that is read only, or in iCloud only, is left as it is, and the change to the pages is made all the same.
- `TipsModel.noteTheLanguage(ofANewCourse:)`: French chosen in New Course.

Tests: `PagesAsTheyCameRenewalTests`, `TipPlacesTests`.
