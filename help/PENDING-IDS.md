# Ids Help still waits for (v2.0.0)

For whoever integrates Help. The ids below name things that are not on
`int/69-tenth-window`, so the checker would refuse them today. Add each one to
its registry when its branch has merged, then delete its row. Until then a page
describes the thing in its own words, and `help/moving/` holds a line for it.

## Merged with `int/73-fourteenth-window`

`assist-wording#wording.menuRollOverWordUsed` can now be cited with `{{say:}}`;
`menuRollOverStudentsWillOpen` holds a placeholder: describe it.

## `issue/1089-a-sidebar-row-marks` (#1089)

The marks are drawings with words beside them, and need no menu id. If a page
names one, add it to `controls.json` from `app-rules#sidebarRowMarks.words`:
`deploying`, `buildingThePreview`, `previewOpen`. (`deployedToday` and
`deployedOnAnotherDay` hold placeholders: describe them.)
