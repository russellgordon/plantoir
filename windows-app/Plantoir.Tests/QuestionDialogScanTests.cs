using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The question dialogs' keys (#979, the Windows half of the mac's #973 and
/// #987), held by source scan because the WinUI app cannot be loaded here.
/// Apple's HIG, Alerts (revised 2024-02-02): "Note that you don't want to make
/// a Cancel button the default button", and "If you want to encourage people
/// to read an alert and not just automatically press Return to dismiss it,
/// avoid making any button the default button." The keys themselves are
/// pressed for real in <c>QuestionDialogKeysUiTests</c>.
/// </summary>
/// <remarks>
/// A question with no default is asked through
/// <c>DialogButtons.AskWithNoDefault</c>, which also puts the focus on the
/// cancelling button: WinUI otherwise gives the first focus to the go-ahead
/// button, and a focused button takes Enter (measured on the Windows VM).
/// So a bare <c>ContentDialogButton.None</c> is refused outside the helper.
/// </remarks>
public class QuestionDialogScanTests
{
    private static string AppFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static IEnumerable<string> Sources() =>
        Directory.EnumerateFiles(AppFolder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                           && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string Relative(string file) => Path.GetRelativePath(AppFolder, file).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>
    /// Every ContentDialog initialiser in a file, as text: <c>new ContentDialog { … }</c>
    /// (with or without <c>()</c>), and a target-typed <c>new() { … }</c> where the type
    /// is ContentDialog, as UpdatePrompts' <c>Plain</c> builds one (the #979 review).
    /// </summary>
    internal static IEnumerable<string> Initialisers(string text) =>
        Regex.Matches(text,
                @"(new\s+ContentDialog\s*(\(\s*\))?|ContentDialog\??\s+\w+\s*(\([^)]*\))?\s*(=>|=)\s*new\s*\(\s*\))\s*\{.*?\n\s*\}",
                RegexOptions.Singleline)
            .Select(match => match.Value);

    [Fact]
    public void TheScanSeesEveryWayADialogIsBuilt()
    {
        const string Built =
            "var first = new ContentDialog\n{\n    Title = \"One\",\n};\n" +
            "var second = new ContentDialog()\n{\n    Title = \"Two\",\n};\n" +
            "private static ContentDialog Plain(string title, string text) => new()\n{\n    Title = title,\n};\n" +
            "ContentDialog fourth = new()\n{\n    Title = \"Four\",\n};\n" +
            "var notADialog = new TextBlock\n{\n    Text = \"Five\",\n};\n";
        var found = Initialisers(Built).ToList();
        Assert.Equal(4, found.Count);
        Assert.Contains(found, dialog => dialog.Contains("Title = title"));
        Assert.DoesNotContain(found, dialog => dialog.Contains("Five"));
        // And on the real file the review named.
        string prompts = File.ReadAllText(Path.Combine(AppFolder, "Services", "UpdatePrompts.cs"));
        Assert.Contains(Initialisers(prompts), dialog => dialog.Contains("CloseButtonText = UpdateWording.OkButton"));
    }

    /// <summary>A Close button that cancels: titled Cancel, or by a wording key that names it so.</summary>
    private static readonly Regex CancellingClose =
        new(@"CloseButtonText\s*=\s*(""Cancel""|[\w.]*(CancelButton|KeepWorking|MenuCancelButton)\b)");

    [Fact]
    public void NoCancelIsTheDefault()
    {
        var offenders = new List<string>();
        foreach (string file in Sources())
            foreach (string dialog in Initialisers(File.ReadAllText(file)))
                if (CancellingClose.IsMatch(dialog) && Regex.IsMatch(dialog, @"DefaultButton\s*=\s*ContentDialogButton\.Close\b"))
                    offenders.Add($"{Relative(file)}: {Regex.Match(dialog, @"Title\s*=\s*[^\n]*").Value.Trim()}");
        Assert.True(offenders.Count == 0,
            "A Cancel is the default here. Ask through DialogButtons.AskWithNoDefault, or make the go-ahead the " +
            "default where nothing can be lost:\n" + string.Join("\n", offenders));
    }

    /// <summary>
    /// The two dialogs allowed to set no default themselves: each opens with
    /// the cursor in a field of its own, so its first focus is never a button
    /// (the wizard's Course code; Class Dates' typed route, whose box needs
    /// Enter for a new line).
    /// </summary>
    private static readonly HashSet<string> FocusAField = new(StringComparer.Ordinal)
    {
        "Views/NewCourseDialog.cs",
        "Views/SectionScheduleDialog.cs",
    };

    [Fact]
    public void NoDefaultIsSetOnlyThroughTheHelper()
    {
        var bare = new Regex(@"=\s*ContentDialogButton\.None\b");
        var offenders = Sources()
            .Where(file => Relative(file) != "Views/DialogButtons.cs" && !FocusAField.Contains(Relative(file)))
            .SelectMany(file => File.ReadAllLines(file)
                .Select((line, index) => (line, index))
                .Where(pair => bare.IsMatch(pair.line) && !pair.line.TrimStart().StartsWith("//"))
                .Select(pair => $"{Relative(file)}:{pair.index + 1}: {pair.line.Trim()}"))
            .ToList();
        Assert.True(offenders.Count == 0,
            "A question with no default button opens with the focus on its go-ahead button, which Enter then presses. " +
            "Use DialogButtons.AskWithNoDefault(dialog):\n" + string.Join("\n", offenders));
    }

    /// <summary>
    /// The questions that have no default, as the mac has them (documentation
    /// 12, "The question dialogs' keys (#979)"), counted per file so one that
    /// loses the helper fails here.
    /// </summary>
    private static readonly Dictionary<string, int> AskedWithNoDefault = new()
    {
        ["MainWindow.EditMenu.cs"] = 1,            // #949 S7c1: Delete the new website too? (Round 33: no default, Keep Website on Escape)
        ["MainWindow.xaml.cs"] = 2,                // the quit question; the synced folder
        ["Views/FactsQuestionDialog.cs"] = 1,      // every question with facts (#1000): both restore questions, Remove the downloaded assistant (D22), Stop Sharing (#824), and the quit question with two or more kinds of work under way (#992, ruling 207)
        ["Views/SidebarPane.xaml.cs"] = 2,         // #949 E3f: Remove Course's Obsidian question (#1092), the one a removal still asks since #1002; (Remove the scheduled deploy asks nothing since #949 S6b, Round 37 number 9); the no-Recycle-Bin question every delete of one file asks (TheTeacherChoseDeleteForGood: Delete Backup, All Backups with one chosen, Delete Archive; #899 W9d and W9e: the confirmations gone)
        ["Views/StartOfYearDialog.cs"] = 1,        // Get Ready's go-ahead (D39); its undo sheet went in #949 E10b
    };

    [Fact]
    public void EveryQuestionWithNoDefaultUsesTheHelper()
    {
        var found = Sources()
            .Select(file => (File: Relative(file),
                             Count: Regex.Matches(File.ReadAllText(file), @"DialogButtons\.AskWithNoDefault\(").Count))
            .Where(pair => pair.Count > 0 && pair.File != "Views/DialogButtons.cs")
            .ToDictionary(pair => pair.File, pair => pair.Count);
        var differences = found.Keys.Union(AskedWithNoDefault.Keys).OrderBy(file => file, StringComparer.Ordinal)
            .Where(file => found.GetValueOrDefault(file) != AskedWithNoDefault.GetValueOrDefault(file))
            .Select(file => $"{file}: expected {AskedWithNoDefault.GetValueOrDefault(file)}, found {found.GetValueOrDefault(file)}")
            .ToList();
        Assert.True(differences.Count == 0, "The questions with no default button changed:\n" + string.Join("\n", differences));
    }

    /// <summary>The questions asked with their facts as rows (#1000, #1002), counted per file.</summary>
    private static readonly Dictionary<string, int> AskedWithFacts = new()
    {
        ["MainWindow.xaml.cs"] = 1,                // the quit question with two or more kinds of work under way (#992, ruling 207)
        ["Views/AssistantSettingsPane.cs"] = 1,    // Remove the downloaded assistant
        ["Views/DeleteAnOldWebsiteDialog.cs"] = 1, // #723: an old website, deleted for good
        ["Views/DeployTokenRows.cs"] = 2,          // #1129: a new token and the class websites; Remove Token
        ["Views/OtherAssistantsSettingsPane.cs"] = 1,   // #903: Remove an assistant Plantoir set up
        ["Views/PlanShareBarView.cs"] = 1,         // #824: Stop Sharing, whose address is gone for good
        ["Views/SidebarPane.Reference.cs"] = 1,    // a reference course's name is taken: Keep Both, Stop or Replace (#1002), for all three doors
        ["Views/SidebarPane.xaml.cs"] = 2,         // Restore from Backup, one section and the whole course
    };

    /// <summary>One dialog draws every question's facts: nothing else in the app draws a row, and each question that has facts is made by it.</summary>
    [Fact]
    public void EveryQuestionWithFactsIsMadeByTheOneDialog()
    {
        var found = new Dictionary<string, int>();
        foreach (string file in Sources())
        {
            string text = File.ReadAllText(file);
            if (Relative(file) == "Views/FactsQuestionDialog.cs") continue;
            // A tip has a Spoken of its own (WindowTips.cs, "tip.Spoken"): that is a tip's name for Narrator, not a row of a question.
            Assert.False(Regex.IsMatch(text, @"FactsQuestionRow|\.DrawnLabel\b|(?<!\btip)\.Spoken\b"), Relative(file) + " draws a question's facts itself");
            int count = Regex.Matches(text, @"FactsQuestionDialog\.Make\(").Count;
            if (count > 0) found[Relative(file)] = count;
        }
        Assert.Equal(AskedWithFacts.OrderBy(pair => pair.Key, StringComparer.Ordinal), found.OrderBy(pair => pair.Key, StringComparer.Ordinal));
        string dialog = File.ReadAllText(Path.Combine(AppFolder, "Views", "FactsQuestionDialog.cs"));
        Assert.Contains("DialogButtons.AskWithNoDefault(dialog);", dialog);
        Assert.DoesNotContain("Critical", dialog);   // nothing red
        Assert.DoesNotContain("DefaultButton", dialog);
        // At Windows' larger text sizes a long label wraps, so the values keep their room.
        Assert.Matches(@"TextWrapping = TextWrapping\.Wrap,\s*MaxWidth = WidestLabel,", dialog);
    }

    private static string Helper() => File.ReadAllText(Path.Combine(AppFolder, "Views", "DialogButtons.cs")).Replace("\r\n", "\n");

    private static string Method(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"not found: {signature}");
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    /// <summary>
    /// A question with no default has its first focus sent to Close as it is
    /// given, never moved afterwards: a focus call of the helper's own in
    /// Opened could be taken for the first focus and leave WinUI's to land on
    /// a go-ahead (#1002 f; R43-83: there may be two).
    /// </summary>
    [Fact]
    public void TheFirstFocusIsSentToCancelBeforeItLands()
    {
        string helper = Helper();
        Assert.Contains("dialog.DefaultButton = ContentDialogButton.None;", Method(helper, "public static void AskWithNoDefault("));
        Assert.DoesNotContain(".Opened +=", helper);
        string show = Method(helper, "public static async Task<ContentDialogResult> ShowAsync(");
        Assert.DoesNotContain(".Focus(", show);
        Assert.DoesNotContain("Focus", Method(helper, "public static void AskWithNoDefault("));
        // The helper's one place that focuses is for a step after work, never a question's first focus (#886).
        Assert.Equal(Regex.Matches(Method(helper, "private static void FocusInItsWindow("), @"\.Focus\(").Count,
                     Regex.Matches(helper, @"\.Focus\(").Count);
        Assert.Contains("comesFromInsideTheDialog: IsInside(dialog, args.OldFocusedElement)", show);
        Assert.Contains("madeByThePersonsPointer: args.FocusState == FocusState.Pointer", show);
        Assert.Contains("Named(dialog, \"CloseButton\")", show);
        // A move WinUI will not redirect is stopped, not let through.
        Assert.Contains("if (close is null || !args.TrySetNewFocusedElement(close)) args.TryCancel();", show);
        // Three things end the watch: the rule's no, a focus that has landed in this dialog, the end of the show.
        Assert.Equal(3, Regex.Matches(show, @"(?<!void )StopListening\(\);").Count);
        Assert.Matches(@"if \(!DialogFirstFocus\.GoesToTheCancellingButton\([^;]*\)\)\s*\{\s*StopListening\(\);\s*return;", show);
        Assert.Contains("if (IsInside(dialog, args.NewFocusedElement)) StopListening();", show);
    }

    /// <summary>
    /// The event is the app's: joined only for the length of one show and left
    /// in its finally, so a question that could not be shown (another dialog
    /// up) leaves nothing that would move the focus in the next dialog; and
    /// only a focus inside this very dialog is moved, so Rename still opens in
    /// its name box.
    /// </summary>
    [Fact]
    public void TheHelperListensToTheAppWideFocusEventOnlyWhileItsDialogIsShown()
    {
        string helper = Helper();
        Assert.Equal(2, Regex.Matches(helper, @"FocusManager\.\w+ \+=").Count);
        Assert.DoesNotContain("FocusManager", Method(helper, "public static void AskWithNoDefault("));
        string show = Method(helper, "public static async Task<ContentDialogResult> ShowAsync(");
        Assert.Matches(@"FocusManager\.GettingFocus \+= SendTheFirstFocusToClose;\s*FocusManager\.GotFocus \+= TheFocusHasLanded;\s*try\s*\{\s*return await dialog\.ShowAsync\(\);\s*\}\s*" +
                       @"finally\s*\{\s*StopListening\(\);\s*\}", show);
        Assert.Matches(@"void StopListening\(\)\s*\{\s*FocusManager\.GettingFocus -= SendTheFirstFocusToClose;\s*FocusManager\.GotFocus -= TheFocusHasLanded;\s*\}", show);
        Assert.Contains("if (!IsInside(dialog, args.NewFocusedElement)) return;", show);
        Assert.Contains("ReferenceEquals(step, dialog)", Method(helper, "private static bool IsInside("));
    }

    /// <summary>
    /// Marking a question does nothing until it is shown through the helper:
    /// the first show after each one is <c>DialogButtons.ShowAsync</c>, or the
    /// sidebar's own helper, which is that.
    /// </summary>
    [Fact]
    public void EveryQuestionWithNoDefaultIsShownThroughTheHelper()
    {
        const string Asked = @"DialogButtons\.AskWithNoDefault\(|FactsQuestionDialog\.Make\(";
        const string Shown = @"DialogButtons\.ShowAsync\(|\bShowDialogSafelyAsync\(|\bshow\(dialog\)|\w+\.ShowAsync\(";
        int questions = 0;
        foreach (string file in Sources())
        {
            if (Relative(file) is "Views/DialogButtons.cs" or "Views/FactsQuestionDialog.cs") continue;
            string text = File.ReadAllText(file);
            foreach (Match asked in Regex.Matches(text, Asked))
            {
                questions++;
                var shown = new Regex(Shown).Match(text, asked.Index);
                Assert.True(shown.Success && !(shown.Value.EndsWith(".ShowAsync(") && shown.Value != "DialogButtons.ShowAsync("),
                    $"{Relative(file)}: a question with no default is shown by \"{shown.Value}\", so its go-ahead takes the first focus");
            }
        }
        Assert.Equal(AskedWithNoDefault.Values.Sum() - 1 + AskedWithFacts.Values.Sum(), questions);   // -1: FactsQuestionDialog's own
        string sidebar = File.ReadAllText(Path.Combine(AppFolder, "Views", "SidebarPane.xaml.cs")).Replace("\r\n", "\n");
        Assert.Contains("return await DialogButtons.ShowAsync(dialog);", Method(sidebar, "private async Task<ContentDialogResult?> ShowDialogSafelyAsync("));
        Assert.Contains("StartOfYearDialog.OfferAsync(folder, course, section, ShowDialogSafelyAsync,", sidebar);
    }

    // ---- A message that reports a problem has no symbol (rulings 219.4 and 221.3) ----

    /// <summary>Anything that draws a symbol or a picture; <c>FactsQuestionDialog.Make</c> draws Plantoir's icon beside a question.</summary>
    private static readonly Regex ASign = new(
        @"\b(FontIcon|SymbolIcon|ImageIcon|BitmapIcon|PathIcon|IconSourceElement|InfoBar|PlanShareNoticeView)\b|\bGlyphs\.|\bnew\s+Image\b|\bFactsQuestionDialog\.Make\b");

    private static string AppSource(string file) => File.ReadAllText(Path.Combine(AppFolder, file)).Replace("\r\n", "\n");

    /// <summary>From a signature to the end of what it opens: a method, an expression, a class inside a class.</summary>
    private static string Drawn(string file, string signature)
    {
        string source = AppSource(file);
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{file} has no \"{signature}\"");
        return source[start..source.IndexOf("\n    }", start, StringComparison.Ordinal)];
    }

