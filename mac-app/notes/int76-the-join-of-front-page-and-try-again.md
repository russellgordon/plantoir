# Tree seventeen: the front page left behind (#1175) joined with one backup for Try Again (#1068)

Into `origin/int/76-seventeenth-window` 93327bcbd (which holds 224-C): `join/1068-try-again-both` d61b2e6c0, clean; then `help/front-page-after-three-changes-both` 77acaff1c, which holds `issue/1175-three-more-changes-windows` a9931a02f: 13 files in conflict.

**Invariant: a change has one backup however often it is tried, Try Again on the front page alone neither saves one nor takes that one, and a front page left behind is said wherever the change was made, at Deploy too.**

## Conflicts: both sides kept

| File | Resolved as |
|---|---|
| `contracts/README.md` | #1068's two `savesOfSeveralPages` rows, and #1175's `sectionIndexPointer.whenItCannotFollow` row. Counts read again from the JSON: 13, 7, 2, 4, 9, 2, 25, 4, 3; 30, 5, 3; 13 |
| `help/controls.json` | All four controls |
| `AssistToolRunner.swift` | `frontPagesLeftBehind`, then #1068's comment on `isTryingAgain` |
| `SectionDetailVerbs.swift`, `somethingIsUpOnThisWindow` | Both `frontPageLeftAtDeploy` and 224-C's `versionsKept` |
| the same, after `tryAgain` | #1068's `hideAgainWithTheDeployOver`, and #1175's three functions |
| the same, `answerAtDeploy` | #1068's body, since the work moved to `LaterClassesAtDeployAnswer.swift`; #1175's line went there (below) |
| `SectionDetailView.swift`, `showAnythingWaiting` | Both again |
| `AssistAgent.cs`, `IHearsTheMenu` | #1068's string `TheNextCallsTryAgain` and its unticked flag; #1175's two methods. #1175's `bool` form is the older one, so it went |
| `AssistWorkspace.StartOfYear.cs` | `FrontPageStillShows`, then #1068's comment on `CopyForTryAgain` |
| `SectionVerbs.cs` | The unticked flag, and the refused front pages told to a new server |
| `SectionDetailView.xaml.cs` | #1068's hide that waits for an answer; `FrontPageLeftBehind` is set after Cancel has returned |
| `StartOfYearDialog.cs` (5 places) | `Behind`, `IsMade`, `Copy` and `ToReplace` all carried; the sheet shown again gets both the front page's functions and `copyToReplace` |
| `DialogTitleScanTests.cs` | Both dialogs |
| `QuestionDialogScanTests.cs` | `reportsAProblem: true` is 13, counted: neither side's 10 or 12 |
| `SaveThatStoppedTests.cs` | The call as it now reads |

## Changed beyond the marks

- **Deploy on the Mac.** `hideTheUntickedClasses` takes the section's run (`for run:`) and hands it the front page before the deploy is told to go ahead or not. A hide stopped with nothing changed hands over nothing, so a message still waiting from an earlier deploy is not lost at each try.
- **Try Again on the front page once the deploy is over (Mac).** After the table, the classes are hidden again in the question's own sheet, which has no menu item. #1175's Try Again asks for one, and would only have closed the sheet. `itemTheFrontPageFollows` answers Hide Pages… there. Windows' dialog has the item already.
- **Two test servers on Windows** were written for the other side's `IHearsTheMenu`, and would not have compiled: `ServerOfTheMenu` (`FrontPageStillShowsTests`) and `TheMenusServer` (`DeployOffersTryAgainTests`).

## Does the front page's own Try Again save a backup? No, and it should not

`class-planning.json`, `sectionIndexPointer.whenItCannotFollow`: "Try Again changes the front page ONLY", and Undo of the change puts it back. The change saved its backup, and by `theCopyOfTheCourse` that one belongs to it. Read on both platforms: neither path reaches the backup, in the sheet, at Deploy, or in Get Ready. A front page tried again by asking for the change afresh is a change of its own and saves one, as before.

No contract wording changed.

## Tests

