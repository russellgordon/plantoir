# 221-F: the last three club words (#1031)

Rulings 221.13, 221.14 and 221.15 (2026-12-24). **A club reads its own words in these three places, and an ordinary course reads what it read before, letter for letter.** Base: `origin/int/74-fifteenth-window` a435151fc, with 7132c1104 merged in.

| Ruling | Contract key (`shared-rules.json`) | Mac | Windows |
|---|---|---|---|
| 221.13, the folder that cannot be removed | `specialNames.classFolderBlocked.reasonForAMeeting` | `SpecialNames.classFolderBlocked(folder:noun:)`; Course Settings and the New Course window | `SpecialNames.ClassFolderBlockedFor`, asked by `ItemProtectionRule` for both |
| 221.14, the first meeting's date | `linksChecklist.wording.datedAsTheFirstClassForAMeeting` | `LinksChecklistWording.datedAsTheFirstClass(name:noun:)`, `LinksChecklistSheet` | the constant only, see below |
| 221.15, the blank on paper | `courseSettingsWording.printingBlankClassNumberForAMeeting`, `printablePages.words.blankClassNumberForAMeeting` | `CourseSettingsWording.printingBlank(_:noun:)`: the switch, the sketch, the activity line | `CourseSettingsWording.PrintingBlank(blank, noun)`: the switch, the sketch, the activity line |

- `{folder}` is the name on the row pressed, never "All Meetings" typed in.
- The students' paper is drawn by `scripts/print_settings.py`, not by the app. One new case in `printablePages.corners.cases`, "all three blanks in a club", is walked by the Mac, by Windows and by `scripts/test_print_settings.py`, so the setting and the paper cannot part.
- The stored value stays `class_number`.
- **An ordinary course's site.** The one file of the build this touches is `quartz/plantoir_print.json`. The contract's `ForAMeeting` keys are kept out of it, so it is the same bytes as before: written by the base's `print_settings.py` and contract and by this branch's for the 13 ordinary corners cases, equal in all 13. A club's file differs in the corner and in the one word, under the key the page has always read.

## A handout made by an assistant (the review's M1)

- The skill `plantoir-handouts` draws the same blanks from the same settings. `tools/check_handout.py` ships on its own and cannot read the contract, so it holds the two words, chosen by `class_noun` as `print_settings.py` chooses them, and `scripts/test_handout_starters.py` (`TheCheckerWantsThePrintFilesBlanks`) holds it to what `print_settings.py` composes, for each `class_noun` and every corners case.
- It also names the wrong word when the corner prints it, Class # in a club or Meeting # in a course.
- `SKILL.md` says it (pinned in `agentGuidance.mustSay`), and so do the comments of the four `.tex` files. Only comments changed there: the seven PDFs of the starters and the two patterns, compiled from e11b9b19b and from here, are equal byte for byte.

## Windows: written, not built

**New Course follows the word chosen for a club**, as the Mac does (`NewCourseDialog.cs`, `WizardProtection`), and redraws the per-section folders when the word changes, because a needed row's reason is written when the row is drawn.

**221.14 on Windows.** `LinksChecklistSheet.SecondLine` shows no date line for `datedAsTheFirstClass`, in any course, so no teacher on Windows reads either form. That difference from the Mac was there before; showing it would change what an ordinary course reads, so it is not built here. **221.14 is Mac only for now**: the Windows checklist lacks the whole date part of a row, which is a separate issue.

Classes for the clerk: `ClubWordsTests`, `ItemProtectionTests`, `SpecialNamesContractTests`, `ClassPageTermTests`, `MarksFloorContractTests`, `LinksChecklistWordingContractTests`, `PrintablePagesTests`, `SettingsAutosaveTests`, `ContractTests`, `AgentGuidanceSkillPinsTests`, `PythonToolchainTests`; on an unlocked desktop `CourseSettingsPrintingUiTests` (in `PrintablePagesUiTests.cs`) and `ClubSettingsUiTests`.

Must-fail rows: `vm-tools/guest/221-f-mustfail.json`, 26 (1 to 8, 19 and 20 Mac; 9 to 11 and 21 to 24 Python; 12 to 18, 25 and 26 Windows; 18 needs an unlocked desktop). Run: 19 to 24, all red. The rest are owed.

## Owed

- `website/pages/printing.html` 62 says "Name, Date and Class #", which is Meeting # in a club. Help says so (`help/pages/printing.md` 57).
- `win-precheck.sh` before review, `verify.sh` in the gate and `verify-deploy.sh` at the window: `scripts/` changed.
