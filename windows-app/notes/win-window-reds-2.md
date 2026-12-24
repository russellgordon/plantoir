# The window reds of 2026-12-24, second round (written, not built)

Branch `fix/win-window-reds`, with `int/69-tenth-window` merged in. Read from `vm-tools/runs/vmb-win-reds-2026-12-24.txt`; nothing was run here.

**`ReturningMidDeploy` (hung twice): PRODUCT (#1148), and the run stopped it early.**
- The clerk's run ended any test after 5, then 4, minutes without a result. This one test takes over 8 minutes on a fast PC, so "hung" in that run proves nothing by itself.
- But #1148 is on record on `dev`: after a deploy to a folder of 1,200 pages the window was seen frozen for at least 35 seconds. By reading: after the last destination, `MultiDestinationDeployRunner` made the deploy's Undo step on the window's thread (lists the replaced folder, reads files, waits for the list's lock, deletes kept folders). No stack trace was ever taken, so this is the likely cause, not a proved one.
- Fix: the step is made on a worker; the run stays "running" until it is made, so no second deploy comes between; nothing can be stopped meanwhile. Test: `UndoDeployStepRecordTests.TheWindowGoesOnAnsweringWhileTheDeploysStepIsMade`.
- If the window still freezes, take the window thread's stack (`dotnet-stack report -p <pid>`) before anything else.
- The Mac's runner is on the main actor: not looked at here (#1148 asks for it).

**`ADomain…NeverWrittenHoweverTheEditEnds`: PRODUCT.** Not on `dev` (the mark is new with #1154). By reading: another app coming to the front takes the keyboard from the box, and that was treated as the box being left, so a half-typed address was marked. Now it is marked only when the keyboard went somewhere else in the window. A good address is also left as typed until the box is left. Tests: the same window test; `RefusedEntryTests.AnotherAppInFrontMarksNoHalfTypedDomain` (reads the source).

**Settings ▸ Deploying, narrow: PRODUCT.** The box had a least width of 360 where the pane has about 266, so its end, where the mark is drawn, was cut off. Now as wide as the pane allows, up to 420. Test: `RefusedEntryTests.TheAccountIdsBoxIsNeverWiderThanItsPane` (reads the source). To look at: default and narrowest width, with a wrong ID in the box.

**`TheAccountIdIsEditedInSettings…`: TEST.** The ID is stored when the teacher leaves the box since #899 Win-33 (on `dev`); the test still wanted it at each keystroke. It now looks after moving to another section.

**`RollOverAsksAboutTheWebsite…`: TEST.** Both classes were already on their dates, so the plan rightly had no table. The second class is now a day off, and the test reads its row and its new date.

**`AnUndoInCourseName…`, `AnUndoInTheFooter…`: TEST (the harness).** They never reached what they are about: `SelectCourse`, and once the launch, let a UI Automation time-out end the test, where `Find` asks again. All these looks now ask again, and print how long the window kept them waiting. A long wait printed there on a quiet machine is a finding about the app.

**`ClosingOneWindow…`: TEST, with one thing open.** Four launches in one test ran past the same limit; it is now a test for each box, and a launch may take 90 s. OPEN: on 2026-12-23 (`runs/vmb-tree6-2026-12-23.txt`) it once failed on its own assertion: the school's name read "Riversidea" as the window closed and the file kept "Riverside". No cause found by reading. If `…InTheSchoolsName…` is red with that message, a teacher's last edit was lost: report it, do not retry it away.

**`AMarkedHeadingWaits…`: NOT FIXED, cause not found.** Two different failures: the typing never reached the row; then the clicked row was not selected. The view and the list's rules read right for both. The test now brings Plantoir to the front before typing, and the second failure says which rows are selected, where they and the pointer are, and what has the keyboard. Nothing it asserts was changed.

Also: two reds that were green when run again (`WhileTheArchiveIsMade…`, the menu time-out in `TheMenusDrawTheLayout…`) had the same kind of unguarded look and are guarded now.

## For the clerk

Nothing else running in the VM. `--blame-hang-timeout 25m` for `ReturningToASectionMidDeployUiTests`; 10m for the rest.

Unit: UndoDeployStepRecordTests, UndoDeployFolderLegStepTests, UndoDeployPreflightTests, StopQuestionsContractTests, BuiltBeforeDeployingTrailTests, LauncherLeaseTests, UndoWriterScanTests, SectionDeployRunSourceTests, RefusedEntryTests, CloudflareAccountInSettingsTests, HarnessSourceRuleTests.

Window: ReturningToASectionMidDeployUiTests, CourseSettingsAutosaveUiTests, MyProgressSettingsUiTests, SettingsUiTests, SectionVerbsUiTests, RefusedEntryUiTests, SectionAndClassesUiTests, WholeCourseRestoreUiTests, PublishToFolderUiTests.

Must-fail rows reds-4 to reds-7 in `vm-tools/guest/fix-win-reds-mustfail.json`.
