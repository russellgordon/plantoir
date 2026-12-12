# #899 U4d-5g: one long page never holds back the rest (Mac fix round, review of 5f and 10a, LOW 1 and LOW 2)

Built on `origin/issue/899-u4d-10a-a-site-health-repair-is-one-step` (39cee0c18). Review: `vm-tools/briefs/2026-12-12-899-u4d-5f-10a-review.md`.

## For PROGRESS

- LOW 2 fixed: `build_site.preflight_changes_line` moves every page entry that could not fit the line even alone to the end of the list (`_pages_that_fit_first`) before `machine_line.listed`, so such a page (a long CR LF `index.md`) is only counted in `count`/`more` and the pages after it are carried. No new contract key or mechanism: `listed` already keeps the first entries that fit.
- LOW 1 NOT built: it needs a new key (see "For the director").

## For documentation 12

- Nothing for Windows' reader: the line's shape is unchanged. When Windows copies the preflight report it must list a page whose entry alone exceeds the cap after the others (Python does this; Windows never builds the line itself, it only reads it).
- Contract: `file-formats.json` → `buildKeepsHidden.rule`, one clause added (text only, no key): a page whose entry could not fit even alone is listed last and only counted. No Windows test reads that sentence; no ledger row.
- No Windows file changed besides this note and the must-fail JSON.

## Runs

- Tests-first commit cb16bd5b8, seen RED (`python3 -m unittest test_build_site_preflight_report`, 14 tests, 2 failures):
  - `test_a_page_too_long_to_carry_never_holds_back_the_pages_after_it`: `AssertionError: Lists differ: [] != ['section1/B/index.md', 'section1/C/index.md', 'section1/D/index.md']`
  - `test_an_entry_that_alone_cannot_fit_goes_to_the_end_of_the_list`: `AssertionError: Lists differ: [] != [{'path': 'Folder 1/index.md', 'readSha': [409 chars]te'}]`
- Fix b5c5f902f. Head, Python (unittest, scripts/): `test_build_site_preflight_report` (14), `test_machine_line_length`, `test_preflight_exclusions`, `test_sidebar_hiding`, `test_backup_leaves_plantoir_addons`, `test_fetch_obsidian_addons`, `test_katex_assets`, `test_make_undo_traces`: all OK.
- Head, Swift, once through `xlock.sh`: `UndoPreviewFoundFoldersStepTests`, `UndoActionStepsTests`, `UndoWriterScanTests`, `FileFormatsContractTests`, `MachineLineLengthReaderTests`, `ObsidianFigureAddOnsTests`, `UndoFigureAddOnsStepTests`: 105 of 105 passed.
- `contracts/undo-traces.json`: not regenerated, unchanged; no trace changed (`test_make_undo_traces` OK).

## Must-fail lines

`windows-app/notes/899-u4d-5g-mustfail.json`, 2 rows (Python), every `find` exactly once at head (checked by script). Not run.

## Set aside

- Making a long CR LF page itself land (not only not block others) needs Python's newline rule in Swift too. Reached by an `index.md` saved with Windows line endings in a course on the Mac. Never handled: that one page keeps a stale or missing folder note in Obsidian (never published).

## Parked

None.

## For U7

None.

## For the director

- LOW 1 (carry the note once): not built, because it needs a new contract key and a new reader rule. The inserts are not one fixed string (an added note and a removed note differ, and the text around the block depends on the page's front matter), so carrying each distinct text once needs either a top-level `inserts` list with a per-page `insertIndex`, or a rule that a page entry with no `insert` reuses an earlier one. Either changes `buildKeepsHidden.rule`'s pages shape, `_report_sentinel_note`/`preflight_changes_line`, `PreviewSettingsStep.report(in:)` and `UndoPreviewFoundFoldersStepTests`, and the Windows reader when it copies. The app side would still be a splice applied to the bytes it compared. With it about 25 pages fit, against about 8 now. The review leans to accepting it as it is.
- Contracts touched: `file-formats.json` (one clause, text only). Both gates, window per ORDER.

## Self-check

1. One invariant (an entry that cannot fit never holds back the rest); nothing else changed except notes, documentation 09 and the contract sentence.
2. Tests-first commit cb16bd5b8 seen red (lines above).
3. 5f classes and Python files once at head; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run.
5. No Swift changed; no `lambda`/`map(` in added Python.
6. Switch off; nothing offered; no new sentence; no link code; nothing teacher-visible beyond notes landing sooner.
7. No new contract row; no trace changed.
8. Set aside filled.
