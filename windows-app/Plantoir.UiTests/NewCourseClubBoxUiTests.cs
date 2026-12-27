using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #1146: "This is a club" in New Course, with real keys and a real click: a
/// teacher's own tick stays theirs. The mac's twin is
/// <c>NewCourseClubBoxUITests.testATeachersOwnTickOfTheClubBoxIsKept</c>. The
/// other half, the box following what is typed and picked, is
/// <c>NewReferenceCourseUiTests.InNewCourseTheClubBoxFollowsTheCodeTypedAndPicked</c>.
/// </summary>
[Collection("drives the real app")]
public class NewCourseClubBoxUiTests
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>Asked until it is true. A query the panel did not answer is "not yet", never an answer.</summary>
    private static bool Becomes(Func<bool> question, int? seconds = null) =>
        Retry.WhileFalse(() =>
        {
            try { return question(); }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }, seconds is { } given ? TimeSpan.FromSeconds(given) : DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result;

    /// <summary>The text control inside the code box; looked up each time, since the panel redraws.</summary>
    private static AutomationElement CodeEdit(DrivenApp app) =>
        Retry.WhileNull(() => app.Find("newCourseCodeBox", "the course-code picker")
                .FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)), DrivenApp.LongEnough).Result
        ?? throw new Xunit.Sdk.XunitException("the course-code picker has no text control inside it");

    private static string CodeShown(DrivenApp app) => CodeEdit(app).Patterns.Value.Pattern.Value.ValueOrDefault ?? "";

    private static bool ClubIsTicked(DrivenApp app) =>
        app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked == true;

    /// <summary>
    /// Replaces what the code box holds with the keys a teacher presses:
    /// Control-A, then a letter at a time, each read back before the next.
    /// </summary>
    private static void TypeTheCode(DrivenApp app, string code)
    {
        app.BringToFront();
        CodeEdit(app).Focus();
        Assert.True(Becomes(() => CodeEdit(app).Properties.HasKeyboardFocus.ValueOrDefault), "the code box never had the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Wait.UntilInputIsProcessed();
        for (int length = 1; length <= code.Length; length++)
        {
            string soFar = code[..length];
            Keyboard.Type(code[length - 1].ToString());
            Assert.True(Becomes(() => string.Equals(CodeShown(app), soFar, StringComparison.OrdinalIgnoreCase)),
                $"the code box never held \"{soFar}\"; it holds \"{CodeShown(app)}\"");
        }
    }

    /// <summary>
    /// The panel has read this code: it offers the code's names. Asked before
    /// every "the box did NOT move", which would otherwise pass on a panel that
    /// had not read the code yet: one handler shows the names and sets the box.
    /// </summary>
    private static bool ThePanelHasRead(DrivenApp app, string code) =>
        app.Window.FindFirstDescendant(cf => cf.ByName($"Suggested names for {code.ToUpperInvariant()}:")) is not null;

    /// <summary>Whether the panel offers any code's names.</summary>
    private static bool NamesAreOffered(DrivenApp app) =>
        app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.Text))
            .Any(text => (text.Properties.Name.ValueOrDefault ?? "").StartsWith("Suggested names for ", StringComparison.Ordinal));

    /// <summary>Types "chem" and picks a course from the list under the box with Down and Return; answers its code.</summary>
    private static string TypeChemAndPickACourse(DrivenApp app)
    {
        TypeTheCode(app, "chem");
        return PickACourseFromChem(app);
    }

    /// <summary>With "chem" typed: picks a course from the list with Down and Return, waits for the panel to read it, and answers its code.</summary>
    internal static string PickACourseFromChem(DrivenApp app)
    {
        // The box tells the panel a moment after the last key, and until then
        // the list is the last code's. "chem" is no course, so its names go.
        Assert.True(Becomes(() => !NamesAreOffered(app)), "the panel never read \"chem\"");
        // Down does nothing until the list is drawn, so it is pressed until it
        // moves; a second row is as good as the first.
        Assert.True(Becomes(() =>
        {
            if (IsACourseCode(CodeShown(app))) return true;
            Keyboard.Type(VirtualKeyShort.DOWN);
            Wait.UntilInputIsProcessed();
            return IsACourseCode(CodeShown(app));
        }), "no suggestion was reached from \"chem\"");
        Keyboard.Type(VirtualKeyShort.RETURN);
        string picked = "";
        Assert.True(Becomes(() =>
        {
            picked = CodeShown(app);
            return IsACourseCode(picked) && ThePanelHasRead(app, picked);
        }), $"the panel never read the course picked; the box holds \"{picked}\"");
        return picked;
    }

    private static bool IsACourseCode(string text) => Regex.IsMatch(text, "^[A-Z]{3}[0-9][A-Z]$");

    // ---- Tests -----------------------------------------------------------------------

    /// <summary>
    /// A tick of the teacher's own stays through typing a course's code and
    /// through picking one. MUST FAIL with the teacher's tick forgotten
    /// (<c>ClubCodeRule.ClubBoxAfterTyping</c>).
    /// </summary>
    [UiFact]
    public void ATeachersOwnTickOfTheClubBoxIsKeptThroughTypingAndPicking()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);

        string picked = TypeChemAndPickACourse(app);
        Assert.True(Becomes(() => !ClubIsTicked(app)), $"{picked} was read as a club");

        app.ClickMiddleOf(app.Find("clubToggle", "This is a club"));
        Assert.True(Becomes(() => ClubIsTicked(app)), "the teacher's click did not tick the box");

        TypeTheCode(app, "ICS4U");   // not one "chem" finds, so its names are news
        Assert.True(Becomes(() => ThePanelHasRead(app, "ICS4U")), "the panel never read ICS4U");
        Assert.True(ClubIsTicked(app), "the teacher's tick was lost while a course's code was typed");

        picked = TypeChemAndPickACourse(app);
        Assert.True(ClubIsTicked(app), $"the teacher's tick was lost when {picked} was picked");
    }
}
