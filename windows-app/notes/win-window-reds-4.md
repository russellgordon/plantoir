# Window reds of tree fourteen, fourth round

Read from `vm-tools/runs/vmc-int73-head-2026-12-24.txt`; written on a machine that builds nothing: **not built, not run.** Each fault is still there on tree fifteen (4900057a7). Started 11:56, hard stop 12:56.

| Test | Verdict | Cause | Done |
|---|---|---|---|
| `NewCourseWizard.TheCreateButtonReallyMakesACourse` | **PRODUCT, #1165** | See below. | **Edit owed in a held file** (`SidebarPane.Menus.cs`, below); its rule and unit test are on this branch. The window test is left alone |
| `ReferenceNameTaken.ImportAsks...` (twice) | TEST | It looked for the backup INSIDE the Backups row; the sidebar's rows are one flat list to UI Automation (as `ACourseIsMoved...`, third round). Backups was there, so a backup was listed. | `EndToEnd.BackupRow` looks in the window, for that course's own backup; a failure lists the rows. `ImportForReferenceUiTests` had the same look and uses it too |
| `ReferenceNameTaken.NewCourseAsks...` (twice) | TEST, most likely; not proven | A greyed menu item was pressed; the run's stack stops at `PressMenuItem`, so which item is not recorded. By reading, Redo: the test pressed it as soon as the old page was on disk, before the Undo was finished and the menu judged again. | `EndToEnd.PressEditItemOnceLit`: pressed once lit AND named for this step (until then Undo can still name the course made before). **If "was never lit" shows, it is the product**, and the message gives both items and what has the keyboard. If `PressRowMenuItem` is in the stack instead, New Reference Course was greyed |
| `ReferenceGroupsUiTests` | Not in this run | The file holds no result for the class. Its reds on record are those of 479f7aa7c, corrected in `win-window-reds-3.md`, which is on this tree. | Nothing |

## What the teacher sees (#1165)

New Course is closed with nothing selected in the sidebar (a first course, or a folder just opened): the new course's Section 1 opens on the right, but its row is not highlighted. Selected before, another row's highlight going may clear the fault; that is not relied on.

Why, from the TreeView's source (microsoft-ui-xaml, 1.7: `ViewModel.cpp`, `SelectedItemsVector::InsertAt_NoContainsCheck`): a row whose group has not been drawn has no node. `SelectedItem = row` then keeps the row and selects no node. `HighlightTheSelection` did this the moment the selection was set, before the new course was drawn; afterwards `RevealTheSelection` and the later tries found `Tree.SelectedItem` already equal to the row and did nothing. The Mac's list selects by value and has no such step.

The fix: a row is highlighted only once it has its node; the tries that already follow each layout then do it. No wait is added.

## The edit owed

**Applied** on `issue/213-ab-group-keys`, 2026-12-24, over that branch's `RowInTheList` (the same two questions). What follows is as it was owed.

`SidebarPane.*` is held by another writer. Apply with `git apply` (checked against this branch); it needs `SidebarTreePath.IsInTheTree`, which is here. Until it is applied the wizard test stays red.

