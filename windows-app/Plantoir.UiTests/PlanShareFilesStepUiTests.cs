using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #992, the files step of the share's dialog in the real window: all of it is
/// seen at any size, and the keys of ruling 257.5 move the selected documents.
/// The share runs <c>PlanShareUiTests</c>' stand-in, so nothing is sent.
/// </summary>
[Collection("drives the real app")]
public class PlanShareFilesStepUiTests
{
    // MARK: - Stored properties

    private const string Shared = "planShareSharedTable";
    private const string NotShared = "planShareNotSharedTable";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    // MARK: - Functions

    private static bool Comes(Func<bool> what) => Retry.WhileFalse(what, Patience, TimeSpan.FromMilliseconds(150)).Result;

    /// <summary>The files step, for the two documents Cells.pdf and Tissues.pdf, both in Shared.</summary>
    private static AutomationElement OpenTheFilesStep(DrivenApp app)
    {
        PlanShareUiTests.StandInThatAsks(app.WorkspacePath);
        PlanShareUiTests.ShowTheBar(app);
        app.Find("planShareButton", "Share Unit Plans").AsButton().Invoke();
        AutomationElement step = PlanShareUiTests.StepAsking(app, PlanSharingWording.ListsSheetTitle);
        PlanShareUiTests.RowOf(app, Shared, "Cells.pdf");
        return step;
    }

