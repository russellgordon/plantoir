using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #824 and #1087 in the real window. Nothing here may reach a website: no
/// marker has the plans' <c>name</c>, so a look skips it
/// (<c>PlanAddressLook.PlansWithANotice</c>), and no share is started.
/// The bar's tests need #801's Planning tab to hold it
/// (<c>ShareBarSlot.Child = new PlanShareBarView(course, workingFolder);</c>);
/// until then they are skipped (<see cref="ShowTheBar"/>). Take the skip out
/// with #801's line, or a lost Planning tab would pass unseen.
/// </summary>
[Collection("drives the real app")]
public class PlanShareUiTests
{
    // MARK: - Stored properties

    private const string Code = "SNC2D";
    private const string Address = "https://plans.invalid/";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    // MARK: - Functions

    private static DrivenApp Launch(string marker) => new(courses =>
    {
        EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Concepts" });
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        string path = PlanSharing.MarkerPath(Path.Combine(courses, Code), year);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, marker);
    });

    private static string Marker(string state, string more = "") => $"{{\"address\": \"{Address}\", \"state\": \"{state}\"{more}}}";

    private static AutomationElement ShowTheBar(DrivenApp app)
    {
        app.SelectCourse(Code);
        AutomationElement? tab = app.FindOrNull("courseTabPlanning", Patience);
        Skip.If(tab is null, "there is no Planning tab to hold the share bar: #801 is not here yet");
        tab!.Patterns.SelectionItem.Pattern.Select();
        return app.Find("planShareBar", "the share bar");
    }

    [UiFact]
    public void ACoursesRowSaysThatItsPlansMayStillBeOpen()
    {
        using var app = Launch(Marker("stopping"));
        AutomationElement badge = app.Find("plansStillOpenBadge-" + Code, "the course's warning");
        string label = PlanSharing.YearLabel(SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now)));
        string words = PlanSharingWording.CourseRowMark.Replace("{year}", label);
        Assert.Equal(words, badge.Name);
        Assert.Contains(words, app.Find("sidebar-" + Code, "the course's row").HelpText);
    }

    [UiSkippableFact]
    public void TheBarShowsAnOpenShareAndStopSharingAsksWithNoDefault()
    {
        using var app = Launch(Marker("shared"));
        ShowTheBar(app);
        Assert.Equal(Address, app.Find("planShareAddress", "the address").Name);
        Assert.Equal(PlanSharingWording.ShareAgain, app.Find("planShareAgain", "Share Again").Name);
        app.Find("planShareStop", "Stop Sharing").AsButton().Invoke();

        AutomationElement? question = Retry.WhileNull(() => app.OpenDialog(), Patience).Result;
        Assert.True(question is not null, "Stop Sharing did not ask");
        Assert.Contains(DrivenApp.TextsUnder(question!), text => text.Contains(Address, StringComparison.Ordinal));
        AutomationElement cancel = question!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.True(Retry.WhileFalse(() => cancel.Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the focus is not on Cancel");
        cancel.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Cancel did not close the question");
    }

    [UiSkippableFact]
    public void TheBarSaysThatAStopWasNotConfirmedAndOffersTryAgain()
    {
        using var app = Launch(Marker("stopping"));
        AutomationElement bar = ShowTheBar(app);
        app.Find("planShareNotice", "the notice");
        List<string> texts = DrivenApp.TextsUnder(bar);
        Assert.Contains(PlanSharingWording.StopUnconfirmedTitle, texts);
        Assert.Contains(texts, text => text.Contains(PlanSharingWording.StopNotCheckedMessage, StringComparison.Ordinal));
        Assert.Equal(PlanSharingWording.TryAgain, app.Find("planShareTryAgain", "Try Again").Name);
    }

    [UiSkippableFact]
    public void ProtectingThePlansTakesTheAnswerKeysTickAway()
    {
        using var app = Launch("{\"documents\": {}}");
        ShowTheBar(app);
        Assert.Equal(PlanSharingWording.Share, app.Find("planShareButton", "Share Unit Plans").Name);
        app.Find("planShareAnswerKeys", "Include Answer Keys");
        app.Find("planShareProtect", "Protect").AsCheckBox().Toggle();
        app.AssertAbsent("planShareAnswerKeys", "Include Answer Keys, with a password");
    }
}
