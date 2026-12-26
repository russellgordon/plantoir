using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #191: each of the four window-level keys — on menu items since #488 — asks
/// <c>DialogGate.Holds</c> before doing anything, so none of them acts under
/// a modal dialog (F2 would otherwise raise a second ContentDialog that WinUI
/// refuses and the app swallows — a key that silently does nothing). A source
/// scan, because the items live in the WinUI project this suite cannot
/// load; <c>Plantoir.UiTests.AcceleratorUnderDialogUiTests</c> presses the key.
/// </summary>
public class AcceleratorDialogGateTests
{
    private static string Menus => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.Menus.cs"));

    /// <summary>
    /// Since #488 the four keys #191 guarded are on MENU ITEMS, and every item's
    /// key and click go through <c>MainWindow.Invoke</c>, whose first act is
    /// <c>DialogGate.Holds</c> for a key (or <c>IsOpen</c> for a click).
    /// </summary>
    [Theory]
    [InlineData("Ctrl+O")]
    [InlineData("Ctrl+N")]
    [InlineData("Ctrl+Shift+R")]
    [InlineData("F2")]
    [InlineData("F1")]   // Help ▸ Plantoir Help (#491)
    public void TheKeyIsOnAMenuItemWhoseRunAsksTheDialogGateFirst(string key)
    {
        Assert.Contains($", \"{key}\")", Menus);   // Key(…, "<key>") on an Add(…) line
        var invoke = Regex.Match(Menus, @"private void Invoke\(Item\? item, Action\? run, string\? keyName, SidebarSelection\? row, object\? detail = null\)\s*\{(?<body>.*?)if \(held\) return;", RegexOptions.Singleline);
        Assert.True(invoke.Success, "MainWindow.Invoke was not found in MainWindow.Menus.cs.");
        Assert.Contains("DialogGate.Holds(root, keyName)", invoke.Groups["body"].Value);
        Assert.Contains("window.Invoke(item, run, name);", Menus);   // every accelerator goes through it
    }

    /// <summary>
    /// The sidebar's Delete key (#491 item 5) is NOT a menu-item key — on an
    /// item it would take Delete from every text field — so it lives on the
    /// tree's KeyDown, which asks the gate itself before it selects or runs
    /// anything.
    /// </summary>
    [Fact]
    public void TheSidebarsDeleteKeyAsksTheDialogGateFirst()
    {
        string sidebar = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        int start = sidebar.IndexOf("private void Tree_KeyDown(", StringComparison.Ordinal);
        Assert.True(start > 0);
        int gate = sidebar.IndexOf("DialogGate.Holds(XamlRoot, \"Delete\")", start, StringComparison.Ordinal);
        int select = sidebar.IndexOf("SelectRow(selection)", start, StringComparison.Ordinal);
        int run = sidebar.IndexOf("_window.RunFromTheSidebar(item, row?.Selection)", start, StringComparison.Ordinal);
        Assert.True(gate > start && select > gate && run > select, $"gate {gate}, select {select}, run {run}");
    }

    /// <summary>
    /// #949 E3's review, MEDIUM 1: Edit ▸ Undo's Ctrl+Z and Redo's Ctrl+Y are
    /// item keys, so they pass <c>Invoke</c>'s <c>DialogGate.Holds</c>, and
    /// the choice itself asks the gate before anything else, so no step moves
    /// under an open dialog (a refusal's own, or any other).
    /// </summary>
    [Fact]
    public void EditUndoAndRedoDoNothingUnderADialog()
    {
        string edit = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"));
        Assert.Contains("Key(VirtualKey.Z, VirtualKeyModifiers.Control, \"Ctrl+Z\"), () => ChooseEditItem(backward: true))", edit);
        Assert.Contains("Key(VirtualKey.Y, VirtualKeyModifiers.Control, \"Ctrl+Y\"), () => ChooseEditItem(backward: false))", edit);
        var choose = Regex.Match(edit, @"private async void ChooseEditItem\(bool backward\)\s*\{(?<body>.*?)if \(_editShown is not", RegexOptions.Singleline);
        Assert.True(choose.Success, "ChooseEditItem's first lines were not found.");
        Assert.Contains("if (DialogGate.IsOpen(Content?.XamlRoot)) return;", choose.Groups["body"].Value);
    }

    [Fact]
    public void NoKeyIsLeftOnTheWindowsRoot()
    {
        string xaml = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml"));
        Assert.DoesNotContain("KeyboardAccelerator ", xaml);
    }
}
