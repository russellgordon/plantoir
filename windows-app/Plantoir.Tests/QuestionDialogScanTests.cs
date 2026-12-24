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
        ["Views/DeployTokenRows.cs"] = 2,          // #1129: a new token and the class websites; Remove Token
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
            Assert.False(Regex.IsMatch(text, @"FactsQuestionRow|\.DrawnLabel\b|\.Spoken\b"), Relative(file) + " draws a question's facts itself");
            int count = Regex.Matches(text, @"FactsQuestionDialog\.Make\(").Count;
            if (count > 0) found[Relative(file)] = count;
        }
        Assert.Equal(AskedWithFacts.OrderBy(pair => pair.Key, StringComparer.Ordinal), found.OrderBy(pair => pair.Key, StringComparer.Ordinal));
        string dialog = File.ReadAllText(Path.Combine(AppFolder, "Views", "FactsQuestionDialog.cs"));
        Assert.Contains("DialogButtons.AskWithNoDefault(dialog);", dialog);
        Assert.DoesNotContain("Critical", dialog);   // nothing red
        Assert.DoesNotContain("DefaultButton", dialog);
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
        Assert.DoesNotContain(".Focus(", helper);
        string show = Method(helper, "public static async Task<ContentDialogResult> ShowAsync(");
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
