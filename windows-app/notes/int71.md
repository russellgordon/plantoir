# Tree twelve: page words, Replace with a file open, a save that stops part way, the longer first deploy

Branch `int/71-twelfth-window`, joined 2026-12-24 on `int/70-eleventh-window` 450a0686b. **WRITTEN, NOT BUILT: no compiler, on either platform, has met this tree.** Merged, in order: `issue/209-p8-scripts` 920d8c85a; `issue/209-p6-replace` 70893eaed; `issue/1068-b-save-stops-part-way-win` a384d6e0c (holds its Mac half); `issue/836-a-longer-first-deploy` 0eb41c7b4 (Mac only). The lists below are what THIS tree adds; `int70.md`'s lists still stand.

## Unit classes, one line

UndoTodaysClassStepTests TodaysClassContractTests UndoHowITeachStepTests HowITeachTests ContractTests UndoActionStepTests UndoActionStepsOnWindowsTests UndoPutBackGuardTests UndoStoppedStepTests UndoRecoveryContractTests UndoWriterScanTests NamedGapLedgerTests ReferenceReplacerTests ReferenceNameTakenTests ReferenceCreationTests ReferenceCopierTests ReferenceImportTests ReferenceShelfTests QuestionDialogScanTests DialogTitleScanTests SectionRowMarkTests WorkLeaseContractTests LauncherLeaseTests LeaseWatcherTests TrailLinesContractTests ActivityTrailWiringTests LauncherRulesContractTests PublishAndLauncherContractTests DeployTokenLauncherContractTests AssistSurfaceContractTests PythonToolchainTests DeployHeldElsewhereTests HeadlessCloudflareDeployTests

## Window classes

ReferenceNameTakenUiTests ReferenceCourseUiTests NewReferenceCourseUiTests ImportForReferenceUiTests

## Must-fail rows

`vm-tools/guest/`, each `-mustfail.json`. Windows: `1068-win` (10), `209-p6` rows 7 to 15, `win-int71` (1). Mac: `mac-int71` (1), `mac-1068` (7; 6 and 7 are new), `209-p6` rows 1 to 6 and 16 (seen red on their own branch), `mac-836` (18). Python: `209-p8` (8, seen red on its own branch). Every `find` is once in this tree and every test named exists; no `find` had moved. `int70.md`'s rows were read too: every one still matches once.

## Mac classes owed, after a build

UndoActionStepsTests HowITeachTests TodaysClassOnTheFrontPageTests UndoKeptCopiesTests UndoStoppedStepTests UndoLaunchRecoveryTests JournaledStepTests PublishStoppedPartWayTests AssistContractTests ClassPlanningContractTests ContractTextShapeTests SharedRulesContractTests AppRulesContractTests FileFormatsContractTests UndoWriterScanTests ActivityTrailWiringTests ReferenceReplacerTests ReferenceNameIsTakenTests ReferenceCreationTests ReferenceCopierTests LongerScheduledDeployTests BuilderWarmUpTests ScheduledPublishOutcomeTests ScheduledDeployTests WorkLeaseLivenessTests WorkLeaseDecliningTests LeaseWatcherTests SectionRowMarkTests RefusedEntryTests DeployAccountNeedTests

Real window: TodaysClassOnTheFrontPageUITests.

## Publish check owed

**#836 changed the three `.sh` launchers, and #209 p8 and #1068 changed `scripts/build_site.py`: the real publish check is owed for this tree.** `verify-deploy.sh`, with the three extra checks in `vm-tools/briefs/2026-12-24-review-836.md` (one run that builds the builder; one with it there; one real scheduled deploy after a recipe change with the section's window open), and `verify-deploy.ps1`, for the shared Python.

Also owed: nine Python tests that need a module this Mac's Python lacks (`test_build_site_page_changes_report`, `test_coverage_tab`, `test_dates_follow_the_class`, `test_front_page_title_repair`, `test_links_checklist`, `test_links_into_hidden_pages`, `test_page_sources`, `test_steady_dates`, `test_unreadable_page_settings`), and `check_video_rules_against_the_site.py` and `browser-checks/picture_enlarger.mjs`, green on p8's own branch; `verify.sh` runs them.

## Pictures owed

- #836, Mac: the four lines above a section's website (before, getting ready, could not finish, while it runs), light and dark, narrow and wide. Look for: the sentence wrapping beside the button; the spinner against the first line; the band under the green or orange notice; the failure's first sentence, bold in the drawing.
- #1068, both platforms: the front page's alert with a page kept (OK and Show in Finder, or Open Folder) and with none kept (OK alone).
- #826, both platforms: the Replace question for a course in the group with no school year, and the refusal naming an open file.

## Conflicts, and how each was settled

One, in `contracts/file-formats.json` → `workLease.lines` (#836 against the tree): lines 4 and 5 as the tree had them (#828), 6 from #1089, 7 from #836, with "(so a course-wide lease that says it has lines 5 and 6 empty)" added to 7. Everything else merged by itself.

In the same file, the case "#836: line 7 on a build lease is ignored" now gives its `sections`; without it `SectionRowMarkTests.EveryBodyCasesSectionsAreRead` would be red.

## Changed beyond the merges

- Mac, review of #1068 LOW 1: a kept page that is gone is named without `.md` (`FolderActions.whatIsStillThere`), as the contract and Windows say. Other files keep their whole name.
- Mac, LOW 2: tests and a row for the guard "settle only when the page holds exactly the new content" (`UndoRaceOnOneFile.settle`), as Windows has.
- Mac: `TodaysClassOnTheFrontPageUITests` still expected the alert before #1068, so it would have been red on its own branch; it now expects the accepted words and the visible kept page.

- From the sweep of tree eleven (`vm-tools/briefs/2026-12-24-sweep-int70.md`): `RefusedEntryTests.swift` follows the Account ID box's mark; `whenDeployIsGreyed` says what #1129 built; `deployTokens.deployGreyed` has `helpOrder` and six `helpOrderCases`, read by `DeployAccountNeedTests.testEveryHelpOrderCase` and `DeployHeldElsewhereTests.EveryHelpOrderCaseIsSaidAsTheContractSays`; four stale comments; Help lines in `outline.json`, `deploy.md` and `destinations.md`. `netlify.md` line 62 is left for #839: it follows from that page's steps 2 and 3, which describe the same sheet.

None of this has been compiled or run.

## Checked by script or by reading, on the Mac

- The Undo writer scan's counts, computed from the joined code: 103 Windows files and 96 Mac files, all as listed. The dialog counts and the gap ledger need no change: no piece adds a dialog or a contract entry Windows owes.
- The Windows files that merged by themselves (`ReferenceCopier.cs`, `NewCourseDialog.cs`, `SidebarPane.Reference.cs`, `AssistWording.cs`, `UndoDoor.cs`, `SectionDetailView.xaml.cs`): nothing found that a C# compiler would refuse.
- Source texts that tests read; `help/build_help.py --check` (0 failures); the Python tests that touch the changed scripts and launchers (100 files green, the nine above skipped), and Help's nine.

## Set aside

- `documentation/10-local-ai-assistant.md`, about line 4517, still describes `aSectionsCopyPutsItBack: false`, which #1068 removed (its review, LOW 5).
