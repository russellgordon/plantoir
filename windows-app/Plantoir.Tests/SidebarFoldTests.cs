using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>Which folds of the sidebar are the teacher's, and which are WinUI's own and undone (#1164).</summary>
public sealed class SidebarFoldTests
{
    private readonly SidebarFold _fold = new();
    private readonly object _group = new();
    private readonly object _anotherRow = new();

    [Fact]
    public void APressOnTheRowThatFoldedMakesItTheTeachers()
    {
        _fold.Folded(_group);
        _fold.Pressed(_group);
        Assert.True(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AKeyThatFoldsOnTheRowThatFoldedMakesItTheTeachers()
    {
        _fold.Folded(_group);
        _fold.KeyPressed(_group, isAKeyThatFolds: true);
        Assert.True(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AFoldWithNoInputIsNot()
    {
        _fold.Folded(_group);
        Assert.False(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AClickOnAnotherRowThenWindowsFoldsIsNot()
    {
        _fold.Pressed(_anotherRow);
        _fold.Folded(_group);
        Assert.False(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AClickOrAKeyOnTheGroupItselfBeforeWindowsFoldsItIsNot()
    {
        _fold.Pressed(_group);
        _fold.KeyPressed(_group, isAKeyThatFolds: true);
        _fold.Folded(_group);
        Assert.False(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AnInputOnAnotherRowAfterWindowsFoldedIsNot()
    {
        _fold.Folded(_group);
        _fold.Pressed(_anotherRow);
        _fold.Pressed(null);
        _fold.KeyPressed(_anotherRow, isAKeyThatFolds: true);
        Assert.False(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AnyOtherKeyIsNot()
    {
        _fold.Folded(_group);
        _fold.KeyPressed(_group, isAKeyThatFolds: false);
        Assert.False(_fold.WasTheTeachers(_group));
    }

    [Fact]
    public void AnInputCountsForOneFoldOnly()
    {
        _fold.Folded(_group);
        _fold.Pressed(_group);
        Assert.True(_fold.WasTheTeachers(_group));
        _fold.Folded(_group);
        Assert.False(_fold.WasTheTeachers(_group));
    }

    /// <summary>A redraw between the fold and its judgement must not open the row: it would undo the teacher's fold.</summary>
    [Fact]
    public void ARowThatFoldedIsLeftAloneUntilItIsJudged()
    {
        Assert.False(_fold.IsNotJudgedYet(_group));
        _fold.Folded(_group);
        _fold.Pressed(_group);
        Assert.True(_fold.IsNotJudgedYet(_group));
        Assert.True(_fold.WasTheTeachers(_group));
        Assert.False(_fold.IsNotJudgedYet(_group));
        string sidebar = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        int opens = sidebar.IndexOf("private void OpenIfItWantsToBe(", StringComparison.Ordinal);
        Assert.Contains("if (_fold.IsNotJudgedYet(row)) return;", sidebar[opens..sidebar.IndexOf("container.IsExpanded = true;", opens, StringComparison.Ordinal)]);
    }

    /// <summary>The pane tells the class of each fold and each input, with the row it was on, and reads no clock. Read as source: this suite cannot open a window.</summary>
    [Fact]
    public void ThePaneTellsWhichRowAndWhichKey()
    {
        string sidebar = Regex.Replace(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")), @"\s+", " ");
        Assert.Contains("_fold.Pressed(RowHolding(args.OriginalSource))), true);", sidebar);
        Assert.Contains("_fold.KeyPressed(RowHolding(args.OriginalSource), isAKeyThatFolds: args.Key is Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Subtract)), true);", sidebar);
        int collapsed = sidebar.IndexOf("private void Tree_Collapsed(", StringComparison.Ordinal);
        string judged = sidebar[collapsed..sidebar.IndexOf("public void Attach(", collapsed, StringComparison.Ordinal)];
        Assert.True(judged.IndexOf("_fold.Folded(row);", StringComparison.Ordinal) is > 0 and var told
                    && told < judged.IndexOf("TryEnqueue(", StringComparison.Ordinal), "the fold is not told before it is judged");
        Assert.Contains("if (_fold.WasTheTeachers(row))", judged);
        Assert.DoesNotContain("UtcNow", judged);
    }

    /// <summary>
    /// Between a group's fold and its judgement the selected row in it is not highlighted again: it would stay
    /// highlighted inside the folded group, and the next filter letter took the app down (#1164). Read as source.
    /// </summary>
    [Fact]
    public void ARowUnderAFoldNotJudgedYetIsNotHighlighted()
    {
        string menus = Regex.Replace(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.Menus.cs")), @"\s+", " ");
        int start = menus.IndexOf("private void HighlightTheSelection(", StringComparison.Ordinal);
        int waits = menus.IndexOf("Equals(row.Selection, chosen)).Any(_fold.IsNotJudgedYet)) return;", start, StringComparison.Ordinal);
        Assert.InRange(waits, start, menus.IndexOf("Tree.SelectedItem = target;", start, StringComparison.Ordinal));
    }

    /// <summary>
    /// A row still highlighted when it leaves the list took the app down (#1164): the highlight comes off
    /// before every removal. Read as source: this suite cannot open a window.
    /// </summary>
    [Fact]
    public void TheHighlightComesOffARowBeforeItLeavesTheList()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string sidebar = "";
        foreach (string file in new[] { "SidebarPane.xaml.cs", "SidebarPane.Reference.cs" })
            sidebar += Regex.Replace(File.ReadAllText(Path.Combine(views, file)), @"\s+", " ");
        Assert.Contains("{ TakeTheHighlightOffWhatLeaves(current.Where(row => !desired.Contains(row))); for (int i = current.Count - 1;", sidebar);
        Assert.Contains("{ TakeTheHighlightOffWhatLeaves([current[at]]); current.RemoveAt(at); }", sidebar);
        MatchCollection removals = Regex.Matches(sidebar, @"_roots\.Remove\((\w+)\)");
        Assert.Equal(3, removals.Count);
        foreach (Match removal in removals)
            Assert.Contains($"TakeTheHighlightOffWhatLeaves([{removal.Groups[1].Value}]); {removal.Value};", sidebar);
    }
}
