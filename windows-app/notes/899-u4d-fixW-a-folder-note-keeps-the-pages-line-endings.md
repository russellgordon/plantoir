# #899 U4d-fixW: a folder note keeps the page's line endings

## For PROGRESS

The excluded-folder note (`index.md`, `scripts/build_site.py`) is now added and taken out byte for byte on every platform: the ordinary write and the reported splice give the same bytes, and the rest of the page, its line ends included, is untouched.

## Cause (confirmed by reading the write path)

`_apply_sentinel_note` and `_remove_sentinel_note` wrote with `Path.write_text`, a text-mode write that turns every LF into CR LF on Windows, while `_report_sentinel_note` encodes the same text as bytes; and `_read_index_page` took every CR out of the page before either rule ran, so a CR LF page came back LF on every platform (that second half is why the old U4d-5g test needed a CR LF page to get a whole-page splice).

## Fix

- `_read_index_page` keeps the page's line ends (decode only).
- Both note writes use `write_bytes(new_text.encode("utf-8"))`.
- The front-matter branch strips leading `\r\n`, not only `\n`, from the rest of the page (no change for LF pages).
- The note's own lines stay LF (the splice code has no rule for following the page's ending; see "Set aside").

## For documentation 12

Windows runs the same Python, so it inherits the fix; no C# change. The four failures of `PythonToolchainTests.SharedPythonTestFilePasses(fileName: "test_build_site_preflight_report.py")` on the PC should go green. No contract key added or changed.

## Runs

- Tests-first commit a5b2eae9c, red (Mac, Python 3):
  - `test_a_page_with_crlf_line_ends_keeps_them_around_the_note`: `b'---\ntitle: Unit overview\n---\n<!-- plantoir[319 chars]s.\n' != b'---\r\ntitle: Unit overview\r\n---\r\n<!-- pl[331 chars]\r\n' : putting the note in changed the page's own bytes`
  - `test_the_ordinary_write_never_translates_line_ends`: `b'\r' unexpectedly found in b'---\r\ntitle: Plain\r\n---\r\n<!-- plantoir:excluded-folder-note:start -->\r\n…' : the ordinary write translated the page's line ends`
- At the head: `scripts/test_build_site_preflight_report.py` 16 of 16 OK; `scripts/test_preflight_exclusions.py` 8 of 8 OK (the only other test file that reads the note functions).
- `test_a_page_too_long_to_carry_never_holds_back_the_pages_after_it` was rewritten: its too-long page was a CR LF page whose splice was the whole page, which the fix removes. It now uses a note put into a folder with a very long name and a cap (`machine_line.max_characters` patched) set just below that entry alone, with three note removals after it.

## Must-fail lines

`windows-app/notes/899-u4d-fixW-mustfail.json`, three rows (each `find` checked unique at the head): both writes back to `write_text`, and the CR strip back in `_read_index_page`. Not run by the writer.

## Other writes looked at (not the same fault)

- `course_config.json`: written as bytes from `_settings_file_bytes`, which deliberately uses `os.linesep` (#999); it is rewritten whole from JSON, not a teacher's page spliced. Left.
- The backup: `shutil.copy2`, bytes. Left.
- Date write (`_replace_the_page_safely`) and title-quote repair: already `newline=""`. Left.

## Set aside

- The note's own lines in a CR LF page are LF; a teacher reaches it by excluding a folder whose `index.md` was saved with CR LF (Windows editors); if never handled, that page has mixed line ends inside the note only, which Obsidian and the build read the same way.
- A page with old-Mac CR-only line ends: no front matter is recognised, so the note would go above the front matter; reached only by a file saved with CR-only line ends, which no current editor writes; if never handled, that page's settings (title, date) stop being read after the note is added.
- Blank lines right after the front matter are folded into one by the existing note rule (LF and CR LF alike); reached by any excluded page with blank lines after its front matter; if never handled, those blank lines are lost once, with no effect on how the page shows.

## Parked

None.

## For the director

- The U4d-5g piece's own motivation (a CR LF page whose splice is the whole page) no longer occurs; its code stays and is still correct for a page under a very long path. Documentation 09's U4d-5g paragraph and the `_pages_that_fit_first` docstring were corrected, and a U4d-fixW paragraph was added.

## Self-check

1. One invariant; changed only `scripts/build_site.py`, its test file, documentation 09 and these notes.
2. Tests-first commit compiles and was seen red (lines above).
3. Only the two Python files that use the note functions, once green; no gate, no suite, no screen.
4. Must-fail rows written, every `find` unique; none run by me.
5. No Swift touched.
6. No interim state; no link code; nothing a teacher sees changes.
7. No contract rows touched.
8. "Set aside" filled.
