# #899 Win-23: the links checklist a build writes is not a change to a course (Windows copy of U4d-5b3)

Writer: Opus, 2026-12-13, started 19:00, hard stop 20:20. Base: Win-22's head aaa720f57 (one stack). Branch `issue/899-wu4d-5b3-the-links-checklist-is-not-a-change`. Ruling carried: Q-P ("The links checklist is left out of a course's tree like the built site").

## Old path, kept or dropped (listed before code)

What a reading of a course's own folder (`UndoListingRule.CourseFolder`, place `courses/<name>`) listed at aaa720f57 (`UndoListingRules.LeavesOut` and `UndoTreeReading.Walk`):
1. `.DS_Store` passed over at every depth, every rule. KEPT.
2. `.merged_output` at the course's top (prefix "") passed over, never walked; deeper down listed. KEPT (same line, same test).
3. Every other folder listed and walked, every file hashed (or read when keeping contents), in enumeration order; the listing text sorts by UTF-8 bytes. KEPT.
4. A folder that cannot be listed, a file that cannot be read, a link: the reading is CannotRead / NotATree. KEPT (unchanged branches; the folder branch only gained the check below, after its walk).
5. `EveryItem` (every place not exactly `courses/<name>`) lists everything. KEPT.

New: in `.publish_state` at the top only (prefix `.publish_state`), `section` + ASCII digits + `.links-checklist.json` and `.` + that + `.` + ASCII digits + `.tmp` are passed over (`IsTheLinksChecklistOrItsTemporary`); that `.publish_state` is added at its place before its walk and taken back out when its walk listed nothing (`ListsOnlyWhenSomethingInsideIsListed`), so order is unchanged when it is listed.

## What landed

- `UndoOpKinds.cs`: `UndoListingRules.LeavesOut(rule, name, prefix)` knows the folder it is in; names `PublishStateName`, `LinksChecklistNameStart`, `LinksChecklistNameEnd`; the walk's folder branch. No reader changes: every reader goes through `ForPlace` (checked against the brief's list). No swap change: taking the course out moves the whole folder; Redo makes the course from its listing, so neither comes back (test 6).
- Contract replay (`UndoOpKindsContractTests.TreeAsListedAt`, the test's own reading of the case's tree): leaves out the checklist and an emptied `.publish_state`, by its own regular expression, apart from the reader's. Ledger: the `UndoListingCases` row (two cases) removed; both run unheld. The other two U4d-5b3 cases (deeper down; not a course's own folder) were already unheld and list everything.
- Bytes: nothing written changes. A listing's SHA changes only for a course holding the build's checklist (or an empty `.publish_state`) at its top: such a course's recorded listing no longer names them.
- Nothing reaches a teacher: no error slot, no sentence, no trail line changes.

## Rider (Win-21 review, tests only, own commit 9bef39a9d)

- LOW 1: `UndoFigureAddOnsStepTests.AnUnfinishedCopyThatCannotBeRemovedFailsOnlyThatAddOn` (a file held open with `FileShare.None` inside the unfinished copy): that add-on `couldNotWrite` with words, the other added alone in the one step. Must-fail row added to `vm-tools/guest/899-wu4d-9-mustfail.json` (a failed removal stops every add-on).
- LOW 2 SKIPPED (does not fit): Windows has one trigger (`ObsidianOpenRoute` → `ObsidianFigureAddOnsQueue.InstallAsync`), and the queue runs on the process's own list, which a test cannot read without a new seam; the maker is fixed inside `Install`, which tests 1 to 9 read. The review rated it optional.

## Runs (VM B; commit line checked after every sync)

- Tests first d504c9641 (`vm-tools/guest/899-wu4d-5b3-classes.ps1 Own`): `UndoLinksChecklistListingTests` 4 failed of 6 (the checklist and its temporary listed; the empty `.publish_state` listed; the answered case lists the checklist; Undo refused as changed since). Green there, as designed: tests 4 and 5 (today lists everything). The rider's class green (it pins today's behaviour).
- Head 474533b5a, `All` (14 classes: the brief's ten, `UndoMadeFolderCheckTests` and `UndoObsidianFirstOpenTests` (they name `UndoListingRules`), `NamedGapLedgerTests`, `UndoFigureAddOnsStepTests`): 891 passed, 0 failed.

## Win-17 rows 7 and 8 (director's rider)

`vm-tools/guest/899-wu4d-3-mustfail.json`, checked against 237bd26b9 (not in this stack): row 7's `old` held an em dash, which Windows PowerShell's `Get-Content` (no BOM) misreads, so NOT-FOUND; now ASCII only, once in the file. Row 8's mutation is real (moves keep insertion order in `MakeAsOps`), but its test was only `UndoActionTraceContractTests`; it now also runs `UndoUnitWordRenameStepTests.TheRenameIsOneStep`, which asserts Day 1's move at `ops[0]` and Day 2's at `ops[1]`. Not run.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-5b3-mustfail.json`, 4 rows, each `old` once at the head, each `new` read to compile: (1) the depth check dropped (a deeper checklist left out); (2) the temporary's digits check dropped; (3) an empty `.publish_state` listed; (4) the checklist itself no longer left out.

## Set aside

- A file of the teacher's own put in `.publish_state` at a course's top: listed, so Undo New Course is refused as changed since, as for any file they add (the Mac's same note).
- A checklist named with non-ASCII digits, or a temporary whose pid part is not digits: listed; the build writes an int and `os.getpid()`.

## Parked

None.

## Self-check

1. One invariant; files: `UndoOpKinds.cs`, the new test class, the contract replay's tree reading, the ledger, notes; the rider's test.
2. Tests-first d504c9641 compiles and was seen red in VM B (Runs).
3. Own classes only, VM B; no PC, no suite; no timed waits.
4. Must-fail rows 4 (+1 rider row), none run by me.
5. No teacher-facing words; `.merged_output` cases unchanged.
