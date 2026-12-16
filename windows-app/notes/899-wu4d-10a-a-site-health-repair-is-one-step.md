# #899 Win-22: one press of a Site Health repair is ONE Undo step (Windows copy of U4d-10a)

Writer: Opus, 2026-12-13, started 18:51, hard stop 20:16. Base: Win-21's head 76784ca9e (one stack). Branch `issue/899-wu4d-10a-a-site-health-repair-is-one-step`.

## Old path, kept or dropped (listed before code)

What a press did on Windows (`SiteHealthRepair.OutcomeOfRepairing` → `Repair`), in order:
1. A course kept for reference → null, nothing attempted. KEPT (in `OutcomeOfRepairing`, as today; `Repair` itself never checked).
2. Only repairable findings (`CanRepair`), in the order given, one result per finding. KEPT.
3. `mediaFolderMissing`: a folder at `Media` → `AlreadyFine`; a file → `Failed`; else `Directory.CreateDirectory` → `Restored`, then the `folderProblemRepaired` line "<code> · put the Media folder back". CHECKS KEPT; the write DROPPED (moved into the step); the line moved after the step.
4. `sectionIndexMissing` N: N not in `section_numbers` → `Failed`; a folder at `sectionN/index.md` → `folderProblemNotRepaired` line now + `Refused` (KEPT, written at decision time as today); a file there → `AlreadyFine`; else `CreateDirectory(sectionN)` (a FILE at `sectionN` threw → `Failed`, KEPT as an explicit check) and `File.WriteAllText` → `Restored`, then "put the front page back" (course, section). The writes DROPPED (moved into the step); the line moved after the step.
5. Any IO/permission/argument exception in a repair → `Failed`. KEPT for the reads.
6. The sheet's sentences (`OutcomeOfRepairing`: put back, could not, `WhatCouldNotBePutBack`, the folder-in-the-way sentence, not-on-the-site-yet). KEPT, unchanged: a refused step arrives as `Failed`.

New, as the Mac's decision order: a second finding for a front page or Media this press already planned → `AlreadyFine`.

## What landed

- `Repair(findings, course, undo, door)` (internal; the public one passes nulls): decide every finding, reading only; then ONE step `repairSiteHealth`, made by the sheet, `holds: "course"`, course = the code, section = the front page's when that is the only repair, else none: Media a `createTree` of an empty folder; a front page `WriteNewFile` (before "no file"); a missing `sectionN` one `createTree` holding only `index.md`. Nothing planned → no step. `Make` throws → every planned finding `Failed`, nothing written. The repaired lines after the step, in finding order, only when it landed.
- `RestoreMedia` / `RestoreIndex`: each one repair as one step (through `Repair`). `OutcomeOfRepairing` gains an internal overload with the list and door.
- `AfterThePressHasDecided` seam ([ThreadStatic]).
- Bytes: the front page is `---\ntitle: <FrontmatterTitle(course_name)>\n---\n`, UTF-8 no BOM, as `File.WriteAllText` wrote it; pinned by tests 1 and 2.
- No `File.`/`Directory.` write left in `SiteHealthRepair.cs` (grep empty); `UndoWriterScanTests` entry removed.
- Ledger: `"repairSiteHealth"` and `action-265` to `action-270` removed (each `old` once, by script); `Converted` gains `repairSiteHealth` with its `Run` branch (default lay: ICS3U, section 1's front page absent, no Media).

## Runs (VM B; commit line checked after every sync)

- Tests first e033b5e7e (b81810929 plus a missing `using`; b81810929 itself does not compile): `UndoSiteHealthRepairStepTests` 8 failed of 10. Green there: `WhatIsFineOrUnlistedOrInTheWayPlansNothing`, `ACourseKeptForReferencePlansNothing` (today's behaviour, kept).
- Head 5237ac434: 10 classes (`vm-tools/guest/899-wu4d-10a-classes.ps1 All`), 583 passed, 0 failed; own class 10 of 10.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-10a-mustfail.json`, 5 rows, each `old` once at head, each `new` read to compile: (1) Media made on disk before the step; (2) the front page written before the step; (3) a repaired line before the step; (4) the section set with two repairs; (5) a refused step read as repaired.

## Set aside

- A file appearing at one planned place between the decision and the step: every repair of that press fails where before one could succeed. Reached only by a save in that instant; pressing again repairs the rest.
- An empty folder made at Media's place in that instant: the door lands the empty tree onto it (the Mac's same note). The result is what the teacher wanted.

## Parked

None.

## Self-check

1. One invariant; files: `SiteHealthRepair.cs`, the new test class, the replay's `Converted`/`Run`, the ledger, the scan entry.
2. Tests-first e033b5e7e compiles and was seen red in VM B.
3. Own classes only, VM B; no PC, no suite; no timed waits.
4. Must-fail rows 5, none run by me.
5. Every outcome sentence today's; `SiteHealthRepairTests` and `SiteHealthContractTests` green.
