using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E3b: Edit ▸ Cut, Copy and Paste are greyed when they can do nothing in
/// the text box that has the keyboard, and the menu lists them after Undo and
/// Redo, below a separator, with their keys shown but never registered (the
/// text box's own keys do the work, so nothing is handled twice).
/// </summary>
public class EditClipboardItemsTests
{
    private static string EditMenu => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"));

    [Fact]
    public void NoTextBoxGreysAllThree()
    {
        Assert.Equal((false, false, false), EditClipboardItems.Enabled(null, aProblemIsChosen: false));
    }

    [Fact]
    public void NothingSelectedLeavesOnlyPaste()
    {
        Assert.Equal((false, false, true), EditClipboardItems.Enabled(new EditClipboardBox(0, false, true), aProblemIsChosen: true));
    }

    [Fact]
    public void NothingToPasteGreysPaste()
    {
        Assert.Equal((true, true, false), EditClipboardItems.Enabled(new EditClipboardBox(4, false, false), aProblemIsChosen: false));
    }

    [Fact]
    public void AReadOnlyBoxOnlyCopies()
    {
        Assert.Equal((false, true, false), EditClipboardItems.Enabled(new EditClipboardBox(4, true, true), aProblemIsChosen: false));
    }

    /// <summary>#1235 (ruling 306.4): with no text box, Copy, and only Copy, acts on the chosen problem.</summary>
    [Fact]
    public void AChosenProblemCanBeCopied()
    {
        Assert.Equal((false, true, false), EditClipboardItems.Enabled(null, aProblemIsChosen: true));
        Assert.Contains("section?.CopyTheChosenProblem();", EditMenu);
    }

    [Fact]
    public void TheItemsFollowRedoBelowASeparatorWithTheirKeysShownNotRegistered()
    {
        string edit = EditMenu;
        int redo = edit.IndexOf("\"editRedo\"", StringComparison.Ordinal);
        int separator = edit.IndexOf("edit.Add(new MenuFlyoutSeparator());", StringComparison.Ordinal);
        int cut = edit.IndexOf("\"editCut\"", StringComparison.Ordinal);
        int copy = edit.IndexOf("\"editCopy\"", StringComparison.Ordinal);
        int paste = edit.IndexOf("\"editPaste\"", StringComparison.Ordinal);
        Assert.True(redo > 0 && separator > redo && cut > separator && copy > cut && paste > copy,
                    $"redo {redo}, separator {separator}, cut {cut}, copy {copy}, paste {paste}");
        Assert.Contains("ShowTheKey(_editCutItem, \"Ctrl+X\")", edit);
        Assert.Contains("ShowTheKey(_editCopyItem, \"Ctrl+C\")", edit);
        Assert.Contains("ShowTheKey(_editPasteItem, \"Ctrl+V\")", edit);
        Assert.DoesNotContain("VirtualKey.X", edit);
        Assert.DoesNotContain("VirtualKey.C,", edit);
        Assert.DoesNotContain("VirtualKey.V", edit);
    }

    [Fact]
    public void TheItemsAreGreyedFromTheBoxTheMenusTook()
    {
        string edit = EditMenu;
        Assert.Contains("ApplyTheClipboardItems(box);", edit);
        Assert.Contains("EditClipboardItems.Enabled(", edit);
    }
}
