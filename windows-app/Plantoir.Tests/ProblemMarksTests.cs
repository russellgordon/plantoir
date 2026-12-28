using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using State = Plantoir.Core.Models.DeployAccountNeed.TokenState;

namespace Plantoir.Tests;

/// <summary>
/// Which mark each kind of problem wears on a PC (rulings 276 and 278; the
/// mac's class of the same name): <c>shared-rules.json</c> → <c>problemMarks</c>.
/// The app's own sources are read for what draws each one; that it is there on
/// screen is <c>LightAndDarkUiTests</c>'.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ProblemMarksTests : IDisposable
{
    private const string Warning = "warning";
    private const string MoreSerious = "moreSerious";
    private const string GoodToKnow = "goodToKnow";
    private const string Triangle = "Glyph=\"&#xE7BA;\"";

    private readonly SettingsOfItsOwn _own = new();

    public void Dispose() => _own.Dispose();

    // ---- The contract ------------------------------------------------------------------

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json")["problemMarks"]!;

    private static JsonObject Row(string kind) =>
        Assert.Single(Rules["kinds"]!.AsArray(), row => row!["kind"]!.ToString() == kind)!.AsObject();

    private static string MarkOf(string kind) => Row(kind)["mark"]!.ToString();

    private static bool AppliesHere(JsonNode row) =>
        row["appliesOn"] is not JsonArray on || on.Any(platform => platform!.ToString() == "windows");

    // ---- The app's sources -------------------------------------------------------------

    private static string App => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static string View(string file) => File.ReadAllText(Path.Combine(App, "Views", file)).Replace("\r\n", "\n");

    private static string Window => File.ReadAllText(Path.Combine(App, "MainWindow.xaml.cs")).Replace("\r\n", "\n");

    /// <summary>A bar's mark, by the severity it is written with: <c>StatusColour.WearItsSign</c> draws the triangle or the red circle from it.</summary>
    private static string MarkOfBar(string name)
    {
        string bar = Regex.Match(View("SectionDetailView.xaml"), $@"<InfoBar x:Name=""{name}""[^>]*>").Value;
        string severity = Regex.Match(bar, @"\bSeverity=""(\w+)""").Groups[1].Value;
        string code = View("SectionDetailView.xaml.cs");
        Assert.DoesNotContain(name + ".Severity", code);
        if (severity != "Informational") Assert.Contains($"StatusColour.WearItsSign({name});", code);
        return severity switch
        {
            "Error" => MoreSerious,
            "Warning" => Warning,
            "Informational" => GoodToKnow,
            _ => $"{name} says \"{severity}\"",
        };
    }

    /// <summary>The mark of a line drawn like a bar: the sign in it, before the words.</summary>
    private static string MarkOfLine(string name)
    {
        string line = Regex.Match(View("SectionDetailView.xaml"), $@"<Grid x:Name=""{name}"".*?<TextBlock", RegexOptions.Singleline).Value;
        string sign = Regex.Match(line, "<FontIcon [^>]*>").Value;
        Assert.Contains("AutomationProperties.AccessibilityView=\"Raw\"", sign);
        return sign.Contains(Triangle, StringComparison.Ordinal) ? Warning : $"{name} is drawn with {sign}";
    }

    private static string If(string mark, string source, params string[] drawnBy)
    {
        foreach (string code in drawnBy) Assert.Contains(code, source);
        return mark;
    }

    // ---- The marks ---------------------------------------------------------------------

    /// <summary>Three meanings, three shapes: told apart with no colour at all (276.3).</summary>
    [Fact]
    public void EachMarkIsAShapeOfItsOwn()
    {
        Assert.Equal(new[] { GoodToKnow, MoreSerious, Warning }, Rules["marks"]!.AsObject().Select(mark => mark.Key).Order(StringComparer.Ordinal));
        string helper = View("StatusColour.cs");
        Assert.Contains("if (bar.Severity == InfoBarSeverity.Warning) bar.IconSource = Triangle();", helper);
        Assert.Contains("else if (bar.Severity == InfoBarSeverity.Error) bar.IconSource = RedCircle();", helper);
        Assert.Contains("else bar.IconSource = null;", helper);   // InfoBar's own "i"
        string mark = View("RefusedEntry.cs");
        Assert.Contains("mark.Children.Add(Glyph(CircleGlyph, circleColour, size));", mark);
        Assert.Contains("TextBlock exclamation = Glyph(ExclamationGlyph, exclamationColour, size);", mark);
    }

    /// <summary>
    /// Every kind the contract names, and what this app draws it with. A kind
    /// that is new in the contract fails this until it has a place here.
    /// </summary>
    [Fact]
    public void EveryKindWearsTheContractsMark()
    {
        string sidebar = View("SidebarPane.xaml");
        string share = View("PlanShareDialog.cs");
        string plans = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Models", "PlanShareMarker.cs"));
        string caution = "Severity = notice.IsCaution ? InfoBarSeverity.Warning : InfoBarSeverity.Informational,";
        string tokens = View("DeployTokenRows.cs");
        string section = View("SectionDetailView.xaml.cs");
        var worn = new Dictionary<string, Func<string>>(StringComparer.Ordinal)
        {
            ["deployNeedsTheAccount"] = () => MarkOfBar("DeployAccountNotice"),
            ["savedTokenDoesNotWork"] = () => If(MoreSerious, tokens, "_panel.SavedTokenIsRefused ? StatusKind.Blocking", "_refusedMark.Visibility = Shown(_panel.SavedTokenIsRefused);"),
            ["savedTokenEnds"] = () => If(MarkOfBar("DeployTokenEndNotice"), tokens, "_panel.SavedTokenEnds(now, TimeZoneInfo.Local) ? StatusKind.Warning"),
            ["customDomainNotValid"] = () => MarkOfBar("CustomAddressNotice"),
            ["folderNotReady"] = () => If(MoreSerious, Window, "StatusColour.WearItsSign(GettingReadyNotice);",
                                          "GettingReadyNotice.Severity = banner.IsError ? InfoBarSeverity.Error : InfoBarSeverity.Informational;"),
            ["assistantFailed"] = () => If(MoreSerious, View("AssistWindow.xaml.cs"), "StatusColour.Wear(body, StatusKind.Blocking);\n        AddCard(\"Assistant\", StatusColour.WithItsMark(body));"),
            ["scheduledDeployFailed"] = () => If(MoreSerious, section, "ScheduledPublishOutcome.IsAFailure(outcome.Outcome) ? InfoBarSeverity.Error"),
            ["scheduledDeployNotStarted"] = () => If(Warning, section, "InfoBarSeverity.Error\n            : InfoBarSeverity.Warning;"),
            ["problemsInThePages"] = () => If(MarkOfLine("NewProblemsLine"), View("SidebarPane.xaml.cs"), "SectionRowMark.DeployStopped or SectionRowMark.Problems => Glyphs.Warning,"),
            ["unitPlansMayBeOpen"] = () => If(If(Warning, share, caution), sidebar,
                                              "Glyph=\"{x:Bind WarningGlyph}\" FontSize=\"12\" Loaded=\"WarningTriangle_Loaded\"\n                                          Visibility=\"{x:Bind WarningVisibility, Mode=OneWay}\""),
            ["unitPlansNotPutBack"] = () => If(If(Warning, share, caution), plans, "new PlanShareNotice(PlanSharingWording.NotPutBackTitle, lines, null, IsCaution: true)"),
            ["deployedFolderGone"] = () => MarkOfBar("DeployedFolderNotice"),
            ["taskEndedBadly"] = () => If(MoreSerious, View("TaskProgressView.xaml.cs"), "OutcomeMark.Children.Add(RefusedEntry.Mark(OutcomeIcon.FontSize));"),
            ["unitPlansNotShared"] = () => If(MoreSerious, share, "else line.Children.Add(RefusedEntry.Mark(14));"),
            ["changeLeftPartWay"] = () => MarkOfLine("ChangeLeftPartWayNotice"),
            ["unitPlansCannotBeShown"] = () => If(MoreSerious, View("PlanningTabView.cs"), "_cannotShow = CannotBeShown(PlanningTabWording.CannotShowTitle,"),
            ["mapCannotBeShown"] = () => If(MoreSerious, View("CoverageTabView.cs"), "_cannotShowMark = StatusColour.MarkAboveATitle();"),
            ["helpCannotBeShown"] = () => If(MoreSerious, View("HelpWindow.cs"), "_cannotShowWords = PlanningTabView.CannotBeShown(PlantoirHelp.CannotShowTitle,"),
        };
        JsonArray kinds = Rules["kinds"]!.AsArray();
        Assert.True(kinds.Count >= 19, $"only {kinds.Count} kinds were read");
        var seen = new List<string>();
        foreach (JsonNode? row in kinds)
        {
            string kind = row!["kind"]!.ToString();
            Assert.NotNull(Rules["marks"]![row["mark"]!.ToString()]);
            if (!AppliesHere(row)) continue;
            Assert.True(worn.ContainsKey(kind), $"{kind} has no place in this test");
            Assert.True(worn[kind]() == row["mark"]!.ToString(), $"{kind}: {worn[kind]()}, and the contract says {row["mark"]}");
            seen.Add(kind);
        }
        Assert.Equal(worn.Keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
    }

    // ---- A whole part of Plantoir that cannot be shown (288.5) -------------------------

    /// <summary>The shared circle, centred above the title; it is <c>RefusedEntry.Mark</c>, so a contrast theme and a screen reader find it as they find the others.</summary>
    [Fact]
    public void ThePartsThatCannotBeShownWearTheSharedCircle() =>
        Assert.Contains("        Grid mark = RefusedEntry.Mark(MarkAboveATitleSize, \"cannotBeShownMark\");\n        mark.HorizontalAlignment = HorizontalAlignment.Center;\n        return mark;",
                        View("StatusColour.cs"));

    /// <summary>The Coverage tab has one title for both: the circle is above it only while the map cannot be shown.</summary>
    [Fact]
    public void TheMapsCircleIsThereOnlyWhileTheMapCannotBeShown()
    {
        string map = View("CoverageTabView.cs");
        Assert.Contains("        instead.Children.Add(_cannotShowMark);\n        instead.Children.Add(_title);\n", map);
        Assert.Contains("            bool cannotShow = face.Kind == CoverageTabDisplay.FaceKind.CannotShow;\n"
                        + "            _cannotShowMark.Visibility = cannotShow ? Visibility.Visible : Visibility.Collapsed;\n", map);
    }

    /// <summary>An empty tab where nothing is wrong has no circle.</summary>
    [Fact]
    public void NoUnitPlansYetHasNoCircle()
    {
        string planning = View("PlanningTabView.cs");
        Assert.Contains("_empty = Words(PlanningTabWording.EmptyTitle,", planning);
        Assert.Equal(1, planning.Split("StatusColour.MarkAboveATitle()").Length - 1);
    }

    // ---- A deploy set for later (278.2) ------------------------------------------------

    /// <summary>Every way a deploy set for later can end but well is on one side, and the side is the contract's.</summary>
    [Fact]
    public void AScheduledDeployThatFailedIsMoreSeriousThanOneThatWasNotStarted()
    {
        var failed = Row("scheduledDeployFailed")["outcomes"]!.AsArray().Select(outcome => outcome!.ToString()).ToList();
        var notStarted = Row("scheduledDeployNotStarted")["outcomes"]!.AsArray().Select(outcome => outcome!.ToString()).ToList();
        Assert.Equal(MoreSerious, MarkOf("scheduledDeployFailed"));
        Assert.Equal(Warning, MarkOf("scheduledDeployNotStarted"));
        Assert.Empty(failed.Intersect(notStarted));
        var needAttention = new List<string>();
        foreach (ScheduledPublishOutcome.Kind kind in Enum.GetValues<ScheduledPublishOutcome.Kind>())
        {
            string key = ScheduledPublishOutcome.ContractKey(kind);
            Assert.True(ScheduledPublishOutcome.IsAFailure(kind) == failed.Contains(key), key);
            if (ScheduledPublishOutcome.NeedsAttention(kind)) needAttention.Add(key);
        }
        // A kind only a PC has (scheduledPublishStopped.onlyOnWindows.kinds) is not in the shared lists,
        // which the Mac walks kind by kind; here it is on the not-started side (IsAFailure false, above).
        var onlyHere = ContractLoader.LoadJson("shared-rules.json")["scheduledPublishStopped"]!["onlyOnWindows"]!["kinds"]!
            .AsObject().Select(pair => pair.Key).ToList();
        Assert.Empty(onlyHere.Intersect(failed.Concat(notStarted)));
        Assert.Equal(needAttention.Order(StringComparer.Ordinal), failed.Concat(notStarted).Concat(onlyHere).Order(StringComparer.Ordinal));
    }

    /// <summary>In the list the failed one is the circle and no triangle, and the row is told which it is each time it is read.</summary>
    [Fact]
    public void TheListShowsTheCircleForAFailedDeployAndNoTriangle()
    {
        string pane = View("SidebarPane.xaml.cs");
        Assert.Contains("row.StoppedDeployFailed = outcome is { } ended && ScheduledPublishOutcome.IsAFailure(ended.Outcome);", pane);
        Assert.Contains("public bool MarkIsAFailure => Mark == SectionRowMark.DeployStopped && StoppedDeployFailed;", pane);
        Assert.Contains("public string MarkGlyph => MarkIsAFailure ? \"\" : Mark switch", pane);
        Assert.Contains("Raise(nameof(StoppedDeployFailed));\n            RaiseTheMark();", pane);
        Assert.Contains("Raise(nameof(MarkFailureVisibility));", pane);
        // The hover text and Narrator's words say which it is too (ruling 279).
        Assert.Contains("PublishStopped is not null ? SectionRowMarkWording.Stopped(StoppedDeployFailed) : \"\",", pane);
    }

    /// <summary>
    /// The list's circle is one shape with the exclamation mark cut out of it
    /// (F0, even and odd), so it says what it is in the one colour a contrast
    /// theme leaves it, the row's own. It has the mark's words for Narrator.
    /// </summary>
    [Fact]
    public void TheListsCircleTellsByItsShapeInAnyOneColour()
    {
        string circle = Assert.Single(Regex.Matches(View("SidebarPane.xaml"), "<PathIcon [^>]*>").Select(icon => icon.Value),
                                      icon => icon.Contains("MarkFailureVisibility", StringComparison.Ordinal));
        string data = Regex.Match(circle, "Data=\"([^\"]*)\"").Groups[1].Value;
        Assert.StartsWith("F0 ", data);
        Assert.Equal(3, data.Count(letter => letter == 'Z'));   // the circle, the stroke, the dot
        Assert.Contains("Loaded=\"FailureCircle_Loaded\"", circle);
        Assert.DoesNotContain("Foreground", circle);
        Assert.Contains("AutomationProperties.Name=\"{x:Bind MarkWords, Mode=OneWay}\"", circle);
        Assert.Contains("AutomationProperties.AutomationId=\"{x:Bind MarkId, Mode=OneWay}\"", circle);
        Assert.Contains("=> StatusColour.WearOnARow((PathIcon)sender, StatusKind.Blocking);", View("SidebarPane.xaml.cs"));
        string helper = View("StatusColour.cs");
        Assert.Contains("if (worn is WarningOnARow or BlockingOnARow && new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)\n        {\n            element.ClearValue(IconElement.ForegroundProperty);", helper);
        Assert.Contains("worn is nameof(StatusKind.Blocking) or BlockingOnARow or ItFailed ? Blocking() : Warning();", helper);
    }

    // ---- The token's status line in Settings (278.1) -----------------------------------

    private async Task<DeployTokenPanel> Answered(string answer, string? problem, string? endsOn)
    {
        var said = new DeployTokenAnswer(true, answer, endsOn, problem, [], []);
        var panel = new DeployTokenPanel(DeployTokenDestination.Cloudflare, _own.Settings, DeployTokenPanelTests.Knowing(State.Unknown, State.Unknown),
                                         () => "a working folder", (_, _, _) => Task.FromResult<DeployTokenAnswer?>(said));
        await panel.CheckAsync();
        return panel;
    }

    [Theory]
    [InlineData("tokenRefused", "statusRefused")]
    [InlineData("tokenExpired", "statusExpired")]
    [InlineData("tokenDisabled", "statusDisabled")]
    [InlineData("tokenCannotUseAccount", "statusCannotUseAccount")]
    public async Task ATokenThatDoesNotWorkIsTheMoreSeriousMark(string problem, string words)
    {
        Assert.Contains(words, Row("savedTokenDoesNotWork")["says"]!.ToString());
        Assert.Equal(MoreSerious, MarkOf("savedTokenDoesNotWork"));
        DeployTokenPanel panel = await Answered("refused", problem, null);
        Assert.True(panel.SavedTokenIsRefused);
        Assert.False(panel.SavedTokenEnds(DateTimeOffset.UtcNow, TimeZoneInfo.Utc));
        Assert.False(panel.IsConnected(DateTimeOffset.UtcNow, TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData("2027-01-06T12:00:00Z", true)]    // ends soon
    [InlineData("2026-12-24T12:00:00Z", true)]    // past its end date, and still works
    [InlineData("2027-12-27T12:00:00Z", false)]
    [InlineData(null, false)]
    public async Task ATokenThatWorksWarnsOnlyAsItEnds(string? endsOn, bool warns)
    {
        Assert.Equal(Warning, MarkOf("savedTokenEnds"));
        var now = new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        DeployTokenPanel panel = await Answered("accepted", null, endsOn);
        Assert.False(panel.SavedTokenIsRefused);
        Assert.Equal(warns, panel.SavedTokenEnds(now, TimeZoneInfo.Utc));
        Assert.Equal(!warns, panel.IsConnected(now, TimeZoneInfo.Utc));
    }

    /// <summary>The circle stands before the words, and is the one a screen reader is not given (<c>RefusedEntry.Mark</c>).</summary>
    [Fact]
    public void TheStatusLinesCircleIsBeforeItsWords()
    {
        string rows = View("DeployTokenRows.cs");
        Assert.Contains("_refusedMark = RefusedEntry.Mark(14);", rows);
        Assert.Contains("Children = { _ring, _tick, _refusedMark, _status, _checkAgain }", rows);
        Assert.Contains("StatusColour.Say(_status, words, trouble);", rows);
    }

    // ---- The line that says a task ended badly (278.4) ---------------------------------

    /// <summary>Bold, whole and in the ordinary text colour, after the red circle; and the same text is plain again for whatever it says next.</summary>
    [Fact]
    public void ALineThatSaysATaskEndedBadlyIsBoldInTheOrdinaryColourAfterTheRedMark()
    {
        string panel = View("TaskProgressView.xaml.cs");
        Assert.Contains("Outcome(label, \"\", Primary, detail);\n        MakeTheLineBold(true);", panel);
        Assert.Contains("PhaseText.FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;", panel);
        Assert.Contains("PhaseText.Opacity = bold ? 1 : 0.7;", panel);
        Assert.Contains("MakeTheLineBold(false);\n        PhaseText.Text = \"Preparing to deploy…\";", panel);
        Assert.Contains("MakeTheLineBold(false);\n            PhaseText.Text = hasMilestones", panel);
        Assert.Contains("MakeTheLineBold(false);\n        PhaseText.Text = label;", panel);
        Assert.Equal(3, panel.Split("PhaseText.Text = ").Length - 1);   // each of them is above
        Assert.Matches("x:Name=\"OutcomeMark\"[^>]*/>\\s*<TextBlock x:Name=\"PhaseText\"", View("TaskProgressView.xaml"));

        JsonNode rule = Rules["resultLine"]!;
        Assert.Contains("Something went wrong", rule["lines"]!.AsArray().Select(line => line!.ToString()));
        Assert.Contains("OutcomeWentWrong(\"Something went wrong\",", panel);
        foreach (JsonNode? line in rule["onWindowsAlso"]!.AsArray()) Assert.Contains($"OutcomeWentWrong(\"{line}\",", panel);
        // The share's line, which was so already.
        Assert.Contains("Paragraph(outcome ?? why!, \"planShareOutcome\", isStrong: outcome is not null)", View("PlanShareDialog.cs"));
    }

    // ---- After Links to Hidden Pages (273.3) -------------------------------------------

    /// <summary>What was published is said plainly; each page left as it was has a line of its own after the triangle, as on the mac.</summary>
    [Fact]
    public void EachPageTheLinksChecklistLeftAloneIsALineWithTheTriangle()
    {
        LinksChecklistSheet sheet = new()
        {
            CourseCode = "ICS3U", Section = 1, Noun = ClassNoun.Class, Rows = [], Ticks = new Dictionary<string, bool>(),
            Brings = new Dictionary<string, IReadOnlyList<string>>(), BringsCount = new Dictionary<string, int>(),
            RowTitles = new Dictionary<string, string>(), NameOf = place => place,
        };
        var published = new LinksChecklistPublished(["Concepts/Ohm"], [], [], ["Loops", "Arrays"], 0, 0, 0) { Declined = ["Watt"] };
        JsonNode words = ContractLoader.LoadJson("shared-rules.json")["linksChecklist"]!["wording"]!;
        LinksChecklistSaid said = published.Reply(sheet);
        Assert.DoesNotContain("changed since", said.Words);
        Assert.Equal(new[]
        {
            words["pageChangedSince"]!.ToString().Replace("{name}", "Loops"),
            words["pageChangedSince"]!.ToString().Replace("{name}", "Arrays"),
            AssistWording.PagesWhoseSettingsCannotBeAddedTo(new[] { "Watt" }),
        }, said.Warnings);
        Assert.Empty(new LinksChecklistSaid("One sentence.").Warnings);

        Assert.Contains("StatusColour.Say(line, warning, StatusKind.Warning);", View("LinksChecklistDialog.cs"));
        // Both doors to the list draw it so.
        Assert.Contains("Content = LinksChecklistDialog.WhatWasSaid(said),", View("SidebarPane.xaml.cs"));
        Assert.Contains("Content = LinksChecklistDialog.WhatWasSaid(said),", View("SectionDetailView.xaml.cs"));
    }
}
