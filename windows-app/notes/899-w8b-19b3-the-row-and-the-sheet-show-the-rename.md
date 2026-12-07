# W8b-19b3: the course's row and the Rename sheet show a rename under way (#899, Windows #949)

Branch `issue/899-w8b-19b3-the-row-and-the-sheet-show-the-rename`, stacked on 19b2b (2125cf27e, which already holds `origin/dev` 986fa1187; no merge needed, checked again before hand-back). Tests first fa6a13a52; code 337e413d2; UI class fixes a3ede525e, b47ab3ed1, a5d7ea7d7; the 19a4a class brought up to 19b2 and 19b2b 43f3a9ddb; these notes last. **`contracts/` changed: two note clauses only.**

## For PROGRESS

While a Rename folder's claim (19a1) holds a course:

- **The row.** Every window's course row shows a small indeterminate `ProgressRing` after the code, whose accessible name and tooltip are `undo.wording.renameFolderUnderWaySidebarRow` (`SpecialNames.RenameFolderUnderWaySidebarRow`). The rule is ONE Core function, `CourseActivity.WorkUnderWay(folder, code)` (the mac's `SidebarView.workUnderWay`, rename only; the copy's "Saving a copy" is a separate gap). `SidebarRow.WorkUnderWay` (null when idle) drives `WorkUnderWayName`, `WorkUnderWayIsShown` (the ring's `IsActive`), `WorkUnderWayVisibility` and the ring's id `sidebar-<code>-work`. It is set on every `ReconcileCourses` pass and by `SidebarPane.RefreshWorkUnderWay()`, which each `MainWindow` calls on its own `DispatcherQueue` from a third handler on 19b1's `CourseActivity.FolderRenameChanged`, `RowWorkChanged`, let go on `Closed`. No poll.
- **The sheet.** `CourseSettingsView.OpenRenameFolderDialog`: from the press of Rename until `RenameFolderAsync` answers, however it answers (done and hidden, refused with the sheet left open, part way, an exception), a `ProgressRing` (id `renameSpinner`, name `CourseActivity.RenamingSpinnerLabel` = `undo.wording.renameFolderUnderWaySpinner`) turns, the name field is disabled and Rename is disabled (`DialogButtons.EnablePrimary`). One local function, `ShowRenaming(bool)`, in the press and in its `finally`. When the sheet stays open, the field comes back and Rename is enabled as the name's check decides; the check is asked directly rather than through `Recheck`, which would clear the failure just shown on the problem line. Cancel is unchanged (20a2's).
- **The four pins in one place** (19a1 review 1, LOW 3): `SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey` pins `renameFolderUnderWay`, `…MenuReason`, `…SidebarRow` and `…Spinner` beside the rename's other four. `FolderRenameClaimTests.TheUnderWaySentenceIsTheContractsOwnByKey` became `TheUnderWaySentenceIsFilledWithTheCourse` (the `{course}` fill only); `FolderRenameGreysTests.TheMenuReasonIsTheContractsOwnByKey` is gone. `FolderRenameShownTests.TheFourUnderWaySentencesArePinnedInOnePlace` counts the pins: four, all in `SpecialFolderRenamerTests`.
- **Riding low (19b2b parked 3): the archived pane carries Restore…'s keyboard focus** as the backup pane does. The backup pane's focus carrying moved into `MainWindow.ShowRestorePane(entryId, enabled, drawn)`; the backup pane calls it with `"backup:" + id`, the archived pane with `"archived:" + id`, so a backup and an archive never share a kept focus. Choosing any other row still forgets it (now: any row that is neither a backup nor an archive). Pinned by `FolderRenameShownTests.TheArchivedPaneCarriesRestoresFocusAsTheBackupPaneDoes`; `FolderRenameButtonsTests.TheArchivedPanesRestoreIsDisabledWhileTheCourseIsRenamingAFolder` updated to the new shape.
- **The 19a4a UI class** (`RenameFolderBusyUiTests`) had gone stale under 19b2 and 19b2b (it pressed Save and Restore… during the hold, and both are now disabled before the click). It now asserts Save disabled with the menu reason on its line and the backup pane's Restore… disabled; the after-the-rename half is unchanged. The click refusals stay as the backstop, proven by `FolderRenameRefusalTests`.

