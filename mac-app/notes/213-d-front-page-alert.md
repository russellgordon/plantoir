**Invariant: when Show on Front Page could not change the front page, the teacher reads the likely cause and can try again with one press; the preview waits until that is over.**

# 213-D: the front page alert (#1068, rulings 213.5 and 213.6, 2026-12-24)

Started 08:30, hard stop 10:10. Branch `issue/1068-front-page-alert` from `origin/int/73-fourteenth-window` (c292dcd80). Contract commit first; then Windows, written and never built; then the Mac.

Read live first: Apple, Alerts ("Prefer verbs and verb phrases that relate directly to the alert text"; the default button on the trailing side; a title that is a whole sentence has its full stop).

## Contract (`class-planning.json` -> `todaysClassOnTheFrontPage`)

- `wording`: `notChangedTitle` is "The front page was not changed."; `couldNotSave` is gone; new `stillShowsLabel`, `couldNotSaveCause`, `done`, `tryAgain`.
- `whenItCouldNotBeSaved` (how the alert is put together and what each button does), `tryAgainCases` (4, run by both platforms) with `howTheTryAgainCasesRun`.
- `keptOnWindows.likelyCauseValue`: OneDrive. `wording.likelyCauseValue` still says iCloud Drive.
- The other alert under that title (`noLongerOffered`) keeps its sentence and OK and takes the new title. That is 211's F4, done here for packet H1.

## Mac

- `SectionDetailView`: `PreviewAlert.frontPageCouldNotBeSaved`; Try Again is `answerTodaysClass` with the same offer, so the busy checks, the rule and the trail line all run each time. `frontPageToTryAgain` is shown by `afterThePreviewAlert` BEFORE the preview starts. A refusal that arrives while it is up waits behind it, as behind the question.
- The two other alerts (`noLongerOffered`, and another change at the same moment) are still said after the preview has started, as before: there is nothing to try again in them.
- Tests: `TodaysClassOnTheFrontPageTests` (`testTryAgainAsksForTheSameClassOnceMore`, `testTryAgainComesBeforeThePreview`, `testTheCouldNotSaveAlertIsTheContractsLines`, `testTheWordingIsTheContracts`); `TodaysClassOnTheFrontPageUITests.testAPageThatCouldNotBeSavedOffersTryAgainBeforeThePreview` (real window: a section folder that takes no new files).

## Windows (written, not built)

- `TodaysClassOnTheFrontPage.cs`: `ShowWithTryAgainAsync` (the loop), `CouldNotSaveAlert`, `NoLongerOfferedAlert`, `LikelyCauseValue`. `SectionDetailView.xaml.cs`: `OfferTodaysClassAsync` gives it one try and `ShowAlertAsync`; it was already before the preview.
- **For a clerk:** the app build (`windows-app/Plantoir/`); classes `TodaysClassContractTests`, `UndoTodaysClassStepTests`, `ClassPlanningContractTests`, `QuestionDialogScanTests`, `DialogTitleScanTests` (its census is 17 now), `UndoWriterScanTests`; rows 6 to 11 of `vm-tools/guest/213-d-mustfail.json` (rows 1 to 5 are the Mac's, through `mac-proof.py`).

## Set aside (not built)

- "Still shows" is the class the page showed when the question was asked. If the other program's own save changed that line to another older class, the alert names the earlier one.

## Run (this Mac, one pass, 2026-12-24 08:40 to 08:45)

- Red first, with three breaks in place (Try Again only closes; a refusal not held; the cause reworded): `testTheWordingIsTheContracts`, `testTheCouldNotSaveAlertIsTheContractsLines`, `testTryAgainComesBeforeThePreview` and the window test failed. `testTryAgainAsksForTheSameClassOnceMore` was not seen red; row 5 is its proof.
- Green, 79 unit and 4 window tests: `TodaysClassOnTheFrontPageTests`, `PreviewStartPageTests`, `UndoActionStepsTests`, `UndoKeptCopiesTests`, `TodaysClassOnTheFrontPageUITests`.
- `help/build_help.py --check`: 0 failures. The whole suite was not run.

## After the review (2026-12-24)

- Windows: `DialogTitleScanTests` counts 17 dialogs in `SectionDetailView.xaml.cs` (18 before; counted with the test's own pattern). Not built.
- `TodaysClassOnTheFrontPageUITests` is `@MainActor`, so the compiler proves its calls: 199 warnings before, 0 after, from a clean build.
- The Try Again cases also say, on both platforms, that a page never saved is as it was and leaves nothing for Undo.
- `origin/int/73-fourteenth-window` (600e34ab6) merged in, no conflicts. The same classes ran green again: 79 unit, 4 window.
