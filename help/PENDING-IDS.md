# Ids Help still waits for (v2.0.0)

For whoever integrates Help. The ids below name things that are not on
`int/69-tenth-window`, so the checker would refuse them today. Add each one to
its registry when its branch has merged, then delete its row. Until then a page
describes the thing in its own words, and `help/moving/` holds a line for it.

## Merged with `int/73-fourteenth-window`: two ids not added

`deployingPartAccountConnected` (`shared-rules#deployTokens.accountRow.connected`)
holds a placeholder for the service, so the pages describe it. `customAddressNotValidButton`
(`shared-rules#deployTokens.customAddressNotValid.button`) is named by no page yet.
`assist-wording#wording.menuRollOverWordUsed` can now be cited with `{{say:}}`;
`menuRollOverStudentsWillOpen` holds a placeholder: describe it.

## `issue/1089-a-sidebar-row-marks` (#1089)

The marks are drawings with words beside them, and need no menu id. If a page
names one, add it to `controls.json` from `app-rules#sidebarRowMarks.words`:
`deploying`, `buildingThePreview`, `previewOpen`. (`deployedToday` and
`deployedOnAnotherDay` hold placeholders: describe them.)

## #1070 (curriculum connections; no branch on the remote yet)

Three labels are typed by hand on `coverage` and `course-settings`, because the
setting is ruled but not built. When #1070 lands, add an id for each to
`controls.json` and swap the typed words for the tokens:

| Label typed | Where |
|---|---|
| Curriculum connections (the setting's name) | `coverage`, `course-settings` |
| Listed in full | `coverage`, `course-settings` |
| Folded into a box | `coverage`, `course-settings` |

## The restore issue (#1163, ruling 211.22)

A label the page describes in its own words until it lands:

| Label | Pages | Waits on |
|---|---|---|
| Try Again (the sheet after tidying up fails; its other button is Done) | `backups` | #1163 |
