# 222-M: Help and the website (ruling 222, entries 5 in Help, 17, 18, 19)

Branch `help/ruling-222`, from `origin/int/74-fifteenth-window` 879e1af7b. Prose and the Help builder only; no app file.

## Premise check (re-found on 879e1af7b)

- 222.5, Help: `help/pages/add-next-class.md` 37 and `make-room.md` 51 said "unpublished". TO DO, done. On the tree a new class page starts `publish: false` (`mac-app/QuartzTeachers/Models/ClassPages.swift` 406, 454). `help/outline.json` 1349 still says "unpublished"; no reader sees it and no entry rules it, so it is left.
- 222.17: about 250 "sheet" on 46 pages, 8 "dialog" lines. TO DO, done.
- 222.18: `publish-pages.md` 36 to 40 were in a `{{windows}}` run. TO DO, done. What was read for the Mac:
  - Space on the selected row, a unit's row included: `Views/Section/SectionVerbSheet.swift` 1426 and `flip` at 681.
  - The two groups and a club's names: `Models/Assist/AssistWording.swift` 2597 to 2613, used at `SectionVerbSheet.swift` 297. Windows: `Plantoir.Core/Models/PageTickChoice.cs` 41.
  - **Not proven by a line of Plantoir's:** Up, Down, Right, Left and the arrow before a name. On a Mac these are the system table's own behaviour (`DisclosureTableRow`, `SectionVerbSheet.swift` 1674). I found no code that handles them and no test that presses them. The only record is `mac-app/notes/900-publish-a-unit.md` 119, which says Space, Right and Left were tried on a unit's row. I did not try them myself.
- 222.19: `help/pages/printing.md` 57 ALREADY SO. `website/pages/printing.html` 62 said only "Class #": done. The app's rule: `Models/CourseSettingsWording.swift` 70, `contracts/shared-rules.json` 33283. `website/shots.json` has no shot that reads that line.
- Ruling 221's owed lines: ALREADY SO (`roll-over.md` 172 in the Mac's run, `printing.md` 57, `replace-reference-course.md` 64). Pictures are not this packet's.
- Ruling 222's owed lines (222-D, E, F, H, K, L): their code is not on the tree, so none was written.

## What changed

1. **First commit (496554519).** `publish-pages.md`: the run's marks out, the club's sentence in. The two paragraphs now sit in a note between steps 3 and 4. That placement is mine: as plain paragraphs they ended the numbered steps and the check refused the page (README, writers' note 21). `controls.json`: `pageGroupOtherMeetings`, `pageGroupAllMeetings`. The two lines of 222.5. The website's line.
2. **222.17.** `help/helpbook/tokens.py`: `{{sheet}}` and `{{sheets}}` beside `{{machine}}` (`SHEET_WORDS`), filled in a `description:` and an `alt:` line too. `checks.py` → `check_sheet_word`: shared text may type neither "sheet" nor "dialog"; a `{{mac}}` run may say sheet and a `{{windows}}` run dialog; the other word in a run is refused. 206 lines on 46 pages were changed by a script; I read the script's list of every change (the words around each one), not each whole page.
3. Windows runs that said "sheet" now say "dialog": `import-for-reference.md` 83 to 87, `roll-over.md` 178, `share-plan.md` 132.
4. **Sheets of another kind** stay, as exact phrases in `help/tone.json` → `exemptions`: a Google Sheet and the teacher's own sheet in it (`class-dates`, nine phrases), A Looking Sheet and "A sheet that prints" (`subject-visual-art`), "a review sheet" and "a hints sheet" (`handouts-with-assistant`), "on one sheet" (`printing`, `subject-mathematics`).
5. `synced-folder.md` 71 now reads "It is never a {{sheet}}." On a Mac the notice is drawn in the window above the path bar (`Views/MainWindowView.swift` 60), so a Mac reader is told the truth.
6. Two existing lines of `help/tests/test_words.py` (135, 141) said "The sheet says"; they now say "The notice says", since the new check would refuse them. The fixture page `first-steps.md` uses the token.

## Not checked

- Whether each of the 206 places is truly a sheet on a Mac and a dialog on a PC in the app. The ruling is for the word everywhere; I did not open the code behind each one.

## For the merge

- `start-of-year.md` 80: `issue/1068-only-partly-done` rewrites this line without the word; take that branch's line.
- `controls.json`: two entries added after `pageGroupAllClasses`; `issue/1001-words` and `issue/1068-only-partly-done` change the same file elsewhere.
- A page merged after this that types "sheet" or "dialog" fails `--check`, with its line named.

## Proof

- `python3 help/build_help.py --check`: 0 failures. `--web`: 92 pages.
- `python3 -B -m unittest discover help/tests`: 223 tests, OK.
- Seen red before the code: `tests.test_words.SheetWordTests` (8) and `tests.test_windows_form.WindowsFormTests.test_one_page_says_dialog_on_a_pc_and_sheet_on_a_mac`.
- Written after the code and never seen red: `tests.test_windows_form.RealSheetWordTests` (4, on the real pages in both forms). The must-fail rows are what would show them red.
- `python3 -B -m unittest website/test_build_data.py`: 66 tests, OK. The packet names no website test; this one was run because it reads `printing.html`.
- Must-fail rows, written and NOT run: `vm-tools/guest/222-m-mustfail.json` (4).

## Set aside

- Keywords and the outline's titles are not read by the check, as for `{{machine}}`. A PC's search finds a page by "dialog" only where a page's text says it.
- A new warning at `publish-pages.md` 39 (a sentence counted as 27 words): it is the ruled words with their four labels blanked.
