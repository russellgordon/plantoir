# 1065-b: the Links checklist offer, Get Ready's Go and Get Ready's Undo refuse while a Rename folder holds the course (#1065)

Base: `origin/issue/1065-a-copy-a-page-and-unit-word-refuse-during-a-rename` 48018d0f2. Branch `issue/1065-b-the-links-offer-and-get-ready-refuse-during-a-rename`. Tests first cf3184ea7; code aff8f86b9.

## Built

Every refusal uses `CourseActivity.folderRenameIsUnderWay(course: course.displayCode)`, asked through `CourseActivity.courseIsRenamingAFolder(folderPath:courseCode:)`, before the deploy question wherever there is one.

- `Models/LinksChecklist/LinksChecklistPublisher.swift` `publish(…)`: the rename first, `.refused(…)`, before the deploy question; nothing read, planned, remembered or written. The sheet shows it as `.problem` as it does for the deploy.
- `Views/SidebarView.swift` `openTheLinksChecklist`: the first branch of the `problem` chain; the sheet shows it, and no "offered" line is written (that already requires `problem == nil`).
- `Views/Section/SectionDetailView.swift`: `linksChecklistWaiting` returns nil on a rename, before the deploy question; `presentLinksChecklist` returns first of all on a rename, before `linksChecklistBuildsHandled.insert` and the trail line (not offered, nothing noted). No deploy question was added there.
- `Models/StartOfYear/StartOfYearPreparation.swift` `carryOut`: before step 0's deploy question, `noteNotDone("folderRenameUnderWay", …)` and `.refused(…)`; nothing re-planned, backed up or written; the preview is not stopped.
- `Views/Section/StartOfYearSheet.swift`: `undo()` first of all after its `guard`: `.problem(…)` and return, the entry not forgotten, `StartOfYearPreparation.undo` not reached. `load()`'s `.undo` case: after the two "has ended" checks and before `whatAnUndoWouldDo`, the same.
- `Scripting/ActivityTrail.swift`: the doc comment on `startOfTheYearNotDone` gives the contract's list (adds `deployUnderWay`, `folderRenameUnderWay`).
- No new sentence, surface, control, confirmation or menu change. No Windows file changed.

## Contract

`contracts/shared-rules.json`, two sentences, no key, row or case; the JSON parses.

1. `activityTrail.mustRecord`, `start of the year not done`, `carries`. Before: "… deployUnderWay, folderRenameUnderWay (Windows since #899 W8b-19a4c; the Mac owes it), backupFailed, …". After: "… deployUnderWay, folderRenameUnderWay, backupFailed, …".
2. `undo.wording.note`. Before: "…, every restore (#909) and both assistants; renameFolderUnderWayMenuReason: …". After: "…, every restore (#909), both assistants, and Copy a Page into the course, Rename Unit Word, the Links checklist offer, Get Ready's Go and Get Ready's Undo (#899 ruling of 2026-12-06; #1065 on the Mac, W8b-19a4b and 19a4c on Windows); renameFolderUnderWayMenuReason: …".

Pins of the old words: none in `mac-app/Tests` or `windows-app/Plantoir.Tests` (grep for "the Mac owes it", "W8b-19a4c; the", "and both assistants"). Mac readers: `UndoSweepFindingsTests` and `SharedRulesContractTests` skip the `note` key; both green.

Windows test classes that read either changed key, for the PC gate:
- `start of the year not done` row: `FolderRenameRefusalTests` (reads that `carries` contains `folderRenameUnderWay`); every-row readers of `activityTrail.mustRecord`: `ActivityTrailWiringTests`, `ContractTests` (and the other `mustRecord` iterators: `AgentGuidanceTests`, `UndoTrailWordsContractTests`, `NamedGapLedger`).
- `undo.wording` (none reads `note` by name): `UndoActionStepTests`, `UndoClassDatesStepTests`, `SpecialFolderRenamerTests`, `FolderRenameClaimTests`, `FolderRenameRefusalTests`, `AssistantRefusesDuringARenameTests`, `FolderRenameGreysTests`, `FolderRenameButtonsTests`, `FolderRenameShownTests`, `UndoLinksChecklistStepTests`, `RenameFolderHeldForTestsTests`, `StartOfYearTests` (StoppedPartWay), `AssistTests`.

## Tests first, red

Commit cf3184ea7 compiled. New class `FolderRenameRefusesLinksAndGetReadyTests`, run alone on it: 5 tests, 10 failures, all 5 red.

- `testGoIsRefusedWhileAFolderIsRenamedAndTheTrailSaysWhy`: "failed - not refused: done(… pagesWritten: 2, … backupFileName: "ICS3U_backup_…zip" …)".
- `testUndoIsRefusedWhileAFolderIsRenamedAndStaysHeld`: "failed - the undo was offered during a rename: undoReady(…)".
- `testPublishingTheLinksChecklistIsRefusedWhileAFolderIsRenamed`: "XCTAssertEqual failed: ("published(…)") is not equal to ("refused("A folder in ICS3U is being renamed right now. Try again once the rename has finished.")") - a rename alone"; "("refused("ICS3U is being deployed just now. …")") is not equal to (… renamed …) - a rename and a deploy: the rename is asked first"; two pages changed; "an answered file was written".
- `testTheLinksChecklistIsNotOfferedWhileAFolderIsRenamed`: "XCTUnwrap failed … courseIsRenamingAFolder( is not asked".
- `testTheTrailReasonIsTheContracts`: XCTAssertFalse failed on "(Windows since #899 W8b-19a4c; the Mac owes it)"; XCTAssertTrue failed, the note lacks "Get Ready's Undo".

