# #899 U4d-5b1: a preview reports its dates and title quotes (Python)

Base `origin/day12/integration-1` (f7423633b). Brief: `vm-tools/briefs/2026-12-12-899-u4d-5b1-a-preview-reports-its-dates-and-title-quotes.md`. Ruling Q-P (2026-12-12): "Yes, both. The links checklist is left out of a course's tree like the built site; the preview's dates and title quotes land in the preview's own step." This is the build's half of the second.

## For PROGRESS

- Riding first (own commit 6f781abbc): the 5g review's LOW 1. `_pages_that_fit_first` measures each page's lone line with `count = len(pages)` and `more = len(pages) - 1`, so a page that fits only without them goes to the end too.
- With `--report-preflight-changes`, `build_section_site` makes ONE report and hands it to the preflight, to `copy_the_section_front_page` (title repair) and to `_date_pages_from_their_classes`. Neither the date pass nor the title repair writes a teacher's page; each records into `report["pending"]` (path inside the course, bytes first read, text the build leaves so far). A later pass starts from that text (`_text_this_build_leaves`), so a page changed by two passes is ONE entry; its splice is worked out once at print time (`_pages_the_build_changes`, `_splice_between`). The line is printed once per section build (`print_the_build_changes`), after `announce_dated_pages`, before `_offer_the_links_checklist`.
- `preflight_the_build_settings` keeps its signature: `report_changes=True` (its own tests) still prints the line itself; a dict (the build's report) is filled and nothing is printed.
- What is said is unchanged: a recorded page reads as "written", so the 📆/🔧 sentences and `PLANTOIR_DATED:` / `PLANTOIR_REPAIRED:` lines are as today.
- Without the flag: byte for byte as at the base (checked: the test fixtures built unflagged at the base and at head leave the same files and print the same lines; the existing date and title tests pass unchanged).

## For documentation 12

- Nothing for Windows to build: Windows' `preview.ps1` never passes the flag, and the Python is shared. When Windows copies 5b2 (the app lands the line), its reader must expect pages in the line that are not `index.md` folder notes: any teacher's page the date pass or the title repair would rewrite (`section1/index.md`, `Unit 1/Lesson 3.md`, …), in the same splice form.
- Contract text only, no key: `file-formats.json` → `buildKeepsHidden.rule` (the dates and title quotes are part of the report, one entry per page, printed once after the date pass); `shared-rules.json` → `pagesDatedByTheBuild.marker.rule` and `buildRepairs.marker.rule` (with the flag the page is reported, not written; the app records the line once its step has landed). No Windows test reads these sentences (`BuildRepairReportTests` quotes the older sentence only in a doc comment); no ledger row.

## Runs

- Riding fix: `test_build_site_preflight_report` 15 OK; the new test red without the fix (`test_an_entry_that_fits_only_without_count_and_more_goes_to_the_end` FAIL).
- Tests-first commit 14895c0c1, seen RED: 11 tests, failures=2, errors=9; nine `TypeError: copy_the_section_front_page() got an unexpected keyword argument 'page_changes'`; `test_the_line_is_printed_once_after_the_dated_pages_and_before_the_checklist` FAIL; `test_the_preflight_handed_a_report_prints_nothing_itself` FAIL (`'config' not found in {}`).
- Head, with `.dd/venv` (python-frontmatter, pyyaml): `test_build_site_page_changes_report` 11, `test_build_site_preflight_report` 15, `test_preflight_exclusions` 8, `test_build_reads_settings_once` 9, `test_machine_line_length` 5, `test_dates_follow_the_class` 16, `test_front_page_title_repair` 13, `test_links_checklist` 8, `test_sidebar_hiding` 9, `test_course_code_rule` 12: all OK.
- `test_build_reads_settings_once.py`: its allowed-line list names the preflight call, which now passes `report_changes=page_changes`; that one line changed.
- No Swift, no xcodebuild.

## Must-fail lines

`windows-app/notes/899-u4d-5b1-mustfail.json`, 5 rows, every `find` checked unique by script at head: (1) the date pass writes through `_replace_the_page_safely` under the flag; (2) the helper ignores the pending text; (3) the preflight prints the line even when handed the build's report; (4) the title repair's reference-course check dropped under the flag; (5) the riding fix's two lines dropped. `classes` holds the Python test file; run with `.dd/venv/bin/python`.

## Set aside

- Two sections of one course previewed at once both report a date for the same course-level page: the second section's step finds the page changed since its read and lands nothing; its next preview reports it again.
- A teacher saves a dated page in Obsidian during a flagged build: its `readSha` no longer matches, the app lands nothing; the console already said the page was dated (5b2 holds the activity record's line until the step lands, but the console line is printed by the build). One preview later it is dated.
- A page so long with CR LF endings that its splice alone passes the cap: listed last and counted in `more`, as 5g settled; dated at a later preview or by a deploy's build.
- A flagged build that stops with an exception between the preflight and the date pass prints no line at all, where before the preflight's line was printed first; reached only by a build that crashes partway; the found folders are reported by the next preview that finishes. (No early `return` or exit lies between the two.)

## Parked

- A shared or per-section file listed in the settings with `..` in its name would make `_vault_sources` hold a page outside the course; under the flag such a page is neither written nor reported (the helper refuses any path that is not plain inside the course), so its date is never set by a preview. Question for Russell, teacher terms: none needed unless the director thinks such a settings entry can occur; a teacher cannot make one through Plantoir.

## For the director

- Self-check 10: `grep -n "_replace_the_page_safely(" scripts/build_site.py` gives two calls, 4802 (`_write_date_into_the_teachers_page`) and 4996 (`_quote_the_front_page_title`); each is after an `if page_changes is not None: … return` branch, so the flag never reaches it (and the build passes the report to both whenever the flag is set).
- 5b2 must read pages that are not folder notes (`PreviewSettingsStep`'s reader limited paths to `…/index.md` in U4d-5); that is 5b2's to change.

## Self-check

1. One invariant; files: `build_site.py`, the new test file, one line of `test_build_reads_settings_once.py`, the riding test, contract text, documentation 03 and 09, notes. Yes.
2. Tests-first commit 14895c0c1 seen red (above). Yes.
3. Only the brief's files, once green; no gate, no Swift. Yes.
4. Five must-fail rows, `find` unique; none run by me. Yes.
5. No Swift touched. Yes.
6. Nothing offered, no interim state, no link code, nothing a teacher sees changes. Yes.
7. No undo contract row changed; no Windows hold needed. Yes.
8. "Set aside" filled. Yes.
9. Riding fix its own commit (6f781abbc), its test green. Yes.
10. See "For the director". Yes.
11. Unflagged fixture builds byte for byte as at the base (scratch comparison, files and printed lines). Yes.
