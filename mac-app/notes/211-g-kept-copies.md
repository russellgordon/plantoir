# 211-g: kept copies stay off the website (#1068, ruling 211.11)

**Invariant: a file Plantoir keeps for the teacher's safety stays in the teacher's folder and is never part of what a section's site is built from, whichever way the build was started.**

## Every kind of kept copy, found by grep

| Kind | Where it lives | On a website? |
|---|---|---|
| A page or other file kept by Undo, `<name> (kept by Undo)[ N].<ext>` (`UndoSwap.visibleName`, `isAPage: true`) | beside its page: top of the course or section, or inside any folder | NEVER, from this piece |
| How I Teach's kept version | top of the course | never, already; same rule now |
| A FOLDER kept by Undo, `<name> (kept by Undo)` (recovery only) | beside its folder | STILL BUILT: a consequence of the ruling of 2026-11-19, which only gave it its name; set aside in the 211 work file |
| What a restore keeps: "… before a restore", "… as it was before restoring again", "… not in the archive", "… made while a restore was unfinished", "Files a restore set aside" | `courses/_backups/` | never: outside every course; pinned |
| Hidden staged files (`.….plantoir-undo-…`, `.plantoir-replacing-`, `.plantoir-importing-`) | beside the page, or in `courses/` | never, already: hidden files are not site files |
| `course_config.backup.json` | top of the course | never, already (`_IGNORED_SHARED_FILES`) |
| Older deploy records, `….previous-<stamp>.json` | the course's hidden folders | never, already |
| A kept download (a PhET simulation) | the builds folder's `.downloaded/` | ON PURPOSE when a page uses it: it is the page's content, not a teacher's kept copy |

## What changed

- `scripts/how_i_teach.py`: `is_a_copy_kept_by_undo`, the copytree filter, the sentence and marker. `scripts/build_site.py`: discovery, the settings' lists, the shared folders' walk, `copy_the_per_section_folders`. Asked before the copy, never swept after: `Media` inside the merged content is the teacher's own folder, linked.
- Contract: `keptByUndoOffTheWebsite`; `howITeachPage.keptByUndo`'s "index (kept by Undo).md" case turned true; one trail event; one bounded marker.
- Mac: `KeptByUndoLeftOffReport`, read by `ScriptRunner` and `ScheduledDeploy`. Windows, WRITTEN, NOT BUILT: `KeptByUndoLeftOffReport.cs`, `BuildMachineLines`, `ActivityTrail`; the scheduled wrapper takes the marker from `TrailMarkers` by itself.
- `verify.sh` plants two kept copies and looks for their words in the built site.
- Help: nothing it says became untrue; no Help sentence changed.

## Words to confirm

The build's output says "🔒 A page whose name ends in “(kept by Undo)” is never put on a class website. It stays in your folder.", made from ruling 211.11's own sentence. The trail: "the build left 2 pages kept by Undo off the website".

## A Windows clerk must run

- Python (`PythonToolchainTests`, or directly): `test_how_i_teach.py`, `test_machine_line_length.py`, `test_folder_not_opened.py`, `test_page_sources.py`, `test_contracts.py`.
- App build; `KeptByUndoLeftOffReportTests`, `BuildMachineLinesTests`, `MachineLineLengthContractTests`, `HowITeachTests`, `UndoHowITeachStepTests`, `ContractTests`.
- Owed: `verify.sh` in the gate; `verify-deploy` on both.

## Set aside

- A FOLDER kept by Undo: its pages are published. Reached only when recovery finds something else in the folder's place.
- A page kept by Undo directly inside Media: Media is linked, not copied, so it is not filtered. Plantoir's Undo writes no page there.
- A kept page can mark a section Edited though its website would not change (the fingerprint counts it). It errs towards building again.
- The unit plan site (colleagues, not a class website) does not ask this rule.