## Must-fail lines

Full log `windows-app/notes/1065-b-mustfail.log`. Each row applied in place, built, run with the new class only, restored byte for byte (SHA-256 checked).

- M1 Go's rename question removed: `testGoIsRefusedWhileAFolderIsRenamedAndTheTrailSaysWhy` RED (line 58, "not refused: done(…)").
- M2 Go's deploy asked before the rename: same test RED (lines 81 and 83, the claim-plus-deploy asserts: the deploy sentence, and `(deployUnderWay)` on the trail).
- M3 `undo()`'s rename question removed: `testUndoIsRefusedWhileAFolderIsRenamedAndStaysHeld` RED (line 129, the undo ran).
- M4 `load()`'s rename question removed: same test RED (line 123, the undo was offered).
- M5 `publish`'s rename question removed: `testPublishingTheLinksChecklistIsRefusedWhileAFolderIsRenamed` RED (lines 175, 184, 187, 189).
- M6 `presentLinksChecklist`'s rename question removed: `testTheLinksChecklistIsNotOfferedWhileAFolderIsRenamed` RED (line 284).

6 of 6 red, every file restored (SHA-256 equal).

## Runs

All through `vm-tools/xlock.sh`, derived data `.dd/`.
- Red: the new class alone on cf3184ea7, 5 tests, 10 failures (`.dd/run-red.log`).
- Green: the brief's twelve classes after the code, 182 tests, 0 failures (`.dd/run-green.log`).
- `origin/dev` 45c54a98e has not moved and is already in the base, so no merge was needed.

## Interface reading

Read live (developer.apple.com HIG JSON, 2026-12-07):
- Sheets: "When people close a sheet, they expect to return to the parent view or window." and "Display only one sheet at a time from the main interface." Each refusal shows in the sheet the teacher is already in (the `.problem` stage the deploy refusal uses); no second sheet.
- Alerts: "Avoid using an alert merely to provide information." and "People don't appreciate an interruption from an alert that's informative, but not actionable." No alert is added; an offer the app makes by itself is simply not made while the rename runs, as a deploy already withholds it. No invisible control, no confirmation.

## For PROGRESS

Mac: the Links checklist offer (menu, the section window's own offers, Publish), Get Ready's Go and Get Ready's Undo refuse while a Rename folder holds the course, with `undo.wording.renameFolderUnderWay`, asked before the deploy; Go notes `start of the year not done` with `folderRenameUnderWay`; a refused undo stays held (#1065, 1065-b).

## For documentation

- Links checklist from the menu: the sheet opens showing the rename sentence; nothing is offered or noted.
- Links checklist offered by the section window: not offered and not noted while the rename runs.
- Links checklist Publish: refused in the sheet with the rename sentence; nothing written.
- Get Ready's Go: refused in the sheet with the rename sentence; trail `start of the year not done … (folderRenameUnderWay)`; nothing backed up or written.
- Get Ready's Undo: refused as the sheet opens and at Put Them Back with the rename sentence; the undo stays held and is offered again once the rename ends.

## Parked

- From the ORDER file, still parked: Copy a Page FROM a course being renamed; a rename whose swap was refused and planned again.
- A Get Ready undo held while a Rename folder moves the pages it would put back: after the rename, is the undo still offered, and should the rename end it as a deploy does? (Reach: Get Ready, then Rename folder on the folder holding those classes, then Undo.) Today the undo is offered again after the rename (the test's last step shows it).
- An offer refused by `presentLinksChecklist` after a build is counted as handled (the after-a-build route inserts the build id before it calls) and is not offered again by itself once the rename ends; the menu item still opens it. Should it come back by itself? (Reach: a preview whose build ends while a folder of the course is being renamed in another window.)
- Windows' `ActivityTrail.cs` (about line 193) has a doc comment that still says "since #899 W8b-19a4c, the Mac owes it"; not changed here (no Windows file). One line for a Windows piece.

## For the director

- `contracts/` changed (two sentences): both gates owed, the Mac gate and the PC suite (Windows classes listed under "Contract").
- #1065 can close when this merges (piece a and this piece are its Mac half).

## Self-check

1. One invariant; nothing out of scope touched (no Copy a Page, Unit Word, `.getReady` opening, assistants, menus, Windows). Yes.
2. The rename asked first at Publish, the menu, `linksChecklistWaiting`, Go and Undo's press, plus `presentLinksChecklist` and Undo's opening; the display code. Yes.
3. Go's reason `folderRenameUnderWay`; the contract's `carries`, the note and `ActivityTrail.swift`'s comment agree. Yes.
4. Nothing offered, noted, backed up, written, put back or forgotten by a refusal (the tests check the files, zips, undo entry, answered file and trail). Yes.
5. No new surface, sentence, invisible control or confirmation; HIG lines quoted. Yes.
6. Tests-first commit compiled and was red; must-fail rows: 6 of 6 red and restored. Yes.
7. House-style grep over the diff empty; MARK sections in the new class. Yes.
8. No run left going; no lock held. Yes.