    /// <summary>To a size in epx at the screen's corner, asked for in real pixels: this process is not DPI-aware, so the thread is, for the call.</summary>
    private static void Resize(DrivenApp app, int width, int height)
    {
        IntPtr window = app.Window.Properties.NativeWindowHandle.Value;
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            double scale = GetDpiForWindow(window) / 96.0;
            Assert.True(SetWindowPos(window, IntPtr.Zero, 0, 0, (int)(width * scale), (int)(height * scale), 0x0014 /* NOZORDER | NOACTIVATE */),
                        "the window would not be resized");
        }
        finally { SetThreadDpiAwarenessContext(previous); }
        WindowMinimumUiTests.Settle(app.Window);
    }

    private static void CancelTheShare(DrivenApp app, AutomationElement step)
    {
        PlanShareUiTests.ButtonOf(step, "CloseButton").AsButton().Invoke();
        Assert.True(Comes(() => app.OpenDialog() is null), "Cancel did not end the share");
    }

    // MARK: - The step fits

    private static readonly string[] Words = { "planShareStepQuestion", "planShareByName", "planShareOwnFiles", "planShareCounts" };

    private static readonly string[] Parts =
    {
        "planShareStepQuestion", "planShareByName", "planShareSearch", "planShareUnitPopup", "planShareKeysOnly",
        "planShareSharedHeader", Shared, "planShareMoveToNotShared", "planShareMoveToShared", "planShareNotSharedHeader", NotShared,
        "planShareOwnFiles", "planShareCounts",
    };

    private static System.Drawing.Rectangle BoxOf(AutomationElement step, string part) =>
        (step.FindFirstDescendant(cf => cf.ByAutomationId(part)) ?? throw new Xunit.Sdk.XunitException("the files step has no " + part)).BoundingRectangle;

    /// <summary>What does not lie whole between the dialog's edges and above its buttons, or "".</summary>
    private static string WhatIsCut(AutomationElement step)
    {
        // The row of buttons begins with Help (#886).
        var first = BoxOf(step, "dialogHelpButton");
        var last = BoxOf(step, "CloseButton");
        var cut = new List<string>();
        foreach (string part in Parts)
        {
            var box = BoxOf(step, part);
            // The buttons end where the content does. UI Automation gives a box's left and its width, each
            // rounded by itself, so two edges in one place can read one apart: one is let go, and a step
            // drawn too wide is caught by the table, whose border goes round it and which is let nothing.
            bool isInside = part == NotShared ? box.Right < last.Right : box.Right <= last.Right + 1;
            if (box.Width <= 0 || box.Height <= 0 || box.Left < first.Left || !isInside || box.Bottom > last.Top) cut.Add($"{part} {box}");
        }
        return cut.Count == 0 ? "" : string.Join("; ", cut) + $"; the buttons are at {first} and {last}";
    }

    /// <summary>UI Automation may give only the part of a text that is seen, so each is held to its height in a large window too.</summary>
    private static Dictionary<string, int> HeightsOfTheWords(AutomationElement step) => Words.ToDictionary(part => part, part => BoxOf(step, part).Height);

    private static void AllOfItIsSeen(DrivenApp app, AutomationElement step, string size)
    {
        WindowMinimumUiTests.Settle(app.Window);
        Assert.True(Comes(() => WhatIsCut(step) == ""), $"{size}: cut off: {WhatIsCut(step)}");
        Assert.False(step.FindFirstDescendant(cf => cf.ByAutomationId("planShareCounts")).IsOffscreen, $"{size}: the count is off screen");
        // One row of each table, at the least, can be read.
        int row = PlanShareUiTests.RowOf(app, Shared, "Cells.pdf").BoundingRectangle.Height;
        Assert.True(BoxOf(step, Shared).Height > row && BoxOf(step, NotShared).Height > row, $"{size}: the tables have no room for a row");
    }

    private static void TheWordsAreAsTallInALargeWindow(DrivenApp app, AutomationElement step, Dictionary<string, int> heights, string size)
    {
        WindowMinimumUiTests.ShowWindow(app.Window.Properties.NativeWindowHandle.Value, 3 /* SW_MAXIMIZE */);
        AllOfItIsSeen(app, step, "maximized");
        foreach (var (part, height) in HeightsOfTheWords(step))
            Assert.True(Math.Abs(height - heights[part]) <= 2, $"{size}: {part} was {heights[part]} tall, and is {height} in a large window");
    }

    [UiFact]
    public void AllOfTheFilesStepIsSeenAtTheSmallestWindow() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        app.Window.Patterns.Transform.Pattern.Resize(400, 400);
        WindowMinimumUiTests.Settle(app.Window);
        WindowMinimumUiTests.IsAtItsSmallest(app.Window);
        AutomationElement step = OpenTheFilesStep(app);
        AllOfItIsSeen(app, step, "the smallest window");
        WindowPicture.IfAsked(app.Window, "992-files-smallest");
        // The two narrow columns' headings, each with its sorting arrow, for the picture.
        app.Find("planShareSharedSortFolder", "the Folder heading").AsButton().Invoke();
        app.Find("planShareNotSharedSortKind", "the Kind heading").AsButton().Invoke();
        WindowMinimumUiTests.Settle(app.Window);
        WindowPicture.IfAsked(app.Window, "992-files-smallest-sorted");
        TheWordsAreAsTallInALargeWindow(app, step, HeightsOfTheWords(step), "the smallest window");
        CancelTheShare(app, step);
    });

    /// <summary>1333 x 933 is the size at which the step was seen cut off (2026-12-27, at 150%). Then the window is made its smallest with the step open.</summary>
    [UiFact]
    public void AllOfTheFilesStepIsSeenAt1333By933AndWhenTheWindowIsMadeSmaller() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        Resize(app, 1333, 933);
        AutomationElement step = OpenTheFilesStep(app);
        AllOfItIsSeen(app, step, "1333 x 933");
        WindowPicture.IfAsked(app.Window, "992-files-1333");
        Dictionary<string, int> heights = HeightsOfTheWords(step);

        app.Window.Patterns.Transform.Pattern.Resize(400, 400);
        WindowMinimumUiTests.Settle(app.Window);
        WindowMinimumUiTests.IsAtItsSmallest(app.Window);
        AllOfItIsSeen(app, step, "made its smallest");
        TheWordsAreAsTallInALargeWindow(app, step, heights, "1333 x 933");
        CancelTheShare(app, step);
    });

    // MARK: - The keys

    // The arrow keys' own scan codes: with the extended flag, as a keyboard sends them. By its virtual
    // key alone FlaUI's arrow is the number pad's, and with Num Lock on Windows lets go of Shift for that.
    private const ushort RightArrow = 0x4D;
    private const ushort LeftArrow = 0x4B;

    private static void PressControlShiftAnd(DrivenApp app, ushort arrow)
    {
        CopyAPageEscapeUiTests.Front(app);
        using (Keyboard.Pressing(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT)) Keyboard.TypeScanCode(arrow, isExtendedKey: true);
    }

    private static void PressTheKeyToNotShared(DrivenApp app) => PressControlShiftAnd(app, RightArrow);

    private static void PressTheKeyToShared(DrivenApp app) => PressControlShiftAnd(app, LeftArrow);

    /// <summary>The names in a table, first cell of each row, as they are read out.</summary>
    private static string NamesIn(DrivenApp app, string table)
    {
        try
        {
            return string.Join(" ", app.Find(table, "the table").FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
                .Select(row => row.Name.Split(',')[0]).OrderBy(name => name, StringComparer.Ordinal));
        }
        catch (COMException) { return "(being drawn)"; }
    }

    private static void TheTablesHold(DrivenApp app, string shared, string notShared, string after) =>
        Assert.True(Comes(() => NamesIn(app, Shared) == shared && NamesIn(app, NotShared) == notShared),
                    $"{after}: Shared holds \"{NamesIn(app, Shared)}\" and Not shared \"{NamesIn(app, NotShared)}\"");

    private static void TheKeyboardIsOn(DrivenApp app, string table, string name) =>
        Assert.True(Comes(() => PlanShareUiTests.RowOf(app, table, name).Properties.HasKeyboardFocus.ValueOrDefault), $"the keyboard is not on {name} in {table}");

    private static bool IsSelected(DrivenApp app, string table, string name)
    {
        try { return PlanShareUiTests.RowOf(app, table, name).Patterns.SelectionItem.Pattern.IsSelected.Value; }
        catch (COMException) { return false; }   // the rows are being made again
    }

    /// <summary>
    /// A click on a row, up to the moment a teacher sees what it did. WinUI
    /// takes the pointer in by a way of its own, so keys sent straight after a
    /// click can be read before it (measured, <c>AllBackupsUiTests</c>): the
    /// arrow button would still be grey, and the key would do nothing.
    /// </summary>
    private static void ChooseWithAClick(DrivenApp app, string table, string name)
    {
        app.ClickMiddleOf(PlanShareUiTests.RowOf(app, table, name));
        Assert.True(Comes(() => IsSelected(app, table, name)), $"the click did not select {name} in {table}");
        TheKeyboardIsOn(app, table, name);
        string arrow = table == Shared ? "planShareMoveToNotShared" : "planShareMoveToShared";
        Assert.True(Comes(() => app.Find(arrow, "the arrow button").IsEnabled), $"{arrow} is grey with {name} selected");
    }

    /// <summary>Right-clicks a row and gives its menu's move, open.</summary>
    private static AutomationElement TheMoveInTheMenuOf(DrivenApp app, string table, string name)
    {
        string words = table == Shared ? PlanShareTableWording.MoveToNotShared : PlanShareTableWording.MoveToShared;
        app.RightClickMiddleOf(PlanShareUiTests.RowOf(app, table, name));
        AutomationElement? move = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf =>
            cf.ByName(words).And(cf.ByControlType(ControlType.MenuItem))), Patience).Result;
        Assert.True(move is not null, "the right-click menu has no " + words);
        return move!;
    }

    /// <summary>
    /// THE TEST THAT DECIDES between 5a and 5b: real keys, pressed with the
    /// keyboard on a row of a list view, which might take them for itself.
    /// After each move the keyboard is on a row, so the whole step can be done
    /// without the pointer.
    /// </summary>
    [UiFact]
    public void CtrlShiftRightAndLeftMoveTheSelectedDocuments() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        AutomationElement step = OpenTheFilesStep(app);
        ChooseWithAClick(app, Shared, "Cells.pdf");

        // The other way does nothing, since nothing is selected there, and the right way follows it with no
        // other click. That the very first press works is InTheSearchBoxTheKeysAreTheTexts'.
        PressTheKeyToShared(app);
        PressTheKeyToNotShared(app);
        TheTablesHold(app, "Tissues.pdf", "Cells.pdf", "Ctrl+Shift+Right");

        TheKeyboardIsOn(app, Shared, "Tissues.pdf");
        Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.True(Comes(() => IsSelected(app, Shared, "Tissues.pdf")), "Space did not select the row");
        PressTheKeyToNotShared(app);
        TheTablesHold(app, "", "Cells.pdf Tissues.pdf", "Ctrl+Shift+Right again");

        TheKeyboardIsOn(app, NotShared, "Tissues.pdf");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        PressTheKeyToShared(app);
        TheTablesHold(app, "Cells.pdf Tissues.pdf", "", "Ctrl+Shift+Left, both selected");
        CancelTheShare(app, step);
    });

    /// <summary>
    /// The first press of the key in the dialog moves the file just clicked.
    /// In the search box Ctrl+Shift+Left is the text's: it selects a word, and
    /// no file moves.
    /// </summary>
    [UiFact]
    public void InTheSearchBoxTheKeysAreTheTexts() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        AutomationElement step = OpenTheFilesStep(app);
        ChooseWithAClick(app, Shared, "Cells.pdf");
        PressTheKeyToNotShared(app);
        TheTablesHold(app, "Tissues.pdf", "Cells.pdf", "the first Ctrl+Shift+Right");
        ChooseWithAClick(app, NotShared, "Cells.pdf");   // so that Ctrl+Shift+Left has a document to move

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_F);
        AutomationElement? Typing() => app.Find("planShareSearch", "the search box").FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit));
        Assert.True(Comes(() => Typing()?.Properties.HasKeyboardFocus.ValueOrDefault == true), "Ctrl+F did not put the keyboard in the search box");
        Keyboard.Type("pdf");
        Assert.True(Comes(() => Typing()?.AsTextBox().Text == "pdf"), "\"pdf\" was not typed in the search box");
        Assert.True(Comes(() => IsSelected(app, NotShared, "Cells.pdf")), "nothing is selected for Ctrl+Shift+Left to move");
        PressTheKeyToShared(app);
        // In place of the word, if the key selected it; if not, the box says "pdfcells.pdf" and no file shows.
        // Not "cells" alone: the search looks at the unit too, and both files are in the unit Cells.
        Keyboard.Type("cells.pdf");
        TheTablesHold(app, "", "Cells.pdf", "Ctrl+Shift+Left in the search box, then \"cells.pdf\"");
        CancelTheShare(app, step);
    });

    /// <summary>The right-click menu shows the key beside the move, which leaves the keyboard on the row now in the same place.</summary>
    [UiFact]
    public void TheRightClickMenuShowsTheKey() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        AutomationElement step = OpenTheFilesStep(app);
        AutomationElement move = TheMoveInTheMenuOf(app, Shared, "Cells.pdf");
        Assert.Equal(PlanShareTableWording.MoveToNotSharedKey, move.Properties.AcceleratorKey.ValueOrDefault);
        WindowPicture.IfAsked(app.Window, "992-files-right-click");
        DrivenApp.PressMenuItem(move);
        TheTablesHold(app, "Tissues.pdf", "Cells.pdf", "the right-click menu's move");
        TheKeyboardIsOn(app, Shared, "Tissues.pdf");
        CancelTheShare(app, step);
    });

    /// <summary>As in File Explorer: a right-click on one of the selected rows moves them all, and on another row that row alone.</summary>
    [UiFact]
    public void ARightClickMovesTheSelectedDocumentsOrTheOneRightClicked() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        AutomationElement step = OpenTheFilesStep(app);
        ChooseWithAClick(app, Shared, "Cells.pdf");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Assert.True(Comes(() => IsSelected(app, Shared, "Cells.pdf") && IsSelected(app, Shared, "Tissues.pdf")), "Ctrl+A did not select both");
        DrivenApp.PressMenuItem(TheMoveInTheMenuOf(app, Shared, "Tissues.pdf"));
        TheTablesHold(app, "", "Cells.pdf Tissues.pdf", "the move, with both selected");

        TheKeyboardIsOn(app, NotShared, "Cells.pdf");   // it comes back once the menu has closed
        ChooseWithAClick(app, NotShared, "Cells.pdf");
        DrivenApp.PressMenuItem(TheMoveInTheMenuOf(app, NotShared, "Tissues.pdf"));
        TheTablesHold(app, "Tissues.pdf", "Cells.pdf", "the move of Tissues.pdf, with Cells.pdf selected");
        CancelTheShare(app, step);
    });

    /// <summary>Greyed or not, each arrow button says what it does and its key when the pointer rests on it.</summary>
    [UiFact]
    public void EachArrowButtonsTipShowsItsKey() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = PlanShareUiTests.Launch("{\"documents\": {}}");
        AutomationElement step = OpenTheFilesStep(app);
        PlanShareUiTests.RowOf(app, Shared, "Cells.pdf").Patterns.SelectionItem.Pattern.Select();
        AutomationElement toNotShared = app.Find("planShareMoveToNotShared", "the move to Not shared");
        AutomationElement toShared = app.Find("planShareMoveToShared", "the move to Shared");
        Assert.True(Comes(() => toNotShared.IsEnabled) && !toShared.IsEnabled, "one arrow should be live and the other grey");
        Assert.True(FixWithButtonsUiTests.RestThePointerOn(app, toNotShared, PlanShareTableWording.MoveToNotSharedTip, "", ""), "no tip over the live arrow");
        Assert.True(FixWithButtonsUiTests.RestThePointerOn(app, toShared, PlanShareTableWording.MoveToSharedTip, "", ""), "no tip over the greyed arrow");
        CancelTheShare(app, step);
    });
}
