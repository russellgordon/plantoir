# 899 u7-19d: notes

Started 20:43, hard stop 21:53. Base 85fedd578.

- Item 1 (u7-19c MEDIUM 1): `structuralRefusal` takes `whenTheUnitWordIsRenamed`; the menu's Add Section passes Round 23 number 2's sentence (the number the sheet would offer). `AddSectionSheet` greys Add Section while `CourseActivity.longChangeHoldReason` (Rename folder, course restore, Unit word) holds, the reason line beside the button; `SectionAdder.addSection` refuses then too, shown in the sheet's warning slot. `structuralHoldReason` now reads its first three holds from `longChangeHoldReason`.
- Item 2 (u7-19c MEDIUM 2): `addClassWaitsForARename` (was `menuNewUnitWaitsForARename`) asks the claim for every `add_next_class` on every surface; the stopped record stays `.menu` and new unit only.
- Item 3 (u7-19c LOW 1): Put Back shows `AssistSectionRestore.whyPutBackWaits` beside its greyed button.
- Item 4: u7-19c row 7 STAYED-GREEN because the test was badly aimed (nothing unsaved, so Save was greyed anyway); the test now makes an unsaved edit and asserts Save comes back after. Row unchanged, repeated as row 6 here.
- Item 5 (u7-14c MEDIUM 1, LOW 2): the Obsidian check is told the named step; another step newest, or it held, answers `notTheNamedStep` (nothing asked, nothing moved, menu re-read); judged again after yes before Obsidian is quit. `choosing` lets one choice run at a time.
- HIG: the Buttons page did not render when fetched live; the reason line follows Course Settings' Save line (same pattern, secondary callout beside the button).
- Classes: UnitWordRenameHoldsTests, EditUndoCommandsTests, UndoObsidianHoldTests, SectionAdderTests (91 tests) and 34 source readers and Unit word classes (339 tests), all green.

Set aside: none.