## Where each ring sits, and why

- **Row**: straight after the course code, in a fifth grid column after the section-only clock and warning (collapsed on a course row), as the mac puts its `ProgressView` after the code. 20 x 20, the smallest the control draws.
- **Sheet**: the mac puts the ring between Cancel and Rename. A `ContentDialog`'s button row takes no other control, so the ring sits at the foot of the sheet's content, right-aligned, just above Rename: the nearest place the sheet allows. No surface was invented.

## Guidance read (2026-12-06)

- Microsoft Learn, "Progress controls": "The *indeterminate* state for ProgressRing shows that an operation is underway, blocks user interaction with the app, and its completion time is unknown." and "If an operation requires all (or a large portion of) interaction with the app to wait until it has been completed, then the indeterminate ProgressRing is the better choice." Followed: indeterminate rings, on the sheet whose controls wait and on the row of the course that waits. "The ProgressRing can be sized as large as you want, but can only be as small as 20x20epx. … set both the height and the width to the same value" and "To make your ProgressRing visible, and animate, you must set the IsActive property to true": followed (20 x 20; `IsActive` only while the work runs, collapsed otherwise).
- Microsoft Learn, "Dialog controls": "Using the built-in buttons will position the buttons appropriately, ensure that they correctly respond to keyboard events …" Followed: Rename and Cancel stay the built-in buttons, Rename disabled in its standard state; nothing is added to the button row. The page says nothing about work running while a dialog is open.
- Microsoft Learn, "Expose basic accessibility information": "An accessible name is the label a screen reader announces for a UI element. Set it on elements that convey meaning …" and, for non-text content, "set AutomationProperties.Name explicitly". Followed: both rings' `AutomationProperties.Name` is the contract's word. Measured in VM A: while active, WinUI's own ProgressRing peer puts its localized indeterminate status before that name ("Busy Renaming"); the UI class accepts the word as the name's end after that status (see "For the director").
- Apple HIG, "Progress indicators": could not be read (the page is rendered by script; the fetch returned only its title). Not quoted; the mac's own lines were copied.

## For documentation 12

"What W4c and W8 owe from U4b2-6": the course row's "Renaming a folder" spinner and the Rename sheet's "Renaming" spinner are now built on Windows (19b3). Windows' row carries no spinner for a copy ("Saving a copy"), which the mac shows.

## Must-fail lines

`vm-tools/guest/899-w8b-19b3-mustfail.json`, five rows, each `old` occurring exactly once at the code head (checked by script):
1. the row's label retyped with a word changed: `SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey`;
2. the row's label left set after the claim ends: `FolderRenameShownTests.TheRowsWorkLabelIsTheContractsWhileAClaimHoldsAndNullAfter`;
3. `"suite": "ui"`: the sheet's ring without its name: `RenameFolderUnderWayUiTests`;
4. `"suite": "ui"`: the field left enabled during the rename: `RenameFolderUnderWayUiTests`;
5. a second pin of `renameFolderUnderWay` in `FolderRenameClaimTests`: `FolderRenameShownTests.TheFourUnderWaySentencesArePinnedInOnePlace`.

Rows of other pieces that now point nowhere: `899-w8b-19a1-mustfail.json` row 5 (`TheUnderWaySentenceIsTheContractsOwnByKey`, the test was renamed; the pin it breaks now lives in `SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey`); `899-w8b-19b2b-mustfail.json` row 2 (its `old`, `actionEnabled: !Sidebar.RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode));`, is now `bool archivedEnabled = !Sidebar.RenameHolds(...)` plus `actionEnabled: archivedEnabled,`). Neither file was edited.

## Runs (VM A, one session)

