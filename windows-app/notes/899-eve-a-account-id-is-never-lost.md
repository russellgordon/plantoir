# #899 eve-a: an Account ID typed in Settings is never lost

Branch `issue/899-eve-a-account-id-is-never-lost`, from `origin/dev` 4a1ba8f16. Tests-first commit 9b2fa66de.

Invariant: a Cloudflare Account ID typed or pasted into Settings is stored when the teacher quits Plantoir or closes Settings, exactly as when they press Return or leave the box.

## For PROGRESS

Mac: a quit going ahead and the Settings window closing both count as leaving the Account ID box (premise: `vm-tools/briefs/2026-12-12-int7-sweep.md`, U4d-7b). Nothing a teacher sees changed.

## For documentation 12

- What Windows must do when it copies U4d-7b (commit the ID only at Return or on leaving the box): also commit it when the Settings window closes and when a quit goes ahead (after any work-under-way question, before any wait), through the same commit, so it is one step named "Undo" plain and the same trail line ("Cloudflare account ID changed in Settings"). A quit called off stores nothing.
- Windows today (`windows-app/Plantoir/Views/DeployingSettingsPane.cs`, `_field.TextChanged`) stores the ID on every keystroke, so it has no loss now; the fault appears only if it copies U4d-7b without this.
- No contract key added or changed; no ledger row.

## Runs

- Red, at 9b2fa66de, `UndoSettingsStepTests` (16 tests, 11 failures in 4 tests):
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:196: error: -[QuartzTeachersTests.UndoSettingsStepTests testAnAccountIDTypedIsStoredWhenTheQuitGoesAhead] : XCTAssertTrue fai
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:197: error: -[QuartzTeachersTests.UndoSettingsStepTests testAnAccountIDTypedIsStoredWhenTheQuitGoesAhead] : XCTAssertEqual fa
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:198: error: -[QuartzTeachersTests.UndoSettingsStepTests testAnAccountIDTypedIsStoredWhenTheQuitGoesAhead] : XCTAssertEqual fa
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:199: error: -[QuartzTeachersTests.UndoSettingsStepTests testAnAccountIDTypedIsStoredWhenTheQuitGoesAhead] : XCTUnwrap failed:
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:172: error: -[QuartzTeachersTests.UndoSettingsStepTests testThePaneCommitsTheAccountIDAtEachOfTheFourMoments] : XCTAssertEqua
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:236: error: -[QuartzTeachersTests.UndoSettingsStepTests testThePaneCommitsWhenItsWindowCloses] : XCTAssertTrue failed - the w
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:237: error: -[QuartzTeachersTests.UndoSettingsStepTests testThePaneCommitsWhenItsWindowCloses] : XCTAssertTrue failed - its o
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:238: error: -[QuartzTeachersTests.UndoSettingsStepTests testThePaneCommitsWhenItsWindowCloses] : XCTAssertTrue failed - commi
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:239: error: -[QuartzTeachersTests.UndoSettingsStepTests testThePaneCommitsWhenItsWindowCloses] : XCTAssertTrue failed - the o
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:214: error: -[QuartzTeachersTests.UndoSettingsStepTests testTheQuitStoresWhatSettingsHoldsOnceItGoesAhead] : XCTAssertEqual f
    /Users/russellgordon/plantoir/wt-eve-a/mac-app/Tests/QuartzTeachersTests/UndoSettingsStepTests.swift:217: error: -[QuartzTeachersTests.UndoSettingsStepTests testTheQuitStoresWhatSettingsHoldsOnceItGoesAhead] : XCTUnwrap failed
- Green, at the code commit: UndoSettingsStepTests, AppUpdatesStartTests, CloudflareAccountInSettingsTests, PreviewBuildRecordTests, SectionDetailStructureTests, StopQuestionTests, ToolchainFingerprintTests, UndoRenameFolderStepTests (the readers of `AppDelegate.swift` and `DeployingSettingsView.swift`) and UndoWriterScanTests: 136 of 136, 9 classes.

## Must-fail lines

`windows-app/notes/899-eve-a-mustfail.json`, 3 rows, each `find` once at the head (checked by script). Not run by the writer.

## Other Settings boxes with the same fault

None. The Account ID is the only text box in Settings (`git grep TextField -- mac-app/QuartzTeachers/Views/Settings`). Every other choice (Preview, Obsidian, Assistant, the two stop questions) is a picker or a toggle stored the moment it changes, through `AppSettings.rememberTheChoice`. The tokens are entered in a sheet that checks and saves them on its own button (`DeployTokenPanel`), not a box committed on leaving.

## Set aside

- Plantoir ends without a quit (a crash, Force Quit, power loss) while an ID is typed and not committed: the teacher reaches it by typing and the Mac failing before Return; the ID is not stored and the box is empty at the next launch.
- A scheduled deploy runs while Plantoir is still open with Settings open and the ID typed but not committed (the teacher clicked to another window without pressing Return): the scheduled run reads the store and finds no ID, though Deploy in the window accepts it.

## Parked

None.

## For the director

- Contracts not touched: Mac gate only.
- The window's close is read through the existing `WindowAccessor` (a background view that reads its window), not a control; nothing answers a key.
- Not verified by running the app: whether SwiftUI's `onDisappear` also fires at the Settings window's close; either way the commit is made once (a second commit finds nothing new).

## Self-check

1. One invariant; files: AppDelegate.swift, DeployingSettingsView.swift, AppSettings.swift (comments), UndoSettingsStepTests.swift, documentation 09, these notes. Yes.
2. Tests-first commit compiles and was seen red (above). Yes.
3. Own classes and source readers only, once green; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows written, each `find` unique; none run. Yes.
5. House style grep empty for my lines; MARK sections kept. Yes.
6. No interim state, no link code, no teacher-visible change. Yes.
7. No contract row added or changed. n/a.
8. Set aside filled. Yes.
