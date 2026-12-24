namespace Plantoir.Tests;

/// <summary>
/// #269 (mac #266) is visual, so its behaviour is driven by
/// <c>ListTablesUiTests</c> (opt-in, unproven while the desktop was locked).
/// This pins the two rules a reviewer could "tidy" away without a window to
/// see it: a DISABLED list ignores Delete (the mac's keys were not stopped by
/// <c>.disabled</c>), and − and Delete share ONE removal path, which asks
/// nothing and is greyed for what the course needs (#986 f).
/// </summary>
public class ListTablesSourceTests
{
    private static string FormBuilders() => File.ReadAllText(Path.Combine(
        ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "FormBuilders.cs"));

    [Fact]
    public void ADisabledListIgnoresDeleteAndMinus()
    {
        string source = FormBuilders();
        Assert.Contains("if (args.Key != Windows.System.VirtualKey.Delete || !list.IsEnabled) return;", source);
        Assert.Contains("if (!list.IsEnabled || Selected() is not { } item) return;", source);
    }

    [Fact]
    public void MinusAndDeleteShareOneRemovalPath()
    {
        string source = FormBuilders().Replace("\r\n", "\n");
        Assert.Contains("removeButton.Click += (_, _) => RemoveSelected();", source);
        // With − greyed, Delete stops before the removal; the keyboard then stays in the table.
        Assert.Contains("            if (!removeButton.IsEnabled) return;\n            RemoveSelected();\n            KeepTheKeyboardHere();\n", source);
        Assert.Contains("list.SelectionChanged += (_, _) => GreyRemove();", source);
    }

    /// <summary>A row's menu and a double-click, the mac's: Remove left out for what the course needs (specialNames.neededItemsAreGreyed), through the one removal path.</summary>
    [Fact]
    public void ARowHasTheMacsMenuAndADoubleClickRenames()
    {
        string source = FormBuilders().Replace("\r\n", "\n");
        Assert.Contains("entry.ContextFlyout = RowMenu(item, display);", source);
        // Drawn after the row is known to be needed, or Remove would be offered on it.
        Assert.True(source.IndexOf("neededAsDrawn.Add(item);", StringComparison.Ordinal)
                    < source.IndexOf("entry.ContextFlyout = RowMenu(item, display);", StringComparison.Ordinal), "the menu is made before the row's protection is known");
        Assert.Contains("bool canRemove = !neededAsDrawn.Contains(item);", source);
        Assert.Contains("if (canRemove)\n            {\n                if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());", source);
        Assert.Contains("rename.Click += (_, _) => onRenameRequested(item);", source);
        Assert.Contains("remove.Click += (_, _) => { removed = true; Remove(item); };", source);
        Assert.Contains("menu.Closed += (_, _) => { if (removed) KeepTheKeyboardHere(); };", source);
        Assert.Contains("list.DoubleTapped += (_, args) =>", source);
        Assert.Contains("if (at is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return;", source);
    }

    /// <summary>A removal asks nothing; a row that became needed says nothing and is drawn again (specialNames.neededItemsAreGreyed).</summary>
    [Fact]
    public void ARemovalAsksNothingAndANeededRowSaysNothing()
    {
        string source = FormBuilders();
        Assert.DoesNotContain("ConfirmRemoval", source);
        Assert.DoesNotContain("ShowAt(", source);
        Assert.DoesNotContain("now.Reason", source);
        // Only the info button leaves the trail line, in the list and in the ticks.
        Assert.Equal(2, source.Split("onRemovalBlocked?.Invoke(").Length - 1);
        // Every row's tick is drawn again when one of them is pressed.
        Assert.Contains("foreach (Action redraw in redraws) redraw();", source);
        Assert.Contains("check.IsEnabled = !wanted;", source);
    }

    /// <summary>
    /// The New Course wizard draws its lists from what the teacher has chosen
    /// so far, so whatever moves an answer must draw every list that asks it:
    /// the switches the Marks list too, and each folder list the other one.
    /// </summary>
    [Fact]
    public void TheWizardsSwitchesAndListsRedrawWhatTheyMove()
    {
        string source = File.ReadAllText(Path.Combine(
            ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "NewCourseDialog.cs"));
        foreach (string toggle in new[] { "prepopToggle", "skeletonToggle", "curriculumToggle", "coverageToggle" })
        {
            int start = source.IndexOf($"{toggle}.Toggled += (_, _) =>", StringComparison.Ordinal);
            Assert.True(start >= 0, $"{toggle} has no handler");
            string handler = source[start..source.IndexOf("};", start, StringComparison.Ordinal)];
            Assert.True(handler.Contains("RebuildStructureLists();"), $"{toggle} leaves the Marks list as it was");
        }
        Assert.Contains("v => _sharedFolders = v, () => { RebuildMarksList(); _redrawPerSectionFolders?.Invoke(); }", source);
        Assert.Contains("v => _perSectionFolders = v, () => { RebuildMarksList(); _redrawSharedFolders?.Invoke(); }", source);
        Assert.Contains("givesRedraw: redraw => _redrawSharedFolders = redraw", source);
        Assert.Contains("givesRedraw: redraw => _redrawPerSectionFolders = redraw", source);
    }
}
