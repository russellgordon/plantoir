using System.Globalization;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// "Deploy tomorrow's class at 6:30 AM" — and the warnings that go with it.
/// </summary>
public sealed class ScheduledDeployTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),
        "plantoir-schedule-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLauncher _launcher = new();

    public ScheduledDeployTests()
    {
        string course = Path.Combine(_folder, "courses", "ICS3U");
        Directory.CreateDirectory(Path.Combine(course, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(course, ".netlify_sites"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(course, ".netlify_sites", "section1.json"), "{}");
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "deploy_target": "netlify",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);
    }

    private void ClassPage(string title, bool published) =>
        File.WriteAllText(
            Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", title + ".md"),
            $"---\ntitle: {title}\npublish: {(published ? "true" : "false")}\n---\nBody.\n");

    private void DatedClassPage(string title, bool published, string created) =>
        File.WriteAllText(
            Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", title + ".md"),
            $"---\ntitle: {title}\ncreated: {created}\npublish: {(published ? "true" : "false")}\n---\nBody.\n");

    // ---- What the sidebar's own dialog says (#400) -------------------------

    [Fact]
    public void TheDialogSaysNothingAboutUnpublishedClassesAndNamesTheDestination()
    {
        ClassPage("Unit 9, Day 1", published: false);
        var rows = ScheduledDeploy.DialogRows(Open().Course("ICS3U").Configuration);
        Assert.Equal(new FactsQuestionRow("Goes to", "Netlify"), rows[0]);
        Assert.DoesNotContain(rows, row => row.Spoken.Contains("not published") || row.Spoken.Contains("Unit 9"));
    }

    /// <summary>The rows are the contract's, in its order, for every choice of the course's lateness setting (ruling 222.11).</summary>
    [Fact]
    public void TheDialogsRowsAreTheContracts()
    {
        var rules = ContractLoader.LoadJson("shared-rules.json");
        var expected = rules["scheduledDeployRefusals"]!["dialogRowsOnWindows"]!["rows"]!.AsArray();
        Assert.Equal(6, expected.Count);
        var choices = rules["scheduledDeployCancellation"]!["wording"]!["settingChoices"]!.AsObject();
        Assert.True(choices.Count >= 4);
        string config = Path.Combine(_folder, "courses", "ICS3U", "course_config.json");
        string saved = File.ReadAllText(config);
        foreach (var (days, window) in choices)
        {
            File.WriteAllText(config, saved.Replace("\"num_sections\": 1,", $"\"num_sections\": 1, \"scheduled_deploy_may_run_late_days\": {days},"));
            string Filled(string words) => words.Replace("{destinations}", "Netlify").Replace("{window}", window!.ToString());
            Assert.Equal(expected.Select(row => new FactsQuestionRow(Filled(row!["label"]!.ToString()), Filled(row["value"]!.ToString()))),
                         ScheduledDeploy.DialogRows(Open().Course("ICS3U").Configuration));
        }
    }

    /// <summary>The title names the course and the section, which no row does (ruling 223.15), and the dialog wears it.</summary>
    [Fact]
    public void TheDialogsTitleNamesTheSection()
    {
        string title = ContractLoader.LoadJson("shared-rules.json")["scheduledDeployRefusals"]!["dialogRowsOnWindows"]!["title"]!.ToString();
        Assert.Equal(title.Replace("{course}", "ICS3U").Replace("{section}", "2"), ScheduledDeploy.DialogTitle("ICS3U", 2));
        Assert.StartsWith(ScheduledDeploy.DialogName, title);
        Assert.Contains("Title = ScheduledDeploy.DialogTitle(course.Code, number),", TheDialogsSource());
    }

    /// <summary>Every place that says what the PC needs also says to stay signed in, in the contract's words (#1179, ruling 257.2).</summary>
    [Fact]
    public void EveryPlaceThatSaysWhatThePCNeedsSaysToStaySignedIn()
    {
        var refusals = ContractLoader.LoadJson("shared-rules.json")["scheduledDeployRefusals"]!;
        var words = refusals["staySignedInOnWindows"]!;
        Assert.Equal(words["clockBesideASection"]!.ToString(), ScheduledDeploy.WhatTheClockSaysItNeeds);
        Assert.Equal(words["assistantAsksAndAnswers"]!.ToString(), ScheduledDeploy.AwakeThenWithTheLidOpen);
        Assert.Equal(words["assistantPlanList"]!.AsArray().Select(need => need!.ToString()), ScheduledDeploy.WhatThePlanSaysItNeeds);

        string[] plan = Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow).Describe().Split('\n');
        Assert.Equal(ScheduledDeploy.WhatThePlanSaysItNeeds.Select(need => "  • " + need), plan.Where(line => line.StartsWith("  • ", StringComparison.Ordinal)));

        Assert.Contains("the teacher signed in", Plantoir.Mcp.McpInstructions.Text);
        string sidebar = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        Assert.Contains("\"Right-click to cancel. \" + Plantoir.Core.Assist.ScheduledDeploy.WhatTheClockSaysItNeeds", sidebar);
    }

    /// <summary>The source of the sidebar's dialog, from its signature to its end.</summary>
    private static string TheDialogsSource()
    {
        string sidebar = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")).Replace("\r\n", "\n");
        int start = sidebar.IndexOf("private async void AskWhenToDeploy(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        return sidebar[start..sidebar.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private AssistWorkspace Open() => new(_folder, _launcher);

    /// <summary>Nothing is known of the saved tokens, whatever this machine or another test holds.</summary>
    private AssistWorkspace OpenKnowingNoTokens() => new(_folder, _launcher)
    {
        TokenStates = DeployTokenPanelTests.Knowing(DeployAccountNeed.TokenState.Unknown, DeployAccountNeed.TokenState.Unknown),
    };

    private static DateTime Tomorrow => DateTime.Now.AddDays(1).Date.AddHours(6).AddMinutes(30);

    // ---- The guard both doors share --------------------------------------

    [Fact]
    public void TheSameRefusalsApplyWhereverTheDeployIsScheduledFrom()
    {
        // The sidebar's "Schedule Deploy…" and the assistant's schedule_deploy
        // call ONE checker. A refusal only one of them made would be a refusal
        // a teacher could walk around by using the other door.
        var course = Open().Course("ICS3U");
        var now = new DateTime(2026, 8, 14, 9, 0, 0);

        Assert.Contains("has already passed",
            ScheduledDeploy.Problem(course, 1, now.AddHours(-1), now));
        Assert.Null(ScheduledDeploy.Problem(course, 1, now.AddDays(1), now));
    }

    /// <summary>
    /// Told apart from every other reason, because its line is red with the red
    /// circle where theirs is grey (ruling 286.2): a time that has passed is
    /// said before a section never deployed, and is the only one that is so.
    /// </summary>
    [Fact]
    public void OnlyATimeThatHasPassedIsSaidToHavePassed()
    {
        var course = Open().Course("ICS3U");
        var now = new DateTime(2026, 8, 14, 9, 0, 0);
        foreach (int neverDeployed in new[] { 1, 2 })
        {
            foreach (DateTime when in new[] { now.AddHours(-1), now })
            {
                Assert.True(ScheduledDeploy.TimeHasPassed(course, when, now));
                Assert.EndsWith("has already passed. Pick a time still to come.", ScheduledDeploy.Problem(course, neverDeployed, when, now));
            }
            Assert.False(ScheduledDeploy.TimeHasPassed(course, now.AddMinutes(1), now));
            Assert.DoesNotContain("has already passed", ScheduledDeploy.Problem(course, neverDeployed, now.AddMinutes(1), now) ?? "");
        }
    }

    [Fact]
    public void ASectionNeverDeployedCannotBeScheduled()
    {
        // deploy.py would ask what to call the website, and at 6:30 in the
        // morning nobody is there to answer — it would simply wait.
        File.Delete(Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites", "section1.json"));
        var course = Open().Course("ICS3U");
        var now = new DateTime(2026, 8, 14, 9, 0, 0);

        string? problem = ScheduledDeploy.Problem(course, 1, now.AddDays(1), now);

        Assert.Contains("has never been deployed", problem);
        Assert.Contains("Nobody would be there to answer", problem);
    }

    [Fact]
    public void ASwitchedDestinationIsNotConsideredDeployedJustBecauseTheOldOneWas()
    {
        // The divergence this regression-tests (documentation/07-deployment.md,
        // contracts/file-formats.json → firstDeployMarkers): a course
        // deployed to Netlify (leaving a .netlify_sites marker) and then
        // switched to Cloudflare has NEVER been deployed to Cloudflare, and
        // its first Cloudflare deploy will ask what to call the site. The
        // .netlify_sites marker from the OLD destination is left in place
        // (nothing deletes it on a switch), so the check must read the
        // marker for the destination the course is configured for NOW, not
        // any marker it happens to find.
        Assert.True(File.Exists(Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites", "section1.json")));
        File.WriteAllText(Path.Combine(_folder, "courses", "ICS3U", "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "deploy_target": "cloudflare_pages",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);
        var course = Open().Course("ICS3U");
        var now = new DateTime(2026, 8, 14, 9, 0, 0);

        string? problem = ScheduledDeploy.Problem(
            course, 1, now.AddDays(1), now, cloudflareAccountID: "0123456789abcdef0123456789abcdef");

        // The PRIMARY-destination wording doesn't name the destination (only
        // an ADDITIONAL destination's refusal does) — the case that matters
        // here is that this refuses at all, rather than reading the leftover
        // Netlify marker as proof Cloudflare has already been deployed.
        Assert.Contains("has never been deployed", problem);
    }

    [Fact]
    public void ACloudflareCourseCannotBeScheduled()
    {
        File.WriteAllText(Path.Combine(_folder, "courses", "ICS3U", "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "deploy_target": "cloudflare_pages",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);
        var course = Open().Course("ICS3U");
        var now = new DateTime(2026, 8, 14, 9, 0, 0);

        // The account ID lives in Plantoir's settings, and an unattended run
        // has no way to be given it.
        // The one text every way to deploy gives (ruling 154, deployTokens.deployGreyed).
        Assert.Equal(new DeployAccountNeed(DeployAccountNeed.Kind.AccountIDMissing, DeployTokenDestination.Cloudflare).AsText,
            ScheduledDeploy.Problem(course, 1, now.AddDays(1), now));
    }

    [Fact]
    public void PlanScheduledDeployReadsTheRealCloudflareAccountIdRatherThanAlwaysRefusing()
    {
        // Found while auditing this feature for mac parity: PlanScheduledDeploy
        // called ScheduledDeploy.Problem with no cloudflareAccountID argument
        // at all, so it defaulted to "" — a Cloudflare-destination course
        // scheduled through the assistant always refused with "Paste your
        // Cloudflare Account ID," even when one was correctly configured in
        // Plantoir's own settings. CloudflareAccountIdOverrideForTests stands
        // in for AppSettings.Load() here so the assertion does not depend on
        // whatever is (or isn't) in the real machine's settings.json.
        File.WriteAllText(Path.Combine(_folder, "courses", "ICS3U", "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "deploy_target": "cloudflare_pages",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);
        Directory.CreateDirectory(Path.Combine(_folder, "courses", "ICS3U", ".cloudflare_sites"));
        File.WriteAllText(Path.Combine(_folder, "courses", "ICS3U", ".cloudflare_sites", "section1.json"), "{}");

        AssistWorkspace.CloudflareAccountIdOverrideForTests = () => "0123456789abcdef0123456789abcdef";
        try
        {
            var plan = OpenKnowingNoTokens().PlanScheduledDeploy("ICS3U", 1, Tomorrow);
            Assert.True(plan.Describe().Length > 0);   // did not throw AssistRefusal
        }
        finally
        {
            AssistWorkspace.CloudflareAccountIdOverrideForTests = null;
        }
    }

    [Fact]
    public void PlanScheduledDeployStillRefusesWithNoCloudflareAccountIdConfigured()
    {
        File.WriteAllText(Path.Combine(_folder, "courses", "ICS3U", "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "deploy_target": "cloudflare_pages",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);

        AssistWorkspace.CloudflareAccountIdOverrideForTests = () => "";
        try
        {
            var refusal = Assert.Throws<AssistRefusal>(
                () => OpenKnowingNoTokens().PlanScheduledDeploy("ICS3U", 1, Tomorrow));
            Assert.Equal(new DeployAccountNeed(DeployAccountNeed.Kind.AccountIDMissing, DeployTokenDestination.Cloudflare).AsText,
                refusal.Message);
        }
        finally
        {
            AssistWorkspace.CloudflareAccountIdOverrideForTests = null;
        }
    }

    [Fact]
    public void ATimeThatHasPassedIsRefused()
    {
        var refusal = Assert.Throws<AssistRefusal>(
            () => Open().PlanScheduledDeploy("ICS3U", 1, DateTime.Now.AddHours(-1)));

        Assert.Contains("has already passed", refusal.Message);
    }

    [Fact]
    public void ItSaysWhatMustBeTrueOfTheComputer()
    {
        string described = Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow).Describe();

        // Said up front, because the alternative is a teacher walking into
        // class to find yesterday's site still up.
        Assert.Contains("switched on, and awake", described);
        Assert.Contains("lid open", described);
        Assert.Contains("Plantoir does not wake the computer up", described);
        // #547 (the mac's #521): the deploy needs the computer AWAKE, not on
        // mains — the task is registered to run on battery — so the cable
        // bullet must not creep back. The battery line is said instead, as a
        // line of its own after the list, where the mac says its own.
        Assert.DoesNotContain("plugged in", described);
        Assert.Contains(ScheduledDeploy.OnBatterySleepsSooner, described.Split('\n'));
        // #554, measured 2026-10-31 on a Lenovo 20QES70500 (i5-8365U, Windows
        // 11 Pro 26200): a PC asleep at the moment ran the deploy when it next
        // woke (StartWhenAvailable), so "nothing happens" was untrue. The
        // sentence says the late run and the window that stops it, for a PC
        // that was switched off too (ruling 223.16).
        Assert.DoesNotContain("nothing happens", described);
        Assert.Contains("If it is off or asleep at that time, Windows deploys the next time the PC is on and you are signed in.", described);
        Assert.DoesNotContain("next wakes", described);
        Assert.Contains("If that is more than 1 week late, the deploy is cancelled, and the site stays as it is.", described);
    }

    [Fact]
    public void ItNamesTheCoursesOwnLatenessWindow()
    {
        string config = Path.Combine(_folder, "courses", "ICS3U", "course_config.json");
        File.WriteAllText(config, File.ReadAllText(config).Replace(
            "\"num_sections\": 1,", "\"num_sections\": 1, \"scheduled_deploy_may_run_late_days\": 1,"));

        string described = Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow).Describe();

        Assert.Contains("If that is more than 1 day late, the deploy is cancelled", described);
    }

    [Fact]
    public void TheWindowIsSaidInTheSettingsOwnWords()
    {
        var rule = ContractLoader.LoadJson("shared-rules.json")["scheduledDeployCancellation"]!;
        var choices = rule["wording"]!["settingChoices"]!.AsObject();
        var offered = rule["theSetting"]!["offered"]!.AsArray();

        Assert.Equal(offered.Count, choices.Count);
        foreach (var days in offered)
            Assert.Equal((string)choices[days!.ToString()]!, ScheduledDeploy.WindowInWords((int)days!));
    }

    /// <summary>What becomes of it on a PC off or asleep then, as the assistant's plan says it: the contract's sentence (ruling 223.16), the same in a club, since it names no class.</summary>
    [Fact]
    public void ThePlanSaysWhatBecomesOfItOnAPcThatIsAsleep()
    {
        var closing = ContractLoader.LoadJson("shared-rules.json")["scheduledDeployRefusals"]!["planClosing"]!;
        string template = closing["whenAsleepThenOnWindows"]!.ToString();
        foreach (int days in Plantoir.Core.Models.CourseConfiguration.OfferedMayRunLateDays)
            Assert.Equal(template.Replace("{window}", ScheduledDeploy.WindowInWords(days)), ScheduledDeploy.WhenAsleepAtThatTime(days));
        Assert.Contains("Plantoir does not wake the computer up. " + ScheduledDeploy.WhenAsleepAtThatTime(7),
                        Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow).Describe().Split('\n').Select(line => line.TrimEnd('\r')));
    }

    /// <summary>Under the day and the time the dialog has the rows and no paragraph: the Netlify note and the reason are its only other words.</summary>
    [Fact]
    public void TheDialogSaysItsFactsInRowsAndNoParagraph()
    {
        string dialog = TheDialogsSource();
        Assert.Contains("FactsQuestionDialog.TheFacts(ScheduledDeploy.DialogRows(course.Configuration), \"scheduleDeploy\");", dialog);
        Assert.Contains("new ScrollViewer { Content = facts, IsTabStop = true };", dialog);
        Assert.Contains("AutomationProperties.SetName(factsScroller, (string)dialog.Title);", dialog);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(dialog, @"new TextBlock\b").Count);
        // The day, the time, the reason, the note and the facts: a paragraph made by a helper would be a sixth.
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(dialog, @"body\.Children\.").Count);
        Assert.Contains("Content = new ScrollViewer { Content = body },", dialog);
        Assert.DoesNotContain("OnBatterySleepsSooner", dialog);
        Assert.DoesNotContain("WhenAsleepAtThatTime", dialog);
        Assert.Contains("FormBuilders.LabeledRow(ScheduledDeploy.DeployAtLabel, day)", dialog);
        Assert.Contains("AutomationProperties.SetName(time, ScheduledDeploy.DeployAtLabel);", dialog);
    }

    /// <summary>
    /// The dialog's order is the Mac's: the day, the time, the reason, the cost, and last the facts, which are
    /// the one part that scrolls, so a small window never cuts off the time or the reason Schedule is grey.
    /// </summary>
    [Fact]
    public void TheDialogPutsTheTimeAndTheReasonBeforeTheFactsWhichScroll()
    {
        string sidebar = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        int last = -1;
        foreach (string added in new[]
                 {
                     "body.Children.Add(FormBuilders.LabeledRow(ScheduledDeploy.DeployAtLabel, day));", "body.Children.Add(time);",
                     "body.Children.Add(StatusColour.WithItsMarkWhenItFailed(warning));", "body.Children.Add(note);", "body.Children.Add(factsScroller);",
                     "DialogScroller.KeepTheRestOnScreen(dialog, body, factsScroller);",
                 })
        {
            int at = sidebar.IndexOf(added, StringComparison.Ordinal);
            Assert.True(at > last, added + " is gone or out of the Mac's order");
            last = at;
        }

        // At the smallest window (900 x 600 epx, a root of 563) the facts give way, and are never less than two lines.
        Assert.Equal(563 - PlanTableLayout.TitleAndButtons - 250, PlanTableLayout.LeftToScroll(563, 250));
        Assert.Equal(PlanTableLayout.FewestToScroll, PlanTableLayout.LeftToScroll(563, 380));
        // A button whose label takes a second line takes its height from what scrolls; a dialog with less than usual gives nothing more.
        Assert.Equal(PlanTableLayout.LeftToScroll(563, 250) - 19, PlanTableLayout.LeftToScroll(563, 250, PlanTableLayout.TitleAndButtons + 19));
        Assert.Equal(PlanTableLayout.LeftToScroll(563, 250), PlanTableLayout.LeftToScroll(563, 250, 90));
        // A dialog is never taller than 756, however tall the window.
        Assert.Equal(PlanTableLayout.LeftToScroll(PlanTableLayout.DialogMaxHeight, 250), PlanTableLayout.LeftToScroll(1400, 250));
    }

    [Fact]
    public void AnUnpublishedClassIsCaughtBeforeTheDeployIsScheduled()
    {
        ClassPage("Unit 2, Day 3", published: false);

        var plan = Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow, new[] { "Unit 2, Day 3" });

        // The failure this exists to prevent: a deploy that runs perfectly at
        // half six and ships a site without tomorrow's class.
        Assert.Equal(("Unit 2, Day 3", (bool?)false), Assert.Single(plan.ClassesNamed));
        Assert.Contains("Unit 2, Day 3 — hidden, so the deploy would ship without it.", plan.Describe());
    }

    [Fact]
    public void APublishedClassRaisesNothing()
    {
        ClassPage("Unit 2, Day 3", published: true);

        var plan = Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow, new[] { "Unit 2, Day 3" });

        Assert.Equal(("Unit 2, Day 3", (bool?)true), Assert.Single(plan.ClassesNamed));
        Assert.DoesNotContain("ship without it", plan.Describe());
    }

    // ---- What an outside assistant passes as `classes` (#469) ---------------

    [Fact]
    public void ClassesAreSplitOnSemicolonsSoATitleWithACommaSurvives()
    {
        // Nearly every class page is called "Unit 2, Day 3". Until #469 this
        // server split `classes` on commas, so the list below was four titles,
        // none of which exists, and the plan could not say the second one was
        // unpublished — the one thing it is there to catch.
        ClassPage("Unit 2, Day 3", published: true);
        ClassPage("Unit 2, Day 4", published: false);
        var tools = new PlantoirTools(Open());
        string when = Tomorrow.ToString(ScheduledDeploy.WrittenForm, CultureInfo.InvariantCulture);

        string planned = tools.PlanScheduledDeploy("ICS3U", 1, when, classes: "Unit 2, Day 3; Unit 2, Day 4").Detail();

        Assert.Contains("Unit 2, Day 4 — hidden, so the deploy would ship without it.", planned);
        Assert.DoesNotContain("Unit 2, Day 3 — hidden", planned);
        Assert.Equal(new[] { "Unit 2, Day 3", "Unit 2, Day 4" },
                     PlantoirTools.ClassTitles("Unit 2, Day 3; Unit 2, Day 4"));
        // A line break separates too, the way the mac's runner reads it.
        Assert.Equal(new[] { "Unit 2, Day 3", "Unit 2, Day 4" },
                     PlantoirTools.ClassTitles("Unit 2, Day 3\r\nUnit 2, Day 4\n"));
    }

    [Fact]
    public void ClassDatesAreReadAlikeWhicheverSeparatorTheAssistantUses()
    {
        // The descriptions say semicolons since #469 (the contract's text), and
        // an assistant that learned the old "commas or spaces" wording must
        // not be broken by that: the dates runner stays forgiving.
        var tools = new PlantoirTools(Open());
        string first = DateText.Iso(DateOnly.FromDateTime(DateTime.Now.AddDays(7)));
        string second = DateText.Iso(DateOnly.FromDateTime(DateTime.Now.AddDays(9)));

        string semicolons = tools.PlanRememberTimetable("ICS3U", 1, $"{first}; {second}").Detail();
        string commas = tools.PlanRememberTimetable("ICS3U", 1, $"{first}, {second}").Detail();
        string spaces = tools.PlanRememberTimetable("ICS3U", 1, $"{first} {second}").Detail();

        Assert.DoesNotContain("aren't dates I can read", semicolons);
        Assert.Equal(semicolons, commas);
        Assert.Equal(semicolons, spaces);
    }

    [Fact]
    public void ThePlanNamesTheDestinationAndTheTime()
    {
        string described = Open().PlanScheduledDeploy("ICS3U", 1, Tomorrow).Describe();

        Assert.Contains("ICS3U Section 1", described);
        Assert.Contains("Netlify", described);
        Assert.Contains("6:30", described);
    }

    [Fact]
    public void TheTaskNameIsPerSectionAndPerWorkingFolder()
    {
        // #309: section 1 and section 2 differ, and so do two working folders.
        string one = TaskScheduling.NameFor("ICS3U", 1, _folder);
        Assert.NotEqual(one, TaskScheduling.NameFor("ICS3U", 2, _folder));
        Assert.NotEqual(one, TaskScheduling.NameFor("ICS3U", 1, Path.Combine(_folder, "last year")));
        Assert.StartsWith("Plantoir deploy ICS3U section 1 ", one);
    }
}
