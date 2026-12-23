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
        ["Views/FactsQuestionDialog.cs"] = 1,      // every question with facts (#1000): both restore questions, Remove the downloaded assistant (D22)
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
        ["Views/AssistantSettingsPane.cs"] = 1,    // Remove the downloaded assistant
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

    /// <summary>The helper sets no default AND moves the first focus to the Close button, the one Escape presses.</summary>
    [Fact]
    public void TheHelperPutsTheFocusOnCancel()
    {
        string helper = File.ReadAllText(Path.Combine(AppFolder, "Views", "DialogButtons.cs"));
        Assert.Contains("dialog.DefaultButton = ContentDialogButton.None;", helper);
        Assert.Contains("FocusTheCloseButton(sender);", helper);
        // WinUI's own first focus is sent to Close as it is given, so neither go-ahead button
        // (R43-83: there may be two) holds it and a queued Enter cannot press one (#1002 f).
        Assert.Contains("FocusManager.GettingFocus += SendTheFirstFocusToClose;", helper);
        Assert.Contains("args.TrySetNewFocusedElement(close);", helper);
        Assert.Contains("dialog.Closed += (_, _) => FocusManager.GettingFocus -= SendTheFirstFocusToClose;", helper);
        Assert.Contains("TemplatePart(dialog, \"CloseButton\") is Control close", helper);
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
