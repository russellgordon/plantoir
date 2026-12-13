# Win-14: one check says whether Undo of a made folder would remove content made since (#899, Windows copy of U4c-8)

Branch `issue/899-wu4c-8-made-folder-changed-check`, a stack on Win-13's head `ae3a90fe1`. Tests first `e632d8a40` (stub: cannot tell now, no answers), code `81accb682`, Win-12 review LOW 1 (tests only) `a24235930`. Started 16:30, hard stop 17:40.

## For PROGRESS

On Windows, one check now says, for the step Undo would take next, whether taking out a folder it made (New Course, Install Example Course, Add folder: any `createTree`) would remove content made since: nothing made since, content made since, or cannot tell now. The Edit menu (W11b, held on u7-13 and u7-14) will read it to grey Undo. Nothing calls it; switch off; nothing a teacher sees changed; no word changed.

## The function and the reader

`Plantoir.Core/Undo/UndoMadeFolderCheck.cs`, step for step as the mac's notes ("For documentation 12"):

- `Decide(made listing, made bytes, reading now, folder path, rule)`: `CannotRead` is `CannotTellNow`; a tree is `NothingMadeSince` exactly when Win-13's `UndoAsMade.IsAsMade` says so, else `ContentMadeSince`; nothing there or a file there is `ContentMadeSince`.
- `Answers(journal, rootOf)`: the offer read WITHOUT the list's lock (`journal.Offer(journal.Read())`; `Read` cuts no torn line and writes nothing); for each `createTree` op of the Undo step, in order, with a path and a listing hash: working folder not resolved (`UndoRecovery.RootOf`, the door's own) `CannotTellNow`; a place on the op's path leading out (`UndoPlaces.FirstPlaceLeadingOut`, the plan's own first check, reused) `ContentMadeSince`; the folder read by the rule its path gives (`UndoListingRules.ForPlace`); the made side loaded as the plan does (`journal.Blob` for the listing, hash-checked; `UndoAsMade.MadeSettingsBytes` for the settings files); when the list no longer holds the listing, judged by the listing hash alone. No step to undo, or no `createTree`: no answers. A list that cannot be read: no answers.

## Agreement with the plan (the brief's test 7, in the mac's form)

Every fixture test ends by taking the Undo itself (`AssertTheUndoAgrees`): `NothingMadeSince` exactly where the Undo takes the folder out; `ContentMadeSince` never where it does, never where it cannot tell, and, for a folder or file still at the place, exactly a refusal as changed since (a folder gone: the plan finds the op already back and takes nothing out, as the mac's notes say); `CannotTellNow` where it refuses as cannot tell now.

## Contract replay

`UndoOpKindsContractTests.EveryMadeFolderChangedCase` replays `undo.madeFolderChangedCases` (12 cases; made tree `undo.asMadeCasesTree`; `changed`, then `placeNow`; `Decide`). No case held, no ledger row.

## Win-12 review LOW 1 (rider, director's message)

`UndoNewCourseStepTests.AStoppedRunLeavesNothing` and `AStoppedExampleRunLeavesNothing` (the mac's `testAStoppedRunLeavesNothing`): a stand-in setup that treats Control-C as input and exits 0 after the stop, so the run ends succeeded AND stopped; nothing lands, no staged folder, no step, no lease, no created line. The test asserts the run was stopped and exited 0, so it cannot pass vacuously. Must-fail rows 5 and 6 drop `!stopped` in each door.

## Must-fail rows

`vm-tools/guest/899-wu4c-8-mustfail.json`, 6 rows, each `old` found exactly once at `a24235930` (checked by script): (1) file counts compared instead of `IsAsMade`; (2) every-item reading for a course folder; (3) an unreadable reading answered `ContentMadeSince`; (4) a folder gone answered `NothingMadeSince`; (5, 6) Win-12 LOW 1, `!stopped` dropped in New Course and in Install Example Course. Not run by the writer.

## Runs

All in VM B, never the PC, never the suite; filter `vm-tools/guest/899-wu4c-8-classes.ps1` (Win-13's set plus `UndoMadeFolderCheckTests` and `UndoNewCourseStepTests`).

- Red at `e632d8a40`: `UndoMadeFolderCheckTests` 14 of 18 failed, for the reason meant (no answers, or the stub's cannot tell now). The four that pass assert what a do-nothing stub also does (no step to undo, no made folder, writes nothing, nothing calls it).
- Green at `81accb682`: `UndoMadeFolderCheckTests` 18 of 18.
- At `a24235930`: `UndoNewCourseStepTests` 18 of 18 (the two new tests pass as the code stands).
- All (own classes plus every source-scan class) at `a24235930`: 1711 of 1712; the one failure `ToolchainReadinessTests.ACopyWaitsForAnEarlierCopyByAnotherProgram`, unrelated (no Undo code), passed alone at the same head (56 of 56).

## Self-check

One invariant; the new file, its tests, the replay, the rider's two tests, these notes, the rows and class files. Tests first seen red. Own classes only. The reader writes nothing (`TheCheckWritesNothing`: the list's and the course's files byte for byte the same after two calls; `TheReaderWritesNothingAndNothingCallsIt`: no writer or lock named in its file, no caller in `Plantoir` or `Plantoir.Core`). Switch off, nothing offered, no link code, no teacher-visible change.

`origin/dev` NOT merged in: the merge was refused by this session's permission check, and the writer's prompt said not to merge other branches. The director merges it.

## Set aside (the mac's four; not built)

- A course changed in the instant between the menu's look and the Undo: the swap refuses as changed since, the last resort ruling 2 leaves.
- A very large course read once per menu look: W11b decides when the menu asks; this reads only when called.
- A made side the list no longer holds: judged by the listing alone, as the plan does, so Obsidian's own first open reads as content made since; nothing lost.
- A list that cannot be read (or a content file that cannot be read): no answers; the door already greys plain Undo.

## Parked

None.
