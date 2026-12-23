# Mac #595: My progress in Course Settings (piece 3k-1)

Started 13:58 on 2026-12-23; hard stop 17:18. Base `origin/dev` 7eb114a4c. Rules: `contracts/shared-rules.json` > `myProgress.settings`; keys: `documentation/08-course-config-reference.md`.

HIG, read live 2026-12-23:
- Lists and tables: "If you don't include a column heading in a single-column table view, use a label or a header to help people understand the context." The list has its label above and no column heading.
- Toggles: "Clearly identify the setting, view, or content the toggle affects." The switch is the form's own toggle, as every other switch in Course Settings.
- Settings: "Minimize the number of settings you offer." Nothing beyond the switch and the list.

How it is built:
- `SuccessCriteriaHeadings` holds the rules (order, repeats, blank); `SuccessCriteriaHeadingsList` the rows, the selection and the row being typed in; `MyProgressSettingsView` draws them.
- What is typed goes into the settings at each keystroke already in its place, so closing the window or quitting mid-row writes a tidy list. `SettingsAutosave` holds the setting back until the edit ends; the table tells it, because told from the box in the cell (`writtenWhenTheEditEnds`) a keystroke was written (run `595-green-1`). The other rows stay where they were until the edit ends.
- Several rows may be selected (Round 43 rulings 59 and 71, which the brief did not name). Rows that come back from outside the list are selected, which is how Undo highlights them.
- The list is greyed while the switch is off, as "Explain the map on the page" is.
