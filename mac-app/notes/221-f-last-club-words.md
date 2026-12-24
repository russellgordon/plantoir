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

## Windows: written, not built

**221.14 on Windows.** `LinksChecklistSheet.SecondLine` shows no date line for `datedAsTheFirstClass`, in any course, so no teacher on Windows reads either form. That difference from the Mac was there before; showing it would change what an ordinary course reads, so it is not built here. For the director.

Classes for the clerk: `ClubWordsTests`, `ItemProtectionTests`, `SpecialNamesContractTests`, `ClassPageTermTests`, `MarksFloorContractTests`, `LinksChecklistWordingContractTests`, `PrintablePagesTests`, `SettingsAutosaveTests`, `ContractTests`; on an unlocked desktop `CourseSettingsPrintingUiTests` (in `PrintablePagesUiTests.cs`) and `ClubSettingsUiTests`.

Must-fail rows: `vm-tools/guest/221-f-mustfail.json`, 18 (1 to 8 Mac, 9 to 11 Python, 12 to 18 Windows; 18 needs an unlocked desktop), written, not run.

## Owed

- Help, for the Help writer: `help/pages/printing.md` 57, "Name, Date and Class #", is Meeting # in a club.
- `win-precheck.sh` before review, `verify.sh` in the gate and `verify-deploy.sh` at the window: `scripts/` changed.
