# n9a (#1074): after Undo Rename Course the built site moves back; the Obsidian title gains its full stop

## For PROGRESS
- #1074: Undo Rename Course moves the built site back to the old code's place; Redo moves it forward again; no site, nothing made. Rider: "HIST2O is open in Obsidian." on the rename's alert and the Undo/Redo alerts (Mac), and on Windows' rename alert.

## For documentation 12
- Windows has no Undo of Rename Course yet. When it gains one: after an Undo or Redo of the rename lands, read the step's folder move `courses/<OLD>` to `courses/<NEW>` and its `course_code` editJSON, and carry the built site (the build folder named after the code, plus the link in the course folder) from the new code to the old on Undo, old to new on Redo, as the forward rename does; only when the source site exists, never making one. The Mac's `UndoRenameCourseStepTests.testUndoAndRedoCarryTheBuiltSiteWithTheCourse` and `testWithNoBuiltSiteUndoAndRedoLandAndMakeNoSite` are the cases.
- Contract key changed: `undo.wording.undoObsidianHoldTitle` is now "{course} is open in Obsidian." Windows: `CourseRenamer.ObsidianHoldTitle` (Plantoir.Core) carries it, the rename's ContentDialog title goes through it; `ModelTests.TheRenamesObsidianTitleEndsWithAFullStop` turns red without the full stop. No Windows test reads the contract key yet (as before).

## Runs
- Tests first `3debb0f5a`, RED (Mac, own classes):
  - UndoRenameCourseStepTests.swift:353 testUndoAndRedoCarryTheBuiltSiteWithTheCourse: XCTAssertEqual failed: ("nil") is not equal to ("Optional(4 bytes)") (and 354, 356)
  - UndoObsidianHoldTests.swift:264 testRussellsWordsLetterForLetterInShortParagraphs: ("HIST2O is open in Obsidian") is not equal to ("HIST2O is open in Obsidian.")
  - UndoObsidianHoldTests.swift:233 to 235 testTheRenamesOwnAlertIsTitledByTheSameWords: the rename's title is a literal of its own
  - guard testWithNoBuiltSiteUndoAndRedoLandAndMakeNoSite green.
- Head (code `021b5a0f8`): UndoRenameCourseStepTests, UndoObsidianHoldTests, UndoSweepFindingsTests, UndoCourseFolderMoveListingTests, BuildOutputLocationTests, plus source readers (FolderRenameGreysRowMenuTests, SectionProblemsTests, AccessibilityNamesTests, NoBackupShowsASizeTests, UndoWriterScanTests): 131 of 131; BackupProblemTitleTests, FolderRenameGreysMenuBarTests, FolderRenameRefusesLinksAndGetReadyTests, ObsidianOpensThePreviewedPageTests, SidebarDeleteKeyTests, StartOfYearRestoreOfferTests, AlertKeysTests, ProgressCancelKeysTests: 77 of 77 (23 skipped). `scripts/test_make_undo_traces.py` OK.
- Windows (VM B, `vm-tools/guest/n9a-classes.ps1`, ModelTests plus all 83 source-scan classes) at 021b5a0f8: 1141 of 1142; the one failure, QuitConfirmationTests.ALauncherForTheFolderIsSeenAndItsOwnStopIsNot, was a Win32Exception starting powershell.exe (file in use), unrelated; that class alone then 6 of 6. Windows red at tests-first not run by the writer (the clerk's).

## Must-fail lines
`windows-app/notes/n9a-mustfail.json`, 3 rows (Undo move left out; codes not swapped on Undo; literal title back in SidebarView); every `find` exactly once at head.

## Set aside
none

## Parked
- The codes are read from the step's folder move (the folder names the rename carried the site between), with the `course_code` editJSON as the mark of a rename; a hand-edited `course_code` that differs from the folder name therefore does not change which site moves. Recorded, not a question.

## For the director
- Base pm-5 branch 8ad23842e; origin/dev 7ef5a6525 is already an ancestor (through pm-5), so no merge commit.
- `contracts/` touched: both gates.

## Self-check
1. One invariant plus the ruled rider; files: CourseRenamer, UndoCheck, BuildOutputLocation, SidebarView, shared-rules (one key), Windows CourseRenamer.cs and SidebarPane, tests, notes, documentation 09. 2. Tests-first compiles, red lines above. 3. Own classes and source readers only; no gate, no suite, no UI class. 4. Must-fail JSON, 3 rows, finds unique. 5. House style grep empty; MARK sections unchanged (functions added under existing "Functions"). 6. No switch, no interim state, no link code, the only teacher-visible change the ruled full stop. 7. Changed contract key is read by the Mac's UndoObsidianHoldTests and UndoSweepFindingsTests; no Windows hold needed (no Windows reader). 8. Set aside: none.
