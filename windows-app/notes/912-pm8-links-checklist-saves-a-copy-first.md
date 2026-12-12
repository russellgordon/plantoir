# #912 pm-8: the links checklist saves a safety copy before Publish changes any page (Mac)

## For PROGRESS

Publish on "Publish Pages That Links Lead To…" now saves a safety copy of the course first, the same copy the Section menu saves before its changes. Only once it is saved are pages changed. While it is saved, a small spinning wheel turns beside the buttons (VoiceOver: "Saving a copy") and Publish, Not Now and the ticks are greyed. When the copy cannot be saved, nothing is written and the sheet says "Nothing was changed: " followed by the copy's own sentence.

## For documentation 12

- **The occasion used:** the Section menu's copy, `BackupOccasion.menu(sectionNumber: <section>, inMenu: .section)`. Backups names and describes it as any Section menu change's copy; no new words. Windows G matches with the menu's copy (`BackUpOnceForThisConversation` from the menu, `MenuBackup`).
- **Order:** after the rename refusal, the deploy refusal and the "nothing left to publish" answer; before the step is planned. A failed copy writes no page, no answered record, no Undo step.
- **The sentence:** "Nothing was changed: " + the store's own sentence for a `SharedMediaStore.Problem` (Windows: `SharedMediaProblem`'s message), else `SharedMediaWording.couldNotSave`. Never the system's words (those go to the trail line only).
- **Trail:** the Section menu's lines (`sectionMenuBackedUpACourse`: "the Section menu backed up the course as {file} ({s} s)" / "the Section menu could not back up the course: {reason}").
- **New contract key:** `contracts/shared-rules.json` → `linksChecklist.wording.wheel` = "Saving a copy" (RULINGS-pm round 1). Windows issue #1079 gives the progress ring beside Publish this text as `AutomationProperties.Name`, no visible label, and greys Publish and Not Now while the copy is saved.
- **Windows test that would turn red:** `LinksChecklistWordingContractTests.EveryKeyIsAMemberWithTheContractsWords`. It now asks `NamedGapLedger.GapsIn` and the key is held by exact name: `Owed(LinksChecklistSheetWording, 1079, V200, Reason912LinksChecklistWheel, "wheel")` (new area constant `LinksChecklistSheetWording`). The #1079 piece removes the row when it adds `LinksChecklistWording.Wheel`. Not run on Windows by the writer: the PC suite proves it.

## HIG (read live 2026-12-12)

- Progress indicators: "Spinners are also good for communicating progress within a small area, such as within a text field or next to a specific control, such as a button." "Avoid labeling a spinning progress indicator. Because a spinner typically appears when people initiate a process, a label is usually unnecessary." "Keep progress indicators moving so people know something is continuing to happen." Followed: an indeterminate small `ProgressView` beside the buttons, spoken name only. It sits to the left of Not Now and Publish (the macOS sheet's button row), not between them.
- Sheets: "The Cancel (or Close) button dismisses a sheet without saving any changes." Not Now stays the cancel button (Esc) and Publish the default (Return); both are greyed, so neither key acts while the copy is saved. No invisible controls.

## Runs

- Tests first `2220c979d`, `LinksChecklistSafetyCopyTests`: 4 run, 12 failures, all expected, e.g.
  - `:149 testACopyTheStoreRefusesChangesNothingAndSaysTheStoresSentence : XCTAssertEqual failed: ("published(...)") is not equal to ("refused("Nothing was changed: \"Media/graph.png\" could not be read, so no backup was saved. ...")")`
  - `:162 testACopyThatFailsOtherwiseSaysCouldNotSaveAndNeverTheSystemsWords : XCTAssertEqual failed` (published, not refused); `:130` answered record written; `:134` "1" is not equal to "0" (an Undo step)
  - `:189 testAGoodPublishSavesTheSectionMenusCopyBeforeAnyPage : XCTAssertEqual failed: ("0") ... the Section menu's copy: []`
  - `:252 testTheSheetGreysPublishAndNotNowWhileTheCopyIsSaved : XCTAssertEqual failed: ("done...` ; `:253` not greyed; `:254` XCTUnwrap failed
- A fifth test, `testTheSheetDrawsTheWheelAndGreysBothButtons` (source read of the sheet), was added after the tests-first commit; must-fail row 6 proves it.
- Head: 19 classes, 232 of 232 passed (AssistSettingsFreshness, DeployAsksAboutLaterClasses, FolderRenameRefusesLinksAndGetReady, LinksChecklistComingWith, LinksChecklistFollowing, LinksChecklistSafetyCopy, LinksChecklist, SameNamedClassPage, SectionVerbs, SheetTitleScan, UndoActionSteps, UndoPreviewDatesStep, UndoReadAhead, WorkingFolderReach, AccessibilityNames, SharedRulesContract, NoBackupShowsASize, SubjectMenuLayout, ActivityTrailWiring).

- Fix round (review lows 1 to 3): tests first `6414488d3`, `testASecondPressWhileTheCopyIsSavedDoesNothing` red: `:306 XCTAssertEqual failed: ("2") is not equal to ("1") - a second press asked for a second copy`; `:307 ("problem("Nothing was changed: The backup could not be saved. Try again.")") is not equal to ("savingACopy")`.
- Fix round head: 18 classes (every reader of `LinksChecklistSheet.swift` or documentation 09, plus LinksChecklistSafetyCopy, LinksChecklist, AccessibilityNames), 217 of 217 passed.
- LOW 3: no change; the wheel is never up while pages are written, since after the copy nothing in the press awaits and the stage turns to `.done` or `.problem` before the main actor can draw (comment on `publish()`, documentation 09).
- LOW 1: the Windows wheel is issue #1079; the ledger row now names #1079.

## Must-fail lines

`windows-app/notes/912-pm8-links-checklist-copy-mustfail.json`, 7 rows: (1) copy skipped → test 3; (2) copy made after the step → test 3; (3) refusal without the prefix → test 1; (4) `error.localizedDescription` for a non-store error → test 2; (5) `isSavingACopy` always false (Not Now and Publish left enabled) → test 4; (6) Not Now's `.disabled` removed from the view → test 5. (7, the review's LOW 2) the `guard stage == .choosing` removed from `publish()` → test 6. Every `find` checked exactly once by script.

## Shared static

The Section menu's copy trail lines are lifted into `ActivityTrail.noteASectionMenuCopy(course:section:inMenu:started:saved:)`; `AssistToolRunner.savingACopy` (menu surface) and the checklist both call it.

## Set aside

- The sheet's window closed (or the app quit) while the copy is saved: reached by closing the course window mid-copy; the copy finishes and the press goes on with no sheet to show its result (nothing is lost; the pages are published and the trail says so).

## Parked

none

## For the director

`contracts/` touched (`linksChecklist.wording.wheel`): both gates. Windows file changes: the held ledger row and `LinksChecklistWordingContractTests` now honouring the ledger (PC suite to confirm).

## Self-check

1. One invariant; changed the brief's files, `ActivityTrail.swift` and `AssistToolRunner.swift` (the shared static), the wording, one contract key, the Windows ledger row and pin, notes, documentation 09.
2. Tests-first `2220c979d` compiles and was seen red (lines above).
3. Own classes only, once green, 232 of 232; no gate, no suite, no UI class.
4. Must-fail rows: 6, each `find` exactly once; none run by the writer.
5. House style grep empty for added lines; MARK sections in the new test class.
6. No interim state; no link code.
7. The new key is in the Mac's wording pin; Windows holds it by exact name under `Reason912LinksChecklistWheel`.
8. Set aside: one line above.
