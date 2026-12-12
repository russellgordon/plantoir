# #899 U4d-9: the figure add-ons install is one step

Branch `issue/899-u4d-9-the-figure-add-ons-install-is-one-step`, built on row 5's pushed head `origin/issue/899-u4d-5-a-preview-s-found-folders-are-one-step` (1adf7632d). `origin/dev` is an ancestor of that head (`git merge-base --is-ancestor`, checked again before the push), so no merge commit was needed.

## For PROGRESS

Row 9: every pass of `ObsidianFigureAddOns.install` that adds at least one Obsidian figure add-on (the three triggers `openInObsidian`, `afterAPreview` and `afterReopening` all reach it through `ObsidianFigureAddOnsQueue.install`) lands as ONE step, `addFigureAddOns`, made by the sheet, `holds: "course"`, no section, whole or absent, planned from what the pass read. A pass that adds nothing makes no step. Undo stays off; nothing a teacher sees changes.

## For documentation 12 (the Windows copy)

- Decide every outcome exactly as today (links, carried copy, defaults, list, then each add-on), reading only. Then plan ONE step:
  - `.obsidian` absent: read the course defaults folder (`support/obsidian_defaults/.obsidian`) into memory (every folder and file, `.DS_Store` left out; a defaults folder that is missing, unreadable, holds anything that is not a file or folder, or has no `app.json` is `refusedSettingsNotSeeded`, nothing planned). The list read is the defaults' own `community-plugins.json` if they carry one, else none. The step is ONE `createTree` of `.obsidian` holding the defaults, `community-plugins.json` (the new list text), and `plugins/<id>/...` for each add-on.
  - `.obsidian` present, `plugins` absent: ONE `createTree` of `plugins` holding `<id>/...` for each add-on; plus the list (below).
  - both present: one `createTree` of `plugins/<id>` per add-on; plus the list.
  - Each add-on's folder: every carried file read ONCE and checked against its pin (size and SHA-256; a mismatch is `refusedCarriedCopy` for every add-on, nothing planned), plus `.plantoir` holding `markerText(version)`, `manifest.json` included from the start (no partial folder, no rename, no manifest-last).
  - The list (when `listAfterAdding` says write): a change planned from the bytes read (`before` = those bytes), or a new file (must not exist) when there was no file.
