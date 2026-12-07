# 873-9d3f: the menu comes back when the copy ends (review 3e's MEDIUM and LOWs 1 to 3), 2026-12-07

Branch `issue/873-9d3f-the-menu-comes-back-when-the-copy-ends`, stacked on `origin/issue/873-9d1f-an-alert-waits-and-quitting-asks-during-the-copy` at 758298b30. Tests first: df46d1673 (built and run in VM A before it was pushed). Product: 0d67191d9, then the head named in the hand-back (these notes). No `contracts/` change, no mac change, no new words, no tooltip change.

## Built

1. MEDIUM 1. `SectionDetailView.OnCopyMarkChanged` and `OnFolderRenameChanged` now call `_window.ApplyMenuEnablement()` after `RefreshChrome()` on the view's thread, as `OnDeployedFolderShowsChanged` does. The window's own refresh for the mark runs before the view's redraw, and the menu reads the buttons, so Section > Preview and Deploy... (and Ctrl+Shift+P, Ctrl+Shift+D) were left greyed until something else set the menu. Now they come back the moment the copy (or the rename) ends, in every window of the folder, by the event. The mac checks its menu at the key press.
2. LOW 1. 9d3's notes and the UI test's comment are corrected: the restore's own `Building` lease greys nothing in its own app (`HeldBy` drops this process's pid), so the copy fact alone greys the buttons during the archive and the UI test turns red without it. `vm-tools/guest/873-9d3-mustfail.json` row 3 now names the UI test (`"suite": "ui"`); the same change is kept as row 6 against the unit pin.
3. LOW 2. `TookTheStart` lets go of `_buildWork` and `_previewWork` before taking them again.
4. LOW 3. `WorkLease.Take` builds its file path through `WorkingFolder.Resolved`, as `SidebarPane.ZipKey` does, so the count (and the file written and removed) is one per folder however it is spelled. The mac canonicalises its key (`WorkLeaseRegistry.Wanted`, #189).
5. Also rides. `DialogTitleScanTests` census for `Views/SectionDetailView.xaml.cs` is 18 (9d3's "Cannot Deploy Yet" while a copy is saved: one OK button, the same shape as the rename's; the scan keeps no title list it must join).

## No UI test for the menu's return

The held-copy seam of 9d1 holds only the whole-course restore, and that restore selects the course row when it ends, which redraws the menu itself; a key press after it cannot tell the fix from the fault. So the order is pinned from the source (`TheMenuIsSetAgainAfterTheButtonsAreRedrawn`), as 9d3's other pins are.

## Tests (red at df46d1673, VM A: 4 of 11 in the run with DialogTitleScanTests)

- `CopyGreysPreviewAndDeployTests.TheMenuIsSetAgainAfterTheButtonsAreRedrawn` (both rows: the copy handler and the rename handler).
- `CopyGreysPreviewAndDeployTests.TheStartLetsGoOfTheLeasesItHeldBeforeTakingThemAgain`.
- `WorkLeaseContractTests.TwoSpellingsOfOneFolderShareOneCount` (forward slashes and a `courses\..` segment).
- `DialogTitleScanTests` 7 of 7 at the tests-first commit (the census line rides there).

## Runs (VM A, once each, at 0d67191d9)

Unit, one run of CopyGreysPreviewAndDeployTests, WorkLeaseContractTests, FolderRenameButtonsTests, PreviewStartRecordTests, SubjectMenusContractTests, NamedGapLedgerTests, UndoWriterScanTests, DialogTitleScanTests, QuestionDialogScanTests: 98 of 98. UI WholeCourseRestoreUiTests 6 of 6.

## Must-fail lines

`vm-tools/guest/873-9d3f-mustfail.json`, three rows, ASCII, each `old` once at the head. Not run by the writer.

1. The copy handler sets the menu before `RefreshChrome` again: `TheMenuIsSetAgainAfterTheButtonsAreRedrawn` (the `OnCopyMarkChanged` row).
2. The let-go removed from `TookTheStart`: `TheStartLetsGoOfTheLeasesItHeldBeforeTakingThemAgain`.
3. The key as spelled (`WorkingFolder.Resolved` taken out of `Take`): `TwoSpellingsOfOneFolderShareOneCount`.

## For documentation 12

When a copy of a course is saved (Back Up Now, a restore's archive) or a Rename folder ends, the Section menu's Preview and Deploy..., and their keys, are available again at once in every window, without a click elsewhere.

## Parked

None new. Review 3e's two questions for Russell stay parked there.