- Red, at fa6a13a52, `FolderRenameShownTests` with the moved pin: 6 failed of 7 (`TheSheetsSpinnerIsNamedByTheContract`, `EachWindowRedrawsItsRowsOnTheChangeNoticeAndLetsGo`, `TheRowsSpinnerIsARealNamedProgressRingAfterTheCode`, `TheArchivedPaneCarriesRestoresFocusAsTheBackupPaneDoes`, `TheRowsWorkLabelIsTheContractsWhileAClaimHoldsAndNullAfter`, `TheFourUnderWaySentencesArePinnedInOnePlace`); the pin `TheRenameSentencesAreTheContractsOwnByKey` passed (its constants came with the tests, so the commit compiled; `WorkUnderWay` and `RenamingSpinnerLabel` were stubs answering null and "").
- At 337e413d2: `774-app-build.ps1` Build succeeded. Unit: `FolderRenameShownTests`, `FolderRenameButtonsTests`, `FolderRenameGreysTests`, `FolderRenameClaimTests`, `SpecialFolderRenamerTests`, `ContractTests`, `SubjectMenusContractTests`, `NamedGapLedgerTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests`, `DialogTitleScanTests`, `QuestionDialogScanTests`, `FolderRenameRefusalTests`: **279 passed of 279**.
- `RenameFolderUnderWayUiTests`, three runs (the cap), none green:
  1. at 337e413d2: the sheet's ring found, its name not the word (diagnosed in run 2);
  2. at a3ede525e: "the sheet's spinner is named "Busy Renaming", not "Renaming"" (WinUI's peer, above);
  3. at b47ab3ed1: the name passed; "the name field stayed enabled while the rename runs" at line 219, a fault in the TEST: `Retry.WhileTrue(…).Result is false` reads FlaUI's success flag, so it failed at once (the run took 16 s in all). Fixed in a5d7ea7d7 to the `Retry.WhileFalse(() => !…).Result` form every other wait uses. **Not run since: the cap was reached.** The clerk's run of this class is its first at a5d7ea7d7 or later.
- `RenameFolderBusyUiTests`: at a5d7ea7d7, failed at line 149 (`ElementNotEnabledException`: Restore… pressed during the hold, disabled since 19b2b; the Save part had passed); at 43f3a9ddb, **1 passed of 1**.

## Left for the next piece

- 20a2 (Cancel during the rename): `ShowRenaming` is the one place the sheet's running state is set; Cancel can read the same.
- Windows' row shows no spinner for a copy being saved (the mac's "Saving a copy"); `CourseActivity.WorkUnderWay` is where it would go.

## For the director

