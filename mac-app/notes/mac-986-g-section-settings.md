# #986 g (Mac): one set of section settings, for the section you choose

Started 01:29 on 2026-12-23, hard stop 03:29. Base `origin/dev` 14e36f706.

## The invariant
Course Settings shows one group of section settings, and it always belongs to the section named in the "Settings for" pop-up button.

## What was built
- `ChosenSectionSettingsView` (new): the group "Section Settings", the button under the heading as drawn, then `SectionSettingsView` for the chosen section. `sectionPreviews` is the empty place for 986-h, between the button and the controls.
- The choice is `CourseSettingsSession.chosenSection`; the Advanced part's open state is there too, so choosing another section does not close it.
- The controls are inside a `ForEach` over a list of one, so a different section means new controls. A field being edited leaves the window, which ends its edit for the section it was typed for.
- Swatches and headline sample: `showsSample` and `showsPairingSample`, false in Course Settings, true in the new-course sheet.

## HIG, read live on 2026-12-23
- Pop-up buttons: "Use a pop-up button to present a flat list of mutually exclusive options or states." "Give people a way to predict a pop-up button's options without opening it. For example, you can use an introductory label". Hence the printed "Settings for".
- Settings: "Restore the most recently viewed pane." Hence the choice survives the Planning tab.
- Layout: "Group related items to clearly express related information or functions."

## Tests
`ChosenSectionSettingsTests`, 12, on the real page in a real window. Red on the old form: 16 failures in 9 of the first 11 (`[1, 2, 3, 4, 5, 6]` where one set was expected, no button, the headline sample still there, 57 points between the scheme and the fonts); the other two hold the words and the new-course sheet's samples.
`SaveEnablesTests.testASectionTogglePressedInTheRealWindowEnablesSave` now presses Section 1's switch: Section 2's is not in the window until it is chosen.

The page names its window (title and subtitle), and the accessibility tree reads both as one title, so a test that finds its window by title must clear the subtitle.

## Must-fail rows
`vm-tools/guest/mac-986-g-section-settings-mustfail.json`, 11 rows; the first 10 have been run by script, row 11 (choosing a section writes nothing) has not.

## Owed on the merged tree (with 986-b)
Once a change is written as its edit ends: a domain being typed when another section is chosen is written once, for its own section (one step, `custom_domains`). It cannot be written on this branch, where nothing is written without Save. The class must then wait for the autosave before `tearDown` deletes its folder.
Help (`section-look`, `destinations`, `course-settings`, `add-section`) is written with 986-h.
