using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1172: Course Settings' "How late a scheduled deploy may still run"
/// (<c>shared-rules.json</c> → <c>scheduledDeployCancellation.theSetting</c>
/// and <c>.wording</c>), the cases the mac's <c>ScheduledDeployCleanupTests</c> read.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ScheduledDeployLatenessSettingTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Key = "scheduled_deploy_may_run_late_days";
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-late-deploy-setting-");

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["scheduledDeployCancellation"]!;
    private static JsonNode Setting => Rule["theSetting"]!;
    private static JsonNode Wording => Rule["wording"]!;
    private string CourseFolder => Path.Combine(_root, "wf", "courses", "ICS3U");
    private string ConfigPath => Path.Combine(CourseFolder, "course_config.json");

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static CourseConfiguration Holding(JsonNode? stored)
    {
        var settings = new JsonObject { ["course_code"] = "ICS3U" };
        if (stored is not null) settings[Key] = stored.DeepClone();
        return CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(settings.ToJsonString()));
    }

    [Fact]
    public void TheChoicesAndTheirWordsAreTheContracts()
    {
        JsonArray offered = Setting["offered"]!.AsArray();
        JsonObject words = Wording["settingChoices"]!.AsObject();
        Assert.Equal(offered.Count, CourseConfiguration.OfferedMayRunLateDays.Count);
        Assert.Equal(offered.Count, words.Count);
        for (int i = 0; i < offered.Count; i++)
        {
            int days = (int)offered[i]!;
            Assert.Equal(days, CourseConfiguration.OfferedMayRunLateDays[i]);
            Assert.Equal((string)words[days.ToString()]!, CourseSettingsWording.MayRunLateChoice(days));
        }
    }

    [Fact]
    public void TheTitleAndTheCaptionAreTheContracts()
    {
        string machine = (string)ContractLoader.LoadJson("shared-rules.json")["specialNames"]!["platformWording"]!["machine"]!["windows"]!;
        Assert.Equal((string)Wording["settingTitle"]!, CourseSettingsWording.MayRunLateTitle);
        Assert.Equal(((string)Wording["settingCaption"]!).Replace("this Mac", "this " + machine, StringComparison.Ordinal),
                     CourseSettingsWording.MayRunLateCaption);
    }

    [Fact]
    public void EveryStoredValueShowsTheChoiceItMeansAndEveryChoiceIsKept()
    {
        foreach (JsonNode? one in Setting["storedValueCases"]!.AsArray())
        {
            CourseConfiguration settings = Holding(one!["stored"]);
            Assert.Equal((int)one["means"]!, settings.ScheduledDeployMayRunLateDays);
            Assert.False(settings.HasUnsavedChanges);   // shown, never written
        }
        foreach (int days in CourseConfiguration.OfferedMayRunLateDays)
        {
            CourseConfiguration settings = Holding(null);
            settings.ScheduledDeployMayRunLateDays = days;
            Assert.Equal(days, (int)JsonNode.Parse(settings.SerializedBytes())![(string)Setting["key"]!]!);
        }
        CourseConfiguration never = Holding(null);
        never.ScheduledDeployMayRunLateDays = 0;
        Assert.Equal((int)Setting["default"]!, never.ScheduledDeployMayRunLateDays);
    }

    /// <summary>One Save Course Settings step of this one member; Undo takes the key away again.</summary>
    [Fact]
    public void ChoosingOneIsAStepUndoTakesBack()
    {
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(_root, "wf", Workspace.MarkerLauncher), "");
        File.WriteAllText(ConfigPath, "{\n  \"course_code\": \"ICS3U\"\n}\n");
        var list = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null);
        UndoDoor Door() => new(list.Journal, list.Maintainers, trail: list.Trail);
        var course = new Course("ICS3U", CourseFolder, CourseConfiguration.Load(ConfigPath));

        course.Configuration.ScheduledDeployMayRunLateDays = 14;
        CourseConfiguration.SaveCourseSettings(course, list, Door());
        Assert.Equal(14, CourseConfiguration.Load(ConfigPath).ScheduledDeployMayRunLateDays);

        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.False(JsonNode.Parse(File.ReadAllText(ConfigPath))!.AsObject().ContainsKey(Key));
    }

    /// <summary>The page draws it under Deploying, before Footer, and a choice goes the way every finished change does.</summary>
    [Fact]
    public void CourseSettingsDrawsItUnderDeploying()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "CourseSettingsView.xaml.cs"));
        int deploying = source.IndexOf("SectionHeaderWithCaption(\"Deploying\"", StringComparison.Ordinal);
        int row = source.IndexOf("LabeledRow(CourseSettingsWording.MayRunLateTitle, lateBox)", StringComparison.Ordinal);
        int added = source.IndexOf("Form.Children.Add(lateRow);", StringComparison.Ordinal);
        int footer = source.IndexOf("SectionHeaderWithCaption(\"Footer\"", StringComparison.Ordinal);
        Assert.True(deploying >= 0 && deploying < row && row < added && added < footer, "the setting is not drawn under Deploying");
        Assert.Matches(@"Config\.ScheduledDeployMayRunLateDays = CourseConfiguration\.OfferedMayRunLateDays\[lateBox\.SelectedIndex\];\s+MarkChanged\(\);", source);
        Assert.Contains("ExampleCaption(CourseSettingsWording.MayRunLateCaption)", source);
    }
}