    /// <summary>What draws each message of the contract's <c>problemMessages.messages</c> here.</summary>
    private static readonly Dictionary<string, (string File, string Signature)> DrawnBy = new()
    {
        ["quitWhileWorkIsUnderWay"] = ("MainWindow.xaml.cs", "private async void AskBeforeQuittingThroughWork("),
        ["quitWhileAPasswordIsChanging"] = ("MainWindow.xaml.cs", "private async void AskBeforeQuittingThroughWork("),
        ["deleteTheNewWebsiteToo"] = ("MainWindow.EditMenu.cs", "private sealed class AskAboutTheNewWebsiteHere("),
        ["newWebsiteWasNotDeleted"] = ("MainWindow.EditMenu.cs", "private sealed class AskAboutTheNewWebsiteHere("),
        ["closeObsidianBeforeUndoOrRedo"] = ("MainWindow.EditMenu.cs", "private async Task<UndoObsidianAnswer> AskToCloseObsidian("),
        ["undoOrRedoCouldNotGoAhead"] = ("MainWindow.EditMenu.cs", "private async Task SayWhyNothingMoved("),
        ["updateWaitsForWork"] = ("Services/UpdatePrompts.cs", "private static ContentDialog Plain("),
        ["updateNeedsAnAdministrator"] = ("Services/UpdatePrompts.cs", "private static ContentDialog Plain("),
        ["sendAReport"] = ("MainWindow.xaml.cs", "private async Task ShowReportDialogs("),
        ["reportIsSaved"] = ("MainWindow.xaml.cs", "private async Task ShowReportDialogs("),
        ["nothingToReportYet"] = ("MainWindow.xaml.cs", "private Task SayThereIsNothingToReport("),
        ["reportCouldNotBeSaved"] = ("MainWindow.xaml.cs", "private async Task ShowReportDialogs("),
        ["anotherChangeReachedAPage"] = ("Views/AnotherProgramChangedAPageDialog.cs", "internal static ContentDialog Make("),
        ["anotherProgramsVersionWasKept"] = ("Views/AnotherProgramChangedAPageDialog.cs", "internal static ContentDialog Make("),
        ["keptPageIsGone"] = ("Views/SectionDetailView.xaml.cs", "ShowAlertAsync(TodaysClassOnTheFrontPage.AlertDescription alert)"),
        ["backupsCloseToTheirLimit"] = ("Views/SidebarPane.xaml.cs", "internal async Task<bool> ShowTheBackupSpaceAlert("),
        ["closeObsidianAndRemoveCourse"] = ("Views/SidebarPane.xaml.cs", "private async Task Remove(Course course, int? sectionNumber)"),
        ["deployAfterAnUndo"] = ("MainWindow.EditMenu.cs", "private sealed class OfferToDeployHere("),
        ["deleteABackupForGood"] = ("Views/SidebarPane.xaml.cs", "private async Task<bool> TheTeacherChoseDeleteForGood("),
        ["deleteAnArchiveForGood"] = ("Views/SidebarPane.xaml.cs", "private async Task<bool> TheTeacherChoseDeleteForGood("),
        ["backUpFailed"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["courseWasRestored"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["sectionWasRestored"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["sectionCameBackFromArchived"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["courseOrSectionNotRestored"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["restoreDidNotFinish"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["folderInTheWayOfARestore"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["backupCouldNotBeOpened"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["backupsNotDeleted"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["archiveNotDeleted"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["couldNotRestore"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["couldNotRemove"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["scheduledDeployNotChanged"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["claudeDidNotOpen"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["codexDidNotOpen"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["copilotDidNotOpen"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["reviseWithCannotStart"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["couldNotRename"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),   // with Try Again it is drawn by AskToTryAgain, as earlierRestoreNotTidied is (#1031, rulings 227.6 and 227.7)
        ["referenceGroupsNotChanged"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
        ["closeObsidianAndRename"] = ("Views/SidebarPane.xaml.cs", "private async Task<CourseRenameStopped?> RenameTheCourse("),
        ["renameChangedAScheduledDeploy"] = ("Views/SidebarPane.xaml.cs", "private async Task<CourseRenameStopped?> RenameTheCourse("),
        ["folderCouldNotBeOpened"] = ("MainWindow.Menus.cs", "private async Task OpenRecentChosen("),   // Open Recent; a folder outside the home folder is the mac's alone
        ["coursePagesAreLocked"] = ("Views/SidebarPane.Reference.cs", "private async Task OpenReferenceInObsidian("),
        ["obsidianAddOnsOffer"] = ("Views/ObsidianWorld.cs", "AskOfferAsync(ObsidianAddOnsRequest request)"),
        ["reopenObsidian"] = ("Views/ObsidianWorld.cs", "AskReopenAsync(ObsidianAddOnsRequest request)"),
        ["closeObsidianToOpen"] = ("Views/ObsidianWorld.cs", "AskClosingAsync(ObsidianClosingRequest request)"),
        ["couldNotOpenInObsidian"] = ("Views/ObsidianWorld.cs", "ShowCouldNotOpenAsync(ObsidianClosingRequest request)"),
        ["settingNotChanged"] = ("Views/SettingPutBackAlert.cs", "internal static async Task<SettingPutBackAnswer> AskAsync("),
        ["earlierRestoreNotTidied"] = ("Views/SidebarPane.xaml.cs", "private async Task<bool> AskToTryAgain("),
        ["materialsCouldNotBeCopied"] = ("Views/SidebarPane.xaml.cs", "private async Task<bool> AskToTryAgain("),
        ["materialsCouldNotBePutBack"] = ("Views/SidebarPane.xaml.cs", "private async Task<bool> AskToTryAgain("),
        ["todaysClassQuestion"] = ("Views/SectionDetailView.xaml.cs", "private async Task<bool> OfferTodaysClassAsync("),
        ["frontPageNotChanged"] = ("Views/SectionDetailView.xaml.cs", "ShowAlertAsync(TodaysClassOnTheFrontPage.AlertDescription alert)"),
        ["anotherChangeReachedTheFrontPage"] = ("Views/SectionDetailView.xaml.cs", "ShowAlertAsync(TodaysClassOnTheFrontPage.AlertDescription alert)"),
        ["previewDidNotAppear"] = ("Views/SectionDetailView.xaml.cs", "private async Task<bool> ShowThePreviewDidNotAppearAsync("),
        ["cannotPreviewYet"] = ("Views/SectionDetailView.xaml.cs", "private async Task<bool> RefusedWhileThisSectionDeploys("),
        ["cannotDeployYet"] = ("Views/SectionDetailView.xaml.cs", "private async Task<string?> DeployAsync("),
        ["whatARepairDid"] = ("Views/FolderProblemsDialog.cs", "public static ContentDialog RepairOutcome("),
        ["deployedFolderNotOpened"] = ("Services/DeployedFolderOpening.cs", "private static async Task CouldNotOpen("),
        ["circuitNotSaved"] = ("Views/SectionDetailView.Circuits.cs", "private async Task SayTheCircuitWasNotSavedAsync("),
        ["fixWithDidNotOpen"] = ("Views/SectionDetailView.xaml.cs", "private async Task FixWithAsync("),
        ["fixWithCannotStart"] = ("Views/SectionDetailView.xaml.cs", "private async Task FixWithAsync("),
        ["planAssistantDidNotOpen"] = ("Views/PlanningTabView.cs", "private async Task Say("),
        ["planAssistantCannotStart"] = ("Views/PlanningTabView.cs", "private async Task Say("),
        ["planPageNotOpenedInBrowser"] = ("Views/PlanningTabView.cs", "private async Task Say("),
        ["shareCouldNotStart"] = ("Views/PlanShareBarView.cs", "private async Task SayTheCourseIsBusy("),
        ["courseSettingsNotSaved"] = ("Views/CourseSettingsView.xaml.cs", "private void SayTheSettingsCouldNotBeSaved("),
        ["stopADeployOrShare"] = ("Views/TaskProgressView.xaml.cs", "AskBeforeStoppingAsync(StopQuestionAsking asking"),
        ["backupStoppedAChange"] = ("Views/SectionVerbDialog.cs", "private void ShowThatTheBackupStopped("),   // Get Ready and the links checklist say it in their own dialogs (AStepThatReportsAProblemHasNoSymbol)
        ["frontPageStillShows"] = ("Views/FrontPageStillShowsDialog.cs", "internal static ContentDialog Make("),   // at Deploy, which waits; the Section menu's dialog says it itself (AStepThatReportsAProblemHasNoSymbol)
        ["commandNeedsTheFolder"] = ("Views/FolderAwayDialog.cs", "internal static ContentDialog Make("),   // the Section menu's open dialog says it as a step (AStepThatReportsAProblemHasNoSymbol)
        ["replaceStoppedByAFullDisk"] = ("Views/SidebarPane.xaml.cs", "private async Task ShowError("),
    };

    /// <summary>The table's rows are the mac's alerts; Windows has no dialog of its own for these.</summary>
    private static readonly Dictionary<string, string> NoDialogHere = new()
    {
        ["sectionNotAdded"] = "Add Section says it in its own dialog, in words alone",
        ["classDatesSavedAndAnEarlierFileKept"] = "Class Dates says it in its own dialog, which stays open, in words alone",
        ["changeNotSaved"] = "the dialog the change was asked from says it itself (AStepThatReportsAProblemHasNoSymbol)",
        ["changeOnlyPartlyMade"] = "the dialog the change was asked from says it itself (AStepThatReportsAProblemHasNoSymbol)",
        ["anotherChangeIsStillBeingMade"] = "the dialog the change was asked from says it itself (AStepThatReportsAProblemHasNoSymbol)",
        ["sectionNotRolledOver"] = "Roll Over's own dialog says it (AStepThatReportsAProblemHasNoSymbol)",
        ["unitWordNotRenamed"] = "Rename of the unit word says it in its own dialog, and a full disk, a page in use or a backup that could not be made in a message of its own (AStepThatReportsAProblemHasNoSymbol)",
    };

    /// <summary>
    /// The one exception: with two or more kinds of work under way the quit
    /// question lists them as a question with facts (#992, ruling 207), and
    /// every such question keeps Plantoir's icon. It asks and reports no problem.
    /// </summary>
    private static readonly HashSet<string> TheQuitQuestion = new(StringComparer.Ordinal) { "quitWhileWorkIsUnderWay", "quitWhileAPasswordIsChanging" };

    /// <summary>
    /// A row for each message, placed or given its reason, and none but the
    /// quit question drawn with a symbol or a picture, critical or not. A
    /// dialog of Windows' own needs no row.
    /// </summary>
    [Fact]
    public void NoMessageOfTheContractsTableHasASymbol()
    {
        var table = ContractLoader.LoadJson("shared-rules.json")["problemMessages"]!;
        Assert.StartsWith("No icon and no symbol in any of these dialogs, critical or not", table["onWindows"]!.ToString());
        var ids = table["messages"]!.AsArray().Select(row => row!["id"]!.ToString()).ToList();
        Assert.Equal(ids.OrderBy(id => id, StringComparer.Ordinal),
                     DrawnBy.Keys.Concat(NoDialogHere.Keys).OrderBy(id => id, StringComparer.Ordinal));
        foreach (string id in ids)
        {
            if (!DrawnBy.TryGetValue(id, out var place)) continue;
            string drawn = Drawn(place.File, place.Signature);
            if (TheQuitQuestion.Contains(id))
            {
                Assert.Single(Regex.Matches(drawn, @"\bFactsQuestionDialog\.Make\b"));
                drawn = drawn.Replace("FactsQuestionDialog.Make(", "");
            }
            Assert.True(drawn.Contains("ContentDialog"), $"{id}: {place.Signature} makes no dialog");
            Assert.False(ASign.IsMatch(drawn), $"{id}: {place.File} draws \"{ASign.Match(drawn).Value}\" in {place.Signature}");
        }
    }

    /// <summary>A Replace the disk had no room for says so in place of the finished import, never before it (<c>whenTheDiskFills.withReplace</c>, ruling 221.11).</summary>
    [Fact]
    public void AReplaceStoppedByAFullDiskNeverShowsTheFinishedImport()
    {
        string source = AppSource("Views/SidebarPane.Reference.cs");
        int asked = source.IndexOf("if (outcomes.FirstOrDefault(outcome => outcome.TheDiskFilledForAReplace) is not { } full) break;", StringComparison.Ordinal);
        int finished = source.IndexOf("Title = ReferenceImport.DoneTitle,", StringComparison.Ordinal);
        Assert.True(asked >= 0 && finished > asked, "the full disk is not asked about before the finished import");
        string between = source[asked..finished];
        int said = between.IndexOf("await ShowError(ReferenceImport.DiskIsFullTitle(full.Course), ReferenceImport.DiskIsFullMessage(full.Course));", StringComparison.Ordinal);
        Assert.True(said >= 0, "its message is not shown");
        // What follows the message goes round again: the finished import is past the end of the loop.
        Assert.Matches(new Regex(@"DiskIsFullMessage\(full\.Course\)\);\s+if \(closing\.IsCancellationRequested \|\| TheFolderMovedUnderThisConfirmation\(askedIn\)\) return;\s+Validate\(\);\s+\}\s+// The done screen"), between);
    }

    /// <summary>
    /// The Rename dialog for the word for a unit says its facts in rows that
    /// follow the box, and in no paragraph (ruling 225.1): the only lines of
    /// their own are an interrupted rename's and, under what failed with its
    /// circle (ruling 282.2), what a rename under way is doing. What is typed
    /// changes the rows where they stand. Nothing moves as she types: the dialog has one width,
    /// and the refusal has its room whether or not it is said.
    /// </summary>
    [Fact]
    public void TheRenameDialogForTheWordForAUnitSaysItsFactsInRows()
    {
        string rename = Drawn("Views/CourseSettingsView.xaml.cs", "private async Task OpenRenameUnitWordDialog()").Replace("\r\n", "\n");
        int made = rename.IndexOf("var body = new StackPanel", StringComparison.Ordinal);
        int shown = rename.IndexOf("var dialog = new ContentDialog", StringComparison.Ordinal);
        Assert.True(made >= 0 && shown > made, "the dialog is not made as it was");
        string body = rename[made..shown];
        Assert.Equal(2, Regex.Matches(body, "new TextBlock").Count);
        Assert.Contains("var interrupted = new TextBlock", body);
        Assert.Contains("UnitWordRenameWording.InterruptedRename(", body);
        // Not there until Rename is pressed, so it moves nothing as she types.
        Assert.Contains("var whatItIsDoing = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };", body);
        Assert.Contains("StatusColour.SayWhyItWaits(whatItIsDoing, UnitWordRenameWording.LookingOver);", body);
        Assert.Matches(@"body\.Children\.Add\(entry\);\s*body\.Children\.Add\(planRows\);\s*body\.Children\.Add\(StatusColour\.WithItsMark\(problem\)\);", body);
        Assert.True(body.IndexOf("body.Children.Add(whatItIsDoing);", StringComparison.Ordinal) > body.IndexOf("body.Children.Add(StatusColour.WithItsMark(problem));", StringComparison.Ordinal),
                    "what a rename is doing is not said under what failed");
        Assert.Contains("FactsQuestionDialog.SayAgain(planRows, UnitWordRenameWording.Rows(survey, oldWord, field.Text));", Between(rename, "void Recheck()", "field.TextChanged += (_, _) => Recheck();"));
        Assert.Contains("dialog.Resources[\"ContentDialogMinWidth\"] = FactsQuestionDialog.Width;", rename);
        Assert.Contains("dialog.Resources[\"ContentDialogMaxWidth\"] = FactsQuestionDialog.Width;", rename);
        Assert.Contains("entry.RowDefinitions[2].MinHeight = interruptedTarget is null ? 20 : 36;", rename);
    }

    private static string Between(string source, string start, string end)
    {
        int from = source.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, $"not found: {start}");
        int to = source.IndexOf(end, from, StringComparison.Ordinal);
        Assert.True(to >= 0, $"not found after it: {end}");
        return source[from..to];
    }

    /// <summary>
    /// The word for a unit that a full disk or a page in use stopped (#1182):
    /// the message, and the Rename dialog after Cancel, each wait their turn
    /// for the window's one place, so neither is refused and lost; the dialog
    /// is made once, before the loop, so the word typed is still in it; and a
    /// refusal with only a line is said in it before it comes back.
    /// Rename… is greyed from its press until all that is done, so a second
    /// press never waits in the same line.
    /// </summary>
    [Fact]
    public void TheRenameDialogAndItsMessageEachWaitTheirTurn()
    {
        string rename = Drawn("Views/CourseSettingsView.xaml.cs", "private async Task OpenRenameUnitWordDialog()").Replace("\r\n", "\n");
        Assert.DoesNotContain(".ShowAsync(", rename);
        Assert.Contains("DialogGate.ShowInTurnAsync(() => next, () => _window.IsClosed ? null : _window.Content?.XamlRoot, () => !_window.IsClosed);", rename);
        Assert.Contains("await ShowInTurn(message);", rename);
        string settings = AppSource("Views/CourseSettingsView.xaml.cs");
        Assert.Contains("_renameUnitWordButton.IsEnabled = waits is null && !_renamingUnitWord && !TheFolderIsAway;", settings);
        Assert.Single(Regex.Matches(settings, @"(?<!Task )OpenRenameUnitWordDialog\(\)"));
        Assert.Matches(@"if \(_renamingUnitWord\) return;\s*_renamingUnitWord = true;\s*RefreshUnitWordButton\(\);\s*try \{ await OpenRenameUnitWordDialog\(\); \}\s*finally\s*\{\s*_renamingUnitWord = false;\s*RefreshUnitWordButton\(\);",
                       Drawn("Views/CourseSettingsView.xaml.cs", "private async Task RenameTheUnitWord()"));
        int loop = rename.IndexOf("        while (true)\n", StringComparison.Ordinal);
        Assert.True(loop >= 0, "the Rename dialog does not come back");
        Assert.Contains("var dialog = new ContentDialog", rename[..loop]);
        Assert.DoesNotContain("new ContentDialog", rename[loop..]);
        Assert.Contains("await ShowInTurn(dialog);", rename[loop..]);
        Assert.Contains("if (ended.Line is { } line) Say(line);\n                comesBack = !ended.Renamed;\n                message.Hide();", rename);
    }

    /// <summary>
    /// After that message the import is there again as the teacher left it
    /// (ruling 223.18): the same sheet, made once before the loop, while what
    /// the disk holds is read again at each press, and a zip it came from is
    /// still opened.
    /// </summary>
    [Fact]
    public void AfterAFullDiskTheSameImportIsThereAgain()
    {
        string source = AppSource("Views/SidebarPane.Reference.cs").Replace("\r\n", "\n");
        int start = source.IndexOf("    private async Task ImportFrom(string chosen,", StringComparison.Ordinal);
        Assert.True(start >= 0, "ImportFrom is gone");
        string import = source[start..];
        int loop = import.IndexOf("        while (true)\n        {\n            ReferenceReplacer.Answer? answer;\n", StringComparison.Ordinal);
        int end = import.IndexOf("        // The done screen", StringComparison.Ordinal);
        Assert.True(loop >= 0 && end > loop, "the import does not go round again");
        string before = import[..loop], round = import[loop..end];
        // The ticks and the years are the sheet's own, so the sheet is made once.
        foreach (string once in new[] { "var importDialog = new ContentDialog", "rows.Add((tick, year, trouble, course));", "importDialog.Content = new ScrollViewer { Content = body };" })
        {
            Assert.Contains(once, before);
            Assert.DoesNotContain(once, round);
        }
        Assert.DoesNotContain(".IsChecked = ", round);
        Assert.DoesNotContain(".SelectedIndex = ", round);
        // Read again for each press, with the question about the name.
        foreach (string again in new[] { "await ShowDialogSafelyAsync(importDialog)", "answer = await AskAboutTheTakenName(question);",
                                         "var existingCodes = ReferenceReplacer.FolderNamesOnDisk(coursesDirectory);", "var shelf = await ShelfAtThePress(coursesDirectory);" })
        {
            Assert.Contains(again, round);
        }
        // The opened zip goes when the import ends: here only when the window is closing.
        Assert.Single(Regex.Matches(import, @"ReferenceZipSource\.Remove\("));
        Assert.Contains("if (closing.IsCancellationRequested) ReferenceZipSource.Remove(openedZip);", round);
    }

    /// <summary>The steps of a longer dialog that report a problem: the title is the dialog's own, and nothing is drawn before a sentence.</summary>
    [Theory]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowThatItStopped(", "_dialog.Title = AssistWording.RollOverStoppedTitle(")]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowThatTheBackupStopped(", "_dialog.Title = stopped.Title;")]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowThatTheSaveStopped(", "_dialog.Title = stopped.Title;")]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowThatTheFrontPageIsBehind(", "_dialog.Title = behind.Title;")]
    [InlineData("Views/FrontPageStillShowsDialog.cs", "internal static ContentDialog Make(", "Title = behind.Title,")]
    [InlineData("Views/LinksChecklistDialog.cs", "private void ShowThatTheSaveStopped(", "_dialog.Title = stopped.Title;")]
    [InlineData("Views/StartOfYearDialog.cs", "private static void ShowThatTheSaveStopped(", "dialog.Title = stopped.Title;")]
    [InlineData("Views/LinksChecklistDialog.cs", "private void ShowThatTheBackupStopped(", "_dialog.Title = stopped.Title;")]
    [InlineData("Views/StartOfYearDialog.cs", "private static void ShowThatTheBackupStopped(", "dialog.Title = stopped.Title;")]
    [InlineData("Views/StartOfYearDialog.cs", "private static void ShowThatTheFrontPageIsBehind(", "dialog.Title = behind.Title;")]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowThatItIsLeftPartWay(", "ChangeLeftPartWayDialog.SetTheButtons(_dialog, left);")]
    [InlineData("Views/LinksChecklistDialog.cs", "private void ShowThatItIsLeftPartWay(", "ChangeLeftPartWayDialog.SetTheButtons(_dialog, left);")]
    [InlineData("Views/LinksChecklistDialog.cs", "private void ShowWhatAnotherProgramChanged(", "AnotherProgramChangedAPageDialog.SetTheButtons(_dialog, kept);")]
    [InlineData("Views/StartOfYearDialog.cs", "private static void ShowThatItIsLeftPartWay(", "ChangeLeftPartWayDialog.SetTheButtons(dialog, left);")]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowThatTheFolderIsAway(", "FolderAwayDialog.SetTheButtons(_dialog, away);")]
    [InlineData("Views/LinksChecklistDialog.cs", "private void ShowThatTheFolderIsAway(", "FolderAwayDialog.SetTheButtons(_dialog, away);")]
    [InlineData("Views/StartOfYearDialog.cs", "private static void ShowThatTheFolderIsAway(", "FolderAwayDialog.SetTheButtons(dialog, away);")]
    [InlineData("Views/FolderAwayDialog.cs", "internal static StackPanel Body(", "Text = away.Paragraphs[index]")]
    [InlineData("Views/ChangeLeftPartWayDialog.cs", "internal static StackPanel Body(", "dialog.Title = left.Title;")]
    [InlineData("Views/SectionVerbDialog.cs", "private void ShowWhatAnotherProgramChanged(", "AnotherProgramChangedAPageDialog.SetTheButtons(_dialog, told);")]
    [InlineData("Views/StartOfYearDialog.cs", "private static void ShowWhatAnotherProgramChanged(", "AnotherProgramChangedAPageDialog.SetTheButtons(dialog, kept);")]
    [InlineData("Views/AnotherProgramChangedAPageDialog.cs", "internal static StackPanel Body(", "FactsQuestionDialog.Body(said.AsQuestion, identifier, reportsAProblem: true)")]
    [InlineData("Views/CourseSettingsView.xaml.cs", "private static TextBlock ShowThatNothingWasRenamed(", "dialog.Title = stopped.Title;")]
    [InlineData("Views/HideStoppedAtDeployDialog.cs", "internal static ContentDialog Make(", "Title = stopped.Title,")]
    [InlineData("Views/PlanShareDialog.cs", "private void MakeNotice(", "Paragraph(notice.Title, identifier, isStrong: true)")]
    [InlineData("Views/CourseSettingsView.Connections.cs", "private async Task ChangeTheConnections(", "Title = said.Title,")]
    [InlineData("Views/CourseSettingsView.LeftPartWay.cs", "private async Task<SaveThatStopped?> SayTheChangeLeftPartWay(", "ChangeLeftPartWayDialog.SetTheButtons(dialog, left);")]
    public void AStepThatReportsAProblemHasNoSymbol(string file, string signature, string title)
    {
        string drawn = Drawn(file, signature);
        Assert.Contains(title, drawn);
        Assert.False(ASign.IsMatch(drawn), $"{file} draws \"{ASign.Match(drawn).Value}\" in {signature}");
        Assert.Equal(Regex.Matches(drawn, @"FactsQuestionDialog\.Body\(").Count, Regex.Matches(drawn, "reportsAProblem: true").Count);
    }

    /// <summary>
    /// The one drawing of a question's facts serves both: a question keeps
    /// Plantoir's icon beside its sentence, a problem has none.
    /// </summary>
    [Fact]
    public void AQuestionKeepsItsPictureAndAProblemHasNone()
    {
        const string Facts = "Views/FactsQuestionDialog.cs";
        Assert.Contains("Body(question, identifier, reportsAProblem: false)", Drawn(Facts, "public static ContentDialog Make("));
        Assert.Contains("reportsAProblem ? Words(question.Message, identifier) : BesideThePicture(question.Message, identifier)", Drawn(Facts, "internal static StackPanel Body("));
        Assert.Contains("ms-appx:///Assets/PlantoirIcon.png", Drawn(Facts, "private static Grid BesideThePicture("));
        Assert.DoesNotMatch(ASign, Drawn(Facts, "private static TextBlock Words("));
        Assert.Contains("reportsAProblem: false", Drawn("Views/PlanShareDialog.cs", "private void PutTheQuestion("));
        Assert.Equal(14, Sources().Sum(file => Regex.Matches(File.ReadAllText(file), "reportsAProblem: true").Count));
    }

    /// <summary>The planning bar's banner is not a dialog, and keeps its sign.</summary>
    [Fact]
    public void ThePlanningBarsBannerKeepsItsSign()
    {
        Assert.Contains("PlanShareNoticeView.Make(notice, \"planShareNotice\"", AppSource("Views/PlanShareBarView.cs"));
        string banner = Drawn("Views/PlanShareDialog.cs", "public static InfoBar Make(PlanShareNotice notice");
        Assert.Contains("Severity = notice.IsCaution ? InfoBarSeverity.Warning : InfoBarSeverity.Informational", banner);
        Assert.DoesNotContain("IsIconVisible", banner);
    }

    /// <summary>
    /// Every symbol and picture drawn in a dialog's own file, counted, so a
    /// new one arrives having been looked at: it is never before a sentence
    /// that reports a problem. The outcome line of a run that has ended is not
    /// such a message.
    /// </summary>
    private static readonly Dictionary<string, int> SignsInDialogs = new()
    {
        ["Views/AboutDialog.cs"] = 1,           // Plantoir's icon, over its name
        ["Views/FactsQuestionDialog.cs"] = 1,   // the picture beside a question
        ["Views/PlanShareDialog.cs"] = 3,       // the outcome line's tick, and its red mark (MakeEnded); the planning bar's banner
    };

    [Fact]
    public void EverySignInADialogIsCounted()
    {
        // RefusedEntry.Mark makes the red mark, so a dialog that calls it draws a sign too.
        var drawn = new Regex(@"\bnew\s+(FontIcon|SymbolIcon|ImageIcon|BitmapIcon|PathIcon|IconSourceElement|InfoBar|Image)\b|\bRefusedEntry\.Mark\(");
        var found = Sources()
            .Where(file => Path.GetFileName(file).EndsWith("Dialog.cs", StringComparison.Ordinal))
            .Select(file => (File: Relative(file), Count: drawn.Matches(File.ReadAllText(file)).Count))
            .Where(pair => pair.Count > 0)
            .OrderBy(pair => pair.File, StringComparer.Ordinal)
            .Select(pair => $"{pair.File}: {pair.Count}");
        Assert.Equal(SignsInDialogs.Select(pair => $"{pair.Key}: {pair.Value}"), found);
    }

    /// <summary>The filled red circle with a cross is gone from the app, and the folder picker's message has no icon of Windows' own.</summary>
    [Fact]
    public void TheRedSignAndTheMessageBoxsIconAreGone()
    {
        foreach (string file in Sources())
            Assert.False(Regex.IsMatch(File.ReadAllText(file), @"\\uEB90|\uEB90|\bGlyphs\.Problem\b", RegexOptions.IgnoreCase), Relative(file) + " has the red sign");
        string picker = AppSource("Services/DeployFolderPicker.cs");
        Assert.Contains("MessageBox(window, problem, title.ToString(), OkAndNoIcon);", picker);
        Assert.Contains("private const uint OkAndNoIcon = 0x0;", picker);
    }

    // ---- The New Course wizard (the mac's NewCourseWizardView rules) ----

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]    // the code list is drawn: Enter chooses there (the #987 review)
    [InlineData(false, false, false)]  // D32: only once the form is complete
    [InlineData(false, true, false)]
    public void CreateCourseIsTheDefaultOnceTheFormIsCompleteAndNoListIsDrawn(bool complete, bool listShown, bool expected) =>
        Assert.Equal(expected, QuestionKeys.CreateCourseIsTheDefault(complete, listShown));

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]   // Russell, 2026-11-18: Escape does nothing while the course is being made
    [InlineData(true, false, false)]   // the list's own Escape first (PickerEscape)
    public void WizardEscapeIsCancelExceptWhileMakingTheCourse(bool listShown, bool creating, bool expected) =>
        Assert.Equal(expected, QuestionKeys.WizardEscapeIsCancel(listShown, creating));

    [Fact]
    public void TheWizardUsesBothRules()
    {
        string wizard = File.ReadAllText(Path.Combine(AppFolder, "Views", "NewCourseDialog.cs"));
        Assert.Contains("QuestionKeys.CreateCourseIsTheDefault(", wizard);
        Assert.Contains("QuestionKeys.WizardEscapeIsCancel(", wizard);
        Assert.Contains("AutoSuggestBox.IsSuggestionListOpenProperty", wizard);
    }

    /// <summary>
    /// Escape is held back while the course is being made by no key catcher
    /// (the #979 review: one on the template's LayoutRoot was a hidden key
    /// catcher): Cancel is the Secondary button while the work runs, so its
    /// click is an answer, and Closing refuses a close with none, the
    /// Windows form of the mac's <c>.interactiveDismissDisabled(creator.isCreating)</c>.
    /// Pressed for real in <c>QuestionDialogKeysUiTests</c>.
    /// </summary>
    [Fact]
    public void TheWizardHoldsEscapeBackByRefusingTheCloseNotByCatchingTheKey()
    {
        string wizard = File.ReadAllText(Path.Combine(AppFolder, "Views", "NewCourseDialog.cs"));
        Assert.DoesNotContain("LayoutRoot", wizard);
        Assert.Matches(@"Closing \+= \(_, args\) =>\s*\{\s*if \(args\.Result == ContentDialogResult\.None\s*&& !QuestionKeys\.WizardEscapeIsCancel\(suggestionsAreShown: false, isCreating: _creator\.IsCreating\)\)\s*args\.Cancel = true;", wizard);
        Assert.Contains("SecondaryButtonClick += OnCancelWhileMaking;", wizard);
        Assert.Matches(@"CloseButtonText = """";\s*SecondaryButtonText = ""Cancel"";", wizard);
        // The only Escape the wizard reads is the code field's own (PickerEscape, the list first).
        Assert.Equal(1, Regex.Matches(wizard, @"\.PreviewKeyDown \+=").Count);
        Assert.Contains("_codeBox.PreviewKeyDown +=", wizard);
    }

    /// <summary>
    /// The important update offer has no Close button, and Escape still closes
    /// it with no key caught (#453; the #979 review deleted its catcher):
    /// WinUI closes a dialog with no answer on Escape anyway. Pressed for
    /// real in <c>UpdateOfferUiTests</c>.
    /// </summary>
    [Fact]
    public void TheUpdateOfferCatchesNoKey()
    {
        string prompts = File.ReadAllText(Path.Combine(AppFolder, "Services", "UpdatePrompts.cs"));
        Assert.DoesNotContain("KeyDown", prompts);
    }
}
