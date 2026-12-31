using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Where the two apps name the same control, Windows shows the words the Mac
/// shows. The shared table is <c>help/controls.json</c>: an entry's
/// <c>label</c> is held to the Swift source by every Help build, and here the
/// Windows label and the control that draws it are held to the same words, so
/// neither side can drift alone.
/// </summary>
public class SameWordsAsTheMacTests
{
    private static JsonNode Control(string id) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "help", "controls.json")))!["entries"]?[id]
        ?? throw new Xunit.Sdk.XunitException($"help/controls.json has no {id}");

    /// <summary><paramref name="drawnBy"/> is a pattern; WORDS in it stands for the Mac's words.</summary>
    [Theory]
    [InlineData("folderListRenameMenuItem", "Views/FormBuilders.cs", @"var rename = new MenuFlyoutItem \{ Text = ""WORDS"" \};")]
    [InlineData("folderListRemove", "Views/FormBuilders.cs", @"var remove = new MenuFlyoutItem \{ Text = ""WORDS"" \};")]
    [InlineData("deployAt", "../Plantoir.Core/Assist/ScheduledDeploy.cs", @"public const string DeployAtLabel = ""WORDS"";")]
    [InlineData("newCourseSheetAdvanced", "Views/NewCourseDialog.cs", @"Header = ""WORDS"",")]
    [InlineData("courseSettingsClassPagesPart", "Views/CourseSettingsView.xaml.cs", @"if \(clubRows\.Count > 0\)\s+\{\s+Form\.Children\.Add\(FormBuilders\.SectionHeaderWithCaption\(ClassPageSchemes\.Say\(Config\.ClassNoun, ""WORDS"", ")]
    [InlineData("courseSettingsMeetingPagesPart", "Views/CourseSettingsView.xaml.cs", @"SectionHeaderWithCaption\(ClassPageSchemes\.Say\(Config\.ClassNoun, ""Class Pages"", ""WORDS""\), null\)\);")]
    [InlineData("back", "Views/SectionDetailView.xaml", @"AutomationProperties\.Name=""WORDS""\s+AutomationProperties\.AutomationId=""previewBackButton""")]
    [InlineData("forward", "Views/SectionDetailView.xaml", @"AutomationProperties\.Name=""WORDS""\s+AutomationProperties\.AutomationId=""previewForwardButton""")]
    [InlineData("reload", "Views/SectionDetailView.xaml", @"AutomationProperties\.Name=""WORDS""\s+AutomationProperties\.AutomationId=""previewReloadButton""")]
    [InlineData("plantoirSettingsCloudflareAccountID", "Views/DeployingSettingsPane.cs", @"Header = ""WORDS"",")]
    [InlineData("plantoirSettingsCloudflareAccountID", "Views/DeployingSettingsPane.cs", @"SetName\(_field, ""WORDS""\);")]
    [InlineData("newCourseSheetClubShortLabel", "Views/NewCourseDialog.cs", @"LabeledRow\(""WORDS"", _shortBox\);")]
    [InlineData("explainTheMapOnThePage", "Views/CourseSettingsView.xaml.cs", @"LabeledRow\(""WORDS"", notesToggle\);")]
    [InlineData("explainTheMapOnThePage", "Views/NewCourseDialog.cs", @"LabeledRow\(""WORDS"", coverageNotesToggle\);")]
    [InlineData("problemReportCouldNotBeSavedTitle", "../Plantoir.Core/Scripting/ReportOffer.cs", @"public const string CouldNotBeSavedTitle = ""WORDS"";")]
    [InlineData("setSchoolYearSheetSetSchoolYearButton", "Views/SidebarPane.Reference.cs", @"PrimaryButtonText = ""WORDS"",\s+CloseButtonText = ""Cancel"",")]
    public void TheControlSaysTheMacsWords(string id, string file, string drawnBy)
    {
        JsonNode control = Control(id);
        string macs = (string)control["label"]!;
        Assert.Equal(macs, (string?)control["windows"]!["label"]);
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", Path.Combine(file.Split('/'))));
        Assert.True(Regex.IsMatch(source, drawnBy.Replace("WORDS", Regex.Escape(macs))), $"{file} does not draw {id} as \"{macs}\"");
    }

    /// <summary>A club's Class Pages part stands between the overall settings and Deploying, as on the Mac.</summary>
    [Fact]
    public void TheClassPagesPartStandsWhereTheMacsDoes()
    {
        string view = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "CourseSettingsView.xaml.cs"));
        int At(string words)
        {
            int at = view.IndexOf(words, StringComparison.Ordinal);
            Assert.True(at >= 0, words + " is gone");
            return at;
        }
        Assert.True(At("LabeledRow(\"Explain the map on the page\", notesToggle)") < At("SectionHeaderWithCaption(ClassPageSchemes.Say(Config.ClassNoun, \"Class Pages\""), "Class Pages is inside the overall settings");
        Assert.True(At("SectionHeaderWithCaption(ClassPageSchemes.Say(Config.ClassNoun, \"Class Pages\"") < At("SectionHeaderWithCaption(\"Deploying\", null)"), "Class Pages is after Deploying");
    }

    /// <summary>
    /// Course Settings' last parts stand in the Mac's order, read from the
    /// Mac's own source. Tab goes through them in the order they are added:
    /// the page gives none a place of its own.
    /// </summary>
    [Fact]
    public void MarksMyProgressAndSidebarVisibilityStandInTheMacsOrder()
    {
        string mac = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", "Views", "CourseSettings", "CourseSettingsView.swift"));
        string windows = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "CourseSettingsView.xaml.cs"));
        InOrder(mac, "FormSectionHeader(\"Content Structure\")", "FormSectionHeader(\"Marks\")", "MyProgressSettingsView(course: course)",
                "FormSectionHeader(\"Sidebar Visibility\")", "ChosenSectionSettingsView(");
        InOrder(windows, "SectionHeaderWithCaption(\"Content Structure\"", "ExampleCaption(CurriculumFoldersOffer.Caption)", "Form.Children.Add(_connectionsRow.Root)", "SectionHeaderWithCaption(\"Marks\"", "SectionHeaderWithCaption(CourseSettingsWording.MyProgressHeader",
                "SectionHeaderWithCaption(\"Sidebar Visibility\"", "        BuildSectionSettings();");
        Assert.DoesNotContain("TabIndex", windows);

        static void InOrder(string source, params string[] parts)
        {
            int before = -1;
            foreach (string part in parts)
            {
                int at = source.IndexOf(part, StringComparison.Ordinal);
                Assert.True(at > before, part + " is gone or out of its place");
                before = at;
            }
        }
    }

    /// <summary>
    /// The button that sends a token or Cloudflare's account ID,
    /// in a deploy and in a share of unit plans (#1019). Its word is in
    /// neither shared table: held to the Mac's own source.
    /// </summary>
    [Theory]
    [InlineData("Scripting/CredentialRequest.swift",
                @"var sendTitleDuringADeploy: String \{\s+return name == NamedQuestion\.repositoryNameConflict \? WebsiteAddressWording\.useButton : ""([^""]+)""",
                "Views/TaskProgressView.xaml.cs", @"Content = panel,\s+PrimaryButtonText = ""WORDS"",")]
    [InlineData("Views/Planning/PlanShareSteps.swift",
                @"Button\(""([^""]+)""\) \{\s+goOn\(\)\s+\}\s+\.defaultButton\(isEnabled: canContinue\)\s+\.accessibilityIdentifier\(""credentialSendButton""\)",
                "Views/PlanShareDialog.cs", @"Put\(request\.Title, content, ""WORDS"",")]
    public void TheButtonThatSendsACredentialSaysTheMacsWord(string macFile, string saidBy, string file, string drawnBy)
    {
        string mac = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", Path.Combine(macFile.Split('/'))));
        Match said = Regex.Match(mac, saidBy);
        Assert.True(said.Success, $"the Mac's button is not where it was in {macFile}");
        string word = said.Groups[1].Value;
        string windows = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", Path.Combine(file.Split('/'))));
        Assert.True(Regex.IsMatch(windows, drawnBy.Replace("WORDS", Regex.Escape(word))), $"{file} does not draw the button as \"{word}\"");
    }

    /// <summary>The report alert's sentence is in neither shared table: held to the Mac's own source.</summary>
    [Fact]
    public void TheReportThatCouldNotBeSavedSaysTheMacsSentence()
    {
        string mac = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", "App", "ProblemReportCommands.swift"));
        Match said = Regex.Match(mac, @"alert\.messageText = couldNotBeSavedTitle\s+alert\.informativeText = """"""\s+(.*?)\s+""""""", RegexOptions.Singleline);
        Assert.True(said.Success, "the Mac's alert is not where it was");
        string sentence = Regex.Replace(said.Groups[1].Value, @"\\\r?\n\s*", "");
        string windows = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        Assert.Matches(@"Title = ReportOffer\.CouldNotBeSavedTitle,\s+Content = """ + Regex.Escape(sentence) + @""",", windows);
    }

    /// <summary>The caption under a club's Short label, held to the Mac's own source too.</summary>
    [Fact]
    public void TheShortLabelsCaptionIsTheMacs()
    {
        string mac = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", "Views", "Wizard", "NewCourseWizardView.swift"));
        Match said = Regex.Match(mac, @"\.accessibilityIdentifier\(""wizardCustomShortNameField""\)\s+\}\s+ExampleCaption\(""([^""]+)""\)");
        Assert.True(said.Success, "the Mac's caption is not where it was");
        string windows = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "NewCourseDialog.cs"));
        Assert.Contains("_shortRow.Children.Add(FormBuilders.ExampleCaption(\"" + said.Groups[1].Value + "\"));", windows);
    }

    /// <summary>The Set School Year sheet's title, the course's code filled in on each.</summary>
    [Fact]
    public void TheSetSchoolYearSheetAsksTheMacsQuestion()
    {
        string mac = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", "Views", "Wizard", "SetSchoolYearSheet.swift"));
        string windows = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.Reference.cs"));
        Match asked = Regex.Match(mac, @"\.sheetTitle\(""([^""]*)""\)");
        Assert.True(asked.Success, "the Mac's title is not where it was");
        Assert.Contains("Title = $\"" + asked.Groups[1].Value.Replace(@"\(course.displayCode)", "{shown}") + "\",", windows);
    }

    /// <summary>All Backups with one backup chosen: the contract's words, on both.</summary>
    [Fact]
    public void AllBackupsWithOneChosenSaysTheContractsWords()
    {
        string words = (string)ContractLoader.LoadJson("course-management.json")["deleteBackup"]!["titles"]!["severalOne"]!;
        Assert.Equal(words, BackupDeleteWording.AllBackupsButton(1));
        JsonNode control = Control("allBackupsDeleteBackupButton");
        Assert.Equal(words, (string?)control["label"]);
        Assert.Equal(words, (string?)control["windows"]!["label"]);
    }
}
