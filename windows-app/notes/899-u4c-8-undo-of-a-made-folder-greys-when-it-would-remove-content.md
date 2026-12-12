# U4c-8: undo-of-a-made-folder-greys-when-it-would-remove-content (#899, Mac)

Branch `issue/899-u4c-8-undo-of-a-made-folder-greys-when-it-would-remove-content`, based on row 8a's head `7e5521e77` (which already holds `origin/dev` `eb495c1ae`; re-checked at hand-back, see "For the director"). Tests first `86e9ef3e2`; code and the rest in the commit after it.

## For PROGRESS

One check now says, for the step Undo would take next, whether taking out a folder it made (a course from New Course or Install Example Course, a reference course, a folder from Add folder) would remove content made since: nothing made since, content made since, or cannot tell now. U7's Edit menu will read it to grey Undo (Russell, 2026-12-11: "it should be greyed out: unable to even be invoked"). Nothing a teacher sees changed; nothing calls it yet; the switch stays off.

## For documentation 12

What Windows must do (the Windows copy of U4c-8), without reading the Swift:

- One pure function `decide(made listing, made file bytes, reading now, folder path, rule) -> nothingMadeSince | contentMadeSince | cannotTellNow`:
  - a reading that could not be read (something inside cannot be listed or read): `cannotTellNow`;
  - nothing at the place, or a file at it: `contentMadeSince`;
  - a folder: `nothingMadeSince` exactly when the Windows `isAsMade` (U4c-8a) says it is as made (made side = the made listing plus the made bytes of the settings files in `undo.obsidianFirstOpen.addsOnItsOwn`), else `contentMadeSince`.
