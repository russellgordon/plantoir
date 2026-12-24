# Small places where Windows fell short of the Mac, 2026-12-24

Written, not built. Branch `fix/win-parity-lows-3`, from `int/74-fifteenth-window`.

| Item | The Mac | Change on Windows | Classes for the clerk |
|---|---|---|---|
| 1. A greyed Open in Browser says why | the tooltip shows on a greyed button (`SectionDetailView.swift`) | the tooltip and the pointer are the new `BrowserFrame`'s, as Deploy's are; given only when its words change (`SetTheTip`) | DeployFolderTests, DeployHeldElsewhereTests; UI: DeployedFolderInBrowserUiTests, WindowMinimumUiTests |
| 2. A Google Sheet that does not answer in time | `SectionScheduleSource.read(fromGoogleSheetLink:)` puts macOS' own words in the sentence: "The request timed out." (measured with URLSession on macOS 26.6) | the words are `schedule-rules.json`, `problems.timedOut`; `SectionScheduleSource.CouldNotFetch(Exception)` | ScheduleRulesContractTests; **on the Mac:** SectionScheduleSourceTests (parsed only) |
| 3. Make Room and a class that cannot be read | `ClassInsertionPlanner.apply`: one to be renamed is named; one only to be re-dated is passed over, unnamed | `AssistWorkspace.PlanTheRoom` does the same, in the one step. Duplicate Class shares it, and so keeps the class standing where the copy is to go, as the Mac does | UndoMakeRoomStepTests, DuplicateClassTests, UndoDuplicateClassStepTests, InsertClassesTests, MakeRoomTableTests, SaveThatStoppedTests |
| 4. The order of Course Settings' parts | `CourseSettingsView.swift`: Marks, My progress, Sidebar Visibility, Section Settings | the same; Tab follows it, since nothing sets a place of its own. Help's `outline.json` already said this order | SameWordsAsTheMacTests, SettingsAutosaveTests; UI: CourseSettingsCaptionUiTests |
| 5. The scan of signs in dialogs | none (a Windows scan) | counts `RefusedEntry.Mark(`; none is on this tree | QuestionDialogScanTests |

The tests of items 1 and 4, and the dialog's half of item 2, read the source: no window can be drawn in a unit test.

Must-fail rows: `vm-tools/guest/winlows3-mustfail.json` (9).

When `issue/219-one-red-mark-windows` merges, `SignsInDialogs["Views/PlanShareDialog.cs"]` becomes 3: that branch puts one mark there.
