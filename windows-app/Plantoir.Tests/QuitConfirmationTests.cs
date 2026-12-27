using System.Diagnostics;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #231 (mac #220, #232): quitting asks before leaving a publish or a preview
/// build unfinished, never for a preview merely open, never while Windows is
/// ending the session; and the quit path's release, though it runs only
/// without a native runtime, refuses to stop anything it cannot prove idle.
/// </summary>
[Collection(SharedActivityState.Name)]
public class QuitConfirmationTests
{
    [Fact]
    public void EveryQuitCaseIsDecidedAsTheContractSays()
    {
        var block = ContractLoader.LoadJson("shared-rules.json")["quittingWhileWorkIsUnderWay"]!;
        // Adopted here (#231): the block names no platform any more.
        Assert.Null(block["appliesOn"]);

        var cases = block["cases"]!.AsArray();
        Assert.True(cases.Count >= 9, $"only {cases.Count} cases");

        foreach (var c in cases)
        {
            var given = c!["given"]!;
            var underWay = new QuitConfirmation.UnderWay
            {
                Deploys = Sections("ADA1O", given["publishesUnderWay"]!.GetValue<int>()),
                PreviewsOpen = given["previewsOpen"]!.GetValue<int>(),
                PreviewBuilds = Sections("ENG2D", given["previewsBeingBuilt"]!.GetValue<int>()),
                Copies = Enumerable.Repeat("SCH3U", given["copiesBeingSaved"]?.GetValue<int>() ?? 0).ToList(),
                DeployedFoldersShown = given["deployedFoldersShown"]?.GetValue<int>() ?? 0,
                SetUps = Enumerable.Repeat("Claude Code", given["assistantsBeingSetUp"]?.GetValue<int>() ?? 0).ToList(),
            };
            Assert.True(c["expectAsk"]!.GetValue<bool>() == QuitConfirmation.ShouldAsk(underWay, ReasonOf(given)), $"\"{c["name"]}\"");
        }
    }

    private static QuitConfirmation.Reason ReasonOf(JsonNode given) => given["quitReason"]!.ToString() switch
    {
        "theTeacherAskedToQuit" => QuitConfirmation.Reason.TheTeacherAskedToQuit,
        "theMacIsLoggingOutOrShuttingDown" => QuitConfirmation.Reason.TheSystemIsEnding,
        var other => throw new InvalidOperationException($"unknown quitReason {other}"),
    };

    /// <summary>Sections 1, 2, … of one course, as <c>casesHow</c> says.</summary>
    private static IReadOnlyList<QuitConfirmation.SectionAtWork> Sections(string course, int count) =>
        Enumerable.Range(1, count).Select(section => new QuitConfirmation.SectionAtWork(course, section)).ToList();

    private static List<string> Names(JsonNode? list) =>
        list is null ? new List<string>() : list.AsArray().Select(name => name!.ToString()).ToList();

    private static JsonNode ShareBlock() =>
        ContractLoader.LoadJson("shared-rules.json")["quittingWhileWorkIsUnderWay"]!["whileUnitPlansAreShared"]!;

