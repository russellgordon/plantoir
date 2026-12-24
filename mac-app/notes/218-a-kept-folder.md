INVARIANT: whatever Undo keeps under a visible name, a file or a whole folder, stays in the teacher's folder, unchanged, and no build of any kind puts any of it on a class website.

# 218-a: a folder kept by Undo stays off the website (#1068, rulings 218.1 and 218.2)

Started 10:34 on 2026-12-24. Contract commit: a01e0dcff.

- Contract `keptByUndoOffTheWebsite`: `rule`, `matching`, `line` (218.2 word for word), `leftAlone`; 13 folder rows in `nameCases`, marked `isAFolder` (a folder has no extension: "Unit 1 (kept by Undo).old" is a kept file's name and not a kept folder's); the marker counts a folder as one; the trail says "page(s) or folder(s)", because "1 page" was untrue of a folder.
- `scripts/how_i_teach.py`: `is_a_folder_kept_by_undo`, `without_folders_kept_by_undo`; the section copy's ignore function and the count at the top take in folders.
- `scripts/build_site.py`: discovery; the settings' lists (`shared_folders`, `per_section_folders`, `expandable`, written back once; `hidden` is the teacher's); the give-up path of the settings' write; the shared folders' walk; the two lists as the copying reads them.
- The build's note about excluded folders is no longer added to or taken out of a kept folder's `index.md`. Before, a kept copy of an excluded folder lost its note at the next build.
- A kept folder that cannot be opened no longer stops a build (`folderNotOpened.whichFolders`, 3 new cases); inside Media it still does, because Media is shared whole.
- Mac and Windows: the trail line's noun only. Windows WRITTEN, NOT BUILT.
- `verify.sh` 6h plants three kept folders: at the top of the course (listed in the settings), at the top of the section, inside a shared folder.
- Help: nothing it says became untrue.

## Premises that had changed

- "The trap", a kept folder an earlier build copied: already so. Every build makes the site's content afresh, and Quartz empties its output first. Pinned by a test for the content; the output only by reading.
- "No app change": two strings, for the trail's noun.

## Checked

- `scripts/test_how_i_teach.py`: 9 of its 30 tests red before, 30 green after. Rows 1 to 8 of `vm-tools/guest/218-a-mustfail.json` run, each red, and 11 and 12 (`test_folder_not_opened.py`; its two new cases seen red before the fix); 9 and 13 (Swift), 10 and 14 (C#) only matched.
- Green too: `test_page_sources`, `test_folder_not_opened`, `test_machine_line_length`, `test_contracts`, `test_preflight_exclusions`, `test_config_write_race`, `test_build_site_preflight_report`, `test_build_reads_settings_once`, `test_sidebar_hiding`.
- Mac: `KeptByUndoLeftOffReportTests` and `HowITeachTests` pass on the second Mac (run 218-a-1, 5cc514dca); not seen red there.

## A Windows clerk must run

- Python (`PythonToolchainTests`, or directly): `test_how_i_teach.py`, `test_preflight_exclusions.py`, `test_config_write_race.py`, `test_build_site_preflight_report.py`, `test_page_sources.py`, `test_folder_not_opened.py`, `test_machine_line_length.py`, `test_contracts.py`.
- App build; `KeptByUndoLeftOffReportTests`, `BuildMachineLinesTests`, `MachineLineLengthContractTests`, `ContractTests`; must-fail rows 10 and 14.
- Owed: `win-precheck.sh`; `verify.sh` in the gate; `verify-deploy` on both platforms.

## Set aside

- A page or folder kept by Undo inside Media: Media is shared, not copied, so it is not left out.
- A folder a teacher names "... (kept by Undo)" by hand is left off too; the build's sentence is the only sign.
