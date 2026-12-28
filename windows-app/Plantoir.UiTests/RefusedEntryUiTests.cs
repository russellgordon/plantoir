using System.Drawing;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The one mark in the real window (#1154): it is drawn, inside the box it
/// marks; what is typed is clear of it; and a box marked before it was on the
/// screen is spaced as any other, marked and put right. How it looks is the
/// clerk's pictures'; which boxes wear it is <c>RefusedEntryTests</c>'.
/// </summary>
[Collection("drives the real app")]
public sealed class RefusedEntryUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private const string Code = CourseFixtures.NeverAsked;

    /// <summary>Where the sign is drawn in <paramref name="box"/>, or null: Narrator passes over it, so it is in the raw view alone.</summary>
    private static Rectangle? Sign(DrivenApp app, AutomationElement box)
    {
        var walker = app.Window.Automation.TreeWalkerFactory.GetRawViewWalker();
        Rectangle around = box.BoundingRectangle;
        Rectangle? found = null;
        void Look(AutomationElement parent)
        {
            for (var child = walker.GetFirstChild(parent); child is not null && found is null; child = walker.GetNextSibling(child))
            {
                if (child.Properties.AutomationId.ValueOrDefault == "refusedEntryMark")
                {
                    Rectangle place = child.BoundingRectangle;
                    if (place.Width > 0 && place.Height > 0 && around.Contains(place)) found = place;
                }
                Look(child);
            }
        }
        try { if (walker.GetParent(box) is { } parent) Look(parent); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        return found;
    }

    private static Rectangle SignIn(DrivenApp app, AutomationElement box, string when) =>
        Retry.WhileNull(() => (object?)Sign(app, box), Patience).Result is Rectangle sign
            ? sign : throw new Xunit.Sdk.XunitException($"{when}, no mark is drawn in the box");

    private static void NoSignIn(DrivenApp app, AutomationElement box, string when) =>
        Assert.True(Retry.WhileFalse(() => Sign(app, box) is null, Patience).Result, $"{when}, the mark is still drawn");

    /// <summary>Where the words in a box are drawn.</summary>
    private static Rectangle Words(AutomationElement typedIn)
    {
        Rectangle[] lines = typedIn.Patterns.Text.Pattern.DocumentRange.GetBoundingRectangles();
        Assert.True(lines.Length > 0 && lines[0].Width > 0, "none of what is typed can be seen");
        return lines[0];
    }

    /// <summary>How far in from the box's edge its words begin.</summary>
    private static int Indent(AutomationElement box) => Words(box).Left - box.BoundingRectangle.Left;

    /// <summary>Rename a folder opens on the present name, which is refused, before the sheet is on the screen.</summary>
    [UiFact]
    public void ABoxMarkedAsItsSheetOpensIsSpacedAsAnyOtherMarkedAndPutRight()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(Code);
        AutomationElement neverMarked = app.Find("courseNameField", "the course's name");
        neverMarked.Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        int indent = Indent(neverMarked);

        app.Find("rename:Concepts", "Rename Concepts…").AsButton().Invoke();
        AutomationElement box = app.Find("renameField", "the new name");
        Rectangle sign = SignIn(app, box, "as the sheet opens");
        Assert.InRange(Indent(box), indent - 1, indent + 1);
        Assert.True(Words(box).Right <= sign.Left, "the mark covers the name");

        box.AsTextBox().Text = "Ideas";
        NoSignIn(app, box, "with a good name");
        Assert.InRange(Indent(box), indent - 1, indent + 1);

        box.AsTextBox().Text = "Concepts";
        SignIn(app, box, "with the present name again");
        Assert.InRange(Indent(box), indent - 1, indent + 1);
        MenuBar.CloseDialog(app);
    }

    /// <summary>The number box has its −, its + and its ✕ as well as the mark: the number is still to be seen, with the keyboard in the box. Emptied, it has nothing to refuse.</summary>
    [UiFact]
    public void TheNumberOfASectionThatExistsIsSeenBesideTheMark()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.ClickMiddleOf(app.Find("sidebar-" + Code, "the course's row"));
        EndToEnd.PressMenuBarItem(app, "Course", "courseAddSection");
        MenuBar.Dialog(app, "Course > Add Section…");
        AutomationElement number = app.Find("addSectionNumber", "the section's number");
        AutomationElement typedIn = number.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit))
            ?? throw new Xunit.Sdk.XunitException("the number box has no box to type in");
        NoSignIn(app, number, "with the number suggested");

        // On the number itself: the middle of the box is its ✕, which empties it.
        app.BringToFront();
        Rectangle digits = Words(typedIn);
        Mouse.Click(new Point(digits.Left + digits.Width / 2, digits.Top + digits.Height / 2));
        Assert.True(Retry.WhileFalse(() => typedIn.Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the number box never took the keyboard");
        Keyboard.Type(VirtualKeyShort.DOWN);   // from 2 to 1, which exists, the keyboard still in the box
        Rectangle sign = SignIn(app, number, "with section 1");
        Assert.True(typedIn.Properties.HasKeyboardFocus.ValueOrDefault, "the number box lost the keyboard");
        Assert.Equal("1", typedIn.AsTextBox().Text);
        Assert.True(Words(typedIn).Right <= sign.Left, "the mark covers the number");
        // The box with the keyboard says why, not only the control round it.
        Assert.Equal(SectionAdder.EntryProblem("1", new[] { 1 }, Code), typedIn.Properties.HelpText.ValueOrDefault);
        // The box wears the one mark, so its sentence has none before it (rulings 206, 207 and 282.2).
        Assert.Null(LineMark.Before(app, app.Find("addSectionRefused", "why the number is refused")));

        // Emptied (entryProblems, ""): no mark and no sentence, and nothing to add.
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(VirtualKeyShort.DELETE);
        Keyboard.Type(VirtualKeyShort.DOWN);   // the box takes what it holds, which is nothing
        NoSignIn(app, number, "with the box emptied");
        Assert.Equal("", typedIn.AsTextBox().Text);
        Assert.Equal("", typedIn.Properties.HelpText.ValueOrDefault ?? "");
        app.AssertAbsent("addSectionRefused", "a sentence under an empty box");
        Assert.False(app.Find("PrimaryButton", "Add Section").IsEnabled, "Add Section was live over an empty box");
        MenuBar.CloseDialog(app);
    }

    /// <summary>
    /// A page another app holds stops Rename Unit Word (ruling 224.G5): a
    /// message of its own names it, and Cancel goes back to the sheet, the
    /// word still typed and the keyboard in it.
    /// </summary>
    [UiFact]
    public void AfterAUnitWordRenameThatFailedTheKeyboardIsInTheWord()
    {
        string page = "";
        using var app = new DrivenApp(courses =>
        {
            CourseFixtures.WriteBoth(courses);
            page = Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 1.md");
            File.WriteAllText(page, "# Unit 1, Day 1\n", new UTF8Encoding(false));
        });
        app.SelectCourse(Code);
        app.Find("renameUnitWordButton", "Rename…").AsButton().Invoke();
        AutomationElement word = app.Find("renameUnitWordField", "the new word");
        word.AsTextBox().Text = "Module";
        var rename = Retry.WhileNull(() =>
        {
            var primary = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
            return primary is { IsEnabled: true } ? primary : null;
        }, Patience).Result;
        Assert.True(rename is not null, "Rename never became enabled");
        word.Focus();
        Assert.True(Retry.WhileFalse(() => word.Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the word never had the keyboard");

        using (new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Keyboard.Type(VirtualKeyShort.RETURN);
            string title = UnitWordRenameWording.PageInUseTitle("Unit 1, Day 1");
            Assert.True(Shows(app, title), "the message that the page is in use never came");
            app.AssertAbsent("renameUnitWordField", "the sheet under its message");
            app.Find("CloseButton", "Cancel").AsButton().Invoke();
            word = app.Find("renameUnitWordField", "the word, after Cancel");
            Assert.Equal("Module", word.AsTextBox().Text);
            app.AssertAbsent("renameUnitWordFailure", "a line for what the message said");
            Assert.True(Retry.WhileFalse(() => word.IsEnabled && word.Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the keyboard did not come back to the word");
        }
        MenuBar.CloseDialog(app);
    }

    private static bool Shows(DrivenApp app, string title) =>
        Retry.WhileFalse(() => app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Append(dialog.Name).Contains(title), TimeSpan.FromSeconds(60)).Result;
}
