# #899 U4d-4: a preview build reports its settings changes and writes none

Branch `issue/899-u4d-4-a-preview-build-reports-its-settings-changes-and-writes-none`, built on `origin/issue/899-u4d-3-the-unit-word-rename-is-one-step` (0368303a2, the top of the window E stack) as the director asked, not on `origin/dev` alone; `origin/dev` holds nothing the branch lacks (checked: `git rev-list HEAD..origin/dev` is 0), so no merge commit was needed.

## Review fixes that ride first (the rows 1b to 3 review)

- **MEDIUM 1** (351c0d8a9): `action-235` to `action-240` (Add Section's traces) added to the `Reason899U4d` `UndoActionTraces` row in `windows-app/Plantoir.Tests/NamedGapLedger.cs`, its comment corrected, and row 2's notes corrected (the "NOT held" reasoning was wrong: the replay stops by name at `members` or `trees` for any step whose Windows action is not converted, `UndoActionTraceContractTests.WhatThisReplayDoesNotMake`). Row 1's notes say nothing of 235 to 240, so they needed no change. **Unbuilt**: Windows cannot be built here. Checked by reading what the ledger demands: `UndoActionTraceContractTests` calls `NamedGapLedger.StillNamed`, so every held name must be a trace in the contract (235 to 240 are); each name appears once in the file (grep: one line holds them); the row lists them in the order the contract does, ahead of 241.
- **LOW 2** (f0b4268fb): `UndoUnitWordRenameStepTests.testARenameKilledBeforeEachOfItsSwapsIsWholeAfterRecovery` kills the rename before each swap and before applied, recovers with the process gone, and checks the course is whole (exactly before, pages and settings by value, or exactly a finished rename) with no staged file; the kill before applied must come out finished. 10 of 10 green.
- **LOW 3** (95076fa48): row 6 of `899-u4d-3-mustfail.json`: `namedPath`'s file-move branch skipped (`&& false`), so `UnitWordRenamerTests.testAChangeOfCapitalisationAloneIsCarriedOut` must fail. Its `find` occurs once at head; not run here.
- LOW 1 and LOW 4 are not this row's.

## For PROGRESS

Row 4 (Python only): `build_site.py --report-preflight-changes`, passed through by `preview.sh`. Under the flag the preflight writes nothing inside the course (not `course_config.json`, not `course_config.backup.json`, not an `index.md` excluded-folder note), builds with exactly the settings its write would have left, and prints one `PLANTOIR-PREFLIGHT-CHANGES <json>` line. No change, no line. Without the flag every run is as before.

## For documentation 12

Windows needs nothing for this row: `preview.ps1` never passes the flag, and without it `build_site.py` behaves exactly as before (tests 2 and the unflagged notes test prove the bytes). Row 5's Windows copy will need to pass the flag and make the step. The shape, for that copy:

- One line on stdout, after preflight and before the long build: `PLANTOIR-PREFLIGHT-CHANGES ` then `json.dumps(report, sort_keys=True, separators=(",", ":"), ensure_ascii=False)`.
- `{"config": {"readSha": "<sha256 hex of the settings bytes read>", "members": {"<key>": {"before": <value>, "after": <value>}}}, "pages": [{"path": "<index.md inside the course, / separators>", "readSha": "<sha256 hex of the bytes read>", "text": "<full text it would write>"}]}`.
- Members are only those preflight writes: `shared_folders`, `shared_files`, `per_section_folders`, `per_section_files`, `expandable`. A member the file did not have is `{"absentBefore": true, "after": ...}` with no `before`, never `null`: these members are lists, but a hand-edited file may hold a real `null`, and `null` must not be read as "absent". When preflight writes at all it writes all four lists, so a list the file lacked is reported `absentBefore` even when it is empty.
- `config` absent when the settings would not change; `pages` absent when no note would change.
- A page's `text` is computed from the page read as UTF-8 with universal newlines (`\r\n` and `\r` become `\n`), exactly as `Path.read_text` read it before; writing it back as UTF-8 bytes gives what an unflagged run writes on a Mac.
- Contract keys changed (text only, no new key): `file-formats.json` → `buildKeepsHidden.rule` and `course-management.json`'s case "a shared folder added since the backup: the same" (`why`), one sentence each naming the flag, the line and its shape. No Windows test reads either sentence; no ledger row is needed.

## Runs

- Tests first (3f5d47163, then f8292af6c, which only shortens two failure messages; the same red): `python3 -m unittest test_build_site_preflight_report` from `scripts/`: 8 run, 5 errors (`TypeError: preflight_the_build_settings() got an unexpected keyword argument 'report_changes'`) and 2 failures (`AssertionError: False is not true : preview.sh's argument loop does not take the flag`; `... build_site.py's arguments do not take the flag`); the unflagged notes test passed, as it should (today's behaviour).
- pytest is not installed on this Mac (neither Homebrew's Python 3.14 nor Xcode's), so the files were run with `python3 -m unittest` / `python3 <file>.py`; they are unittest files and pytest would run them the same.
- At head: `test_build_site_preflight_report` 8 OK, `test_preflight_exclusions` 8 OK, `test_build_reads_settings_once` 9 OK. Every other `scripts/test_*.py` that reads the changed lines as text or calls the changed functions: `test_build_started_marker` 6 OK, `test_coverage_maps` 24 OK, `test_overall_backlinks` 5 OK, `test_phet` 41 OK, `test_port_blocks` 92 OK, `test_published_pages_record` 13 OK, `test_share_plan` 56 OK, `test_stop_preview` 35 OK (5 skipped), `test_stop_quietly` 9 OK, `test_swift_launcher_marker` 10 OK, `test_two_previews_one_address` 16 OK (1 skipped); `test_sidebar_hiding` 9 OK and `test_course_code_rule` 12 OK (they read the two contract files); `test_make_undo_traces` 38 OK. Exit 77 (not run, python-frontmatter not on this Mac's Python; `verify.sh` runs them in the image): `test_coverage_tab`, `test_dates_follow_the_class`, `test_front_page_title_repair`, `test_links_checklist`, `test_page_sources`, `test_unreadable_page_settings`.
- `test_build_reads_settings_once.test_the_build_opens_the_settings_file_in_one_place` pins the build's lines that name `config_file`; its allowed preflight line now carries `report_changes=report_preflight_changes` (the call is kept on one line for it).
- Mac (review LOW 2 only): `UndoUnitWordRenameStepTests` 10 of 10 through `xlock.sh`.
- `contracts/undo-traces.json` was not touched (`make_undo_traces.py` not needed: no undo row changed).

## Must-fail lines

`windows-app/notes/899-u4d-4-mustfail.json`, 3 rows, all in `scripts/build_site.py`, class `scripts/test_build_site_preflight_report.py` (run with `cd scripts && python3 -m unittest test_build_site_preflight_report`): 1, the flag ignored by the compare-and-swap's write (`test_a_found_folder_is_reported_and_nothing_is_written`); 2, the writing note functions called instead of their twins (`test_folder_notes_are_reported_and_no_page_is_written`); 3, the report built from the settings read rather than computed (`test_the_line_is_one_line_of_json_naming_the_settings_the_build_uses`). Every `find` occurs exactly once at head (checked by script); none run by me. Plus row 6 of `899-u4d-3-mustfail.json` (review LOW 3).

## For the director

**Inventory: every other write a preview build makes inside `courses/<CODE>/`, apart from `.merged_output`** (grep of `build_site.py` and `preview.sh` for `write_text`, `write_bytes`, `open(…, "w")`, `os.replace`, `shutil`, `mkdir`, `unlink`; each traced to its path). There ARE some, so U4c-8's check could read a course as changed since after a bare preview; yours to rule, nothing built:

1. **The date pass writes a class's date into the teacher's own page** (`_write_date_into_the_teachers_page`, from `_date_pages_from_their_classes(…, write_back=not frozen_course)`, about line 11341; "dates follow the class"). A teacher page, rewritten in place through `_replace_the_page_safely` (its front matter's `created` or the section's date key). When: any build of a course not kept for reference that gives a class page a date its own page lacks.
2. **The front page's title is quoted in the teacher's `section<N>/index.md`** (`_quote_the_front_page_title`, #584, called at about 5027). A teacher page. When: a build meets a section front page whose title Plantoir once wrote unquoted and that reads wrong; not for a course kept for reference.
3. **The links checklist file** `courses/<CODE>/.publish_state/section<N>.links-checklist.json` (`_links_checklist_path`, written by `_write_json_atomically` or removed, about 3925 to 3939, #379). Hidden state. When: every build of a section whose broken-link finding has hidden pages to offer (written), or none (removed if present).
4. (This row's own: `course_config.json`, its backup, and the `index.md` notes; now reportable.)

Not inside the course: the preview address claims (temporary folder), the course's dating lock (in `.merged_output` or the temporary folder), the Swift block jobs and cache (in the builder, per `preview.sh` about 3826), the work leases (`courses/.internal/activity/`, outside the course folder).

## Set aside

- A teacher edits `course_config.json` during a flagged build: the report's read SHA no longer matches, so row 5's step will refuse to plan and the next preview reports again. How: Save in Course Settings during a preview build. If never handled: one preview's found folder waits for the next preview.
- A course with hundreds of excluded folders: the report line carries every page's full text and is long. How: excluding many folders, each with an `index.md`. If never handled: one long console line; nothing wrong.
- An `index.md` that is not UTF-8: reported nowhere (skipped with the same "Could not read" line the writing version prints), as the writing version skipped it. How: a page saved in another encoding. If never handled: no note on that page, as today.
- A page with `\r\n` line endings: the reported text has `\n` endings, as the writing version on a Mac writes. How: a page made on Windows. If never handled: row 5 writes `\n` endings, as a Mac build does today.

## Parked

None.

## Self-check

1. One invariant (the flag: report, write nothing; without it, as before); files outside the brief: the review fixes (ledger, row 2's notes, a test, row 3's must-fail file), `test_build_reads_settings_once.py` (its pinned line follows the call), documentation 03 (the flag in `preview.sh`'s list) and 09, notes. No scan entries (no Swift writer changed).
2. Tests-first commit runs and was seen red (lines quoted above).
3. pytest not installed: the brief's files run with unittest; no Swift touched for row 4; no gate, no whole suite, no container.
4. Must-fail rows in the JSON (3), every `find` unique; none run by me.
5. No Swift changed for row 4; the LOW 2 test has no `DispatchQueue`, `map`, `filter`, `reduce` or `$0`, in the class's existing MARK sections.
6. Undo switch untouched; nothing offered; no link code; nothing a teacher sees changes (the flag is passed by nobody yet).
7. No undo contract row changed; `undo-traces.json` untouched; `test_make_undo_traces.py` 38 OK.
8. "Set aside" filled.
9. Without the flag, test 2 and the unflagged notes test prove today's bytes.
10. The inventory is above: three other writes inside the course.
