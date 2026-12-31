using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// Which page of Help each dialog's Help button and F1 open (#886). The pages
/// are <c>help/outline.json</c>'s own (<c>opensFrom</c>), so a sheet it gains
/// or moves fails here until the PC's dialog follows. The dialogs are read from
/// the source: one cannot be made in a unit test. <c>DialogHelpUiTests</c>
/// presses the button and F1.
/// </summary>
public class DialogHelpPagesTests
{
    // MARK: - Stored properties

    /// <summary>The outline's sheets and alerts that have no dialog on a PC, and why.</summary>
    private static readonly Dictionary<string, string> NoDialogHere = new(StringComparer.Ordinal)
    {
        ["sheet: CredentialRequestSheet (cloudflareAccountIDHelp)"] = "the steps fold down in Settings, Deploying: no dialog",
        ["sheet: DeployingSettingsView's account help (CredentialRequestSheet)"] = "the same steps",
        ["sheet: SectionVerbSheet (.result after Undo Last Change)"] = "Edit > Undo took its place: no dialog",
        ["sheet: SectionScheduleCourseMissingView"] = "Class Dates opens only on a course that was read",
    };

    /// <summary>Each dialog, by words of its own beside the call, and the page it is given there.</summary>
    private static readonly (string File, string Beside, string Page)[] Given =
    [
        ("MainWindow.EditMenu.cs", "\"undoRollOverNewWebsite\"", "RollOver"),
        ("MainWindow.EditMenu.cs", "\"undoRollOverNewWebsiteNotDeleted\"", "RollOver"),
        ("MainWindow.EditMenu.cs", "\"editUndoObsidianQuestion\"", "Undo"),
        ("MainWindow.EditMenu.cs", "\"editUndoRefused\"", "Undo"),
        ("MainWindow.Guidance.cs", "\"guidanceAskDialog\"", "ReviseWith"),
        ("MainWindow.xaml.cs", "DialogButtons.AskWithNoDefault(dialog);\n                                AutomationProperties.SetAutomationId(dialog, \"quitQuestionDialog\");", "Quitting"),
        ("MainWindow.xaml.cs", "Title = ReportOffer.Title(offer?.Ending),", "Report"),
        ("MainWindow.xaml.cs", "Title = ReportOffer.CouldNotBeSavedTitle,", "Report"),
        ("MainWindow.xaml.cs", "Title = ReportOffer.NothingToReportYetTitle,", "Report"),
        ("MainWindow.xaml.cs", "Title = ReportOffer.SavedTitle,", "Report"),
        ("Services/UpdatePrompts.cs", "public Task ShowHeldAsync(", "Updates"),
        ("Services/UpdatePrompts.cs", "public Task ShowNeedsAdministratorAsync(", "Updates"),
        ("Views/AddSectionDialog.cs", "PrimaryButtonText = \"Add Section\";", "AddSection"),
        ("Views/AnotherProgramChangedAPageDialog.cs", "Identifier + \"Dialog\"", "Undo"),
        ("Views/AssistantSettingsPane.cs", "\"assistantRemoveQuestion\"", "LocalAssistant"),
        ("Views/CopyAPageDialog.cs", "Title = Say(\"sheetTitle\"", "CopyAPage"),
        ("Views/CourseFolderNotOpenedDialog.cs", "\"folderNotOpenedDialog\"", "DeployFailed"),
        ("Views/CourseSettingsView.xaml.cs", "\"renameUnitWordDialog\"", "UnitWord"),
        ("Views/CourseSettingsView.xaml.cs", "\"renameFolderDialog\"", "CourseFolders"),
        ("Views/DeployTokenRows.cs", "_id + \"TokenWindow\"", "DeployTokens"),
        ("Views/DeployTokenRows.cs", "_id + \"TokenWebsites\"", "DeployTokens"),
        ("Views/DeployTokenRows.cs", "_id + \"RemoveToken\"", "DeployTokens"),
        ("Views/LinksChecklistDialog.cs", "LinksChecklistWording.SheetTitle", "LinksChecklist"),
        ("Views/NewCourseDialog.cs", "_cameForReference = forReference;", "ImportForReference : DialogHelpPages.NewCourse"),
        ("Views/ObsidianWorld.cs", "\"obsidianWaiting\"", "WriteInObsidian"),
        ("Views/OtherAssistantsSettingsPane.cs", "\"assistantSetUpConfirmation\"", "SetUpAssistant"),
        ("Views/OtherAssistantsSettingsPane.cs", "\"otherAssistantRemoveQuestion\"", "SetUpAssistant"),
        ("Views/PicturesMissingDialog.cs", "Title = report.Title,", "Backups"),
        ("Views/PlanShareBarView.cs", "\"planShareStopQuestion\"", "SharePlan"),
        ("Views/PlanShareDialog.cs", "\"planShareDialog\"", "SharePlan"),
        ("Views/SectionDetailView.xaml.cs", "PrimaryButtonText = AssistWording.DeployTickedButton,", "LaterClasses"),
        ("Views/SectionDetailView.xaml.cs", "Text = hid.Said,", "LaterClasses"),
        ("Views/SectionScheduleDialog.cs", "PrimaryButtonText = \"Remember These Dates\";", "ClassDates"),
        ("Views/SectionVerbDialog.cs", "\"sectionVerbDialog\"", "ForCommand(item)"),
        ("Views/SidebarPane.Reference.cs", "PrimaryButtonText = \"Set School Year\",", "SchoolYear"),
        ("Views/SidebarPane.Reference.cs", "\"replaceReferenceCourse\"", "ReplaceReferenceCourse"),
        ("Views/SidebarPane.Reference.cs", "PrimaryButtonText = \"Keep a Copy\",", "KeepForReference"),
        ("Views/SidebarPane.Reference.cs", "PrimaryButtonText = ReferenceImport.ChooseAFolder,", "ImportForReference"),
        ("Views/SidebarPane.Reference.cs", "PrimaryButtonText = ReferenceImport.ImportButton,", "ImportForReference"),
        ("Views/SidebarPane.Reference.cs", "Title = ReferenceImport.DoneTitle,", "ImportForReference"),
        ("Views/SidebarPane.ReferenceGroups.cs", "Title = Said(renaming is null ? \"newGroupTitle\"", "ReferenceGroups"),
        ("Views/SidebarPane.xaml.cs", "Title = ScheduledDeploy.DialogTitle(course.Code, number),", "ScheduleDeploy"),
        ("Views/SpecialFoldersHelpDialog.cs", "\"specialFoldersHelpDialog\"", "SpecialFolders"),
        ("Views/SidebarPane.xaml.cs", "Title = \"All Backups\",", "Backups"),
        ("Views/SidebarPane.xaml.cs", "Title = $\"Rename {course.Code}\",", "RenameCourse"),
        ("Views/SidebarPane.xaml.cs", "OneSectionRestoreWording.Question(item.CourseCode, section,", "Backups"),
        ("Views/SidebarPane.xaml.cs", "RestoreWholeCourseWording.Question(item.CourseCode, item.Maker,", "Backups"),
        ("Views/StartOfYearDialog.cs", "\"startOfYearDialog\"", "StartOfYear"),
        ("Views/TaskProgressView.xaml.cs", "Title = req.Title,", "ForCredential(req.Name)"),
        ("Views/WebsiteAddressAtDeployDialog.cs", "\"websiteAddressAtDeployDialog\"", "ForCredential(asks.Address ? ScriptQuestion.SiteName : ScriptQuestion.TeacherSurname)"),
        ("Views/WebsiteAddressDialog.cs", "\"websiteAddressDialog\"", "ForCredential(question.QuestionId)"),
    ];

