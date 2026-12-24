INVARIANT: a folder kept by Undo is never offered as one whose work counts for marks.

# 220-e: folders kept by Undo leave the marks list (#1068, ruling 220.6)

Started 13:15 on 2026-12-24, from `int/74` 3edee3058. Contract commit: 06f60cc5f.

- Contract: `gradedFolders.choices.walk.keptByUndo`, the rule's last sentence, five cases (19 now); `gradedFolders.floor` cases F18 and F19 (19 now).
- One check in `offer` (the two copy lists) and one in the walk, which neither records a kept folder nor goes inside it. Both ask `KeptByUndoName`. The marks floor reads the same walk, so it needed no check of its own.
- Windows: `MarksFloor.After` built its own copy of the list; it now asks `GradedFolderChoices.For`, as the Mac's floor does.
- No new words.

## A Windows clerk must run (written, not built)

- App build; `GradedFolderChoicesTests`, `MarksFloorContractTests`, `GradedFolderContractTests`, `GradedFoldersNewCourseContractTests`, `ItemProtectionTests`, `ExcludedItemsContractTests`, `SpecialFoldersHelpContractTests`, `ContractTests`.
- Must-fail rows 4 to 6 of `vm-tools/guest/220-e-mustfail.json`.

## Set aside

- A course whose marks list already names a kept folder keeps that name in `graded_folders`, with no row to untick, as any name without a row is kept. It counts nothing.
- What the settings file lists, in a course never asked: the "special folders" help sheet can still name "Tasks (kept by Undo)" beside "Work that counts for marks". It tells, it does not offer, and it reads the two copy lists only.
- A course folder in which no folder is found but kept ones: the floor's old rule (F11) then counts every name in the pool, a kept one included.

## Checked on the Mac

- Red first, with the contract and the tests only: `GradedFolderChoicesTests`, 3 of 17 tests (four of the five new choices cases, F18, F19 and the new test). The fifth, a name that only looks like one, passes before and after: it guards the other way.
- Green with the product, 127 tests: that class, `SharedRulesContractTests`, `SpecialFoldersHelpTests`, `ExcludedItemsContractTests`, `WizardStructureTests`, `KeptByUndoLeftOffReportTests`. Python `test_contracts.py`: 9.
- Must-fail rows 1 to 3 (Swift) and 4 to 6 (C#) match their files; none was run.
