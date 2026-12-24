# Window reds of tree 479f7aa7c, third round

Written on a machine that builds nothing: **not built, not run.** Everything below is by reading, and the "steadied" ones are proven only by the next run. No product file is changed.

| Test | Verdict | Evidence | Done |
|---|---|---|---|
| `ReturningShowsTheDeploy…` (twice) | PRODUCT, #1148 | The panel says Done, and Deploy is still grey 10 s later. Since 2926395cc the run counts as going on until its Undo step is made (`MultiDestinationDeployRunner`, `_isRecordingItsStep`), and 1,200 pages take longer. The teacher sees a finished deploy with Deploy grey a while; the window no longer freezes. | Left, as asked |
| `AMarkedHeadingWaits…` (twice) | **UNDECIDED** | The removal is in the file (`["I can"]`); the marked row's own step was not there 10 s later. `AMarkedRowWaitsWhileAnotherIsRemoved…` makes the same two steps with the real write and passes. Read right: the list, the autosave, the write, the view. Read as possible: a late second step, since it waits until the first one's `SayWhatThereIsToDo` has asked `schtasks`; or a refused one. If it never comes, a heading the teacher retyped is not saved. | Each step waited for by itself; a failure prints the clock, the trail's end, the box, the rows and any dialog, which tells late from refused from never made |
| `AnEmptiedName…` (twice) | TEST | The club deploys to Netlify by default; the first reading of Deploy was taken before the token store had answered "not saved" (#1129), the second after. | The club deploys to a folder; the button's reason is printed |
| `TheFourAccelerators…` (twice) | TEST | The query for the folder picker threw `E_UNEXPECTED` while the picker opened (first) or closed (again). | An unanswered query is neither "open" nor "gone" (`EndToEnd.FolderPickerIsGone`, used by `ChooseInFolderPicker` too) |
| ReferenceGroups `TheDeleteKeyRemoves…`, `AGroupsRow…` (UP), `AHeadingClicked…` (HOME) (twice) | TEST, most likely; not proven | A key was typed straight after a click with nothing waited for, and the two reach the window by different ways. `SidebarDeleteKeyUiTests` waits for the click and passes on the same tree. The key's path in the product reads right. | `SelectTheRow`: the row is selected, then has the keyboard, then the key. Two messages: "did not select it", "does not have the keyboard". **If either still shows, or the key still does nothing after both, it is the product** |
| ReferenceGroups `ACourseIsMoved…` (twice) | TEST | It looked for the course INSIDE the group's row; the sidebar's rows are one flat list to UI Automation. The second run's click fell on a submenu still opening. | Asked by place, before and after; the item pressed by its Toggle pattern |
| `AnIdTyped…` (once) | TEST, stale | The Account ID is stored when the field is left (#899 Win-33). | The field is left, as in the test beside it |
| `RollOverOntoANewAddress…` (once) | TEST | The address was read before it had followed the box. | Waited for |
| `RollOverStoppedByAPage…` (once) | TEST | UI Automation timed out on the press. | A press not answered in time is a press: never made twice, the next wait tells. Queries guarded |
| `TheMenusDraw…` (once) | TEST | The Classes menu was asked to open while the Section menu was closing. | Asked again only while it says it is shut |
| `ARestoreThatKept…` (once) | TEST | UI Automation timed out inside `OpenDialog`. | Asked again. `OpenDialog` itself is not changed: a time-out must not read as "no dialog" |
| `DeployGreysWithItsReason…` (once) | TEST | As `AnEmptiedName…`: the token answer came in the middle. | The course deploys to a folder; the reason is printed |

`origin/issue/213-ab-group-keys` fixes none of the four ReferenceGroups reds and does not touch those tests; it adds one test to the file, after `TheDeleteKeyRemovesTheSelectedGroup`. That new test types F2 right after a click on the group's row: use `SelectTheRow` there once both are in one tree.

**To re-run.** Window: ReferenceGroupsUiTests, MyProgressSettingsUiTests, CourseSettingsAutosaveUiTests, AcceleratorUnderDialogUiTests, OutsideDeployGreysUiTests, SettingsUiTests, SectionVerbsUiTests, WholeCourseRestoreUiTests, SectionAndClassesUiTests, OpenRecentUiTests, MenuGreysUnderADialogUiTests, DeployFolderUiTests. Unit: HarnessSourceRuleTests.

**Set aside.** None.
