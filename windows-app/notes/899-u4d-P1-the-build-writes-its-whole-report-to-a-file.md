# #899 U4d-P1: a preview's build writes its whole report to a file the app names

Brief: `vm-tools/briefs/2026-12-12-899-u4d-P1-the-build-writes-its-whole-report-to-a-file.md`. Base `origin/day12/integration-3` (9177c35a3). Never merged alone: P2 (the app reads the file) starts from this head and the two merge together.

## For PROGRESS

- `build_site.py --report-preflight-changes <file>` writes the whole report (`config`, every `pages` splice, `console`) as one JSON file at exactly `<file>` (UTF-8 bytes, `<file>.tmp-<pid>` then `os.replace`), then prints one line `PLANTOIR_PREFLIGHT_CHANGES: {"sha256": "<hex of the file's bytes>"}`. No change: no file, no line. Write failure (`OSError`): temporary removed, no line, the build goes on.
- Under the flag the date pass's "📆 Gave N …" sentence and the front page's title-quoted "written" sentence go into the file's `console` list, in print order, not to stdout. `PLANTOIR_DATED:`, `PLANTOIR_REPAIRED:`, the two "📆 Left the date …" sentences and the "left as it was" sentence print as before.
- Shortening removed: `preflight_changes_line`, `_pages_that_fit_first`, `count`/`more` for this line, `machineLineLength.listsReadByAStep(Rule)`. The line joins `machineLineLength.bounded`.
- `preview.sh`: the flag takes a value (refused without one, as `--port`), passed to the build as two quoted words through the array `REPORT_PREFLIGHT_ARGS` (bash 3.2 safe under `set -u`).

## For documentation 12

Windows must, when it copies U4d's preview step: make `preview.ps1` accept `--report-preflight-changes <file>` (one value, refused without one with "❌ --report-preflight-changes requires a value", exit 1) and pass both words to `build_site.py`; read the file the app named, check its SHA-256 against the line's `sha256`, and land `config`, every page and show `console` lines from it. Contract keys changed:
- `file-formats.json` → `sidebarHiding.buildKeepsHidden.rule`: the file, the temporary name and rename, `console`, the fixed line, no shortening.
- `shared-rules.json` → `machineLineLength`: `listsReadByAStep` and `listsReadByAStepRule` removed; `PLANTOIR_PREFLIGHT_CHANGES:` added to `bounded`; `boundedNote` names it. No Windows test reads these keys (its reader tests iterate `lists`).
- `shared-rules.json` → `pagesDatedByTheBuild.marker.rule`, `buildRepairs.marker.rule`: the sentence goes to the file's `console` list under the flag; the machine line is still printed.
- `app-rules.json` → `launcherFlags.preview`: new entry `--report-preflight-changes <file>`. `ContractTests.AppRules_LauncherFlags_MatchesContract` would turn red; held in `NamedGapLedger.cs` as `Owed(PreviewLauncherFlags, 899, V200, Reason899U4d, "--report-preflight-changes")`, with one clause added to `Reason899U4d`. Unbuilt here; window F's PC run proves it.
- `contracts/README.md` row 609 updated (no `listsReadByAStep`).

## Runs

Venv `.dd/venv` (python-frontmatter, pyyaml). Tests-first commit 5927e019f, RED:
- `test_build_site_preflight_report.py`: FAILED (failures=10, errors=2), e.g. `ERROR: test_the_file_holds_every_page_and_the_line_only_its_sha` (`TypeError: 'PosixPath' object is not callable`), `FAIL: test_preview_sh_passes_the_flag_to_the_build`, `FAIL: test_the_builder_reads_the_flag`, `FAIL: test_a_file_that_cannot_be_written_gives_no_line_and_the_build_goes_on`.
- `test_build_site_page_changes_report.py`: FAILED (errors=12), `AttributeError: module 'build_site' has no attribute 'report_console'` (10 of them), `test_a_preview_reports_every_page_however_many` among them.
- `test_machine_line_length.py`: `FAIL: test_the_preflight_line_names_only_its_file_and_is_bounded`.

Two fixture slips in those tests were corrected with the code (the big course now leaves "Unit 1" unlisted so the settings change too; the UTF-8 test puts the é inside the splice). At head, all OK: preflight_report 17, page_changes_report 12, machine_line_length 5, preflight_exclusions 8, build_reads_settings_once 9, dates_follow_the_class 16, front_page_title_repair 13, course_code_rule 12, preview_sh_questions 13, deploy_non_interactive 16, deploy_sh_questions 19, plus every other `scripts/test_*.py` naming `app-rules`, `file-formats`, `machineLineLength`, `buildKeepsHidden` or `preview.sh` (see "For the director"). No Swift, no xcodebuild, no UI test, nothing on screen.