    private static readonly Regex AGiving = new(@"DialogHelp\.(?:Give|With)\(");

    // MARK: - Computed properties

    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    private static List<DialogHelpPage> Pages
    {
        get
        {
            var pages = new List<DialogHelpPage>();
            foreach (FieldInfo field in typeof(DialogHelpPages).GetFields(BindingFlags.Public | BindingFlags.Static))
                pages.Add((DialogHelpPage)field.GetValue(null)!);
            return pages;
        }
    }

    /// <summary>Every page of the outline by its id, with what opens it.</summary>
    private static Dictionary<string, List<string>> Outline
    {
        get
        {
            var outline = JsonNode.Parse(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "help", "outline.json")))!;
            var found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (JsonNode? section in outline["sections"]!.AsArray())
                foreach (JsonNode? page in section!["pages"]!.AsArray())
                {
                    var opens = new List<string>();
                    if (page!["opensFrom"] is JsonArray lines)
                        foreach (JsonNode? line in lines) opens.Add(line!.ToString());
                    found[page["id"]!.ToString()] = opens;
                }
            return found;
        }
    }

    // MARK: - Functions

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", Path.Combine(file.Split('/')))).Replace("\r\n", "\n");

    private static IEnumerable<string> Sources(string project)
    {
        string folder = Path.Combine(WindowsApp, project);
        foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal)) continue;
            if (file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".xaml", StringComparison.Ordinal)) yield return file;
        }
    }

    /// <summary>Each row's page is the outline's page for that sheet, and none is there twice.</summary>
    [Fact]
    public void EveryPageIsTheOnesTheOutlineGivesThatDialog()
    {
        Dictionary<string, List<string>> outline = Outline;
        Assert.NotEmpty(Pages);
        foreach (DialogHelpPage page in Pages)
        {
            Assert.True(outline.TryGetValue(page.Id, out List<string>? opens), $"the outline has no page {page.Id}");
            foreach (string line in page.OpensFrom)
                Assert.True(opens!.Contains(line), $"the outline does not open {page.Id} from \"{line}\"");
        }
    }

    /// <summary>Every sheet and alert the outline gives a page has one here, or a reason it has no dialog on a PC.</summary>
    [Fact]
    public void EverySheetAndAlertOfTheOutlineIsHere()
    {
        var here = new List<string>(NoDialogHere.Keys);
        foreach (DialogHelpPage page in Pages) here.AddRange(page.OpensFrom);

        var owed = new List<string>();
        foreach (List<string> opens in Outline.Values)
            foreach (string line in opens)
                foreach (string kind in new[] { "sheet: ", "alert: ", "dialog: " })
                    if (line.StartsWith(kind, StringComparison.Ordinal)) owed.Add(line);

        here.Sort(StringComparer.Ordinal);
        owed.Sort(StringComparer.Ordinal);
        Assert.Equal(owed, here);
    }

    /// <summary>A question a deploy asks opens the page the outline names for that request.</summary>
    [Fact]
    public void EveryRequestOfADeployOpensItsOwnPage()
    {
        foreach (CredentialRequest request in new[] { CredentialRequests.CloudflareToken, CredentialRequests.CloudflareAccountID, CredentialRequests.NetlifyToken,
                                                      CredentialRequests.GitHubToken,
                                                      CredentialRequests.TeacherSurname, CredentialRequests.SiteName, CredentialRequests.SiteNameConflict,
                                                      CredentialRequests.RepositoryNameConflict })
        {
            DialogHelpPage? page = DialogHelpPages.ForCredential(request.Name);
            Assert.True(page is not null, $"{request.Name} has no page");
            Assert.Contains($"sheet: CredentialRequestSheet ({request.Name})", page.OpensFrom);
        }
        Assert.Null(DialogHelpPages.ForCredential(CredentialRequests.UnitPlanPassword.Name));
    }

    [Fact]
    public void EveryCommandOfTheClassesMenuOpensItsOwnPage()
    {
        Assert.Same(DialogHelpPages.AddClass, DialogHelpPages.ForCommand(Item.AddClass));
        Assert.Same(DialogHelpPages.PublishPages, DialogHelpPages.ForCommand(Item.PublishPages));
        Assert.Same(DialogHelpPages.PublishPages, DialogHelpPages.ForCommand(Item.HidePages));
        Assert.Same(DialogHelpPages.PublishClassForADate, DialogHelpPages.ForCommand(Item.PublishClassForADate));
        Assert.Same(DialogHelpPages.Preview, DialogHelpPages.ForCommand(Item.RebuildPreview));
        Assert.Same(DialogHelpPages.ReDateClasses, DialogHelpPages.ForCommand(Item.ReDateClasses));
        Assert.Same(DialogHelpPages.MakeRoom, DialogHelpPages.ForCommand(Item.MakeRoomForClasses));
        Assert.Same(DialogHelpPages.RollOver, DialogHelpPages.ForCommand(Item.RollOverToANewYear));
    }

    /// <summary>Each dialog is given its own page, and no dialog is given one that is not in the table above.</summary>
    [Fact]
    public void EachDialogIsGivenItsOwnPage()
    {
        foreach ((string file, string beside, string page) in Given)
        {
            string source = Source(file);
            int at = source.IndexOf(beside, StringComparison.Ordinal);
            Assert.True(at >= 0, $"{file} has no {beside}");
            // The first page named after the dialog's own words is the one it is given.
            Match named = Regex.Match(source[at..], @"DialogHelpPages\.(?<page>[^;]*?)\)+;");
            Assert.True(named.Success && named.Index < 1200, $"{file}: the dialog at {beside} is given no page of Help");
            string given = named.Groups["page"].Value;
            if (page.EndsWith(')')) given += ")";
            Assert.True(given == page, $"{file}: the dialog at {beside} is given {given}, not {page}");
        }

        int givings = 0;
        foreach (string file in Sources("Plantoir"))
            if (!file.EndsWith("DialogHelp.cs", StringComparison.Ordinal)) givings += AGiving.Matches(File.ReadAllText(file)).Count;
        Assert.Equal(Given.Length, givings);
    }

    /// <summary>
    /// Help belongs to the table of several versions kept, which is the
    /// outline's sheet; one version is an alert there and has no page.
    /// </summary>
    [Fact]
    public void OnlySeveralVersionsKeptHaveHelp() =>
        Assert.Contains("if (said.IsSaidInATable) DialogHelp.Give(dialog, DialogHelpPages.Undo);", Source("Views/AnotherProgramChangedAPageDialog.cs"));

    /// <summary>One visible button, named "Help", that a click and F1 press alike, and that opens Help's own window.</summary>
    [Fact]
    public void TheButtonIsSeenNamedAndCarriesF1()
    {
        string help = Source("Views/DialogHelp.cs");
        Assert.Equal("Help", PlantoirHelp.HelpButtonName);
        Assert.Contains("AutomationProperties.SetName(help, PlantoirHelp.HelpButtonName);", help);
        Assert.Contains("Content = new SymbolIcon(Symbol.Help),", help);
        Assert.Contains("help.Click += (_, _) => HelpWindow.ShowPage(page.Id);", help);
        Assert.Matches(@"Key = VirtualKey\.F1 \};\s*key\.Invoked \+= \(_, pressed\) =>\s*\{[^}]*pressed\.Handled = true;\s*HelpWindow\.ShowPage\(page\.Id\);", help);
        Assert.Contains("help.KeyboardAccelerators.Add(key);", help);
        Assert.DoesNotContain("KeyDown", help);
        Assert.DoesNotContain("Opacity", help);
    }

    /// <summary>
    /// Always there (the owner's ruling of 2026-11-20): beside the row WinUI
    /// hides while a dialog works, not in it, and never greyed. After that row,
    /// so a dialog's first focus is not Help's; and there from the dialog's
    /// first layout, so nothing moves as it opens.
    /// </summary>
    [Fact]
    public void TheButtonIsThereWhileADialogWorks()
    {
        string help = Source("Views/DialogHelp.cs");
        Assert.Contains("space.Children.Add(help);", help);
        Assert.DoesNotContain("row.Children.Add(", help);
        Assert.DoesNotContain("IsEnabled", help);
        Assert.Contains("dialog.Loading += (_, _) =>", help);
        Assert.DoesNotContain("dialog.Opened", help);
        Assert.Contains("- DialogHelp.HeightKept(_dialog)", Source("Views/SectionVerbDialog.cs"));
    }

    /// <summary>The button takes room from the others, so in every dialog that has it a long label goes onto a second line and is never cut.</summary>
    [Fact]
    public void NoLabelIsCutForTheButtonsRoom()
    {
        Assert.Contains("if (child is Button other) other.ContentTemplate = ChangeLeftPartWayDialog.WordsWhole();", Source("Views/DialogHelp.cs"));
        Assert.Contains("<TextBlock Text=\"{Binding}\" TextWrapping=\"Wrap\" TextAlignment=\"Center\" />", Source("Views/ChangeLeftPartWayDialog.cs"));
    }

    /// <summary>A control that is seen and enabled is reached by the keyboard, at every moment.</summary>
    [Fact]
    public void TheKeyboardReachesTheButtonAtEveryMoment() =>
        Assert.DoesNotContain("IsTabStop", Source("Views/DialogHelp.cs"));

    /// <summary>
    /// Help may hold the focus while a dialog works, so every step that
    /// follows work puts it on its own button, or Enter would open Help. A
    /// step with a table leaves it to the table.
    /// </summary>
    [Theory]
    [InlineData("SectionVerbDialog", "private void ShowPlan(string card)", "FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowEveryChange(", "if (list is null) FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowThatItStopped(", "FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowThatTheBackupStopped(", "FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowThatTheFolderIsAway(", "FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowThatTheSaveStopped(", "FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowThatTheFrontPageIsBehind(", "FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowThatItIsLeftPartWay(", "if (!left.IsSaidInATable) FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowWhatAnotherProgramChanged(", "if (table is null) FocusTheAnswer();")]
    [InlineData("SectionVerbDialog", "private void ShowResult(string said)", "FocusTheAnswer();")]
    [InlineData("CopyAPageDialog", "private async Task CopyNow()", "DialogButtons.FocusTheAnswer(_dialog);")]
    [InlineData("CopyAPageDialog", "private void ShowRefusal(string sentence)", "DialogButtons.FocusTheAnswer(_dialog);")]
    [InlineData("NewCourseDialog", "private void FinishProgress()", "DialogButtons.FocusTheAnswer(this);")]
    [InlineData("LinksChecklistDialog", "private void ShowThatTheSaveStopped(", "DialogButtons.FocusTheAnswer(_dialog, goesAhead: true);")]
    [InlineData("LinksChecklistDialog", "private void ShowThatTheBackupStopped(", "DialogButtons.FocusTheAnswer(_dialog, goesAhead: true);")]
    [InlineData("LinksChecklistDialog", "private void ShowThatTheFolderIsAway(", "DialogButtons.FocusTheAnswer(_dialog, goesAhead: away.OffersTryAgain);")]
    [InlineData("LinksChecklistDialog", "private void ShowThatItIsLeftPartWay(", "if (table is null) DialogButtons.FocusTheAnswer(_dialog, goesAhead: true);")]
    [InlineData("LinksChecklistDialog", "private void ShowWhatAnotherProgramChanged(", "if (table is null) DialogButtons.FocusTheAnswer(_dialog, goesAhead: false);")]
    [InlineData("StartOfYearDialog", "private static void ShowThatItIsLeftPartWay(", "DialogButtons.FocusTheAnswer(dialog, goesAhead: true);")]
    [InlineData("StartOfYearDialog", "private static void ShowWhatAnotherProgramChanged(", "DialogButtons.FocusTheAnswer(dialog, goesAhead: false);")]
    [InlineData("StartOfYearDialog", "private static void ShowThatTheSaveStopped(", "DialogButtons.FocusTheAnswer(dialog, goesAhead: true);")]
    [InlineData("StartOfYearDialog", "private static void ShowThatTheBackupStopped(", "DialogButtons.FocusTheAnswer(dialog, goesAhead: true);")]
    [InlineData("StartOfYearDialog", "private static void ShowThatTheFrontPageIsBehind(", "DialogButtons.FocusTheAnswer(dialog, goesAhead: true);")]
    [InlineData("StartOfYearDialog", "private static void ShowThatTheFolderIsAway(", "DialogButtons.FocusTheAnswer(dialog, goesAhead: away.OffersTryAgain);")]
    public void EachAnswerPutsTheFocusOnItsOwnButton(string dialog, string step, string moves)
    {
        string source = Source($"Views/{dialog}.cs").Replace("\r\n", "\n");
        int begins = source.IndexOf(step, StringComparison.Ordinal);
        Assert.True(begins > 0, $"{dialog} has no {step}");
        string body = source[begins..source.IndexOf("\n    }\n", begins, StringComparison.Ordinal)];
        int moved = body.LastIndexOf(moves, StringComparison.Ordinal);
        Assert.True(moved > 0, $"{step} leaves the focus where it was");
        Assert.True(moved > body.LastIndexOf("ButtonText = ", StringComparison.Ordinal), $"{step} moves the focus before its buttons are set");
    }

    /// <summary>
    /// Help is never on the web: the only addresses of plantoir.app in the app
    /// are About's link to the website and the feed the updater reads.
    /// </summary>
    [Fact]
    public void NothingOpensTheWebsiteForHelp()
    {
        var addresses = new List<string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
            foreach (string file in Sources(project))
                foreach (Match address in Regex.Matches(File.ReadAllText(file), @"https?://(?:www\.)?plantoir\.app[^\s""<]*"))
                    addresses.Add($"{Path.GetFileName(file)} {address.Value}");
        addresses.Sort(StringComparer.Ordinal);
        Assert.Equal(new[]
        {
            "AboutDialog.cs https://plantoir.app",
            "AboutDialog.cs https://plantoir.app",
            "AppUpdates.cs https://plantoir.app/updates/windows.xml",
        }, addresses);
    }
}
