using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The window's half of #734 (the mac's #717), which no model test can reach
/// — the WinUI views cannot be built here, so their shape is read from the
/// source, comment lines taken out so a comment that names a member cannot
/// satisfy a scan for the code. Each assertion is a statement about what the
/// code DOES, and each was seen to go red with the line it guards commented
/// out (the closing comment on #734 lists them).
/// </summary>
public sealed class SectionProblemsSourceTests
{
    private static string Source(params string[] parts) =>
        string.Join("\n", File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n").Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static string View => Source("Views", "SectionDetailView.xaml.cs");

    /// <summary>From <paramref name="signature"/> to the member's closing brace at four spaces.</summary>
    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {signature}");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"no end to {signature}");
        return source[start..end];
    }

    /// <summary>
    /// THE invariant (#991): nothing a build, a deploy, the assistant or an
    /// opened section does opens a dialog or the list. The list has two doors,
    /// both presses: Review… on the page (named once in its XAML, once where it
    /// is defined, nowhere else) and the section menu's item.
    /// </summary>
    [Fact]
    public void NothingABuildFindsOpensByItself()
    {
        string view = View;
        Assert.Equal(1, Times(view, "LinksChecklistDialog.OfferAsync("));
        Assert.Contains("LinksChecklistDialog.OfferAsync(", Body(view, "    private async void HiddenPagesReview_Click("));
        Assert.Equal(1, Times(view, "HiddenPagesReview_Click"));
        string xaml = Source("Views", "SectionDetailView.xaml");
        Assert.Equal(1, Times(xaml, "HiddenPagesReview_Click"));
        Assert.Contains("x:Name=\"HiddenPagesReview\" Grid.Column=\"2\" Click=\"HiddenPagesReview_Click\"", xaml);

        int doors = 0;
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        foreach (string file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
            if (!file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                doors += Times(File.ReadAllText(file), "LinksChecklistDialog.OfferAsync(");
        Assert.Equal(2, doors);
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        Assert.Contains("LinksChecklistDialog.OfferAsync(", Body(sidebar, "    private async Task OpenLinksChecklist("));

        // The one dialog about a problem is what a repair did, after its press.
        Assert.DoesNotContain("NewProblems(", Source("Views", "FolderProblemsDialog.cs"));
        Assert.Equal(1, Times(view, "FolderProblemsDialog."));
        Assert.Contains("FolderProblemsDialog.RepairOutcome(", Body(view, "    private async Task PresentRepairOutcomeAsync("));
        // The band's own drawing and reading show no dialog.
        foreach (string method in new[] { "    private void ShowTheFindingsBand(", "    private void ReadTheHiddenPages(", "    private void ShowTheProblems(", "    private async void ReadTheProblems(" })
            Assert.DoesNotContain("Dialog", Body(view, method));
    }

    /// <summary>Review… waits by the menu item's own rule, asked again whenever a deploy, a rename, a restore or an Undo begins or ends.</summary>
    [Fact]
    public void ReviewAsksTheMenuItemsRule()
    {
        string view = View;
        Assert.Contains("!CourseActivity.TheHiddenPagesListWaits(folder, _course.Code, _sectionNumber)", view);
        Assert.Contains("RefreshReview();", Body(view, "    private void RefreshChrome("));
        Assert.Contains("CourseActivity.PublishChanged += OnPublishChanged;", view);
        Assert.Contains("!StartOfYearGroupWaits(situation)",
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Models", "SubjectMenuRules.cs")));
    }

    /// <summary>When the hidden pages' line is read (<c>linksChecklist.offeredWhen.whenItIsRead</c>).</summary>
    [Fact]
    public void TheHiddenPagesLineIsReadWhenItCanHaveChanged()
    {
        string view = View;
        foreach (string method in new[]
                 {
                     "    internal void ShowTheUndoResult(", "    private void OnWindowActivated(", "    private void TakeWhatTheDeployLeft(",
                     "    private async void HiddenPagesReview_Click(", "    private async void HiddenPagesDismiss_Click(",
                 })
            Assert.Contains("ReadTheHiddenPages();", Body(view, method));
        Assert.EndsWith("        ReadTheHiddenPages();", Body(view, "    private void OnLoaded(").TrimEnd());
        const string runEnds = "if (args.PropertyName == nameof(_previewRunner.IsRunning) && !_previewRunner.IsRunning)\n            {\n                ReadTheProblems();\n                ReadTheHiddenPages();\n            }";
        Assert.Contains(runEnds, view.Replace("\r\n", "\n"));
        string window = Source("", "MainWindow.xaml.cs");
        Assert.Contains("SectionProblems.LinksMarkerArrived += LinksMarkerArrived;", window);
        Assert.Contains("SectionProblems.LinksMarkerArrived -= LinksMarkerArrived;", window);
        Assert.Contains("SectionProblems.NoteLinksMarker(offered);",
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Scripting", "ScriptRunner.cs")));
    }

    /// <summary>
    /// #1235: a row's words are not repeated as a tooltip or as help text, they
    /// are below the list, where a tab stop reads them; a row is chosen as soon
    /// as the rows are made; and Last found is no column.
    /// </summary>
    [Fact]
    public void TheChosenRowIsExplainedBelowTheList()
    {
        string table = Source("Views", "SectionProblemsView.cs");
        string row = Body(table, "    private Row MakeRow(");
        Assert.DoesNotContain("SetHelpText", row);
        Assert.DoesNotContain("SetToolTip(item", row);
        Assert.Contains("_list.SelectionChanged += (_, _) => ShowTheExplanation();", table);
        Assert.Contains("_list.SelectedItem = _rows.FirstOrDefault(row => row.Problem.Id == chosenId)?.Item ?? _list.Items.FirstOrDefault();",
                        Body(table, "    internal void Show("));
        string explained = Body(table, "    private void ShowTheExplanation(");
        Assert.Contains("SectionProblemsWording.ExplanationOf(chosen.Problem, _sectionNumber)", explained);
        Assert.Contains("_explanation.IsTabStop = chosen is not null;", explained);
        Assert.Contains("AutomationProperties.SetName(_explanation, SectionProblemsWording.SpokenExplanation(explanation, lastFound));", explained);
        Assert.DoesNotContain("LastFound }", table);
    }

    /// <summary>Ruling 306.2 and page forty-two: what went wrong is the one bold line; the place and when it was last found are grey.</summary>
    [Fact]
    public void TheExplanationsBoldAndGreyAreAsDrawn()
    {
        string table = Source("Views", "SectionProblemsView.cs");
        string explained = Body(table, "    private void ShowTheExplanation(");
        Assert.Contains("var wentWrong = Paragraph(explanation.WhatWentWrong);\n        wentWrong.FontWeight = FontWeights.SemiBold;", explained);
        Assert.Equal(1, Times(explained, "FontWeight = "));
        Assert.Contains("heading.Children.Add(InGrey(explanation.Place));", explained);
        Assert.Contains("words.Children.Add(InGrey(SectionProblemsWording.LastFoundOn(lastFound)));", explained);
        Assert.Equal(2, Times(explained, "InGrey("));
        Assert.Contains("if (Quiet() is { } quiet) words.Foreground = quiet;", Body(table, "    private static TextBlock InGrey("));
    }

    private static int Times(string text, string what) => text.Split(what).Length - 1;

    /// <summary>The per-build dialog, its queue and the route that fed them are gone.</summary>
    [Fact]
    public void ThePerBuildDialogIsGone()
    {
        string view = View;
        Assert.DoesNotContain("FolderProblemsDialog.Findings(", view);
        Assert.DoesNotContain("FolderProblemQueue", view);
        Assert.DoesNotContain("NoteHealthFindings(", view);
        Assert.DoesNotContain("nameof(_previewRunner.HealthFindings)", view);
        Assert.DoesNotContain("public static ContentDialog Findings(", Source("Views", "FolderProblemsDialog.cs"));
        Assert.False(File.Exists(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Models", "FolderProblemQueue.cs")));
    }

    /// <summary>
    /// The tab never moves the web view: it is collapsed under the Problems
    /// tab, never removed from the tree and never re-sourced — and what is
    /// under the tab leaves the Tab order with it.
    /// </summary>
    [Fact]
    public void TheWebViewStaysMountedUnderTheTab()
    {
        string view = View;
        string chrome = Body(view, "    private void RefreshChrome(");
        Assert.Contains("Preview.Visibility = previewShown && websiteShown ? Visibility.Visible : Visibility.Collapsed;", chrome);
        Assert.Contains("BaseLayer.Visibility = websiteShown ? Visibility.Visible : Visibility.Collapsed;", chrome);
        Assert.Contains("ContentArea.Children.Add(_problemsView);", view);
        foreach (string signature in new[] { "    private void ShowTheProblems(", "    private void SectionTabs_SelectionChanged(", "    private void ShowTab(" })
        {
            string body = Body(view, signature);
            foreach (string forbidden in new[] { "Preview.Source", "Children.Remove", "Children.Clear", "Preview.Close", "NavigateToString" })
                Assert.DoesNotContain(forbidden, body);
        }
        string xaml = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionDetailView.xaml"));
        Assert.DoesNotContain("<TabView", xaml);
        Assert.Contains("<SelectorBar x:Name=\"SectionTabs\"", xaml);
    }

    /// <summary>The Problems view asks no disk whether an assistant is installed while it draws (#736's rule, held from the start).</summary>
    [Fact]
    public void TheProblemsViewSearchesNothingWhileItDraws()
    {
        string table = Source("Views", "SectionProblemsView.cs");
        Assert.DoesNotContain("IsAvailable", table);
        Assert.DoesNotContain("File.", table);
        Assert.DoesNotContain("Directory.", table);
        Assert.DoesNotContain("SectionProblemsRecord.Read(", table);
        // The tick rules are TickTable's, called rather than copied.
        Assert.Contains("TickTable.TickWithSpace(args, _list, row.Item, row.Box);", table);
        Assert.Contains("TickTable.Status(item, box);", table);
    }

    /// <summary>
    /// #777: a row with a tick is itself a toggle, on the Problems tab and in
    /// every <c>TickTable</c>, and tells UI Automation when its box changes, so
    /// Narrator speaks the change with the focus on the row. It is one event of
    /// the row's own, with no announcement beside it (that would speak twice).
    /// </summary>
    [Fact]
    public void ARowWithATickIsAToggleAndTellsOfItsChange()
    {
        foreach (string file in new[] { "SectionProblemsView.cs", "TickTable.cs" })
        {
            string table = Source("Views", file);
            Assert.Equal(1, Times(table, "var item = new TickRow(box)"));
            Assert.DoesNotContain("new ListViewItem", table);
            Assert.DoesNotContain("RaiseNotificationEvent", table);
        }
        string row = Source("Views", "TickRow.cs");
        Assert.Contains("box.Checked += (_, _) => TellOfTheChange();", row);
        Assert.Contains("box.Unchecked += (_, _) => TellOfTheChange();", row);
        Assert.Equal(1, Times(row, "RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, before, now)"));
        Assert.Contains("patternInterface == PatternInterface.Toggle ? this : base.GetPatternCore(patternInterface)", row);
        Assert.Contains("protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);", row);
        Assert.DoesNotContain("RaiseNotificationEvent", row);
        Assert.DoesNotContain("LiveRegion", row);
    }

    /// <summary>
    /// #1017: a dimmed Fix with button's tooltip is its frame's, never the
    /// button's own (a disabled WinUI control opens no tooltip; measured on the
    /// PC, documentation 12), and the reason stays on the button as HelpText.
    /// </summary>
    [Fact]
    public void TheFixWithTooltipIsOnTheButtonsFrame_AndTheHelpTextOnTheButton()
    {
        string table = Source("Views", "SectionProblemsView.cs");
        string show = Body(table, "    private void ShowTheFixButtons(");
        Assert.Contains("ToolTipService.SetToolTip(frame, help.Length > 0 ? help : null);", show);
        Assert.Contains("AutomationProperties.SetHelpText(button, help);", show);
        Assert.Contains("frame.Visibility = visibility;", show);
        Assert.DoesNotContain("ToolTipService.SetToolTip(button", table);
        Assert.Contains("Footer.Children.Add(_fixWithClaudeFrame);", table);
        Assert.Contains("Footer.Children.Add(_fixWithCodexFrame);", table);
        Assert.Contains("Footer.Children.Add(_fixWithCopilotFrame);", table);
        Assert.DoesNotContain("Footer.Children.Add(_fixWithClaude);", table);
    }

    /// <summary>The sidebar's marker is read from the store's memory, on every reconcile and when the store says something moved.</summary>
    [Fact]
    public void TheSidebarReadsTheMarkerFromMemory()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string reconcile = Body(sidebar, "    private void ReconcileSections(");
        Assert.Contains("row.HasProblems = SectionProblems.HasMarker(Workspace.WorkspacePath, course.Code, number);", reconcile);
        Assert.Contains("row.HasProblems = SectionProblems.HasMarker(folder, row.CourseCode, row.SectionNumber);",
                        Body(sidebar, "    public void RefreshProblemMarkers("));
        Assert.DoesNotContain("SectionProblemsRecord.Read(", sidebar);
        Assert.DoesNotContain("SectionProblems.Reload(", sidebar);
        Assert.DoesNotContain("SectionProblems.ReloadA", sidebar);
        int rowStart = sidebar.IndexOf("public sealed class SidebarRow", StringComparison.Ordinal);
        string row = sidebar[rowStart..sidebar.IndexOf("public sealed partial class SidebarPane", rowStart, StringComparison.Ordinal)];
        Assert.Contains("HasProblems ? Plantoir.Core.Models.SectionProblemsWording.MarkerHelp : \"\",", row);
        Assert.Contains("SectionRowMark.DeployStopped or SectionRowMark.Problems => WarningWords,", row);
        Assert.Contains("$\"problemsBadge-{CourseCode}-section{SectionNumber}\"", row);
        string xaml = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml"));
        // The row's help text holds the warning's words (and, on a course, the work under way: #899 19b review 1, LOW 5).
        Assert.Contains("AutomationProperties.HelpText=\"{x:Bind RowHelpText, Mode=OneWay}\"", xaml);
        Assert.Contains("public string RowHelpText => string.Join(\" \", new[] { MarkWords, WarningTooltip, WorkUnderWayName }", row);
        Assert.Contains("AutomationProperties.AutomationId=\"{x:Bind MarkId, Mode=OneWay}\"", xaml);
        Assert.DoesNotContain("scheduledPublishWarning", xaml);
    }

    /// <summary>
    /// The moments a record is read: the view's own preview's marker, a
    /// deploy's ending, the view appearing, the window becoming active
    /// (throttled), the courses loading, a marker from any run in this app.
    /// </summary>
    [Fact]
    public void TheRecordIsReadAtTheMomentsItCanHaveChanged()
    {
        string view = View;
        Assert.Contains("if (args.PropertyName == nameof(_previewRunner.ProblemsMarker) && _previewRunner.ProblemsMarker is not null)", view);
        Assert.Contains("ReadTheProblems();", Body(view, "    private void TakeWhatTheDeployLeft("));
        string loaded = Body(view, "    private void OnLoaded(");
        Assert.Contains("SectionProblems.Changed += OnProblemsChanged;", loaded);
        Assert.Contains("ReadTheProblems();", loaded);
        Assert.Contains("SectionProblems.Changed -= OnProblemsChanged;", Body(view, "    private void OnUnloaded("));
        Assert.Contains("ScheduledHealthFindings.Take(", Body(view, "    private void TakeAnythingTheScheduledDeployFound("));

        string window = Source("MainWindow.xaml.cs");
        Assert.Contains("if (throttled && now - _problemsReadAt < TimeSpan.FromSeconds(3)) return;", Body(window, "    private void ReadTheProblems("));
        Assert.Contains("ReadTheProblems(throttled: true);", window);
        // #1222: pages hidden by Plantoir, on any thread, are read again on this window's own.
        Assert.Contains("SectionProblems.PagesChanged += ProblemPagesChanged;", window);
        Assert.Contains("SectionProblems.PagesChanged -= ProblemPagesChanged;", window);
        string pagesChanged = Body(window, "        void ProblemPagesChanged(").Split("SectionProblems.PagesChanged += ")[0];
        Assert.Contains("DispatcherQueue.TryEnqueue(", pagesChanged);
        Assert.Contains("SectionProblems.ReloadAsync(shown, course.Code, course.SectionNumbers.ToList());", pagesChanged);
        Assert.Contains("SectionProblems.MarkerArrived += ProblemsMarkerArrived;", window);
        Assert.Contains("SectionProblems.MarkerArrived -= ProblemsMarkerArrived;", window);
        Assert.Contains("if (args.PropertyName is nameof(WorkspaceViewModel.Courses)) ReadTheProblems(throttled: false);", window);
        Assert.Contains("SectionProblems.NoteMarker(problems);",
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Scripting", "ScriptRunner.cs")));
    }
}
