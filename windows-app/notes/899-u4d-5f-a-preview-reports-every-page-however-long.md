# #899 U4d-5f: a preview reports every page however long (Mac fix round for rows 4, 5 and 9)

Built on `origin/issue/899-u4d-9-the-figure-add-ons-install-is-one-step` (063387421). Review: `vm-tools/briefs/2026-12-12-899-u4d-5-9-review.md`.

## For PROGRESS

- MEDIUM 1 fixed: each page in `PLANTOIR_PREFLIGHT_CHANGES:` is now a splice of the bytes read (`from`, `remove`, `insert`), not the page's whole text, so a long folder page no longer drops itself and every page after it. Note rule stays in Python (`build_site._splice_between`); the app applies the splice to the bytes it compared (`PreviewSettingsStep.Page.spliced(into:)`), and a splice that does not fit lands nothing at all (no new sentence).
- LOWs 1 to 7 of the review done (see "For the director").

## For documentation 12

What Windows must do when it copies U4d-5 (it has no reader yet; it never passes the flag):

- The line's page entries are `{"path": "<…/index.md inside the course>", "readSha": "<SHA-256 hex of the bytes read>", "from": <UTF-8 byte offset>, "remove": <byte count>, "insert": "<text>"}`. There is no `text` key any more (the U4d-5 notes' shape is replaced by this one).
- To land a page: read its bytes once, compare SHA-256 with `readSha`, then planned bytes = `read[0..from) + UTF-8(insert) + read[from+remove..)`. If `from < 0`, `remove < 0`, `from > read.Length` or `from + remove > read.Length`, or `from`/`remove` is not a whole number, land NOTHING (no step, no file written), exactly as for a `readSha` mismatch. Plan the page's write from `read`, never from a second read.
- `from` and `remove` are bytes, not UTF-16 units: an accented title before the note makes them differ (`test_an_accented_page_name_in_both_spellings_is_spliced_in_bytes`).
- Contract keys changed: `file-formats.json` → `buildKeepsHidden.rule` (the `pages` shape); `shared-rules.json` → `obsidianAddOnsForFigures.sidecar.why` and `vaultCases.note` (reworded, no case changed). No Windows test reads those sentences. `contracts/README.md` names `listsReadByAStep` and `listsReadByAStepRule`.
- Windows files edited, UNBUILT (edited by reading neighbours; window F's PC run proves them): `ObsidianFigureAddOnsTests.cs` gains `EveryHeldVaultCaseIsStillInTheContract` (`NamedGapLedger.StillNamed(ObsidianVaultCases, …)`, copied from `UndoActionTraceContractTests.EveryHeldActionTraceIsStillInTheContract`); `NamedGapLedger.cs` `Reason899U4d` gains the clause for `previewFoundFolders` (U4d-5).

## Runs

- Tests-first commit d04987776, seen RED:
  - Python (`python3 -m unittest test_build_site_preflight_report`, 12 tests): 3 failures, 1 error, the review's measurement reproduced: `AssertionError: 'more' unexpectedly found in {'pages': [], 'count': 2, 'more': 2} : a page was left out of the line` (`test_a_long_page_and_a_short_page_both_reach_the_app`); `{'pages': [], 'count': 1, 'more': 1}` (`test_a_note_taken_out_is_a_splice_that_removes_it`); `Lists differ: ['path', 'readSha', 'text'] != ['from', 'insert', 'path', 'readSha', 'remove']` (`test_folder_notes_are_reported_and_no_page_is_written`); `KeyError: 'from'` (`test_an_accented_page_name_in_both_spellings_is_spliced_in_bytes`).
  - Swift (`UndoPreviewFoundFoldersStepTests`, 16 tests): 11 failed, among them `testALongPageAndAShortPageLandInOneStep`, `testManyPagesLandInOneStep`, `testAnAccentedPageNameLandsInBothSpellings`, `testASpliceInTheMiddleReplacesOnlyItsBytes`, `testASpliceThatDoesNotFitTheBytesReadMakesNoStepAndWritesNothing`: `XCTUnwrap failed: expected non-nil value of type "Report" - PLANTOIR_PREFLIGHT_CHANGES: {"pages":[{"from":…` (the old reader refuses a splice).
- Head, Python (unittest): `test_build_site_preflight_report`, `test_machine_line_length`, `test_preflight_exclusions`, `test_sidebar_hiding`, `test_backup_leaves_plantoir_addons`, `test_fetch_obsidian_addons`, `test_katex_assets`, `test_make_undo_traces` all OK. A 20,000-pair random check of `_splice_between` (accents, combining marks, CJK, emoji) reconstructs every pair.
- Head, Swift: `UndoPreviewFoundFoldersStepTests`, `UndoActionStepsTests`, `UndoWriterScanTests`, `FileFormatsContractTests`, `MachineLineLengthReaderTests`, `ObsidianFigureAddOnsTests`, `UndoFigureAddOnsStepTests`: 105 of 105 passed, once. `undo-action-steps.json` unchanged by the recording.
- `contracts/undo-traces.json`: not regenerated, unchanged (`test_make_undo_traces.py` OK; no trace changed).

## Must-fail lines

`windows-app/notes/899-u4d-5f-mustfail.json`, 4 rows (2 Python, 2 Swift), every `find` exactly once at head (checked by script). Not run.

## Set aside

- A page with CR LF line endings on the Mac: the writing preflight rewrote the whole page with LF, so its splice is the whole page and it can still be too long for the line. Reached by an `index.md` saved with Windows line endings in a course on the Mac. It stays out of the line as before this fix (reported again each preview, never landed).

## Parked

- **Q-5f (for the director; measured, not built).** One splice that adds the excluded-folder note costs about 470 characters of the line (path of about 40 characters, SHA, offsets, the 303-character note). Under the 4,000-character cap about 8 pages fit one line beside the settings. With more folder notes at once, the line carries the first that fit (`count`, `more`); the next preview finds those settled and reports the next ones, so every page lands, but over several previews, each its own Undo step. `machineLineLength` allows only one line per marker with `count`/`more`, no continuation lines, so I did not invent one. Options: accept this (recommended: nine or more excluded folders changing at one preview is rare); or a contract mechanism for continuation lines (both apps' readers change).

## For U7

None.

## For the director

- LOW 1: `test_machine_line_length.py` asserts `listsReadByAStep == {PREFLIGHT_CHANGES_MARKER: "pages"}`; README lists both keys and the test.
- LOW 2: `UndoWriterScanTests` `ScriptRunner.swift` entry now says the preflight writes nothing and names the build's remaining writes (dates, title quotes, links checklist; Q-P, row 5b).
- LOW 3: `Reason899U4d` clause for `previewFoundFolders` (Windows, unbuilt).
- LOW 4: `MemberChange.absentBefore` removed (a matching `readSha` already proves `before`; comment says so).
- LOW 5: `sidecar.why` and `vaultCases.note` reworded true of both apps, naming Windows' held case.
- LOW 6: `EveryHeldVaultCaseIsStillInTheContract` (Windows, unbuilt).
- LOW 7: the `Result` doc comment moved back above `Result`.
- Contracts touched: `file-formats.json`, `shared-rules.json` (text only), `README.md`. Both gates, window F.

## Self-check

1. One invariant (every page reaches the app) plus the review's LOWs as ordered; nothing else changed.
2. Tests-first commit d04987776 compiles and was seen red (lines above).
3. Own classes only, through `xlock.sh`; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run.
5. House style: no `map`/`filter`/`reduce`/`$0`/`DispatchQueue` in added Swift; MARK sections on the types touched.
6. Switch off; nothing offered; no new sentence; no link code; nothing teacher-visible beyond pages now landing.
7. No new contract row; no trace changed.
8. Set aside filled.