```diff
diff --git a/windows-app/Plantoir.Tests/ReferenceGroupRowTests.cs b/windows-app/Plantoir.Tests/ReferenceGroupRowTests.cs
index bea2ab471..87c0ae14e 100644
--- a/windows-app/Plantoir.Tests/ReferenceGroupRowTests.cs
+++ b/windows-app/Plantoir.Tests/ReferenceGroupRowTests.cs
@@ -148,6 +148,10 @@ public sealed class ReferenceGroupRowTests
         string sidebar = Source("Views", "SidebarPane.xaml.cs");
         Assert.Contains("RefreshNoMatches(); // A row made again or moved lost its highlight; tried again once the rows are laid out. HighlightTheSelection();", sidebar);
         Assert.Contains("HighlightTheSelection(evenFromAHeading: true); RefreshMinusButton(_window.CurrentSituation());", sidebar);
+        // Never before the row has its node, which would leave it marked selected and never drawn so (#1165).
+        string menus = Source("Views", "SidebarPane.Menus.cs");
+        Assert.Contains("&& IsInTheTree(selection)", Between(menus, "internal void SelectRow(", "Tree.SelectedItem = row;"));
+        Assert.Contains("&& IsInTheTree(selection)", Between(menus, "private void HighlightTheSelection(", "Tree.SelectedItem = target;"));
     }
 
     /// <summary>Ruling 211.1: a selected group shows exactly what nothing selected shows, with courses in the folder and with none; never "Course Not Found".</summary>
diff --git a/windows-app/Plantoir/Views/SidebarPane.Menus.cs b/windows-app/Plantoir/Views/SidebarPane.Menus.cs
index c2147ca5d..5422da72a 100644
--- a/windows-app/Plantoir/Views/SidebarPane.Menus.cs
+++ b/windows-app/Plantoir/Views/SidebarPane.Menus.cs
@@ -63,7 +63,7 @@ public sealed partial class SidebarPane
     internal void SelectRow(SidebarSelection selection)
     {
         if (!Equals(Workspace.Selection, selection)) Workspace.Selection = selection;
-        if (FindRow(_roots, selection) is { } row && !ReferenceEquals(Tree.SelectedItem, row))
+        if (FindRow(_roots, selection) is { } row && IsInTheTree(selection) && !ReferenceEquals(Tree.SelectedItem, row))
         {
             try { Tree.SelectedItem = row; }
             catch (Exception ex) { App.LogDiagnostic($"SelectRow could not highlight the row: {ex.Message}"); }
@@ -119,7 +119,7 @@ public sealed partial class SidebarPane
         if (Workspace.Selection is { } selection)
         {
             var path = SidebarTreePath.To(_roots, row => row.Children, row => Equals(row.Selection, selection));
-            if (path.Count > 0 && path.Take(path.Count - 1).All(group => group.IsExpanded)) target = path[^1];
+            if (path.Take(path.Count - 1).All(group => group.IsExpanded) && IsInTheTree(selection)) target = path[^1];
         }
         var highlighted = Tree.SelectedItem as SidebarRow;
         if (ReferenceEquals(highlighted, target)) return;
@@ -130,6 +130,16 @@ public sealed partial class SidebarPane
         if (fromAHeading) _window.ApplyMenuEnablement();   // the commands act on the selected row again
     }
 
+    /// <summary>
+    /// Whether the selection's row can be highlighted yet. A course just made has
+    /// no nodes for its sections until it is drawn: SelectedItem would then keep
+    /// the row and never draw it as selected, and every later try would find it
+    /// "selected" already (#1165).
+    /// </summary>
+    private bool IsInTheTree(SidebarSelection selection) =>
+        SidebarTreePath.IsInTheTree(SidebarTreePath.To(_roots, row => row.Children, row => Equals(row.Selection, selection)),
+                                    Tree.RootNodes, node => node.Content, node => node.Children);
+
     /// <summary>The way to the row <see cref="RevealTheSelection"/> is bringing on screen, outermost first; null when none is.</summary>
     private IReadOnlyList<SidebarRow>? _toReveal;
 
```

## To re-run

Window: NewCourseWizardUiTests (after the edit), ReferenceNameTakenUiTests, ImportForReferenceUiTests, ReferenceGroupsUiTests, RemoveAndRestoreAskNothingUiTests (the other user of the reveal). Unit: RemoveAndRestoreAskNothingTests, ReferenceGroupRowTests, AfterCreateCourseTests, HarnessSourceRuleTests. Must-fail: `vm-tools/guest/win-reds-4-mustfail.json`, rows 2 and 3 only after the edit.

**Issues.** #1165 stays open until the edit is in and the wizard test is green. #826 and #1002 have no product fault found here; their window proof is owed until ReferenceNameTakenUiTests is green.

**Set aside.** None.
