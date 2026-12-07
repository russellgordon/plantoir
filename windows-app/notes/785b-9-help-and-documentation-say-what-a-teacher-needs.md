# 785b-9 (#785): Help and the documentation say what a teacher needs

Branch `issue/785b-9-help-and-documentation-say-what-a-teacher-needs`, from `origin/issue/785b-7-no-backup-shows-a-size` (0ffe6f386). Russell's rulings followed: THE MODEL line 4 (no word of the mechanism reaches a teacher), RULINGS 2026-12-07, 1 (no size anywhere) and 2 (Help says only to use Back Up Now for a copy to carry elsewhere; nothing about an older Plantoir).

## For PROGRESS

Mac Help: the Backups page names no mechanism and no size, and says in one sentence to make a backup with Back Up Now to take a course to another computer or working folder. Doc 09 tells 785b as built in one account; doc 12 gains "For #912: what the mac's 785b brought"; `backups.sharedMedia.rejected`'s last option is true of the finished restore.

## For documentation 12

Written into doc 12 by this piece ("For #912: what the mac's 785b brought", the 785b-9 line): Windows' Help says the same Back Up Now sentence when its `{{windows}}` runs are written; `help/tests/test_backups_page_names_no_mechanism.py` is pure Python and is discovered on Windows. `backups.sharedMedia.rejected` changed; no Windows file reads it (`grep -rn '"restoring the pages' windows-app mac-app/Tests scripts`: empty before the change).

## HIG read

