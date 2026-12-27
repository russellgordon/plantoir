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
        Assert.Contains("rename.Click += (_, _) => onRenameRequested!(item);", source);
        Assert.Contains("remove.Click += (_, _) => chosen = true;", source);
        Assert.Contains("                    chosen = false;\n                    Remove(item);\n                    KeepTheKeyboardHere();\n", source);
        Assert.Contains("list.DoubleTapped += (_, args) =>", source);
        Assert.Contains("if (at is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return;", source);
    }

    /// <summary>
    /// A removal in Course Settings draws the WHOLE form again, a moment
    /// later: the list that had the keyboard is asked for before, and the one
    /// in its place is given it after. In the window:
    /// <c>MarksPoolRemovalUiTests.AFoldersRowHasAMenuAndADoubleClickRenames</c>.
    /// </summary>
    [Fact]
    public void TheListKeepsTheKeyboardWhenTheFormIsDrawnAgain()
    {
        Assert.Contains("panel.Tag = new KeyboardOfAList(title, KeepTheKeyboardHere);", FormBuilders());
        string settings = File.ReadAllText(Path.Combine(
            ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "CourseSettingsView.xaml.cs")).Replace("\r\n", "\n");
        Assert.Contains("        string? list = FormBuilders.ListWithTheKeyboard(Form);\n        BuildForm();\n", settings);
        Assert.Contains("        if (list is not null) FormBuilders.GiveTheKeyboardToTheList(Form, list);\n", settings);
    }

    /// <summary>
    /// Ruling 222.10: in these lists F2 renames the selected folder or does
    /// nothing. It is marked handled BEFORE anything is asked, in every list
    /// the one builder makes, or the Course menu's F2 renames the course.
    /// </summary>
    [Fact]
    public void F2IsSpentInEveryListAndRenamesOnlyTheSelectedFolder()
    {
        string source = FormBuilders().Replace("\r\n", "\n");
        int start = source.IndexOf("        panel.PreviewKeyDown += (_, args) =>\n", StringComparison.Ordinal);
        Assert.True(start >= 0, "the lists do not see F2 on its way down");
        string handler = source[start..source.IndexOf("\n        };", start, StringComparison.Ordinal)];
        Assert.StartsWith("        panel.PreviewKeyDown += (_, args) =>\n        {\n"
                          + "            if (args.Key != Windows.System.VirtualKey.F2) return;\n"
                          + "            args.Handled = true;\n", handler);
        Assert.Contains("if (onRenameRequested is null || !list.IsEnabled) return;", handler);
        Assert.Contains("if (args.KeyStatus.WasKeyDown || addFlyout.IsOpen) return;", handler);
        Assert.Contains("if (Selected() is not { } item || DialogGate.Holds(list.XamlRoot, \"F2\")) return;", handler);
        Assert.EndsWith("            onRenameRequested(item);", handler);
        // Hooked for every list, not only where renaming is offered.
        Assert.DoesNotContain("if (onRenameRequested is not null) panel.PreviewKeyDown", source);
        Assert.Contains("addPanel.PreviewKeyDown += (_, args) =>\n        {\n"
                        + "            if (args.Key == Windows.System.VirtualKey.F2) args.Handled = true;\n        };", source);
    }

    /// <summary>
    /// Ruling 222.10: with a row's menu open F2 renames the folder the menu is
    /// for, and with a note open it does nothing. Both are drawn outside the
    /// list, so each hears the key itself, or the Course menu's F2 answers.
    /// </summary>
    [Fact]
    public void F2InAnOpenMenuOrNoteNeverRenamesTheCourse()
    {
        string source = FormBuilders().Replace("\r\n", "\n");
        Assert.Contains("                if (args.Key != Windows.System.VirtualKey.F2) return;\n"
                        + "                args.Handled = true;\n"
                        + "                if (onRenameRequested is null || !CanRename() || args.KeyStatus.WasKeyDown) return;\n"
                        + "                menu.Hide();\n"
                        + "                onRenameRequested(item);\n", source);
        Assert.Contains("menu.Opened += (_, _) => HearKeysIn(menu.Items[0], heard);", source);
        Assert.Contains("menu.Opened += (_, _) => HearKeysIn(hideItem, SpendF2);", source);
        Assert.Contains("flyout.Opened += (_, _) => HearKeysIn(text, SpendF2);", source);
        // The note leaves the keyboard on its popup, not on its presenter.
        Assert.Contains("if (popup.Child == presenter) Hear(popup);", source);
        Assert.Contains("    internal static void SpendF2(object sender, KeyRoutedEventArgs args)\n    {\n"
                        + "        if (args.Key == Windows.System.VirtualKey.F2) args.Handled = true;\n", source);
    }

    /// <summary>Ruling 222.10: no row of a tick list can be renamed, so F2 does nothing in Marks, the curriculum folders and Sidebar Visibility.</summary>
    [Theory]
    [InlineData("public static StackPanel MembershipToggleList(")]
    [InlineData("public static StackPanel SidebarVisibilityTable(")]
    public void F2DoesNothingInATickList(string builder)
    {
        string source = FormBuilders();
        int start = source.IndexOf(builder, StringComparison.Ordinal);
        Assert.True(start >= 0, builder + " is gone");
        Assert.Contains("panel.PreviewKeyDown += SpendF2;", source[start..source.IndexOf("return panel;", start, StringComparison.Ordinal)]);
    }

    private static string MyProgress() => File.ReadAllText(Path.Combine(
        ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "MyProgressSettingsView.cs")).Replace("\r\n", "\n");

    /// <summary>
    /// Ruling 223.17: in the list of success criteria headings F2 opens the one
    /// selected heading for typing, or does nothing. It is marked handled before
    /// anything is asked, or the Course menu's F2 renames the course.
    /// </summary>
    [Fact]
    public void F2InTheHeadingsOpensTheOneSelectedOrDoesNothing()
    {
        string source = MyProgress();
        Assert.Contains("        _list.PreviewKeyDown += ListPreviewKeyDown;\n", source);
        Assert.Contains("        buttons.PreviewKeyDown += FormBuilders.SpendF2;\n", source);
        int start = source.IndexOf("    private void ListPreviewKeyDown(", StringComparison.Ordinal);
        Assert.True(start >= 0, "the list does not see F2 on its way down");
        string handler = source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Contains("    {\n        if (args.Key != VirtualKey.F2) return;\n        args.Handled = true;\n", handler);
        Assert.Contains("if (args.KeyStatus.WasKeyDown || !_list.IsEnabled || args.OriginalSource is TextBox) return;", handler);
        Assert.Contains("if (_list.SelectedItems.Count != 1 || DialogGate.Holds(_list.XamlRoot, \"F2\")) return;", handler);
        Assert.Contains("if (RowOf(drawn.Id) is not { IsPlaceholder: false } row) return;", handler);
        Assert.EndsWith("        if (row.Open is { } open) TakeTheKeyboard(open.Id);\n        else Rename(row.Name);", handler);
    }

    /// <summary>Ruling 223.17: a heading's menu shows F2 beside Rename and hears it itself; the row opens once the menu has closed.</summary>
    [Fact]
    public void F2InAHeadingsOpenMenuRenamesThatHeading()
    {
        string source = MyProgress();
        Assert.Contains("rename.KeyboardAcceleratorTextOverride = \"F2\";", source);
        Assert.DoesNotContain("KeyboardAccelerators.Add(", source);
        Assert.Contains("            if (args.Key != VirtualKey.F2) return;\n            args.Handled = true;\n"
                        + "            if (!offersRename || args.KeyStatus.WasKeyDown) return;\n"
                        + "            renamesOnceClosed = true;\n            menu.Hide();\n", source);
        Assert.Contains("menu.Opened += (_, _) => FormBuilders.HearKeysIn(menu.Items[0], heard);", source);
        Assert.Contains("            if (!renamesOnceClosed) return;\n            renamesOnceClosed = false;\n            Rename(heading);\n", source);
    }

    /// <summary>The folder's menu shows F2, as text only: a real accelerator there would be a second F2 in the window. Elsewhere F2 stays the Course menu's.</summary>
    [Fact]
    public void TheFoldersMenuShowsF2AndTheCourseMenuKeepsIt()
    {
        string source = FormBuilders();
        Assert.Contains("rename.KeyboardAcceleratorTextOverride = \"F2\";", source);
        Assert.DoesNotContain("KeyboardAccelerators.Add(", source);
        string menus = File.ReadAllText(Path.Combine(
            ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.Menus.cs"));
        Assert.Contains("rename.KeyboardAccelerators.Add(_courseRenameKey);", menus);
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
