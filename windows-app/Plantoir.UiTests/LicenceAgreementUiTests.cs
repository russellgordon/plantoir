using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1018 through the real window: a teacher who has not agreed meets the
/// Licence Agreement step before anything else. Drawings 39 to 41 of prototype
/// page four. The rule and the words are <c>LicenceAgreementTests</c>.
/// </summary>
[Collection("drives the real app")]
public class LicenceAgreementUiTests
{
    private static string Record(DrivenApp app) => Path.Combine(app.StateDirectory, LicenceAgreement.RecordName);

    private static string Trail(DrivenApp app)
    {
        string path = Path.Combine(app.StateDirectory, "Logs", "activity.txt");
        if (!File.Exists(path)) return "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static bool Chosen(DrivenApp app, string id) =>
        app.Find(id, "a choice on the Licence Agreement").Patterns.SelectionItem.Pattern.IsSelected.Value;

    private static void Choose(DrivenApp app, string id) =>
        app.Find(id, "a choice on the Licence Agreement").Patterns.SelectionItem.Pattern.Select();

    private static bool ContinueCanBePressedBecomes(DrivenApp app, bool expected) =>
        Retry.WhileFalse(() => app.Find("licenceAgreementContinue", "Continue").IsEnabled == expected,
                         TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100)).Result;

    /// <summary>Whether one of this run's windows holds this element, asked again when UI Automation did not answer.</summary>
    private static bool AWindowHolds(DrivenApp app, string id) =>
        (Retry.WhileNull(() => DrivenApp.Once(id, () =>
                app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId))
                   .Any(window => window.FindFirstDescendant(cf => cf.ByAutomationId(id)) is not null) ? "yes" : "no"),
            TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(250)).Result
         ?? throw new Xunit.Sdk.XunitException($"UI Automation never said whether a window holds {id}")) == "yes";

    [UiFact]
    public void NothingOpensUntilTheTeacherAgrees()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, hasAgreed: false);

        // As it opens: the words, nothing chosen, Continue grey, and no other window.
        Assert.Equal(LicenceAgreement.Title, app.Find("licenceAgreementTitle", "the title").Name);
        Assert.Equal(LicenceAgreement.Introduction, app.Find("licenceAgreementIntroduction", "the sentence under it").Name);
        Assert.Equal(LicenceAgreement.Terms, app.Find("licenceAgreementTerms", "the terms").Name);
        Assert.Equal(LicenceAgreement.Accept, app.Find("licenceAgreementAccept", "the first choice").Name);
        Assert.Equal(LicenceAgreement.DoNotAccept, app.Find("licenceAgreementDoNotAccept", "the second choice").Name);
        Assert.False(Chosen(app, "licenceAgreementAccept"));
        Assert.False(Chosen(app, "licenceAgreementDoNotAccept"));
        Assert.False(app.Find("licenceAgreementContinue", "Continue").IsEnabled);
        Assert.True(app.Find("licenceAgreementQuit", "Quit Plantoir").IsEnabled);
        Assert.False(AWindowHolds(app, "appMenuBar"), "Plantoir's window is open before the teacher agreed");
        WindowPicture.IfAsked(app.Window, "1018-as-it-opens");

        Choose(app, "licenceAgreementDoNotAccept");
        Assert.True(Chosen(app, "licenceAgreementDoNotAccept"));
        Assert.True(ContinueCanBePressedBecomes(app, false));
        WindowPicture.IfAsked(app.Window, "1018-not-accepted");

        Choose(app, "licenceAgreementAccept");
        Assert.True(ContinueCanBePressedBecomes(app, true), "Continue stays grey once \"I accept the agreement\" is chosen");
        WindowPicture.IfAsked(app.Window, "1018-accepted");

        // Changing back greys it again.
        Choose(app, "licenceAgreementDoNotAccept");
        Assert.True(ContinueCanBePressedBecomes(app, false), "Continue can be pressed with \"I do not accept the agreement\" chosen");
        Assert.False(File.Exists(Record(app)), "recorded before the teacher pressed Continue");

        Choose(app, "licenceAgreementAccept");
        Assert.True(ContinueCanBePressedBecomes(app, true));
        app.Find("licenceAgreementContinue", "Continue").Patterns.Invoke.Pattern.Invoke();

        _ = app.FindTopLevel("addCourseButton", "Plantoir's window, on the teacher's courses");
        Assert.Equal(LicenceAgreement.TermsVersion, File.ReadAllText(Record(app)));
        Assert.True(Retry.WhileFalse(() => !AWindowHolds(app, "licenceAgreementContinue"), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250)).Result, "the step stayed open beside Plantoir's window");
        Assert.Contains(LicenceAgreement.AgreedLine, Trail(app));
    }

    /// <summary>Continue is the default button (drawing 40): Enter does nothing until "I accept the agreement" is chosen, then presses it.</summary>
    [UiFact]
    public void EnterPressesContinueOnceTheAgreementIsAccepted()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, hasAgreed: false);

        app.BringToFront();
        app.Find("licenceAgreementAccept", "the first choice").Focus();
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.False(AWindowHolds(app, "appMenuBar"), "Enter opened Plantoir with nothing chosen");
        Assert.False(File.Exists(Record(app)));

        app.ClickMiddleOf(app.Find("licenceAgreementDoNotAccept", "the second choice"));
        Assert.True(Chosen(app, "licenceAgreementDoNotAccept"));
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.False(AWindowHolds(app, "appMenuBar"), "Enter opened Plantoir with \"I do not accept the agreement\" chosen");
        Assert.False(File.Exists(Record(app)));

        app.ClickMiddleOf(app.Find("licenceAgreementAccept", "the first choice"));
        Assert.True(ContinueCanBePressedBecomes(app, true));
        Keyboard.Type(VirtualKeyShort.RETURN);
        _ = app.FindTopLevel("addCourseButton", "Plantoir's window, on the teacher's courses");
        Assert.Equal(LicenceAgreement.TermsVersion, File.ReadAllText(Record(app)));
    }

    [UiFact]
    public void QuitPlantoirQuitsAndLeavesItUnanswered()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, hasAgreed: false);
        using var process = Process.GetProcessById(app.ProcessId);

        Choose(app, "licenceAgreementDoNotAccept");
        app.Find("licenceAgreementQuit", "Quit Plantoir").Patterns.Invoke.Pattern.Invoke();

        Assert.True(process.WaitForExit(30_000), "Plantoir is still running after Quit Plantoir");
        Assert.False(File.Exists(Record(app)), "not agreeing was recorded as agreeing, so it is never asked again");
        string trail = Trail(app);
        Assert.Contains(LicenceAgreement.ClosedWithoutAgreeingLine, trail);
        Assert.Contains("Plantoir closed", trail);
    }
}