1. **WinUI names a turning ring "Busy <name>".** Narrator will say "Busy Renaming" / "Busy Renaming a folder" where VoiceOver says "Renaming". Options: (a) keep the platform's standard peer (recommended: the status word is how Narrator users learn a ring is turning, and the contract word is the name we give); (b) a ProgressRing subclass with its own automation peer that drops the status. A teacher with Narrator reaches it by renaming a folder.
2. **The 20770 clause** (`contracts/shared-rules.json`, `referenceCourses.replacing…`'s rule, not edited, as the brief says): its first half, "the Mac only until Windows' W8 renames a folder off the main thread", is no longer true (Windows has since 19a1). Its second half (no reference course replaced on Windows until #826) is not checked here.
3. `RenameFolderUnderWayUiTests` reached the three-run cap before a green run (run 3 failed on a test-side wait, fixed unrun in a5d7ea7d7). It needs one run in a VM before merge.
4. Parked edge (not built): a reference course's row is in its own group and gets no spinner; can a Rename folder run on a course kept for reference? A teacher would reach it only through Course Settings of a reference course, which may not offer Rename folder.

## Tidy (2026-12-06, after the director's read)

- **`RenameFolderUnderWayUiTests` at 8ba710082 (a5d7ea7d7's wait), VM A:** 1 passed of 1, twice running (28 s, 20 s). No change needed: the test already waits only on element states and asserts the process alive after the released rename and at the end. `RenameFolderBusyUiTests` once after: 1 passed of 1. (The VM's x64 app had to be built first, `774-app-build.ps1`; the first suite call said "The app did not build".)
- **Must-fail rows**, proven together in VM A at 61dbad1d8 (`runs/d06-19b3-tidy.proof.txt`, classes 107 of 107):
  - 19a4a row 1 (the hold's wait removed) STAYED GREEN before: the test's probe fires before the wait, and nothing read whether the rename went on without the release file. `RenameFolderHeldForTestsTests.AHeldRenameReadsNothingAndKeepsItsClaimUntilTheReleaseFileExists` now records, in the swap question (on the rename's own thread, after the hold and the plan), whether the release file existed, and asserts it did. Row unchanged: RED.
  - 19a4c row 3 was NOT-FOUND because its `old` held an em dash, which the guest's Windows PowerShell 5.1 `Get-Content -Raw` reads as ANSI. Now two ASCII `edits` that comment out the same block: RED (3 of 25). Also non-ASCII, not in this tidy's scope: `899-w8c-2a-mustfail.json` row 2.
  - 19a1 row 5: its `test` now names `SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey`, where the pin lives since 19b3. RED.
  - 19b2b row 2: `old` is now `actionEnabled: archivedEnabled,` (to `actionEnabled: true,`). RED.
- **The 20770 clause** (`referenceCourses` replace `sequence` rule): its first half named a condition Windows has met (its Rename folder runs off the main thread under the claim since 19a1, `CourseSettingsView` `RenameHoldingTheCourse(… Task.Run(…))`). Now: "read on the Mac only, because Windows replaces no reference course until #826; Windows' Rename folder already holds the course off the main thread, since W8b-19a1". True on both: the Mac's `ReferenceReplacerTests` reads `folderRename`; Windows has no replacer (`NamedGapLedger` `Reason826`). No Mac test reads that rule's prose. At 582a35f4b in VM A, `ContractTests`, `NamedGapLedgerTests`, `ReferenceCourseTests`, `ReferenceRefusalTests`, `ReferenceImportTests`: 94 passed of 94 (`runs/d06-19b3-tidy-contract.proof.txt`).
- Director's ruling on point 1: the platform's own ProgressRing peer stays ("Busy Renaming"); no custom peer. Point 3 (reference-course row) stays unbuilt.

## Self-check

1. One invariant; out of scope untouched (no menu or button rule, no copy spinner, no Cancel, no close, no contract key, row or sentence). The 19a4a class edit only brings its assertions up to 19b2 and 19b2b.
2. Every word by key: `SpecialNames.RenameFolderUnderWaySidebarRow` and `…Spinner`, read through `CourseActivity.WorkUnderWay` and `RenamingSpinnerLabel`; the four `renameFolderUnderWay…` keys pinned in one place, counted by test.
3. Real `ProgressRing`s with accessible names and ids, visible only while the work runs; standard disabled states; no invisible control; no new sentence, button or confirmation.
4. The row follows `FolderRenameChanged` on each window's `DispatcherQueue`, let go on `Closed`; the sheet follows the rename's own await; no poll; no sleep in a test (every wait is `Retry` on an element's state).
5. `contracts/`: the two note clauses, nothing else (`git diff` of contracts: two lines).
6. The tests-first commit fa6a13a52 compiled and ran; red 6 of 7, named above.
7. Every must-fail row's `old` occurs exactly once at the head.
8. No run left going; VM A's lock was mine and is released; VM A parked (suspended).

## Fix round (2026-12-06, review 1 of 19b1 to 19b3)

Review: `vm-tools/briefs/2026-12-06-899-w8b-19b-review-1.md`. Tests first 073360c3a (compiles; red named below); fix e742edb8a. Nothing a teacher sees changes; no contract change.

- **MEDIUM 1, Course Settings let go only on Unloaded.** Now one function, `CourseSettingsView.LetGo()` (`ListenForTheAccount(false)`, safe twice: the second call finds `_listeningForTheAccount` false and returns), called from its Unloaded and from `MainWindow.Closed` (`(DetailHost.Content as CourseSettingsView)?.LetGo();`, beside the section view's `LetGoAsTheWindowCloses`). It frees the Account ID listener too. No measurement of Unloaded was relied on. Every other subscriber to `CourseActivity.FolderRenameChanged` was checked the same way: MainWindow's three handlers (`-=` in `Closed`), `AssistWindow` (`-=` on its own `Closed`), `SectionDetailView` (`OnUnloaded`, which `LetGoAsTheWindowCloses` calls from `Closed`). None had the gap. `FolderRenameButtonsTests.EverySubscriberToTheChangeNoticeIsOneTheClosingWindowLetsGoOf` lists the four subscriber files (a new one fails until it is added to the close) and reads each let-go in `Closed`; `CourseSettingsLetsGoThroughOneFunctionFromUnloadedAndFromTheClose` pins the one function.
- **LOW 1 and LOW 2, doubled summaries.** `AssistSectionRestore.ButtonTitle` and `SectionDetailView.RefreshPreviewTitle` have their summaries back; `MainWindow.EmptyState`'s, separated the same way, too. `FolderRenameShownTests.NoMemberCarriesItsNeighboursSummary`.
- **LOW 3, the restore pane redrawn on any course's rename.** `RestorePaneChanged` now redraws only when `RestorePaneIsStale()`: the pane's Restore… would be drawn otherwise than `_restorePaneButton.IsEnabled`. The drawn state and the question are both read from `BackupRestoreEnabled(backup)` and `ArchivedRestoreEnabled(item)` (one function each, used by the draw too), so a rename of another course leaves the pane and Delete…'s focus alone. `TheRestorePaneIsDrawnAgainOnlyWhenItsRestoreWouldChange`; `TheWindowRedrawsABackupOrArchivedPaneOnTheChangeNoticeAndLetsGo` updated.
- **LOW 4, focus after a refusal.** `sheetStaysUp` is cleared just before `dialog.Hide()`; the press's `finally` gives the name field `FocusState.Programmatic` when the sheet is still up. `TheNameFieldTakesTheFocusBackWhenTheSheetStaysUp` (source pin; no UI class drives a refusal).
- **LOW 5, the row's help text.** `SidebarRow.RowHelpText` joins the warning's words (#734) and the work under way; the course row's `AutomationProperties.HelpText` binds it, raised from both setters. `TheRowsHelpTextSaysTheWorkUnderWay`, `SectionProblemsSourceTests`' pin moved to it, and `RenameFolderUnderWayUiTests` now reads the course row's help text during the hold and its absence after.
- **LOW 6**: already done in the tidy above (19a1 row 5, 19b2b row 2).
- **Lows left**: none.
- **Parked**: none new.

Runs, VM A (`runs/d06-19b-fix.proof.txt`): app build exit 0; red at 073360c3a, 9 failed of 39 in the three red classes; at e742edb8a the ten classes (`FolderRenameGreysTests`, `FolderRenameButtonsTests`, `FolderRenameShownTests`, `FolderRenameRefusalTests`, `CourseSettingsSaveTests`, `DialogTitleScanTests`, `QuestionDialogScanTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests`, `SectionProblemsSourceTests`) 183 passed of 183. Must-fail `vm-tools/guest/899-w8b-19b-fix-mustfail.json`, eight rows, ASCII only, each `old` once: rows 1 to 6 and 8 RED, tree clean after each; row 7 is a UI row (the row's help text bound to the warning alone, `RenameFolderUnderWayUiTests`), not run red. Then `774-app-build.ps1` Build succeeded; `RenameFolderUnderWayUiTests` 1 passed of 1 (29 s), `RenameFolderBusyUiTests` 1 passed of 1 (21 s). VM A parked (suspended) and unlocked.
