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
        string source = FormBuilders();
        Assert.Contains("removeButton.Click += (_, _) => RemoveSelected();", source);
        Assert.Contains("if (removeButton.IsEnabled) RemoveSelected();", source);
        Assert.Contains("list.SelectionChanged += (_, _) => GreyRemove();", source);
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
}
