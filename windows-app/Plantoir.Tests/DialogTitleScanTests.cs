using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// One dialog title shape (#491 item 3; the mac's <c>SheetTitleScanTests</c>).
/// Every ContentDialog's title is a plain string in WinUI's own title style —
/// no <c>TitleTemplate</c>, no element as a title — so size and weight cannot
/// differ. The four dialogs with an explanation under the title draw it with
/// <c>FormBuilders.DialogExplanation</c>, first in their content. Titles stay
/// in sentence case (Russell, on the mac's half).
/// </summary>
/// <remarks>
/// The census counts every place a dialog is made, per file, so a NEW dialog
/// arrives having been looked at: when it fails, check the new dialog's title
/// is a plain string and whether it carries an explanation (then use the
/// helper), and update the count. Read from source: the WinUI app cannot be
/// loaded here.
/// </remarks>
public class DialogTitleScanTests
{
    private static string AppFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static IEnumerable<string> Sources(string pattern) =>
        Directory.EnumerateFiles(AppFolder, pattern, SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                           && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string Relative(string file) => Path.GetRelativePath(AppFolder, file).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Where dialogs are made, and how many, on 2026-10-15 (batch 3B of the catch-up to mac 1.7.1).</summary>
    private static readonly Dictionary<string, int> Census = new()
    {
        ["MainWindow.EditMenu.cs"] = 5,   // #949 E1e: the Obsidian question before Edit > Undo or Redo, and "Obsidian didn’t close"; E6: the offer to deploy, its title UndoDeployOffer.Title, a plain string; +2 with #949 S7c1: "Delete the new website too?" and "The new website wasn't deleted.", their titles the plain strings UndoNewWebsiteAfterRollOver.Title and NotDeletedTitle, their messages under FormBuilders.DialogExplanation
        ["MainWindow.Guidance.cs"] = 1,
        ["MainWindow.Menus.cs"] = 1,   // -1 with #991: Publishing and Deploying opens Help's page in the browser
        ["MainWindow.xaml.cs"] = 7,
        ["Services/DeployedFolderOpening.cs"] = 1,   // #889: couldNotOpen, its title the contract's couldNotOpenTitle
        ["Services/UpdatePrompts.cs"] = 1,
        ["Views/DeployTokenRows.cs"] = 1,   // #1129: Add or Change a token, a plain title from the contract
        ["Views/AboutDialog.cs"] = 1,
        ["Views/AddSectionDialog.cs"] = 1,
        ["Views/AnotherProgramChangedAPageDialog.cs"] = 1,   // #1068: from the banner and at Deploy, its title a plain string of the contract's, no explanation under it
        ["Views/AssistWindow.xaml.cs"] = 1,   // #949 S5d: Restore Section N asks no question now; the download offer stays
        ["Views/CopyAPageDialog.cs"] = 1,
        ["Views/CourseFolderNotOpenedDialog.cs"] = 1,   // #870: a deploy or a preview that stopped at a folder it could not open; its title the contract's, its reason and advice the message, a paragraph each (no explanation under the title)
        ["Views/CourseSettingsView.xaml.cs"] = 5,   // +1 with #986: the settings that could not be saved, title and message the contract's; +1 with #899 W8b-19a2: Preview Again's "Cannot Preview Yet" while a Rename folder holds the course; +1 with #1182: the word for a unit could not be changed, title and message the contract's
        ["Views/CourseSettingsView.Connections.cs"] = 1,   // #1070: the curriculum connections could not be changed, title and message the contract's
        ["Views/CourseSettingsView.LeftPartWay.cs"] = 1,   // #1070: a connections change left part way, its title ChangeLeftPartWay.Title, a plain string set by ChangeLeftPartWayDialog.SetTheButtons, no explanation under it
        ["Views/DeleteAnOldWebsiteDialog.cs"] = 1,   // #723: the list of old websites, its title a plain string of the contract
        ["Views/FactsQuestionDialog.cs"] = 1,   // #1000, #992: a question with facts as rows, its title the question's plain string, its message a sentence beside Plantoir's icon
        ["Views/FolderAwayDialog.cs"] = 1,   // #1068, ruling 225.5: a command while the working folder is away, its title Open Recent's, a plain string
        ["Views/FolderProblemsDialog.cs"] = 1,   // -1 with #991: new problems are a line in the band; what a repair did stays
        ["Views/FrontPageStillShowsDialog.cs"] = 1,   // #1175: a front page left behind by the classes hidden for a deploy, its title the contract's, its sentence and steps the message
        ["Views/HideStoppedAtDeployDialog.cs"] = 1,   // #1068, ruling 225.10: the classes unticked at Deploy could not be hidden, its title the plain string Hide Pages' own message has, no explanation under it
        ["Views/HelpWindow.cs"] = 1,   // #886, ruling 274.1: the browser did not take a page of Help, its title the plain string the Planning tab's alert has
        ["Views/LinksChecklistDialog.cs"] = 1,
        ["Views/NewCourseDialog.cs"] = 1,
        ["Views/MaterialsFolderView.cs"] = 1,   // #1257: the folder chosen for materials could not be saved, title and message the contract's, the same two Course Settings' own alert has (no explanation under the title)
        ["Views/ObsidianWorld.cs"] = 5,   // the add-ons offer and the reopen question (#581); the closing question (#1003), the wait and the alert (#1008)
        ["Views/OtherAssistantsSettingsPane.cs"] = 1,   // #903: the confirmation before a set-up, its title the contract's, its words under FormBuilders.DialogExplanation (Remove's question is FactsQuestionDialog's)
        ["Views/PlanningTabView.cs"] = 1,   // #801, #820: one alert, for Plan a Unit's refusal and its door, and for Open in Browser
        ["Views/PicturesMissingDialog.cs"] = 1,   // #912 night 3w: a restore that could not find some pictures, its title a plain string, its message the alert's own words (no explanation under the title)
        ["Views/PlanShareBarView.cs"] = 1,   // #824: the course that is busy, its title the contract's, its words under FormBuilders.DialogExplanation (Stop Sharing's question is FactsQuestionDialog's)
        ["Views/PlanShareDialog.cs"] = 1,   // #824: the one dialog of a share, its title a plain string at every step
        ["Views/SectionDetailView.xaml.cs"] = 18,   // -1 with #1068: the front page that was not changed goes through ShowAlertAsync; +1 with #899 W7b2-9: ShowAlertAsync, which renders the kept-file alert and its keptGone; +2 with #736: Fix with…'s refusal and its "didn’t open"; #928: "Cannot Preview Yet" for a start that cannot go ahead is one dialog, ShowPreviewRefusal, for the press's two refusals, the run that never started and the automated start (17 became 15); +1 with #899 W8b-19a2: Deploy's "Cannot Deploy Yet" while a Rename folder holds the course (the preview paths use ShowPreviewRefusal); +1 with #873-9d3: Deploy's "Cannot Deploy Yet" while a copy of the course is saved (one OK button, the same shape as the rename's); +1 with #884: "GitHub Copilot stopped as soon as it started" after Fix with GitHub Copilot…, its title a plain string, no explanation under it
        ["Views/SectionDetailView.Circuits.cs"] = 1,   // #487: a circuit that could not be saved, its title the contract's plain string, its message under FormBuilders.DialogExplanation
        ["Views/SectionScheduleDialog.cs"] = 1,
        ["Views/SectionVerbDialog.cs"] = 1,
        ["Views/SidebarPane.Reference.cs"] = 7,   // +1 with #823: the question Import Courses for Reference… begins with, a folder or a backup; its title the contract's, its words the message, no explanation under the title
        ["Views/SidebarPane.ReferenceGroups.cs"] = 1,   // #827: New Group… and Rename Group…, one dialog, its title the contract's
        ["Views/SettingPutBackAlert.cs"] = 1,   // #899 W8c-1b: the one Put It Back alert of Set School Year, Save and a one-file Rename folder
        ["Views/SidebarPane.xaml.cs"] = 14,   // -2 with #1002 f: both restore questions are FactsQuestionDialog's; +1 with #1063: the one alert about the space backups use, its title the contract's, its message the content; -2 with #1002: Remove Course, Remove Section and Restore from Archive ask nothing; +1 with #949 E3f: Remove Course's Obsidian question in place of its own (#1092; title the contract's plain string, its words under FormBuilders.DialogExplanation, Close Obsidian and Remove and Cancel); -1 with #949 S6b: Remove Scheduled Deploy asks nothing first (Round 37 number 9); +1 with #899 Win-38: Delete Backup of a backup OneDrive keeps online only, Round 22 number 4's question (no title, the message its content, Delete and Cancel); -1 with #899 W9e: Delete Archive's confirmation gone, its no-Recycle-Bin question the one helper Delete Backup's callers share (TheTeacherChoseDeleteForGood); -1 with #899 W9d: Delete Backup's two confirmations gone, its no-Recycle-Bin question (title the contract's, the message its content) in; +1 with #873 R5w: AskToTryAgainAfterAHeldFile, "a file open elsewhere" with Try Again and Cancel, its title a plain string, its message the content (no explanation under the title)
        ["Views/SpecialFoldersHelpDialog.cs"] = 1,
        ["Views/StartOfYearDialog.cs"] = 1,   // -1 with #949 E10b: Get Ready's undo sheet gone
        ["Views/TaskProgressView.xaml.cs"] = 2,   // +1 with #1009: "Stop the deploy?"; -1 with #1019: the box that asked any question
        ["Views/WebsiteAddressAtDeployDialog.cs"] = 1,   // #1019: a first deploy's address and last name, its title the contract's, its sentence under FormBuilders.DialogExplanation
        ["Views/WebsiteAddressDialog.cs"] = 1,   // #1019: a Netlify address asked for during a deploy, its title the contract's, its sentence under FormBuilders.DialogExplanation
    };

    [Fact]
    public void EveryDialogIsCounted()
    {
        var made = new Regex(@"new\s+ContentDialog\b|:\s*ContentDialog\b|ContentDialog\s+\w+\s*=\s*new\s*\(");
        var found = Sources("*.cs")
            .Select(file => (File: Relative(file), Count: File.ReadAllLines(file).Count(line => made.IsMatch(line))))
            .Where(pair => pair.Count > 0)
            .ToDictionary(pair => pair.File, pair => pair.Count);
        var differences = found.Keys.Union(Census.Keys).OrderBy(file => file, StringComparer.Ordinal)
            .Where(file => found.GetValueOrDefault(file) != Census.GetValueOrDefault(file))
            .Select(file => $"{file}: counted {Census.GetValueOrDefault(file)}, found {found.GetValueOrDefault(file)}")
            .ToList();
        Assert.True(differences.Count == 0,
            "A dialog was added or removed. Check its title is a plain string, and if it explains itself under the title, " +
            "use FormBuilders.DialogExplanation first in its content; then update the census:\n" + string.Join("\n", differences));
    }

    [Fact]
    public void NoTitleIsATemplateOrAnElement()
    {
        var shaped = new Regex(@"\bTitleTemplate\b|\bTitle\s*=\s*new\b");
        var offenders = Sources("*.cs").Concat(Sources("*.xaml"))
            .SelectMany(file => File.ReadAllLines(file).Select((line, index) => (file, line, index)))
            .Where(entry => shaped.IsMatch(entry.line))
            .Select(entry => $"{Relative(entry.file)}:{entry.index + 1}: {entry.line.Trim()}")
            .ToList();
        Assert.True(offenders.Count == 0, "A dialog title must be a plain string:\n" + string.Join("\n", offenders));
    }

    /// <summary>
    /// WinUI cuts a dialog's title off after two lines, and a question can need
    /// more (#826): every question with facts lifts that limit once it is laid
    /// out. This reads our own source alone: that WinUI's template still has the
    /// part, and the words are drawn, is <c>ReferenceNameTakenUiTests</c>'.
    /// </summary>
    [Fact]
    public void AQuestionsTitleIsNotCutOffAfterTwoLines()
    {
        string dialog = File.ReadAllText(Path.Combine(AppFolder, "Views", "FactsQuestionDialog.cs"));
        Assert.Contains("body.Loaded += (_, _) => ShowTheWholeTitle(dialog);", dialog);
        Assert.Contains("DialogButtons.TemplatePart(dialog, \"Title\")", dialog);
        Assert.Contains("words.MaxLines = 0;", dialog);
    }

    [Theory]
    [InlineData("Views/AddSectionDialog.cs")]
    [InlineData("Views/SidebarPane.Reference.cs")]   // Keep a Copy for Reference
    [InlineData("Views/SpecialFoldersHelpDialog.cs")]
    [InlineData("Views/CredentialRequestPanel.cs")]  // every credential request
    public void TheFourWithAnExplanation_UseTheOneShape(string file) =>
        Assert.Contains("FormBuilders.DialogExplanation(", File.ReadAllText(Path.Combine(AppFolder, file)));
}