- `StoppedChangeAlertTests.testNothingGoesOverTheFrontPagesAlertOrTheVersionsKept`: new, for the two conditions no test held. Reads the source: the state is the view's own.
- `DeployOffersTryAgainTests.testTheFrontPageLeftBehindByTheHideIsKeptAndItsTryAgainSavesNoBackup`: new. `testTryAgainAfterTheTable…` now ends with a front page left behind, and counts one backup (the lows of #1068's review, L1).
- `FrontPageStillShowsTests.testDeployHandsOverWhatTheHideSaid` and `DeployAsksAboutLaterClassesTests` read the call as it now is.
- Windows, written and never compiled or run: `DeployOffersTryAgainTests.TryAgainOnTheFrontPageAfterTheHideSavesNoCopy`, and one line in `TheWindowKeepsNothingUntilTheHideHasWorked`.
- Counted again with the scans' own patterns, on Windows: `UndoWriterScanTests` (106 files), `DialogTitleScanTests` (35), the questions with no default and the signs: all agree. `SharedStateScanTests`: no new static that changes. There is no `QuestionDialogScanTests` on the Mac; its nearest, `SheetTitleScanTests` and `SheetConventionScanTests`, were run.

## Must-fail lists (`vm-tools/guest/`)

- New: `join76-mustfail.json` (Mac, 6), `join76-win-mustfail.json` (75: `join-1068`'s 47, `223-d`'s 26, 2 new) and `join76-win-proof.json`.
- Mended, their text having moved: `222-f` row 18 (here); `222-g-win` row 21 (by 223-D); `222-h-win` rows 3 and 17 (by #1068's branch).
- Every `find` of the 222-F, 222-G, 222-H, 223-C, 223-D, 223-H, 224-C, 225-K, 225-L and `join-1068` lists is there once.
- Not mended, rows of older lists that these branches had moved already: `1068-b2b` 16 and 22, `209-p9` 6, `220-c` 7 and 17, `223-a` 2, 10 and 13, `223-f` 4 and 16, `224-a` 12 and 13, `949-e7` 3, 4 and 10, `a3-win` 3, `batch-C` 1, `mac-3k-3` 21.

## Set aside

- The window closed while the classes are being hidden at Deploy: the front page is kept as if the deploy followed, so it is said only after that section's next deploy. As #1175 had it.

## Runs

- Mac: the project generated, built and run through `xlock.sh`. Red first, five mutations at once (both conditions out of both questions, `itemTheFrontPageFollows`, the hand-over, a backup in Try Again): the three named tests failed, each on its own line. Then green: 17 classes, 404 tests, no failure, one skipped (`UndoWriterScanTests.testNoWriterWaitsBeforeARelease`, a release's own check). They are the 11 classes these merges changed, `SharedRulesContractTests`, the two scans above, `AnotherProgramChangedAPageTests`, `StartOfYearTests` and `StartOfYearLeftPartWayTests`. The whole suite was not run.
- `join76-mustfail.json` as a list was not run; its six rows are those five mutations, singly.
- Help: `build_help.py --check`, 0 failures under both Pythons; its 12 test files pass.
- Windows: nothing built or run. Read against both branches: every line either side added is there, or is accounted for above; no member is there twice; the callers of the signatures both sides changed were read.

## Tree seventeen, Help and one class alone, taken in (2026-12-25)

- `origin/int/76-seventeenth-window` d9df180a6. Two files conflicted. `contracts/README.md`: this branch's counts, counted again, and the tree's three new rows. `SaveThatStopped.swift`: `forAnotherChange` and `whatToDoAndAskAgain` are both there; another change still being made gives `whatToDoAndAskAgain` nothing to say, as before.
- Beyond the marks: `FrontPageStillShowsTests.AnAssistantGetsReadyAndItsPlanAskedAgainCarriesTheCode` (Windows) was wrong, not the product. Every plan's copy for the model ends "Nothing has been changed. Show this to the teacher and ask before going ahead.", on both platforms (`PlantoirTools.Proposing`, `AssistToolOutcome.planned`); the test left it out.
- `help/deploy-front-page-and-try-again` and `issue/1068-one-class-alone-at-deploy-mac`: no conflict. Four lines of `later-classes.md` then say what the review of the second gave.