Apple HIG "Writing", read live 2026-12-07 (developer.apple.com, the page's JSON). Lines followed:

- "Be clear. Choose words that are easily understood and convey the right thing. Check each word to be sure it needs to be there. If you can use fewer words, do so."
- "Choose simple, plain language and write with accessibility and localization in mind, avoiding jargon and gendered terminology."
- "Be action oriented. Active voice and clear labels help people navigate through your app from one step to the next."
- "Create a list of common terms, and reference that list to keep your language consistent." (the menu is named by its token, as the page names it in "Back up a course")

Also read: `help/README.md` items 1 to 23 (item 23: "computer", never a bare "Mac"; item 3: the menu as a `{{menu:}}` token) and `help/tone.json`.

## Every sentence added or changed

Help (`help/pages/backups.md` 50, under "The backups Plantoir makes by itself", the only Help change):

- "To take a course to another computer or working folder, make a backup with {{menu:courseBackUpNow}}." (renders "… make a backup with Course ▸ Back Up Now.")
  - HIG: action oriented (an imperative a teacher can do), plain words, no word of why (no jargon), the menu's own name.
  - True of the code at the base: Back Up Now calls the backup door with `.teacherPressedBackUp` (`mac-app/QuartzTeachers/Models/WorkspaceModel.swift` 2471); that occasion is the one that does not keep pictures once (`mac-app/QuartzTeachers/Models/BackupItem.swift` 155 to 156, `keepsPicturesOnce` false); so `CourseArchiver.backingUp` writes it as a whole zip (`mac-app/QuartzTeachers/Models/CourseArchiver.swift` 362, `zipping`), which holds the whole course with its Media folder (the page's own line 34, unchanged). Every other occasion is small (`BackupItem.swift` 157 to 162) and needs this working folder's store.

Size lines (item 1 of the brief): none found on the base. `grep -n -iw size help/pages/backups.md` empty, `grep -rn allBackupsColumnSize help/` only the piece-7 test's own assertion, `grep -rniE "how much (room|space)|backups take" help/pages` empty. Nothing removed; nothing added about room, space or size.

Contract (not read by a teacher): `backups.sharedMedia.rejected`, last option: "restoring the pages first and looking for the pictures afterwards", why: "By then the course's own copies have been replaced (#785 plan review, amendment 4), so a picture found only there is lost. The restore looks for every picture first, in the store and then in the course's current Media; it then goes ahead and names those not found, with nothing asked (#1002; ANSWERS 2, 2026-12-06), and refuses with nothing changed only when none is found."

Doc 09: the "For 785b: every door … must call the marker guard" bullet became "785b, as built": THE MODEL as the rule, one line per piece with its branch, the doors made to read a small backup before 5b, the cuts, and U5's seam pointed at. "785b's Media slot (nothing today)" in the restore's steps and the M-h sentence ("before 785b turns the writer on") became history. "36 cases" was already 38 (piece 8).

## For the release notes

Facts the release notes may carry, in plain words, naming no size: the copies Plantoir makes by itself take less room on the disk; to take a course to another computer or working folder, make a backup with Back Up Now. Never "store", "shared", "checksum", "list", "sweep", "small backup" or a number of megabytes (THE MODEL line 4, RULINGS 1). No release notes were written here: they are the director's at the cut.

## Must-fail lines

Log: `windows-app/notes/785b-9-mustfail.log`.

- M1: "kept once in a shared store" put into the Back Up Now sentence: `test_the_page_names_no_mechanism` red, "AssertionError: Lists differ: ['kept once', 'store', 'shared'] != []". Restored byte for byte (`cmp`).
- M2: "simply" put into the same sentence: `build_help.py --check` "FAILED: help/pages/backups.md:50: tone: 'simply' (praise)", 1 failure. Restored byte for byte.

## Runs

- Tests-first commit d984db895: the new test is green on the base (a guard; M1 proves it can go red). It treats "shared page(s)" as allowed: the page's "Restore one section" uses "A shared page" for a page every section shares, which a teacher sees and which is not the mechanism; "shared" about anything else is refused.
- `/usr/bin/python3 -I -B help/build_help.py --check`: 0 failures, 3 warnings (all other pages: start-of-year sentence length, `rollOverToANewYear`, `rollOverButton`). `--web` to the scratchpad: 0 failures, 89 pages; the sentence renders with "Course ▸ Back Up Now".
- Every `help/tests/test_*.py` (9 files): OK. `scripts/test_held_skills.py`: OK.
- `origin/dev` merged before the last run: already up to date.
- Mac classes `SharedRulesContractTests`, `RestoreRecoveryTests`, `SharedMediaContractTests` through `xlock.sh` (log `.dd/run-final.log`): RestoreRecovery 20, SharedMediaContract 19, SharedRulesContract 67: 106 tests, 0 failures, `** TEST SUCCEEDED **`.

## Self-check

1. Tests-first commit d984db895 runs; green on the base; M1 turns it red.
2. The new test passes; `grep -inE "store|shared|checksum|sweep|small backup" help/pages/backups.md` shows only `OneSectionRestore.swift` in the front matter and "restore"/"shares"/"shared page" in the body.
3. Help's only addition is the one Back Up Now sentence; no size, room or space; nothing about two computers, an older Plantoir, a sync service or fourteen days.
4. `grep -n "For 785b\|785b will\|until 785b\|36 cases\|asks before the swap\|asked before the swap" documentation/09-mac-app.md contracts/course-management.json`: empty.
5. Doc 12's section names owed lines for 1, 2, 3, 4, 5a-1, 5a-2, 5b, 6a to 6d, 7, 8 and 9; 5b0's notes have no "For documentation 12" heading, said in one line, and its "For #912 (Windows)" lines copied.
6. No Swift and no Windows code changed (only notes and doc 12); `--check` and `--web` clean; help tests, `test_held_skills.py` and the three Mac classes green.
7. No edge case written into Help; parked below.

## Parked

- The Restore a backup steps do not say that the alert after a restore may name pictures that could not be put back (785b-6b's sentence, which a teacher sees): add one line under "If it does not work"? Outside this brief's "nothing else changes".

## For the director

- The picture `backups-1` is still `awaiting_capture` (`help/scenes.json`); when taken it shows three columns (Course, Made, Made By) and no size.
- Piece 7W's notes are not on this base; doc 12 names its brief, `2026-12-07-windows-no-backup-shows-a-size.md`.
