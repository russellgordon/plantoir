# #899 Win-21: adding Obsidian's figure add-ons is ONE Undo step (Windows copy of U4d-9 with U4d-Q's second bullet)

Writer: Opus, 2026-12-13, started 18:40, hard stop 20:20. Base: Win-20's head a1a7c6f68 (one stack). Branch `issue/899-wu4d-9-the-figure-add-ons-pass-is-one-step`.

## Old path, kept or dropped (listed before code)

What `ObsidianFigureAddOns.Install` did on Windows, in order:
1. A linked `.obsidian` or `plugins` → `refusedLink` for every add-on. KEPT.
2. The carried copy re-hashed (`CarriedCopyMatches`) → `refusedCarriedCopy`. KEPT, now read ONCE (`ReadCarriedCopy`), and those bytes are what the step plans. `CarriedCopyMatches` (public) is unchanged.
3. Defaults copied onto disk (`CopyTree`) when `.obsidian` was absent. DROPPED (moved into the step): read into memory (`ReadFolder`; a defaults folder missing, unreadable, holding a link or anything not a file or folder, or with no `app.json` is `refusedSettingsNotSeeded`, nothing planned).
4. The `app.json` check → `refusedSettingsNotSeeded`. KEPT (on the defaults read in memory, or on disk when `.obsidian` is there).
5. The list read; anything but an array of strings → `refusedListUnreadable`. KEPT (the defaults' own list when they come first, as the old copy-then-read gave).
6. A leftover `<id>.plantoir-partial` removed. KEPT, outside the step.
7. Decide each add-on (`vaultCases`). KEPT, unchanged.
8. The list written (`WriteAtomically`), a failure making every add-on `couldNotWrite`. DROPPED (moved into the step).
9. Each add-on's writes (partial folder, copies, marker, rename, manifest last; Plantoir's unfinished copy removed in `Write`). DROPPED (moved into the step); the unfinished copy is now removed BEFORE the step (U4d-Q), only where `Decide` answers add (the marker, no readable manifest); a failed removal makes that add-on `couldNotWrite` with the error's words and the others go on.
10. Outcomes in pinned order. KEPT. No trail line is written by the pass (the callers write theirs from the outcomes, unchanged).

## What landed

- `ObsidianFigureAddOns.Install(…, undo, door)` (internal; the public one passes nulls): after the reads, ONE step `addFigureAddOns`, made by the sheet, `holds: "course"`, no section, course = the course folder's name: `.obsidian` absent → one `createTree` of `.obsidian` (defaults, list, `plugins/<id>/…`); `plugins` absent → one `createTree` of `plugins`; else one `createTree` per add-on; each add-on's folder its carried files as read, `.plantoir` (`MarkerText`) and `manifest.json` from the start; the list planned from the bytes read (`WriteBytes(…, plannedFrom:)`), or a new file (`UndoActionStep.WriteNewFile`, new: before "no file", never a second read). A pass that adds nothing makes no step. Any failure of `Make` → every add-on being added `couldNotWrite` with the door's words, nothing written.
- `AfterThePassHasRead` seam ([ThreadStatic], so a pass in another test class never meets it).
- Removed: `Write`, `WriteAtomically`, `CopyTree`. Writing calls left in the file: `Remove` (2; the two leftover removals). `UndoWriterScanTests`: 13 → 2, `notAStep`.
- Ledger (by script): `"addFigureAddOns"`, the `ObsidianVaultCases` row and `action-259` to `action-264` removed; `Converted` gains `addFigureAddOns`, with `LayTheFigureAddOnsCourse` (the mac's `recordTheFigureAddOnsActions`) and its `Run` branch.
- Bytes: none changed (`ListText`, `MarkerText` as today).

## Runs (VM B; commit line checked after every sync)

- Tests first 6746e12d7: `UndoFigureAddOnsStepTests` 10 failed of 12, as expected. Green there: `ACarriedFileThatFailsItsPinPlansNothing` and `AFolderWithoutTheMarkerIsNeverRemoved` (today's behaviour, kept; guards for must-fail rows 3 and 4).
- Head 4b60c8f40: 11 classes (`vm-tools/guest/899-wu4d-9-classes.ps1 All`: the own class, `ObsidianFigureAddOnsTests` with the vault case no longer held, `ObsidianOpenRouteTests`, `ObsidianNeverClosedUnaskedTests`, `ObsidianRouteSourceTests`, `UndoActionStepsOnWindowsTests`, `UndoActionTraceContractTests`, `UndoTakeInTreeTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests`, `NamedGapLedgerTests`), 592 passed, 0 failed.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-9-mustfail.json`, 6 rows, each `old` found once at head: (1) the defaults copied to disk before the step; (2) the list written before the step; (3) the carried copy read a second time after the pass has read; (4) the unfinished copy's marker check dropped (`Decide`); (5) a refused step's words dropped; (6) a pass that adds nothing plans every add-on again.

## Set aside

- Bundled defaults that hold an EMPTY folder: today's `CopyTree` copied files only, so an empty folder was not made; the step makes it. Reached only by a changed app bundle; none today.
- Bundled defaults carrying their own `plugins/<id>` or list: planned inside the one tree as read (today's copy did the same). Reached only by a changed bundle.
- A course folder outside `courses\` (tests, a hand-moved folder): no working folder, so the step is written plainly in shadow and refused in live, as every step is.

## Parked

None.

## Rider

Win-19's must-fail row 7 (`vm-tools/guest/899-wu4d-P2-mustfail.json`): its `old` now includes the `else if` branch Win-20 kept, so the mutation adds a final `else` and compiles; `old` once at a1a7c6f68 and at Win-19's head. vm-tools ece34a3. Not run.

## Self-check

1. One invariant; files: `ObsidianFigureAddOns.cs`, `UndoActionStep.cs` (`WriteNewFile`), the new test class, the replay's `Converted`/lay/run, the ledger, the scan entry.
2. Tests-first commit 6746e12d7 compiles and was seen red in VM B.
3. Own classes only, in VM B; no PC, no suite; no timed waits added (the seam runs in the pass; `Retrying` is today's, unchanged).
4. Must-fail rows in the JSON (6), every `old` once at head; none run by me.
5. `grep` for `File.`/`Directory.` writes in `ObsidianFigureAddOns.cs`: only `Remove` (the two leftover removals).
