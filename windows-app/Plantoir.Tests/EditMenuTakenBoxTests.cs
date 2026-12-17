using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E3c (the review of E3b, MEDIUM 1): an Edit item (Undo, Cut, Copy,
/// Paste) acts on the text box that had the keyboard at the moment the menu
/// took it, or on none; never on a box remembered from an earlier pass, one no
/// longer loaded, or one in another window. The rule is judged by
/// <see cref="EditMenuTakenBox{TBox}"/> from plain facts; the window feeds it
/// from the focus move itself (the source checks below).
/// </summary>
public class EditMenuTakenBoxTests
{
    private sealed class Box(string name)
    {
        public string Name { get; } = name;
        public bool StillHere { get; set; } = true;
    }

    private static bool StillHere(Box box) => box.StillHere;

    private static string EditMenu => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"));

    private static string Menus => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.Menus.cs"));

    [Fact]
    public void TheKeyboardRouteActsOnTheBoxItLeft()
    {
        var taken = new EditMenuTakenBox<Box>();
        var name = new Box("name");
        // Tab to the Edit title, then Enter: the keyboard moves from the box to the menu bar, then into the menu.
        taken.KeyboardMoves(fromTheMenus: false, intoTheMenus: true, leftBox: name);
        taken.KeyboardMoves(fromTheMenus: true, intoTheMenus: true, leftBox: null);
        Assert.Same(name, taken.ToActOn(keyboardInTheMenus: true, focused: null, StillHere));
    }

    [Fact]
    public void AnEarlierPassIsNeverUsed()
    {
        var taken = new EditMenuTakenBox<Box>();
        var earlier = new Box("earlier");
        taken.KeyboardMoves(false, true, earlier);
        // The menu closes and the keyboard goes back to the page.
        taken.KeyboardMoves(true, false, null);
        // Later the menus take the keyboard from something that is not a text box.
        taken.KeyboardMoves(false, true, null);
        Assert.Null(taken.ToActOn(true, null, StillHere));
    }

    [Fact]
    public void TheKeyboardLeavingTheMenusForgetsTheBox()
    {
        var taken = new EditMenuTakenBox<Box>();
        taken.KeyboardMoves(false, true, new Box("name"));
        taken.KeyboardMoves(true, false, null);
        Assert.Null(taken.ToActOn(true, null, StillHere));
    }

    [Fact]
    public void ABoxNoLongerHereIsNotActedOn()
    {
        var taken = new EditMenuTakenBox<Box>();
        var name = new Box("name");
        taken.KeyboardMoves(false, true, name);
        name.StillHere = false;
        Assert.Null(taken.ToActOn(true, null, StillHere));
    }

    [Fact]
    public void WithTheKeyboardOutsideTheMenusTheFocusedBoxIsTheOne()
    {
        var taken = new EditMenuTakenBox<Box>();
        var earlier = new Box("earlier");
        var now = new Box("now");
        taken.KeyboardMoves(false, true, earlier);
        Assert.Same(now, taken.ToActOn(keyboardInTheMenus: false, focused: now, StillHere));
        now.StillHere = false;
        Assert.Null(taken.ToActOn(false, now, StillHere));
    }

    [Fact]
    public void AnItemChosenPassesTheKeyboardThroughNothingAndKeepsTheBox()
    {
        // Seen in the VM: title, the menu's popup, the menu, an item; then,
        // as the item is chosen, the item to nothing and back to an item.
        var taken = new EditMenuTakenBox<Box>();
        var name = new Box("name");
        taken.KeyboardMoves(false, true, name);
        taken.KeyboardMoves(true, true, null);
        taken.KeyboardComesBack(intoTheMenus: true);
        Assert.Same(name, taken.ToActOn(true, null, StillHere));
    }

    [Fact]
    public void ComingBackFromNothingOutsideTheMenusForgetsTheBox()
    {
        var taken = new EditMenuTakenBox<Box>();
        taken.KeyboardMoves(false, true, new Box("name"));
        taken.KeyboardComesBack(intoTheMenus: false);
        // And a later return into the menus from nothing takes no box.
        taken.KeyboardComesBack(intoTheMenus: true);
        Assert.Null(taken.ToActOn(true, null, StillHere));
    }

    [Fact]
    public void TheWindowRemembersTheBoxFromTheFocusMoveForEveryItem()
    {
        string edit = EditMenu;
        Assert.Contains("FocusManager.GettingFocus += KeyboardMoving;", edit);
        Assert.Contains("FocusManager.GettingFocus -= KeyboardMoving;", edit);
        Assert.Contains("args.OldFocusedElement", edit);
        Assert.Contains("_boxTheMenusTook.KeyboardMoves(", edit);
        Assert.Contains("if (args.NewFocusedElement is null) return;", edit);
        Assert.Contains("_boxTheMenusTook.KeyboardComesBack(intoTheMenus);", edit);
        // The menu's popup counts as the menus: the keyboard passes through it.
        Assert.Contains("if (at is Popup { Child: MenuFlyoutPresenter }) return true;", edit);
        // One box for all four items, asked for as each acts.
        Assert.DoesNotContain("_editBoxAtOpening", edit);
        Assert.DoesNotContain("_clipboardBoxAtOpening", edit);
        Assert.Contains("Control? box = TheBoxToActOn();", edit);
        Assert.Contains("EditUndoTextBox? box = UndoOf(TheBoxToActOn());", edit);
    }

    [Fact]
    public void TheBoxIsStillLoadedAndInThisWindowBeforeAnItemActs()
    {
        string edit = EditMenu;
        Assert.Contains("box.IsLoaded && box.XamlRoot == Content?.XamlRoot", edit);
    }

    [Fact]
    public void AHoverOverTheTitlesRemembersNoBox()
    {
        // The pointer and the bar's GotFocus still draw the menus, but no
        // opening route chooses the box: only the focus move does.
        string edit = EditMenu.Replace("\r\n", "\n");
        int opening = edit.IndexOf("private void EditMenuIsOpening()", StringComparison.Ordinal);
        Assert.True(opening > 0);
        int end = edit.IndexOf("\n    }\n", opening, StringComparison.Ordinal);
        string body = edit[opening..end];
        Assert.DoesNotContain("KeyboardMoves", body);
        Assert.Contains("TheBoxToActOn()", body);
        Assert.Contains("AppMenuBar.GotFocus += (_, _) => MenuIsOpening();", Menus);
    }
}