- One reader: find the step Undo would take next (the fold's offer, read WITHOUT the list's lock so nothing is written, not even a torn-line cut); for each `createTree` op of it, in order, with a path and a listing hash: if the working folder cannot be resolved, `cannotTellNow`; if a place on the op's path leads out of the working folder (the plan's own first check), `contentMadeSince`; read the folder by the rule its path gives; load the made side as the plan does (listing blob and the settings files' blobs; when the list no longer holds them, judge by the listing hash alone: same hash nothing made since, else content made since, unreadable cannot tell, absent or a file content made since); else `decide`. A step with no `createTree`, or no step to undo: no answers.
- It must agree with the plan for Undo: `nothingMadeSince` only where the plan takes the folder out; `contentMadeSince` only where it does not (refused as changed since, or the folder already gone, where the plan takes nothing out); `cannotTellNow` where it refuses as cannot tell now.
- Contract keys added (all under `contracts/shared-rules.json` → `undo`): `madeFolderChangedRule` (the rule text, per op kind: `createTree` judged here; `writeFile`, `editJSON` not, U7's question), `madeFolderChangedCasesHow`, `madeFolderChangedCases` (12 cases: `name`, `place`, `changed` path to text or null, optional `placeNow` `absent` or `file`, `answer`, `why`; the made tree is `undo.asMadeCasesTree`). No case needs an unreadable folder (not made the same way on both platforms).
- No Windows test reads these keys, so nothing turns red there and no `NamedGapLedger.cs` row was added (as U4c-8a). The Windows copy adds a replay of `madeFolderChangedCases` (made tree at `place`, read with contents, apply `changed`, then `placeNow`, ask `decide`).

## Runs

- Red at `86e9ef3e2` (stub returning `cannotTellNow` and no answers): `UndoMadeFolderCheckTests`, `UndoObsidianFirstOpenTests`, `UndoJournalContractTests`, `UndoWriterScanTests`, `SharedRulesContractTests`: 118 tests, 38 failures, every one in `UndoMadeFolderCheckTests` (12 tests, e.g. `testACourseJustLandedHasNothingMadeSince`: `XCTAssertEqual failed: ("0") is not equal to ("1") - one createTree`) and `UndoJournalContractTests.testMadeFolderChangedCases` (`madeFolderChangedCases 'nothing changed since the course was made': the answer is cannotTellNow`). The two that passed against the stub (`testAStepWithNoMadeFolderHasNoAnswers`, `testTheCheckWritesNothing`) assert what a stub that does nothing also does. Log `.dd/run-red.log`.
- Green with the code (same five classes): 118 of 118 passed, 0 failures (`UndoMadeFolderCheckTests` 14 of 14). Log `.dd/run-green.log`.
- `python3 scripts/test_make_undo_traces.py`: OK (no undo row moved).

## Must-fail lines

`windows-app/notes/899-u4c-8-mustfail.json`, 4 rows (every `find` checked unique by script at the head): 1 the decision compares file counts instead of `isAsMade` (`testAPageChangedIsContentMadeSince`); 2 the reading made with `.everyItem` for a course folder (`testABuiltSiteInsideIsNothingMadeSince`); 3 an unreadable reading answered `contentMadeSince` (`testAnUnreadableFolderInsideIsCannotTellNow`); 4 a folder gone answered `nothingMadeSince` (`testTheFolderGoneIsContentMadeSince`). Not run by the writer.

## Riding

- LOW 11-1 done: row 2 of `windows-app/notes/899-u4c-11-mustfail.json` now keeps its held paths in the test process's own environment (`getenv`/`setenv`/`unsetenv` on `PLANTOIR_MUSTFAIL_899_U4C_11_HELD`), never `UserDefaults.standard`; only its `replace` changed, and its `find` is still exactly once in `ReferenceImporter.swift` at this head (checked by script). No Swift changed for it.
- Sweep LOW 2 done: documentation 09's placement bullet now says the three reference doors plan the placement into the landing step (`landAsOneStep`) and only `CourseRestorer` (and `forgetRemoved`) still call the shelf on their own.
- Sweep LOW 3 done: documentation 09's readiness bullet now says the refusal still comes first, nothing is ever half made under the course's code since U4c-7, and the `course created` line is written after the landing.

## Set aside

- A course changed in the instant between the menu's look and the Undo: the swap refuses as changed since, the last resort ruling 2 leaves.
- A very large course read once per menu look: U7 decides when the menu asks; this function reads only when called.
- A made side the list no longer holds (pruned or damaged content store): judged by the listing alone, as the plan does, so Obsidian's own first open reads as content made since; nothing is lost (the safe direction).
- A list that cannot be read at all (`offer()` throws): no answers; `availability` already says `notReadable` and greys plain Undo.

## Parked

None.

## For U7

- Read `UndoMadeFolderCheck.answers(in:resolveRoot:)` for the step `availability(.backward)` offers; any `contentMadeSince` greys "Undo <action>". `cannotTellNow` is U7's to word or grey (the plan would refuse it as cannot tell now, keeping the list).

## For the director

- contracts/ touched (`shared-rules.json`): both gates, window D (with 8a).
- `origin/dev` was already in row 8a's head; re-fetched before the push (see the hand-back for any merge commit).
- The brief's test 7 ("contentMadeSince exactly when the plan refuses as changed since") cannot hold for the folder gone, where the plan finds the op already back and is ready with nothing to take out; the brief's own invariant ("never contentMadeSince where the plan would take it out") does hold, and test 7 checks that form: for a folder still there, content made since is exactly a refusal as changed since.

## Self-check

1. One invariant; files: the new `UndoMadeFolderCheck.swift`, its tests, the replay and one contract test, `shared-rules.json`, documentation 09, these notes, the two must-fail files. Yes.
2. Tests-first `86e9ef3e2` compiled and was seen red (lines above). Yes.
3. Own classes only, once green; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows in the JSON, every `find` unique, none run. Yes.
5. House style grep empty; MARK sections in both new types and the test class. Yes.
6. Switch off, nothing offered, no interim state, no link code (the plan's existing `placeLeavingTheFolder` is called, nothing new), no teacher-visible change. Yes.
7. New contract cases run in the Mac replay (`testMadeFolderChangedCases`); Windows reads none, nothing to hold. Yes.
8. Set aside filled. Yes.
9. Writes nothing (test 10); `git grep -n "UndoMadeFolderCheck" -- mac-app/QuartzTeachers` shows only its own file. Yes.
10. Test 7's agreement runs in every fixture test that has a step's plan (1 to 6 and 8). Yes.
11. The three riding items are done and named above. Yes.
