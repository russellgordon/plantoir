# #899 U4d-5b3: the links checklist is never a change to a course (Mac)

Base `origin/issue/899-u4d-5b2-a-preview-s-dates-are-in-its-step` (80a31f3d4), which already holds `origin/dev` (1a9a99139): no merge commit was needed. Brief: `vm-tools/briefs/2026-12-12-899-u4d-5b3-the-links-checklist-is-not-a-change-to-a-course.md`. Ruling carried: Q-P ("Yes, both. The links checklist is left out of a course's tree like the built site; the preview's dates and title quotes land in the preview's own step."), first half.

## For PROGRESS

- `UndoTreeListing.Rule.leavesOut(_:inside:)` (was `leavesOut(_:atTheTop:)`, one caller, the walk) now knows the folder it is in. In a course's own folder (`Rule.courseFolder`, a tree op at exactly `courses/<name>`) it leaves out, inside `.publish_state` at the top only, `section<N>.links-checklist.json` (N digits) and `.section<N>.links-checklist.json.<pid>.tmp` (pid digits). Names: `UndoTreeListing.publishStateName`, `linksChecklistNameStart` (`section`), `linksChecklistNameEnd` (`.links-checklist.json`); matcher `isTheLinksChecklistOrItsTemporary`.
- The walk lists `.publish_state` at a course's top only when its walk listed something (`Rule.listsOnlyWhenSomethingInsideIsListed`); the line is inserted at the folder's place in the `folders` array, so order is unchanged when it is listed.
- The swap (`UndoCheck.removeAFolderLeftOut`, and the take-out of a `createTree`) needed no change: taking a course out moves the whole folder, so what the listing passes over goes with it, as `.merged_output` does (test 4 green with no swap change). Redo makes the course from its listing, so neither `.publish_state` nor the checklist comes back. `isAsMade` needed no change.
- `scripts/make_undo_traces.py` → `listing_text` (the Python reference `test_make_undo_traces.py` checks every `listingCases` row against) gained the same rule; `undo-traces.json` is current (no regeneration).

## For documentation 12

- Windows' reader of a course's own folder (when `place` is built) leaves out, in `.publish_state` at the course's top only, a file named `section` + digits + `.links-checklist.json`, and one named `.` + that name + `.` + digits + `.tmp`; it lists `.publish_state` there only when something inside it is listed. Everything else is listed as before. Taking the folder out takes them with it; Redo does not put them back.
- Contract: `shared-rules.json` → `undo.listingCases` gains four cases (names in the ledger row), `listingCasesHow` one sentence. Ledger: a new `Owed(UndoListingCases, 899, V200, Reason899U4d, …)` holds all FOUR by exact name, with one clause added to `Reason899U4d`; names checked by script against the contract, byte for byte. Unbuilt; window F's PC run proves it.

## Runs

- Tests-first commit 89e165d56, seen RED (`.dd/run-red.log`), 3 of 5 failed: `testAChecklistWrittenByABuildIsNothingMadeSince` ("("…contentMadeSince") is not equal to ("…nothingMadeSince")"); `testTheFourContractCasesListAsTheMacReadsThem` ("listingCases 'a course's own folder: the links checklist a build writes in .publish_state at its top is never listed': the folder is not listed as it was made", and every case's listing); `testUndoTakesTheChecklistOutAndRedoDoesNotPutItBack` ("refused(…changedSince(firstPath: "courses/ICS3U", others: 0), clearedTheList: true)" is not equal to "undone(seq: 1…)"). Green at the commit, as designed: test 3 (the base lists everything) and test 5 (the names were declared in that commit so it compiles).
- How the listings were made (self-check 9): the contract cases were committed with empty `listing` and `listingSha`; after the code, one run of the class (`.dd/run-values.log`) printed the Mac replay's own `made.text` and `made.sha` for each case, which a script pasted into the contract. Cases (c) and (d) printed the same at the base and at the head.
- Head, one run (`.dd/run-all.log`): UndoLinksChecklistListingTests, UndoOpKindsTests, UndoMadeFolderCheckTests, UndoTakeInTreeTests, UndoJournalContractTests, ReferenceCreationTests, UndoWriterScanTests, plus UndoCourseListingTests (it judges `.merged_output`, the rule changed): 116 of 116 passed. `python3 scripts/test_make_undo_traces.py`: 38 OK; `make_undo_traces.py --check`: current.

## Must-fail lines

`windows-app/notes/899-u4d-5b3-mustfail.json`, 4 rows (the brief's four), every `find` unique at the head: 1 the checklist no longer left out; 2 the rule at every depth (case (c)); 3 the `.publish_state` line always added (case (a)); 4 the rule in every tree (case (d)). Not run by the writer.

## Set aside

- A teacher who opens `.publish_state` in the Finder and puts a file of their own there: it is listed, so Undo New Course greys, as for any file they add.
- An empty `.publish_state` folder at a course's top (a build that wrote a checklist and then removed it): not listed, so it is taken out with the course; nothing of the teacher's is in it.
- A temporary whose pid part is not digits, or a checklist for a section numbered with non-ASCII digits: listed; a teacher cannot reach it (the build writes `os.getpid()` and an int).

## Parked

None.

## For the director

- The brief says cases (c) and (d) pass on Windows as it is. They do not: Windows' `CheckListingCase` allows only `name, tree, listing, listingSha, why` (`OnlyKeys`), so any case carrying `place` fails there, which is why U4c held every `place` case, the passing-anyway ones included. All four are held (a comment on the row says why); leaving (c) and (d) unheld would turn the Windows suite red.
- `scripts/make_undo_traces.py` is outside the brief's file list but had to change: `test_make_undo_traces.py` (in the brief's run list) checks every listing case against its Python reference.

## Self-check

1. One invariant; files: `UndoOpKinds.swift`, the new test class, `shared-rules.json`, `make_undo_traces.py` (see above), doc 09, the ledger, notes. No scan entry changes (no writer put through the door).
2. Tests-first 89e165d56 compiles and was seen red (above).
3. Own classes only (plus UndoCourseListingTests), once green; no gate, no whole suite, no UI class.
4. Must-fail rows written, 4, each `find` unique; none run.
5. House style grep empty for added Swift lines; MARK sections in the new class; the touched `Rule` keeps its `Functions` section.
6. Switch off, nothing offered; no interim state; no link code; nothing a teacher sees changes.
7. Four new contract rows in the Mac replay (`UndoOpKindsTests` and the new class) and held by exact name under `Reason899U4d`, checked by script.
8. Set aside filled.
9. Every new `listing` and `listingSha` came from the Mac replay's output (Runs).
10. `.merged_output`'s cases unchanged byte for byte (`git diff` touches no line of them; UndoCourseListingTests green).