    /// <summary>
    /// #992, ruling 207: the title, the sentence, the rows and the trail line
    /// of every case, exactly. The kinds this app cannot do yet run through the
    /// same rule; that nothing records them is
    /// <see cref="EveryKindThisAppCanDoIsHandedToTheQuestion"/>'s to say.
    /// </summary>
    [Fact]
    public void EveryQuestionIsAssembledAsTheContractSays()
    {
        var cases = ShareBlock()["cases"]!.AsArray();
        Assert.True(cases.Count >= 21, $"only {cases.Count} cases");
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            var given = c["given"]!;
            var underWay = new QuitConfirmation.UnderWay
            {
                Deploys = Sections("ADA1O", given["sectionPublishesUnderWay"]!.GetValue<int>()),
                Shares = Names(given["sharesUnderWay"]),
                PasswordChanges = Names(given["passwordChangesUnderWay"]),
                Stops = Names(given["stopsUnderWay"]),
                SharesPastTakingBack = Names(given["sharesPastTakingBack"]),
                LaterTries = Names(given["laterTriesUnderWay"]),
                PreviewBuilds = Sections("ENG2D", given["previewsBeingBuilt"]!.GetValue<int>()),
                Copies = Enumerable.Repeat("SCH3U", given["copiesBeingSaved"]!.GetValue<int>()).ToList(),
                SetUps = Names(given["assistantsBeingSetUp"]),
            };
            bool asks = c["expectAsk"]!.GetValue<bool>();
            Assert.True(asks == QuitConfirmation.ShouldAsk(underWay, ReasonOf(given)), name);
            if (!asks) continue;
            var (title, message) = QuitConfirmation.Question(underWay);
            Assert.True(c["expectQuestion"]!.ToString() == title, $"{name}: {title}");
            Assert.True(c["expectMessage"]!.ToString() == message, $"{name}: {message}");
            var expected = (c["expectRows"]?.AsArray() ?? new JsonArray())
                .Select(row => new FactsQuestionRow(row![0]!.ToString(), row[1]!.ToString())).ToList();
            Assert.True(expected.SequenceEqual(QuitConfirmation.Rows(underWay)), $"{name}: {string.Join("; ", QuitConfirmation.Rows(underWay))}");
            Assert.Equal(c["expectTrailKept"]!.ToString(), QuitConfirmation.TrailLine(underWay, quitAnyway: false));
            Assert.Equal(c["expectTrailQuit"]!.ToString(), QuitConfirmation.TrailLine(underWay, quitAnyway: true));
        }
    }

    /// <summary>Every row's label, for one and for several, and what it says of quitting.</summary>
    [Fact]
    public void EveryRowIsTheContracts()
    {
        var rows = ShareBlock()["words"]!["rows"]!.AsObject();
        var doing = new Dictionary<string, Func<int, QuitConfirmation.UnderWay>>
        {
            ["deploys"] = count => new() { Deploys = Sections("SNC2D", count) },
            ["shares"] = count => new() { Shares = Courses(count) },
            ["passwordChanges"] = count => new() { PasswordChanges = Courses(count) },
            ["stops"] = count => new() { Stops = Courses(count) },
            ["previews"] = count => new() { PreviewBuilds = Sections("SNC2D", count) },
            ["copies"] = count => new() { Copies = Courses(count) },
            ["setUps"] = count => new() { SetUps = Courses(count) },
        };
        Assert.Equal(rows.Select(row => row.Key), doing.Keys);
        int place = 0;
        foreach (var (kind, words) in rows)
        {
            foreach (int count in new[] { 1, 2 })
            {
                // Another kind beside it, so there are rows; the deploys' is a copy.
                var underWay = kind == "deploys" ? doing[kind](count) with { Copies = Courses(1) }
                                                 : doing[kind](count) with { Deploys = Sections("ADA1O", 1) };
                string label = words![count == 1 ? "one" : "several"]!.ToString()
                    .Replace("{course}", "SNC2D").Replace("{tool}", "SNC2D").Replace("{section}", "1").Replace("{n}", "2");
                var drawn = QuitConfirmation.Rows(underWay);
                Assert.Equal(2, drawn.Count);
                Assert.Equal(new FactsQuestionRow(label, words["ifYouQuit"]!.ToString()), drawn[place == 0 ? 0 : 1]);
            }
            place++;
        }
        // A share past its point of no return says so in its row (ruling 211.2).
        var past = new QuitConfirmation.UnderWay { Deploys = Sections("ADA1O", 1), Shares = Courses(1), SharesPastTakingBack = Courses(1) };
        Assert.Equal(rows["shares"]!["ifYouQuitPastTakingBack"]!.ToString(), QuitConfirmation.Rows(past)[1].Value);
    }

    /// <summary>
    /// Ruling 209.11: a share Plantoir puts back by itself is no part of a quit.
    /// An update still waits for it, and says what it always has.
    /// </summary>
    [Fact]
    public void ALaterTryIsNoneOfAQuitsBusiness()
    {
        CourseActivity.Reset();
        try
        {
            using (CourseActivity.BeginPlanWork(@"C:\wf", "SNC2D", PlanWork.Sharing, () => true, isALaterTry: true))
            {
                var underWay = CourseActivity.UnderWay();
                Assert.Equal(new[] { "SNC2D" }, underWay.LaterTries);
                Assert.Equal(0, underWay.Publishes);
                Assert.Empty(underWay.SharesPastTakingBack);
                Assert.False(QuitConfirmation.ShouldAsk(underWay, QuitConfirmation.Reason.TheTeacherAskedToQuit));
                Assert.Equal("a deploy", QuitConfirmation.WhatIsUnderWay(underWay));
                Assert.True(CourseActivity.IsPublishing(@"C:\wf", "SNC2D"), "the course is still held");
                using (CourseActivity.BeginPlanWork(@"C:\wf", "ICS3U", PlanWork.Sharing, () => false))
                    Assert.Equal(new[] { "ICS3U" }, CourseActivity.UnderWay().Shares);
            }
            Assert.Equal(new QuitConfirmation.UnderWay(), CourseActivity.UnderWay());
        }
        finally { CourseActivity.Reset(); }
        string gate = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Services", "UpdatePrompts.cs"));
        Assert.Contains("underWay.Publishes + underWay.LaterTries.Count", gate);
    }

    private static List<string> Courses(int count) => new[] { "SNC2D", "ICS3U" }.Take(count).ToList();

    [Fact]
    public void EveryWordOfTheQuestionIsTheContracts()
    {
        var words = ShareBlock()["words"]!;
        var said = new Dictionary<string, string>
        {
            ["question"] = QuitConfirmation.QuestionTemplate,
            ["deployingOne"] = QuitConfirmation.DeployingOne,
            ["deployingSeveral"] = QuitConfirmation.DeployingSeveral,
            ["sharingOne"] = QuitConfirmation.SharingOne,
            ["sharingSeveral"] = QuitConfirmation.SharingSeveral,
            ["changingPasswordOne"] = QuitConfirmation.ChangingPasswordOne,
            ["changingPasswordSeveral"] = QuitConfirmation.ChangingPasswordSeveral,
            ["stoppingOne"] = QuitConfirmation.StoppingOne,
            ["stoppingSeveral"] = QuitConfirmation.StoppingSeveral,
            ["listSeparator"] = QuitConfirmation.ListSeparator,
            ["lastSeparator"] = QuitConfirmation.LastSeparator,
            ["messageOne"] = QuitConfirmation.MessageOne,
            ["deployClause"] = QuitConfirmation.DeployClause,
            ["passwordClause"] = QuitConfirmation.PasswordClause,
            ["stopClause"] = QuitConfirmation.StopClause,
            ["deployMessage"] = QuitConfirmation.Question(new() { Deploys = Sections("ADA1O", 1) }).Message,
            ["trailLine"] = QuitConfirmation.TrailTemplate,
            ["shareMessage"] = QuitConfirmation.ShareMessage,
            ["shareMessagePastTakingBack"] = QuitConfirmation.ShareMessagePastTakingBack,
            ["severalThingsTitle"] = QuitConfirmation.SeveralThingsTitle,
            ["severalThingsMessage"] = QuitConfirmation.SeveralThingsMessage,
        };
        // Every key but `rows`, which EveryRowIsTheContracts reads.
        Assert.Equal(words.AsObject().Select(word => word.Key).Where(key => key != "rows").OrderBy(key => key, StringComparer.Ordinal),
                     said.Keys.OrderBy(key => key, StringComparer.Ordinal));
        foreach (var (key, sentence) in said) Assert.True(words[key]!.ToString() == sentence, $"{key}: {sentence}");

        var settingUp = ContractLoader.LoadJson("shared-rules.json")["quittingWhileWorkIsUnderWay"]!["whileAnAssistantIsSetUp"]!["words"]!;
        Assert.Equal(settingUp["settingUpOne"]!.ToString(), QuitConfirmation.SettingUpOne);
        Assert.Equal(settingUp["settingUpSeveral"]!.ToString(), QuitConfirmation.SettingUpSeveral);
        Assert.Equal(settingUp["message"]!.ToString(), QuitConfirmation.Question(new() { SetUps = Courses(1) }).Message);
    }

    /// <summary>
    /// The rule can name seven kinds of work; the app hands it the ones it can
    /// do. The rest are held by name against the issue that brings each, and
    /// this goes red the day one is filled in and still held.
    /// </summary>
    [Fact]
    public void EveryKindThisAppCanDoIsHandedToTheQuestion()
    {
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string filled = File.ReadAllText(Path.Combine(root, "Plantoir.Core", "Models", "CourseActivity.cs"))
                        + File.ReadAllText(Path.Combine(root, "Plantoir", "MainWindow.xaml.cs"));
        var members = new Dictionary<string, string>
        {
            ["deploys"] = "Deploys", ["shares"] = "Shares", ["passwordChanges"] = "PasswordChanges", ["stops"] = "Stops",
            ["previews"] = "PreviewBuilds", ["copies"] = "Copies", ["setUps"] = "SetUps",
        };
        var kinds = ShareBlock()["words"]!["rows"]!.AsObject().Select(row => row.Key).ToList();
        Assert.Equal(kinds, members.Keys);
        var here = kinds.Where(kind => System.Text.RegularExpressions.Regex.IsMatch(filled, $@"\b{members[kind]} = ")).ToList();
        var owed = NamedGapLedger.GapsIn(NamedGapLedger.QuitKindsNotRecordedHere, kinds, here);
        Assert.Equal(kinds.Where(kind => !owed.Contains(kind)), here);
    }

    /// <summary>
    /// The window draws the rows with the one dialog every question with facts
    /// uses, under the same two buttons, and names the copies from its own
    /// courses.
    /// </summary>
    [Fact]
    public void TheWindowDrawsARowForEachThing()
    {
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs")).Replace("\r\n", "\n");
        Assert.Matches(@"var rows = QuitConfirmation\.Rows\(underWay\);\s*ContentDialog dialog;\s*if \(rows\.Count > 0\)", window);
        Assert.Matches(@"dialog = FactsQuestionDialog\.Make\(\s*new FactsQuestion\(title, message, rows, QuitConfirmation\.QuitAnyway, QuitConfirmation\.KeepWorking\),\s*""quitQuestionDialog""\);", window);
        var row = new FactsQuestionRow("Saving a copy of SCH3U", "The copy could be left unfinished");
        Assert.Equal("Saving a copy of SCH3U:", row.DrawnLabel);
        Assert.Equal("Saving a copy of SCH3U, The copy could be left unfinished", row.Spoken);
    }

    /// <summary>
    /// A Close that waited for another dialog (#1022): asked when work is still
    /// under way, and never a quit unasked when it has ended meanwhile.
    /// </summary>
    [Fact]
    public async Task ACloseThatWaitedNeverQuitsUnasked()
    {
        int asked = 0;
        Func<bool, Func<Task<bool>>> answering = quits => () => { asked++; return Task.FromResult(quits); };
        var deploying = new QuitConfirmation.UnderWay { Deploys = Sections("ADA1O", 1) };
        const QuitConfirmation.Reason Teacher = QuitConfirmation.Reason.TheTeacherAskedToQuit;

        Assert.False(await QuitConfirmation.GoesAheadAtItsTurnAsync(new QuitConfirmation.UnderWay(), Teacher, answering(true)));
        Assert.Equal(0, asked);
        Assert.True(await QuitConfirmation.GoesAheadAtItsTurnAsync(deploying, Teacher, answering(true)));
        Assert.False(await QuitConfirmation.GoesAheadAtItsTurnAsync(deploying, Teacher, answering(false)));
        Assert.Equal(2, asked);

        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs")).Replace("\r\n", "\n");
        Assert.Matches(@"underWay = CourseActivity\.UnderWay\(\) with \{[^}]*\};\s*return QuitConfirmation\.GoesAheadAtItsTurnAsync\(underWay, reason, AskAsync\);", window);
    }

    [Fact]
    public void NoButtonIsTheDefaultCancelKeepsWorkingAndAPublishIsNamedFirst()
    {
        // #987: no default button, Escape is Cancel, and Cancel keeps working.
        var buttons = ContractLoader.LoadJson("shared-rules.json")["quittingWhileWorkIsUnderWay"]!["buttons"]!;
        Assert.Null(buttons["default"]);
        Assert.Equal("keepWorking", buttons["escape"]!.ToString());
        Assert.Equal(buttons["titles"]!["keepWorking"]!.ToString(), QuitConfirmation.KeepWorking);
        Assert.Equal(buttons["titles"]!["quitAnyway"]!.ToString(), QuitConfirmation.QuitAnyway);
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        // No default, and the focus starts on Cancel so Enter never quits (#979, measured:
        // with no default WinUI focused Quit Anyway and Enter pressed it).
        Assert.Contains("CloseButtonText = QuitConfirmation.KeepWorking,\n                                    XamlRoot = Content.XamlRoot,\n                                };\n" +
                        "                                // quittingWhileWorkIsUnderWay.buttons: default null, escape keepWorking (#987).\n" +
                        "                                // No default, and the focus starts on Cancel, so Enter never quits (#979).\n" +
                        "                                DialogButtons.AskWithNoDefault(dialog);",
                        window.Replace("\r\n", "\n"));
        // The question names both, the deploy first; the updater's line only the deploy.
        var both = new QuitConfirmation.UnderWay { Deploys = Sections("ADA1O", 1), PreviewBuilds = Sections("ENG2D", 1) };
        Assert.Equal("a deploy", QuitConfirmation.WhatIsUnderWay(both));
        Assert.Equal("deploying Section 1 of ADA1O and building the preview of Section 1 of ENG2D", QuitConfirmation.EverythingUnderWay(both));
        // One kind alone keeps a sentence of its own.
        Assert.Equal(("Plantoir is still building the preview of Section 1 of ENG2D.",
                      "Quitting now could leave it unfinished. Nothing on the class website changes."),
                     QuitConfirmation.Question(new() { PreviewBuilds = Sections("ENG2D", 1) }));
        Assert.Equal(("Plantoir is still saving a copy of SCH3U.",
                      "Quitting now could leave the copy unfinished. Nothing on the class website changes."),
                     QuitConfirmation.Question(new() { Copies = new[] { "SCH3U" } }));
    }

    [Fact]
    public void TheAppsOwnRecordsCountPublishesAndPreviewBuildsNotOpenPreviews()
    {
        CourseActivity.Reset();
        try
        {
            using (CourseActivity.BeginPreviewBuild(@"C:\wf", "ICS3U", 1))
            using (CourseActivity.BeginPublish(@"C:\wf", "ICS3U", 2))
            {
                var underWay = CourseActivity.UnderWay();
                Assert.Equal(1, underWay.Publishes);
                Assert.Equal(1, underWay.PreviewsBeingBuilt);
                // Each by name: the question says which (#992, ruling 207).
                Assert.Equal(new QuitConfirmation.SectionAtWork("ICS3U", 2), Assert.Single(underWay.Deploys));
                Assert.Equal(new QuitConfirmation.SectionAtWork("ICS3U", 1), Assert.Single(underWay.PreviewBuilds));
            }
            Assert.Equal(new QuitConfirmation.UnderWay(), CourseActivity.UnderWay());
        }
        finally { CourseActivity.Reset(); }
    }

    /// <summary>
    /// 873-9d1f (review 3d's MEDIUM 2; the mac's <c>QuitConfirmation.workUnderWay</c>, which counts
    /// <c>CourseActivity.activeCopies</c>): a copy of a course this app is saving off the window's thread (Back Up
    /// Now, the one-section restore, the whole-course restore's archive) makes quitting ask, by the one
    /// <c>_zipping</c> mark every window reads, in the words that already name a copy.
    /// </summary>
    [Fact]
    public void QuittingAsksWhileThisAppSavesACopyOfACourse()
    {
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string window = File.ReadAllText(Path.Combine(root, "Plantoir", "MainWindow.xaml.cs"));
        Assert.Contains("var underWay = CourseActivity.UnderWay() with { Copies = SidebarPane.CopiesBeingSaved(Workspace.Courses), SetUps = App.AssistantSetUps.NamesBeingSetUp };", window);
        string menus = File.ReadAllText(Path.Combine(root, "Plantoir", "Views", "SidebarPane.Menus.cs"));
        Assert.Matches(@"internal static IReadOnlyList<string> CopiesBeingSaved\(IEnumerable<Course> shown\)\s*\{\s*List<string> marks;\s*lock \(_zipping\) marks = _zipping\.ToList\(\);", menus);
        // The code a teacher reads, not a reference course's folder name (the mac's displayCode).
        Assert.Contains("codes.Add(course is null ? code : ReferenceCourse.ShownCode(course));", menus);
        string rule = File.ReadAllText(Path.Combine(root, "Plantoir.Core", "Models", "QuitConfirmation.cs"));
        Assert.DoesNotContain("the count is always zero here", rule);

        var oneCopy = new QuitConfirmation.UnderWay { Copies = new[] { "SCH3U" } };
        Assert.True(QuitConfirmation.ShouldAsk(oneCopy, QuitConfirmation.Reason.TheTeacherAskedToQuit));
        Assert.False(QuitConfirmation.ShouldAsk(oneCopy, QuitConfirmation.Reason.TheSystemIsEnding));
    }

    // ---- The release, hardened (dead while a native runtime is present) ------

    [Fact]
    public void TheReleaseAsksDockerToAnswerAndRefusesWhileALauncherRuns()
    {
        var recorded = new List<string[]>();
        FolderContainers.CommandRunnerOverride = recorded.Add;
        try
        {
            FolderContainers.ReleaseEverythingAtQuit(new[] { @"C:\Windows" });
            if (recorded.Count == 0) return;   // a native runtime beside the tests: nothing to release
            string[] command = Assert.Single(recorded);
            string joined = string.Join(" ", command);
            // Programs by their System32 path, never by name.
            Assert.Equal(FolderContainers.PowerShell, command[0]);
            Assert.Contains(FolderContainers.Wsl, joined);
            // An emptiness check that must ANSWER to count as idle.
            Assert.Contains("rc -eq 0", joined);
            Assert.Contains("$LASTEXITCODE -eq 0", joined);
            // Nothing stopped while a launcher for the folder runs.
            Assert.Contains("Get-CimInstance Win32_Process", joined);
        }
        finally { FolderContainers.CommandRunnerOverride = null; }
    }

    /// <summary>
    /// The launcher check, asked of Windows' real process list: a powershell
    /// running this folder's preview.ps1 counts, the same folder's --stop run
    /// does not, and a folder whose name holds wildcard and regex characters
    /// is matched literally; so is one whose name holds a curly apostrophe,
    /// which PowerShell reads as a single quote (#1112).
    /// </summary>
    [Theory]
    [InlineData("C++ 26(27) [quit]")]
    [InlineData("Mr O’Brien’s ‘quit’ it's café `$x; a&b ")]
    public void ALauncherForTheFolderIsSeenAndItsOwnStopIsNot(string name)
    {
        if (!OperatingSystem.IsWindows()) return;
        string folder = Path.Combine(Path.GetTempPath(), name + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        string script = Path.Combine(folder, "preview.ps1");
        File.WriteAllText(script, "Write-Output 'running'\nStart-Sleep -Seconds 60");
        Process? building = null, stopping = null;
        try
        {
            Assert.False(Ask(folder), "nothing is running yet");

            stopping = Start(script, "ICS3U", "1", "--stop");
            Assert.False(Ask(folder), "the launcher's own --stop run must not count");

            building = Start(script, "ICS3U", "1", "--build-only");
            Assert.True(Ask(folder), "a build of this folder must count");
        }
        finally
        {
            foreach (var p in new[] { building, stopping })
                try { p?.Kill(entireProcessTree: true); } catch { }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    private static Process Start(string script, params string[] arguments)
    {
        var info = new ProcessStartInfo(FolderContainers.PowerShell) { CreateNoWindow = true, UseShellExecute = false };
        foreach (string a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }.Concat(arguments))
            info.ArgumentList.Add(a);
        info.RedirectStandardOutput = true;
        var process = Process.Start(info)!;
        // The script is running, so Windows lists the process with its command line.
        Task<string?> firstWord = process.StandardOutput.ReadLineAsync();
        Assert.True(firstWord.Wait(TimeSpan.FromSeconds(60)) && firstWord.Result == "running", "the launcher never ran");
        return process;
    }

    private static bool Ask(string folder)
    {
        var info = new ProcessStartInfo(FolderContainers.PowerShell)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
        };
        foreach (string a in new[] { "-NoProfile", "-Command", "if (" + FolderContainers.LauncherRunningFor(folder) + ") { 'BUSY' } else { 'FREE' }" })
            info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        string said = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return said == "BUSY";
    }
}