## Must-fail lines

`windows-app/notes/899-u4d-P1-mustfail.json`, 4 rows, every `find` exactly once at head (checked by script): 1 writer keeps the first 20 pages → `test_a_preview_reports_every_page_however_many`; 2 "Gave" printed under the flag → `test_the_dates_machine_line_is_as_today_under_the_flag`; 3 SHA over the report without `console` → `test_the_file_holds_every_page_and_the_line_only_its_sha`; 4 a text-mode write straight to the file, no rename → `test_the_file_is_utf_8_bytes_written_under_a_temporary_name_and_renamed`. Not run by me.

Earlier rows checked by script at head (5f, 5g, 5b1, fixW): every `find` now once.
- 5b1 row 3 rewritten (the call now passes the file: `print_the_build_changes(report, report_changes)`); decision unchanged.
- 5b1 row 5 removed: `alone["count"]` lived in `_pages_that_fit_first`, gone.
- 5f row 1 rewritten against `_pages_the_build_changes` (`entry.update(_splice_between(change["read"], written))`); its `find` was already stale since 5b1; decision (a splice, not the whole page) unchanged.
- 5g rows 1 and 2 removed (the file is now `[]`): the reordering they broke is gone.
- fixW rows 1 to 3 unchanged. 5bfix row 2 (Swift, `keepingOnly`) is P2's.

Tests that pinned the shortening: `test_a_report_too_long_for_the_cap_keeps_the_first_pages_that_fit` became `test_the_file_holds_every_page_and_the_line_only_its_sha` (1 and 72 pages, whole, fixed line length); `test_a_page_too_long_to_carry_never_holds_back_the_pages_after_it`, `test_an_entry_that_alone_cannot_fit_goes_to_the_end_of_the_list`, `test_an_entry_that_fits_only_without_count_and_more_goes_to_the_end` went with `_pages_that_fit_first` (a long page whole in the file stays covered by `test_a_long_page_and_a_short_page_both_reach_the_app`); `test_a_preflight_report_with_many_long_pages_stays_under_the_cap` became `test_the_preflight_line_names_only_its_file_and_is_bounded`.

## Set aside

- A build whose console sentence has no page entry (a dated page outside the course folder, so `_record_page_change` records nothing): reached only by a page outside the course being dated; the sentence goes to `console` but, with no other change, no file is written, so it is not shown.
- Two builds of one section writing the same report file at once: the app names one file per run, and `.tmp-<pid>` keeps the temporaries apart; a teacher cannot start two previews of one section.

## Parked

None.

## For the director

- `origin/dev` is already contained in the base (checked at hand-back), so no merge commit.
- Of the 45 other `scripts/test_*.py` that read a touched file, 44 are OK; `test_image_only_tests_say_so.py` fails 2 here and 3 on the base 9177c35a3 (run from a `git archive` copy), so it is not this piece's.
- Merge with P2 only; shares `contracts/file-formats.json`, `contracts/shared-rules.json`, `NamedGapLedger.cs` (`Reason899U4d`) with 6x/6y: re-check the ledger's held names by script after the second merge.
- Documentation 09's older "U4d-5" paragraph still says the line is shortened and names `listsReadByAStep`; it describes the app's reading (P2's), so P2 corrects it with its own paragraph.
- The line was added to `machineLineLength.bounded` (not asked by the brief): it gives the removed keys' test a real replacement and holds the line under the cap in `test_the_bounded_markers_stay_under_the_cap_at_their_worst`. No app test reads `bounded`.

## Self-check

1. One invariant; files: `build_site.py`, `preview.sh`, three contracts and README row, the tests, the ledger row and reason, notes, must-fail files, documentation 03 and 09.
2. Tests-first commit 5927e019f compiles (Python) and was seen red (above).
3. Own Python files only, green; no gate, no Swift, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. No Swift changed (`git diff origin/day12/integration-3 --stat -- '*.swift'` empty).
6. Nothing a teacher sees changes; no interim state; no link code.
7. The new `launcherFlags.preview` entry is held by exact name under `Reason899U4d` (checked byte for byte).
8. "Set aside" filled.
9. `git grep -n "_pages_that_fit_first\|preflight_changes_line" -- scripts` empty; `count`/`more` appear in the two report tests only inside `assertNotIn`.
10. Unflagged run unchanged: `test_without_the_flag_the_pages_are_written` (both sentences printed, no file), `test_without_the_flag_the_write_and_backup_are_as_today`, `test_without_the_flag_the_folder_notes_are_written_as_today`.
11. No Swift file changed.
