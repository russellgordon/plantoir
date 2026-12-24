using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// "Keep this course for reference" in the running app (#823): the choice
/// under a taken code, what the wizard then withholds, the shelf's own door,
/// and a course really made beside the live one of its code.
/// </summary>
[Collection("drives the real app")]
public class NewReferenceCourseUiTests
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>A live ICS3U and last year's kept for reference, so the shelf is drawn.</summary>
    private static void WriteCourses(string courses)
    {
        foreach (var (folder, extra) in new[] { ("ICS3U", ""), ("ICS3U-2025", ", \"kept_for_reference\": true, \"reference_school_year\": 2025") })
        {
            string directory = Path.Combine(courses, folder);
            Directory.CreateDirectory(Path.Combine(directory, "section1"));
            File.WriteAllText(Path.Combine(directory, "section1", "index.md"), "# Section 1\n");
            File.WriteAllText(Path.Combine(directory, "course_config.json"),
                "{\"course_code\": \"ICS3U\", \"course_name\": \"Computer Science\", \"num_sections\": 1, \"section_numbers\": [1], " +
                "\"shared_folders\": [], \"per_section_folders\": [], \"shared_files\": [], \"per_section_files\": []" + extra + "}");
        }
    }

    private static bool Becomes(Func<bool> question, int seconds = 15) =>
        Retry.WhileFalse(question, TimeSpan.FromSeconds(seconds), TimeSpan.FromMilliseconds(250)).Result;

    [UiFact]
    public void ATakenCodeOffersToKeepThisOneAndTheCourseIsMadeBesideTheLiveOne()
    {
        using var app = new DrivenApp(WriteCourses);
        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, "ICS3U");

        Assert.True(Becomes(() => app.FindOrNull("referenceOffer", TimeSpan.FromMilliseconds(400))?.Name
            == ReferenceCreation.Say("offerUnderTheRefusal", "ICS3U")), "the offer never came under the refusal");
        app.Find("keepForReferenceButton", "Keep for Reference").AsButton().Invoke();

        AutomationElement create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Becomes(() => create.Name == ReferenceCreation.Wording["createButton"]), $"the button says {create.Name}");
        Assert.NotNull(app.FindOrNull("referenceSchoolYearPicker"));
        app.AssertAbsent("newCourseCodeWarning", "the taken-code refusal");
        app.AssertAbsent("prepopulateToggle", "the ready-made pages toggle");
        app.AssertAbsent("wizardDeployingCaption", "the Deploying section");
        Assert.True(Becomes(() => create.IsEnabled), "Create Reference Course never became available");
        create.AsButton().Invoke();

        Assert.True(Becomes(() => create.Name == "Close" && create.IsEnabled, seconds: 300), "the course was never finished");
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        string made = Path.Combine(app.WorkspacePath, "courses", $"ICS3U-{year}");
        JsonNode written = JsonNode.Parse(File.ReadAllText(Path.Combine(made, "course_config.json")))!;
        Assert.Equal("ICS3U", (string)written["course_code"]!);
        Assert.True((bool)written["kept_for_reference"]!);
        create.AsButton().Invoke();
        Assert.True(Becomes(() => app.FindOrNull($"sidebar-ICS3U-{year}", TimeSpan.FromSeconds(1)) is not null, seconds: 20),
            "the new reference course never appeared on the shelf");
    }

    /// <summary>#1144: "chem", typed to find SCH3U, reads as a club's code; from New Reference Course… neither box moves for it.</summary>
    [UiFact]
    public void TypingToFindACourseMovesNeitherBox()
    {
        using var app = new DrivenApp(WriteCourses);
        app.PressRowMenuItem("referenceGroup", ReferenceCreation.Wording["newReferenceCourseMenuItem"]);
        TypeTheCode(app, "chem");
        Assert.False(app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked);
        TypeTheCode(app, "SCH3U");

        Assert.True(Becomes(() => app.FindOrNull("referenceToggle", TimeSpan.FromMilliseconds(400))?.AsCheckBox().IsChecked == true),
            "keeping the course for reference was turned off by typing");
        Assert.False(app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked);
        Assert.Equal(ReferenceCreation.Wording["createButton"], app.Find("PrimaryButton", "the wizard's Create button").Name);
    }

    /// <summary>The code box emptied, then typed into a letter at a time with real keys, as a teacher does; each letter is read back before the next.</summary>
    private static void TypeTheCode(DrivenApp app, string code)
    {
        AutomationElement edit = Retry.WhileNull(() => app.Find("newCourseCodeBox", "the course-code picker")
                .FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit)), TimeSpan.FromSeconds(10)).Result
            ?? throw new Xunit.Sdk.XunitException("the course-code picker has no text control inside it");
        edit.Focus();
        edit.Patterns.Value.Pattern.SetValue("");
        for (int length = 1; length <= code.Length; length++)
        {
            FlaUI.Core.Input.Keyboard.Type(code[length - 1].ToString());
            string sofar = code[..length];
            Assert.True(Becomes(() => string.Equals(edit.Patterns.Value.Pattern.Value.Value, sofar, StringComparison.OrdinalIgnoreCase)), $"the box never held \"{sofar}\"");
        }
    }

    /// <summary>#1146, on Windows: in New Course the club box follows the code as it is typed with real keys, and a suggestion picked is read the same way.</summary>
    [UiFact]
    public void InNewCourseTheClubBoxFollowsTheCodeTypedAndPicked()
    {
        using var app = new DrivenApp(WriteCourses);
        NewCourseWizardUiTests.OpenWizard(app);
        TypeTheCode(app, "chem");
        Assert.True(Becomes(() => app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked == true), "a club's code did not tick the box");
        TypeTheCode(app, "SCH3U");
        Assert.True(Becomes(() => app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked == false), "a course's code left the box ticked");

        TypeTheCode(app, "chem");
        FlaUI.Core.Input.Keyboard.Press(FlaUI.Core.WindowsAPI.VirtualKeyShort.DOWN);
        FlaUI.Core.Input.Keyboard.Press(FlaUI.Core.WindowsAPI.VirtualKeyShort.ENTER);
        Assert.True(Becomes(() => app.Find("newCourseCodeBox", "the course-code picker")
                .FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit))?.Patterns.Value.Pattern.Value.Value is { Length: 5 }),
            "no suggestion was picked");
        Assert.True(Becomes(() => app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked == false), "the course picked was read as a club");
    }

    /// <summary>#1144, #1146: a teacher's own tick of the club box is theirs, and a club is never kept for reference.</summary>
    [UiFact]
    public void TickingTheClubBoxClearsTheReferenceBox()
    {
        using var app = new DrivenApp(WriteCourses);
        app.PressRowMenuItem("referenceGroup", ReferenceCreation.Wording["newReferenceCourseMenuItem"]);
        TypeTheCode(app, "SCH3U");
        Assert.True(Becomes(() => app.FindOrNull("referenceToggle", TimeSpan.FromMilliseconds(400))?.AsCheckBox().IsChecked == true), "the choice was not already made");
        app.Find("clubToggle", "This is a club").AsCheckBox().IsChecked = true;
        Assert.True(Becomes(() => app.FindOrNull("referenceToggle", TimeSpan.FromMilliseconds(400))?.AsCheckBox().IsChecked != true),
            "a club is still being kept for reference");
    }

    [UiFact]
    public void TheShelfsHeadingOpensTheWizardWithTheChoiceAlreadyMade()
    {
        using var app = new DrivenApp(WriteCourses);
        app.PressRowMenuItem("referenceGroup", ReferenceCreation.Wording["newReferenceCourseMenuItem"]);
        NewCourseWizardUiTests.PutCodeIn(app, "ICS4U");

        Assert.True(Becomes(() => app.FindOrNull("referenceToggle", TimeSpan.FromMilliseconds(400))?.AsCheckBox().IsChecked == true),
            "the choice was not already made");
        NewCourseWizardUiTests.PutCodeIn(app, "ZZZ9Z");
        Assert.True(Becomes(() => app.FindOrNull("noReadyMadePagesForReference", TimeSpan.FromMilliseconds(400))?.Name
            == ReferenceCreation.Say("noReadyMadePages", "ZZZ9Z")), "a code with no ready-made pages was not told so");
        Assert.Equal(WizardWording.CreateCourseButton, app.Find("PrimaryButton", "the wizard's Create button").Name);
    }
}
