# #899 U4d-7b: a Settings change is one step (Mac)

Base: 7a's pushed head `origin/issue/899-u4d-7a-a-step-with-no-working-folder` (449d30ce8). `origin/dev` (1a9a99139) was already in it and had not moved, so there is no merge commit.

## For PROGRESS

Each change of one of the seven choices Settings shows is ONE step with no working folder (7a's `JournaledStep(maker:)`), action `changeSetting` made by the sheet, of one `external` op `preference:<key>`, before and after as stored: `previewOpensAt`, `obsidianFigureAddOns`, `assistantModelChoice`, `assistantAsksBeforeChanging`, `asksBeforeStoppingADeploy`, `asksBeforeStoppingAShareOfUnitPlans`, `cloudflareAccountID`. The step is the only writer of the store for these keys (`AppSettings.rememberTheChoice` from each `didSet`; `grep defaults.set(` in `AppSettings.swift` finds only the three off-list keys). The Account ID is one step at Return, at leaving the box (new `@FocusState` on the visible field), at the pane closing and at "Use This ID" (`DeployingSettingsView.commitTheAccountID` -> `AppSettings.commitCloudflareAccountID`), never per letter. `AppSettings` follows its store's `didChangeNotification` and shows an Undo or a Redo without a step. Choices changed outside Settings are steps too (director's answer 2): the stop questions' "Don't ask again", the assistant's offer, "Not Now, Don't Ask Again"; "Add Them" is held and rides in the Add Figure Add-Ons step it starts (`ObsidianFigureAddOns.install(riding:)`), a step of its own only if no add-ons step carried it. Menu names: none (director's answer 1, "No, just Undo.").

## For documentation 12

What Windows must build (unbuilt):

- Every change of the seven choices above is one step with no working folder (Windows' copy of 7a), action `changeSetting`, maker the sheet, of one external op `preference:<key>`; before is the stored value (absent when not set), after the new stored value (string raw values; booleans as JSON booleans). A change to what the store already holds makes no step. Nothing else writes those keys. Off the list: `assistantPlansAccepted`, `assistantToldAboutConfirmationSetting`, `cloudflareTokenEndsOn`, the deploy tokens, the chosen Settings pane, window memory.
- The Account ID box writes only the in-memory value while typing; Return, leaving the box, closing the pane and "Use This ID" each commit once, from the value at the last commit.
- The settings object follows its store: a value an Undo or Redo writes is shown without a step; the Account ID follows only when the stored ID changed since the last commit (so another key's change never wipes typing).
- The same choices made outside Settings go through the same path (stop questions' "Don't ask again", the assistant's stop-asking offer, figure add-ons "Not Now, Don't Ask Again"). "Add Them": shown at once, held, carried as an external op by the one add-ons pass the press starts, and made a step of its own when the press ends without such a step (Obsidian did not close, reopen declined, nothing to add, the step refused).
- Contract: new `contracts/shared-rules.json` -> `undo.settingsSteps` (`rule`, `menuName`, `offTheList`, `steps`: seven rows of `key` and `pane`, no `menuName` in any row). No Windows test reads `undo` members wholesale (checked: only per-row key checks), so nothing is held and no ledger row was added; `Reason899U4d` is unchanged.

## Runs

- Tests first, 9b4b54ffe (`UndoSettingsStepTests` alone, 8 tests, 32 failures, `.dd/run-red.log`): `:99 testEachChoiceIsOneStepOfItsPreference : XCTUnwrap failed ... previewOpensAt: no step`; `:150 testTheAccountIDTypedLetterByLetterIsOneStepAtItsCommit : XCTAssertEqual failed: ("Optional("0")") is not equal to ("Optional("first")") - nothing stored while typing` (and per letter), `:155 ("0") is not equal to ("1")`; `:172 testThePaneCommitsTheAccountIDAtEachOfTheFourMoments : ("0") is not equal to ("5")`; `:203 testUndoAndRedoAreShownAndMakeNoNewStep : ("0") is not equal to ("2")`; `:229 testTheContractTableHoldsTheSevenKeys : XCTUnwrap failed`; `:269 testInShadowAListThatCannotBeWrittenStillRemembersTheChoice : ("0") is not equal to ("2")`. Green already: `testAChoiceSetToWhatItIsMakesNoStep`, `testTheOffListKeysMakeNoStep` (they pin that the new path keeps it). The three Add Them / outside-Settings tests were added with the code (not in the tests-first commit).
- At the head, once: the brief's classes and every class that reads a changed file (23 classes, `.dd/run-green1.log`): 409 tests, 23 skipped (`ProgressCancelKeysTests`' screen tests, `NO-MAIN-SCREEN`), 1 failure: `CloudflareDeployTests.testTheAccountIDIsRememberedForTheTeacherNotTheCourse` set the ID and expected it stored with no commit, the behaviour this piece changes; the test now commits (one line). Re-run `CloudflareDeployTests` and `UndoSettingsStepTests`: 24 of 24, `** TEST SUCCEEDED **`. `python3 scripts/test_make_undo_traces.py` green (no trace changed).

## Must-fail lines

`windows-app/notes/899-u4d-7b-mustfail.json`, 5 rows, class `UndoSettingsStepTests`, every `find` exactly once at the head (script): 1 `previewOpensAt` written with `defaults.set` again (test 1); 2 the Account ID written on every letter (test 3); 3 the store not followed (test 5: the settings do not show the Undo); 4 `plansAccepted` put through the step (test 4); 5 the Add Them rider dropped from the add-ons step (riding test). Brief row 3 as written ("the re-read makes a step") has no single-place sabotage: a re-read is kept from making a step twice over (the following flag, and the step's own "the store already holds it" check), so row 3 breaks the following itself. Not run by me.

## Set aside

- Plantoir quits while the teacher is typing an Account ID and has not pressed Return or left the box: what was typed since the last commit is not remembered (today it was, letter by letter). (Brief.)
- Two windows' Settings both open and one choice changed in each in the same instant: the second step finds it changed since and is refused; the second window shows the first's value once the store reports it. (Brief; Settings is one window on the Mac, `AppSettings.shared` one object.)
- An Undo of an earlier Account ID step while the teacher is typing a new one: the typed text is replaced by the undone value.
- After an Undo of the Account ID, the next commit with nothing typed writes the "changed in Settings" trail line (the pane's `accountIDWhenNoted` predates the Undo).
- Plantoir quits while "Add Them"'s reopen question is up: the held choice is never stored (shown yes, stored as before).
- A value in one of these keys that no preference type can carry (`cannotTell`): the step plans `before` as not set, the door finds it changed since and refuses, and the setting shows the stored value again.

## Parked

None.

## Left for the next piece

- `changeSetting` is not yet recorded into `contracts/undo-action-steps.json` and has no action traces. Reason, read from the code: `scripts/make_undo_traces.py` `make_recorded_step` raises for externals outside a folder move (it takes externals only in Rename Course's shape), and the Mac replay (`UndoActionStepsTests.replayActionTraces`) sets externals through `UndoAppPlaces(schedules:)`, whose preference family is the app's own store, so a `preference:` trace would need a test store in the replay first; Windows would then need the traces held by position. Stopped at the budget's stop figure. `undo.stackCases` "U2, external: a preference set through the app, undone and redone, with no working folder" already proves the list's side on both platforms.

## For the director

- contracts/ touched (`undo.settingsSteps`): both gates, window F.
- HIG read: "Text fields" (validate "when people switch to another field": the focus-lost commit) and "Undo and redo" (menu item labels may name the result; overruled by Russell's "No, just Undo.").
- The Add Them hold changes no sentence or control; it changes only when the choice is stored.

## Self-check

1. One invariant; files: `AppSettings.swift`, `DeployingSettingsView.swift`, `ObsidianFigureAddOns.swift` and `OpenInObsidianRoute.swift` (Add Them rides, director's answer 2), `contracts/shared-rules.json`, the new test class, `CloudflareDeployTests` (one commit line), documentation 09, these notes, the must-fail JSON.
2. Tests-first commit 9b4b54ffe compiles and was seen red (above).
3. Own classes and the readers only: 409 run, 1 expected failure fixed and re-run green (Runs); no gate, no whole suite, no UI class, nothing launched.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style grep empty for my lines; MARK sections in the new class and in `HeldChoice`.
6. Switch off, nothing offered, no interim state, no link code; the only teacher-visible change is when the Account ID is stored (Return, leaving the box, closing, "Use This ID").
7. One contract member added, no case rows; no Windows test reads it, nothing held.
8. Set aside filled.
9. `grep -n "defaults.set(" AppSettings.swift`: only `cloudflareTokenEndsOn`, `plansAccepted`, `hasBeenToldAboutTheSetting`.
10. The seven keys and the off-list keys as the ruling says (test 6).
11. HIG sections named above.
