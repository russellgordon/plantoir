namespace Plantoir.Tests;

/// <summary>
/// A control that cannot act is greyed, and a greyed control never keeps the
/// keyboard (#1208, #1215), and the course-code list closes over a code already
/// here (#838). The WinUI views cannot be built here, so their shape is read
/// from the source, comment lines taken out. That the keyboard really goes and
/// comes back is <c>ProblemsTabUiTests</c>',
/// <c>CurriculumConnectionsSettingsUiTests</c>' and <c>ClubSettingsUiTests</c>'.
/// </summary>
public sealed class KeyboardWhileGreyedTests
{
    private static string AppFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static string Source(string view) =>
        string.Join("\n", File.ReadAllText(Path.Combine(AppFolder, "Views", view)).Replace("\r\n", "\n").Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    /// <summary>From <paramref name="signature"/> to the member's closing brace at four spaces.</summary>
    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {signature}");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"no end to {signature}");
        return source[start..end];
    }

    /// <summary>Each of <paramref name="parts"/> is there, after the one before it.</summary>
    private static void InOrder(string text, params string[] parts)
    {
        int from = 0;
        foreach (string part in parts)
        {
            int at = text.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"\"{part}\" is not there, or not in its order");
            from = at + part.Length;
        }
    }

    /// <summary>No control in the app is told to keep the keyboard once it is greyed.</summary>
    [Fact]
    public void NoControlKeepsTheKeyboardOnceItIsGreyed()
    {
        var keeping = new List<string>();
        int read = 0;
        foreach (string file in Directory.EnumerateFiles(AppFolder, "*", SearchOption.AllDirectories))
        {
            if (!file.EndsWith(".cs", StringComparison.Ordinal) && !file.EndsWith(".xaml", StringComparison.Ordinal)) continue;
            string place = Path.GetRelativePath(AppFolder, file).Replace('\\', '/');
            if (place.StartsWith("obj/", StringComparison.Ordinal) || place.StartsWith("bin/", StringComparison.Ordinal)) continue;
            read++;
            if (File.ReadAllText(file).Contains("AllowFocusWhenDisabled", StringComparison.Ordinal)) keeping.Add(place);
        }
        Assert.True(read > 50, $"only {read} files were read");
        Assert.Empty(keeping);
    }

    /// <summary>The Unit word's Rename…: the keyboard is moved before it greys, and given back once it can be pressed.</summary>
    [Fact]
    public void TheUnitWordsRenameGivesUpTheKeyboardBeforeItGreys() =>
        InOrder(Body(Source("CourseSettingsView.xaml.cs"), "    private void RefreshUnitWordButton()"),
                "_renameKeyboard.MoveOff(_renameUnitWordButton, name.Box, comesBack: _renamingUnitWord);",
                "_renameUnitWordButton.IsEnabled = ",
                "_renameKeyboard.GiveBackTo(_renameUnitWordButton);");

    /// <summary>The two Curriculum connections buttons: the same, and a press waits until the keyboard has reached its button.</summary>
    [Fact]
    public void TheConnectionsButtonsGiveUpTheKeyboardBeforeTheyGrey()
    {
        string view = Source("CurriculumConnectionsSettingsView.cs");
        InOrder(Body(view, "    public void Draw()"),
                "_keyboard.MoveOff((RadioButton)item, _information, comesBack: _choice.IsBeingChanged);",
                "_buttons.IsEnabled = mayChoose;",
                "_keyboard.GiveBackTo(");
        InOrder(view, "_buttons.SelectionChanged += ", "_buttons.DispatcherQueue.TryEnqueue(", "press(form);");
        Assert.Equal(1, view.Split("press(form)").Length - 1);
    }

    /// <summary>Review… and Dismiss are greyed for as long as a press of either is dropped, and nothing else sets that.</summary>
    [Fact]
    public void ReviewAndDismissAreGreyWhileAPressOfEitherIsAnswered()
    {
        string view = Source("SectionDetailView.xaml.cs");
        string refresh = Body(view, "    private void RefreshReview()");
        Assert.Contains("&& !_reviewIsUp;\n        HiddenPagesDismiss.IsEnabled = !TheFolderIsAway && !_reviewIsUp;", refresh);
        InOrder(Body(view, "    private void TheReviewIsUp(bool isUp, Control pressed)"),
                "_bandKeyboard.MoveOff(HiddenPagesReview, ", "_bandKeyboard.MoveOff(HiddenPagesDismiss, ",
                "_reviewIsUp = isUp;", "RefreshReview();", "_bandKeyboard.GiveBackTo(pressed);");
        Assert.Equal(1, view.Split("_reviewIsUp = ").Length - 1);
        foreach (string button in new[] { "HiddenPagesReview", "HiddenPagesDismiss" })
        {
            InOrder(Body(view, $"    private async void {button}_Click("),
                    $"TheReviewIsUp(true, {button});", "finally", $"TheReviewIsUp(false, {button});", "ReadTheHiddenPages();");
        }
    }

    /// <summary>#838, ruling 257.1: a code already here has no rows, and its list is closed.</summary>
    [Fact]
    public void TheCodeListClosesForACodeAlreadyHere() =>
        InOrder(Body(Source("NewCourseDialog.cs"), "    private void RefreshCodeSuggestions()"),
                "!MakesAReferenceCourse && ReferenceCreation.IsTakenByACourseHere(typed, CourseFolderNamesHere)",
                "|| isRefusedAsTaken)", "_codeBox.ItemsSource = null;", "_codeBox.IsSuggestionListOpen = false;", "return;",
                "_codeBox.ItemsSource = CourseCatalog.Matching(");
}