- Make the step. If the door refuses, nothing is written, not the list, and every add-on being added is `couldNotWrite` with the door's words. Then `added` for each.
- Kept as today: an `<id>.plantoir-partial` leftover is removed before planning (a staged leftover of Plantoir's own, not a step). A pass where an add-on to add has Plantoir's own unfinished copy at `plugins/<id>` (marker, no manifest) runs today's writes for the whole pass (parked: the door has no op that takes a folder out inside a step).
- Contract: `undo-action-steps.json` gains the recorded step `addFigureAddOns` (two `createTree` and the list's `writeFile`); `undo-traces.json` gains `action-253` to `action-258`. `shared-rules.json` → `obsidianAddOnsForFigures.vaultCases`: the case "a write fails: the list is written, the add-ons are not" is now "a write fails: nothing is written, not the list, not the add-ons", `listAfter` null, its `why` cut to its first sentence (the rest said why a written list was harmless, which is no longer what happens); still 23 cases.
- Held in `NamedGapLedger.cs` under `Reason899U4d` (one clause added to its text): `"addFigureAddOns"` in the `UndoActionStepsOnWindows` row; `action-253` to `action-258` in the `UndoActionTraces` row (each holds `trees`, where Windows' replay stops by name for an unconverted action; checked by script against the regenerated traces, each name once); and a new area `ObsidianVaultCases` with the one changed vault case held by its exact name. `ObsidianFigureAddOnsTests.RunVaultCase` gained the ledger hook the brief allows (a held case runs through `NamedGapLedger.HeldCaseStillStopsAtItsGap` and must still fail with "a list was written"; the old body is now `RunTheVaultCase`). **Unbuilt: this Mac cannot build Windows; window F's PC run proves it.**

## Runs

- Tests first (42be32d3c), `run-red.log`: `UndoFigureAddOnsStepTests` red in `testTwoAddOnsAreOneStepOfTwoFoldersAndTheList`, `testWithNoSettingsTheOneTreeIsTheSettingsFolder`, `testAPlaceTakenAfterThePlanWritesNothing` ("failed - obsidian-tikzjax: added"), `testAReadOnlyPluginsFolderWritesNothing`, `testAPassThatAddsNothingMakesNoStep` ("XCTAssertEqual failed: ("0") is not equal to ("1")"), `testUndoTakesTheAddOnsOutAndRedoPutsThemBack`, `testEveryTriggerNamesTheSameActionAndMaker`; `ObsidianFigureAddOnsTests.testEveryVaultCase` ("is not equal to ("nil") - a write fails: nothing is written, not the list, not the add-ons: the list"); `UndoActionStepsTests.testEveryDailyActionIsOneStepThroughTheDoor` ("addFigureAddOns: 0 steps, not one", "addFigureAddOns: no step on the list").
- With the code, the seam moved from "after the plan" to "after the reads, before planning" (`afterThePassHasRead`), so test 3c, `testAListSavedAfterTheReadIsNeverWrittenOver`, was added in the code commit (must-fail row 3's); test 3a still takes the place before the step is made.
- `undo-action-steps.json` written with `TEST_RUNNER_PLANTOIR_WRITE_UNDO_ACTION_STEPS=1`; `python3 scripts/make_undo_traces.py` (258 action traces); `python3 scripts/test_make_undo_traces.py` OK (38 tests).
- At the code, one run (`run-all.log`): `UndoFigureAddOnsStepTests` 8 of 8, `ObsidianFigureAddOnsTests` 41 of 41, `UndoActionStepsTests` 19 of 19, `UndoWriterScanTests` 6 of 6: 74 of 74. Those are also every class that reads `ObsidianFigureAddOns.swift` as source text (`ObsidianFigureAddOnsTests`, `UndoWriterScanTests`); `OpenInObsidianRoute.swift` is unchanged.

## Must-fail lines

`windows-app/notes/899-u4d-9-mustfail.json`, 4 rows, all in `ObsidianFigureAddOns.swift`, class `UndoFigureAddOnsStepTests`: 1, the list written before the step (`testAReadOnlyPluginsFolderWritesNothing`); 2, an add-on folder made by today's `write` (createDirectory and copies) instead of a `makeTree` (`testTwoAddOnsAreOneStepOfTwoFoldersAndTheList`); 3, the list planned with `write(_:to:)` instead of `plannedFrom:` (`testAListSavedAfterTheReadIsNeverWrittenOver`); 4, a pass that adds nothing planning every add-on again (`testAPassThatAddsNothingMakesNoStep`; a pass with nothing to add has no op to plan, so the real decision broken is the early return). Every `find` once at head (checked by script); none run by me.

## Set aside

- Obsidian opens the course while a pass is planned: today's open check runs before the pass, as now; the step may land under an open Obsidian in that instant. Reached by opening Obsidian by hand in that second. Obsidian could write its list back over the added ids, as before this row.
- A teacher deletes `community-plugins.json` between the read and the step: the planned write meets no file and the door refuses; nothing is written, the next pass adds them. Reached by deleting the file in that instant. One pass's add-ons wait for the next.
- Bundled defaults that carry their own `plugins/<id>` or `community-plugins.json`: planned inside the one tree as read (today's copy did the same). Reached only by a changed app bundle. None today.
- The course's folder is not named for its code (a course outside `courses/<code>`): the step names `courseURL.lastPathComponent` as the course, and outside a working folder it is made without a record in shadow, as every step is. Reached only by tests and hand-moved folders. The step's course name could differ from the code.

## Parked

- For the director: Plantoir's own unfinished add-on copy (an older Plantoir's leftover, marker but no manifest) sits at the add-on's real place. The door has no planning op that takes a folder out inside a step (`remove` is for a file; `setAside` leaves a visible folder Obsidian would try to load). That pass keeps today's writes (`installReplacingAnUnfinishedCopy`, the whole pass) and the vault case "Plantoir's unfinished copy (marker, no manifest) is replaced" passes on it. Should the door grow an op, or should the leftover be treated as a staged leftover and removed before the step like the partial folder?

## Left for the next piece

- The unfinished-copy pass as one step, once the director rules on the question above.

## For U7

- The menu's words for `addFigureAddOns` and who made it (the brief: "the menu's words and who made it are U7's"; today every trigger records `madeBy: "sheet"`).

## For the director

- `UndoWriterScanTests`: `Models/ObsidianFigureAddOns.swift` is now `(10, "notAStep: …")`: the partial folder's removal, plus the parked unfinished-copy pass's own writes, named as parked in the label.
- The step's course code is the course folder's name (`install` takes only the folder; its signature is unchanged, so no caller or test changed).
- `install` returns `added` for every add-on in a step that landed; a step the door refused leaves `couldNotWrite` with `JournaledStepError`'s words for each add-on being added.

## Self-check

1. One invariant; outside the brief's files only the notes, documentation 09, the scan entry, the ledger rows and the one Windows test hook the brief allows.
2. Tests-first commit 42be32d3c compiles and was seen red (lines above).
3. Own classes only, once green (74 of 74); no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON (4), every `find` unique; none run by me.
5. House style: `git diff 1adf7632d -- '*.swift' | grep "DispatchQueue\|.map {\|.filter {\|.reduce(\|$0"` empty for added lines; MARK sections in the new test class, `FolderInMemory`.
6. Switch off (the tests set `modeOverride = .live` for themselves only); nothing offered; no interim state; no link code (the `refusedLink` checks unchanged); no teacher-visible change.
7. `addFigureAddOns` is in the Mac's recording and replay; held on Windows by exact name, `action-253` to `action-258` each once (script).
8. "Set aside" filled.
9. No `createDirectory`, `copyItem`, `moveItem`, `.write(to:` or `removeItem` on the step's path; left: the partial folder's removal and the parked unfinished-copy pass (today's code, unchanged).
10. The one Windows test change is the ledger hook in `RunVaultCase`; unbuilt, said above.
