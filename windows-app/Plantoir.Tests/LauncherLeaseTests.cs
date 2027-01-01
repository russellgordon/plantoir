using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// The work leases <c>deploy.ps1</c> takes for itself and whose they are when
/// they are read (#956, #962): <c>shared-rules.json</c> →
/// <c>workLeases.ownDescendants</c>, <c>workLeases.launcherLeases</c> and
/// <c>returningToASectionMidDeploy.heldElsewhere</c>. Real processes, and the
/// real <c>deploy.ps1</c> in a scratch folder deploying to a scratch folder:
/// its rebuild is a stand-in, and nothing reaches an account.
/// </summary>
public sealed class LauncherLeaseTests : IDisposable
{
    private const string Course = "EXC2O";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "launcher-lease-" + Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _trail;
    private readonly List<Process> _started = new();
    private readonly List<int> _startedByOthers = new();

    public LauncherLeaseTests()
    {
        _folder = Path.Combine(_root, "folder");
        _trail = Path.Combine(_root, "trail");
        Directory.CreateDirectory(Path.Combine(_folder, "courses", Course));
        Directory.CreateDirectory(_trail);
    }

    public void Dispose()
    {
        foreach (int id in _startedByOthers) EndById(id);
        foreach (var process in _started)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            process.Dispose();
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");

    // ---- Whose lease it is ------------------------------------------------

    [Fact]
    public void EveryOwnDescendantsCaseIsDecidedAsTheContractSays()
    {
        var cases = Rules["workLeases"]!["ownDescendants"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 18, $"only {cases.Count} cases were read");
        var wrong = new List<string>();
        foreach (var c in cases)
        {
            var table = new Dictionary<int, WorkLease.ProcessFacts>();
            foreach (var p in c!["processes"]!.AsArray())
            {
                int id = (int)p!["id"]!;
                table[id] = new(id, (int)p["parent"]!, (long)p["started"]!, (bool?)p["plantoir"]);
            }
            bool own = WorkLease.HolderIsOwn((int)c["me"]!, (int)c["holder"]!, id => table.GetValueOrDefault(id));
            if (own != (bool)c["own"]!) wrong.Add(c["name"]!.ToString());
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void ThePlantoirProgramsAreTheContractsAndTheRealOnesNames()
    {
        var names = Rules["workLeases"]!["ownDescendants"]!["plantoirPrograms"]!["names"]!.AsArray().Select(name => name!.ToString());
        Assert.Equal(names, WorkLease.PlantoirPrograms);
        foreach (var (project, name) in new[] { ("Plantoir", "Plantoir"), ("Plantoir.Mcp", "plantoir-mcp") })
        {
            string file = File.ReadAllText(Path.Combine(RepoRoot, "windows-app", project, project + ".csproj"));
            Assert.Contains($"<AssemblyName>{name}</AssemblyName>", file);
            Assert.Contains(name, WorkLease.PlantoirPrograms);
        }
    }

    /// <summary>
    /// The window's assistant works in <c>plantoir-mcp</c>, a child of Plantoir,
    /// and its build lease is what stops the window building the same course at
    /// the same time. So does a launcher that server started; a launcher this
    /// program started itself never does.
    /// </summary>
    [Fact]
    public void TheWindowsOwnAssistantServerHoldingTheBuildStopsTheWindowBuilding()
    {
        string server = Path.Combine(_root, "plantoir-mcp.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), server);
        var assistant = Start(server, "/d /c powershell -NoProfile -Command \"$PID; [Console]::In.ReadLine()\"");
        int itsLauncher = int.Parse(assistant.StandardOutput.ReadLine()!);
        int myLauncher = AShell();

        string lease = WriteLease(_folder, Course, WorkLease.Building, assistant.Id);
        Assert.Equal(assistant.Id, WhatStopsTheWindow()?.Pid);
        File.Delete(lease);

        lease = WriteLease(_folder, Course, WorkLease.Building, itsLauncher);
        Assert.Equal(itsLauncher, WhatStopsTheWindow()?.Pid);
        File.Delete(lease);

        WriteLease(_folder, Course, WorkLease.Building, myLauncher);
        Assert.Null(WhatStopsTheWindow());
        Assert.Empty(WorkLease.LiveLeasesOfOthers(_folder));
    }

    private WorkLease.Other? WhatStopsTheWindow() =>
        WorkLease.InTheWay(WorkLease.Asker.ABuild, _folder, Course, claim: null);

    /// <summary>
    /// <c>heldElsewhere.cases</c>: whether Deploy can be pressed, with real
    /// holders. Asked of <see cref="WorkLease.InTheWay"/>, which is what the
    /// window asks. The folder that is not ready and the course kept for
    /// reference are the window's own answers, given before it asks this.
    /// </summary>
    [Fact]
    public void EveryDeployHeldElsewhereCaseIsDecidedAsTheContractSays()
    {
        var rule = Rules["returningToASectionMidDeploy"]!["heldElsewhere"]!;
        var cases = rule["cases"]!.AsArray();
        string courseWide = rule["help"]!.ToString().Replace("{course}", Course);
        Assert.True(cases.Count >= 21, $"only {cases.Count} cases were read");
        var holders = new Dictionary<string, int>();
        var wrong = new List<string>();
        foreach (var c in cases)
        {
            // A course kept for reference has no Deploy button: DeployIsGreyedFor's first line.
            if (c!["keptForReference"] is not null || c["button"]?.ToString() == "none") continue;
            string name = c["name"]!.ToString();
            string folder = Path.Combine(_root, Guid.NewGuid().ToString("N"));
            string elsewhere = folder + "-another";
            // This section is 1 and its sibling 2, whichever of them is asked about.
            int asked = c["section"]!.ToString() == "sibling" ? 2 : 1;
            foreach (string each in new[] { folder, elsewhere }) Directory.CreateDirectory(Path.Combine(each, "courses"));
            var written = new List<string>();
            var ids = new List<int>();
            foreach (var hold in c["holds"]!.AsArray())
            {
                string who = hold!["holder"]!.ToString();
                if (!holders.TryGetValue(who, out int id)) holders[who] = id = AHolder(who);
                ids.Add(id);
                written.Add(WriteLease(hold["folder"]!.ToString() == "this" ? folder : elsewhere,
                    hold["course"]!.ToString(), hold["kind"]!.ToString(), id, NumbersOf(hold["sections"] as JsonArray)));
            }
            string? notReady = (bool)c["folderReady"]! ? null : "the folder is not ready";
            string forASection = rule["helpForASection"]!.ToString().Replace("{course}", Course).Replace("{section}", asked.ToString());
            SectionButtons.Look Drawn()
            {
                DeployHold hold = DeployHolds.Of(Course, WorkLease.LiveLeasesOfOthers(folder), _ => false, asked);
                // What greys the button is what refuses its press (#828).
                if ((hold == DeployHold.Nothing) != (WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, Course, claim: null, asked) is null))
                    wrong.Add($"{name}: the button's answer is {hold}, and the press's is not");
                return SectionButtons.Deploy(deployUnderWay: false, hold, notReady, renamingAFolder: false, copying: false, courseCode: Course, section: asked);
            }
            SectionButtons.Look look = Drawn();
            bool available = look.Enabled;
            if (available != (bool)c["deployAvailable"]!) wrong.Add($"{name}: available {available}");
            string help = c["help"]!.ToString();
            string expected = help switch
            {
                "heldElsewhere" => courseWide,
                "heldElsewhereForASection" => forASection,
                "folderReadinessReason" => notReady!,
                "ordinary" => SectionButtons.DeployOrdinaryHelp,
                _ => throw new Xunit.Sdk.XunitException($"a help nobody knows: {help}"),
            };
            if (look.Tip != expected) wrong.Add($"{name}: says \"{look.Tip}\"");
            switch (c["then"]!.ToString())
            {
                case "theHolderRemovesItsLease": foreach (string file in written) File.Delete(file); break;
                case "theHolderIsKilled":
                    foreach (int id in ids.Distinct()) EndById(id);
                    holders.Clear();
                    break;
            }
            if (c["afterThen"] is { } after && Drawn().Enabled != (bool)after) wrong.Add($"{name}: after {c["then"]}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The sections a case's hold names, 'this' as 1 and 'sibling' as 2; null when it names none.</summary>
    private static int[]? NumbersOf(JsonArray? sections) =>
        sections?.Select(which => which!.ToString() == "sibling" ? 2 : 1).ToArray();

    private int AHolder(string who)
    {
        switch (who)
        {
            case "this": return Environment.ProcessId;
            case "itsLauncher": return AShell();
            case "gone":
                int ended = AShell();
                _gone = Facts(ended);
                EndById(ended);
                return ended;
            default: return AStranger();   // "another", "aLeftBehindLauncher"
        }
    }

    // ---- What deploy.ps1 holds --------------------------------------------

    [Fact]
    public void EveryLauncherLeasesCaseHoldsWhatTheContractSays()
    {
        var cases = Rules["workLeases"]!["launcherLeases"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 10, $"only {cases.Count} cases were read");
        var wrong = new List<string>();
        foreach (var c in cases)
        {
            var deploy = new Deploy(this, unreadableStart: c!["start"] is not null);
            string heldBy = c["heldBy"]!.ToString();
            int? app = heldBy is "running" or "endsDuringTheDeploy" ? AShell() : null;
            deploy.HeldBy = heldBy switch
            {
                "absent" => null,
                "notANumber" => "abc",
                "gone" => AnEndedProcess().ToString(),
                _ => app.ToString(),
            };
            // Sharing unit plans has no section number: --plans stands in its place.
            string section = c["section"] is null ? "1" : "";
            var arguments = new List<string> { c["course"] is null ? Course : "NOSUCH" };
            if (section.Length > 0) arguments.Add(section);
            arguments.AddRange(c["arguments"]!.AsArray().Select(a => a!.ToString() == "<a folder>" ? deploy.Target : a.ToString()));
            deploy.Begin(arguments);
            var held = new List<string>();
            if (deploy.WaitUntilItBuilds())
            {
                held = deploy.LeaseFiles().Select(file => file.Split('.')[1]).Order().ToList();
                if (heldBy == "endsDuringTheDeploy") EndById(app!.Value);
                deploy.LetItGoOn();
            }
            deploy.WaitForItsEnd();

            string name = c["name"]!.ToString();
            // It builds nothing, so what it held is on the trail alone. It has gone past
            // the place where a deploy takes its leases once it asks for a token.
            if (section.Length == 0 && !deploy.Output.Contains("Connect to Cloudflare."))
                wrong.Add($"{name}: it ended before it asked for a token\n{deploy.Output}");
            var expected = c["expect"]!.AsArray().Select(kind => kind!.ToString()).Order().ToList();
            if (!held.SequenceEqual(expected)) wrong.Add($"{name}: held [{string.Join(",", held)}]\n{deploy.Output}");
            if (deploy.LeaseFiles().Count > 0) wrong.Add($"{name}: a lease was left behind");
            if (Directory.Exists(deploy.Activity)) wrong.Add($"{name}: the folder it made was left behind");
            string lines = c["linesOnTheTrail"]?.ToString() ?? (expected.Count > 0 ? "true" : "false");
            foreach (var (line, there) in new[]
            {
                (Line("launcherLineWhenADeployRunningOutsidePlantoirHoldsItsSection", section), lines == "true"),
                (Line("launcherLineWhenItLetsItsSectionGo", section), lines is "true" or "secondOnly"),
            })
            {
                int times = deploy.TrailLines().Count(each => each.EndsWith(line, StringComparison.Ordinal));
                if (times != (there ? 1 : 0)) wrong.Add($"{name}: \"{line}\" is there {times} times");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The contract's line for this course and section, found by its key.</summary>
    private static string Line(string key, string section)
    {
        string text = ContractLoader.LoadJson("shared-rules.json").ToJsonString();
        var match = Regex.Match(text, "\"" + key + "\":(\"(?:[^\"\\\\]|\\\\.)*\")");
        Assert.True(match.Success, key + " is not in the contract");
        return JsonNode.Parse(match.Groups[1].Value)!.ToString().Replace("{course}", Course).Replace("{section}", section);
    }

    /// <summary>
    /// The body the reader needs: this process's name, its moment in the shape
    /// both apps compare, its start exactly as <see cref="WorkLease.StartMoment"/>
    /// writes it, an empty line and the one section.
    /// </summary>
    [Fact]
    public void ALeaseSaysWhoHoldsItAndWhichSection()
    {
        var deploy = new Deploy(this);
        deploy.Begin(new[] { Course, "1", "--to-folder", deploy.Target });
        Assert.True(deploy.WaitUntilItBuilds(), deploy.Output);
        string process = deploy.Process.ProcessName;
        string start = WorkLease.StartMoment(deploy.Process.StartTime);
        foreach (string kind in new[] { "build", "publish" })
        {
            string[] body = File.ReadAllText(Path.Combine(deploy.Activity, $"{Course}.{kind}.{deploy.Process.Id}.lease")).Split('\n');
            Assert.Equal(new[] { deploy.Process.Id.ToString(), process, body[2], start, "", "sections 1=" + body[2], "" }, body);
            Assert.True(WorkLease.IsMomentShape(body[2]), body[2]);
        }
        Assert.Equal(2, deploy.LeaseFiles().Count);
        Assert.Null(WorkLease.InTheWay(WorkLease.Asker.ABuild, deploy.Folder, Course, claim: null));   // this program started it
        deploy.LetItGoOn();
        deploy.WaitForItsEnd();
    }

    /// <summary>A way out that is not a success gives them back too.</summary>
    [Fact]
    public void ADeployThatFailsGivesItsLeasesBack()
    {
        var deploy = new Deploy(this) { BuildFails = true };
        deploy.Begin(new[] { Course, "1", "--to-folder", deploy.Target });
        Assert.True(deploy.WaitUntilItBuilds(), deploy.Output);
        Assert.Equal(2, deploy.LeaseFiles().Count);
        deploy.LetItGoOn();
        deploy.WaitForItsEnd();
        Assert.Equal(1, deploy.Process.ExitCode);
        Assert.Empty(deploy.LeaseFiles());
    }

    /// <summary>
    /// The app's Cancel sends Control-C, and that way out gives them back too.
    /// The app ends a run that has not stopped two seconds later; this asks only
    /// that Control-C alone is enough, with a bound for a run that hangs.
    /// </summary>
    [Fact]
    public void ACancelledDeployGivesItsLeasesBack()
    {
        var deploy = new Deploy(this);
        var (held, ended) = deploy.CancelInATerminal();
        Assert.Equal(2, held);
        Assert.True(ended, "Control-C did not end deploy.ps1:\n" + deploy.Output);
        Assert.Empty(deploy.LeaseFiles());
    }

    /// <summary>
    /// A run Control-C cannot end is terminated after the app's grace, and the
    /// app then removes that run's lease files, never another program's (#962).
    /// </summary>
    [Fact]
    public async Task TheAppRemovesTheLeasesOfADeployItHadToEnd()
    {
        string activity = AFolderWhoseDeployCannotBeCancelled();
        var runner = new ScriptRunner();
        runner.Run("deploy.ps1", new[] { Course, "1" }, _folder);
        await UntilItHoldsItsLeases(activity);
        string another = WriteLease(_folder, Course, WorkLease.Publishing, AStranger());

        await runner.CancelByUser();
        await runner.WaitUntilFinished().WaitAsync(TimeSpan.FromMinutes(1));

        Assert.Equal(1, runner.FallbackTerminations);   // Control-C did not end it
        Assert.Equal(new[] { another }, Directory.GetFiles(activity));
    }

    /// <summary>
    /// Windows PowerShell exits 0 when Control-C ends it. The deploy is still
    /// one that was stopped (<c>stopQuestions.aStoppedDeploy</c>): not deployed,
    /// and the section is not marked as published.
    /// </summary>
    [Fact]
    public async Task ACancelledDeployThatExitsWithZeroIsNotADeploy()
    {
        string directory = Path.Combine(_folder, "courses", Course);
        Directory.CreateDirectory(Path.Combine(directory, "section1"));
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            $$"""{"course_code":"{{Course}}","section_numbers":[1],"num_sections":1,"deploy_target":"local_folder","deploy_folder_path":""}""");
        File.WriteAllText(Path.Combine(directory, "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "exit 0\r\n");   // what makes it a working folder
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"),
            $"[IO.File]::WriteAllText('{Path.Combine(_folder, HoldsItsLeases)}', '')\r\nwhile ($true) {{ Start-Sleep 60 }}\r\n");
        var course = Assert.Single(Workspace.DiscoverCourses(_folder));
        var run = new MultiDestinationDeployRunner();
        Task deploying = run.RunAsync(course, 1,
            new[] { new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_root, "site")) }, "", _folder, buildReason: null);
        await TheStandInHasStarted();

        run.Cancel();
        await deploying.WaitAsync(TimeSpan.FromMinutes(1));

        Assert.Equal(0, run.Legs[0].Runner.LastExitCode);
        Assert.False(run.CurrentOutcome.AllSucceeded, "a cancelled deploy reads as every destination deployed");
        Assert.False(File.Exists(SectionPublishState.StampPath(directory, 1)), "a cancelled deploy marked the section as published");
    }

    /// <summary>The same for a deploy the assistant's server started and stopped.</summary>
    [Fact]
    public async Task TheAssistantsServerRemovesTheLeasesOfADeployItStopped()
    {
        string activity = AFolderWhoseDeployCannotBeCancelled();
        string another = WriteLease(_folder, Course, WorkLease.Publishing, AStranger());
        using var stop = new CancellationTokenSource();
        var run = new Plantoir.Mcp.LauncherRunner().Run("deploy", new[] { Course, "1" }, _folder, progress: null, stop.Token);
        await UntilItHoldsItsLeases(activity);

        stop.Cancel();
        await run.WaitAsync(TimeSpan.FromMinutes(1));

        Assert.Equal(new[] { another }, Directory.GetFiles(activity));
    }

    private const string HoldsItsLeases = "holds-its-leases";

    /// <summary>A stand-in <c>deploy.ps1</c> that takes the two leases and then waits where Control-C cannot reach it.</summary>
    private string AFolderWhoseDeployCannotBeCancelled()
    {
        string activity = Path.Combine(_folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"),
            $"foreach ($kind in 'build', 'publish') {{ [IO.File]::WriteAllText(\"{activity}\\{Course}.$kind.$PID.lease\", 'x') }}\r\n" +
            $"[IO.File]::WriteAllText('{Path.Combine(_folder, HoldsItsLeases)}', '')\r\n" +
            "$null = (New-Object Threading.ManualResetEvent $false).WaitOne()\r\n");
        return activity;
    }

    private async Task UntilItHoldsItsLeases(string activity)
    {
        await TheStandInHasStarted();
        Assert.True(Directory.GetFiles(activity).Length >= 2, "the stand-in took no leases");
    }

    private async Task TheStandInHasStarted()
    {
        var there = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FileSystemWatcher(_folder, HoldsItsLeases);
        watcher.Created += (_, _) => there.TrySetResult();
        watcher.EnableRaisingEvents = true;
        if (File.Exists(Path.Combine(_folder, HoldsItsLeases))) there.TrySetResult();
        await there.Task.WaitAsync(TimeSpan.FromMinutes(1));
    }

    /// <summary>
    /// Ended outright it gives nothing back, and its leases read as gone at
    /// once. Started by a program that has ended, they are another program's
    /// for as long as it runs (#439's leftover run).
    /// </summary>
    [Fact]
    public void ALeftBehindDeployStopsTheWindowUntilItIsEnded()
    {
        var deploy = new Deploy(this);
        deploy.Begin(new[] { Course, "1", "--to-folder", deploy.Target }, byAProgramThatEnds: true);
        Assert.True(deploy.WaitUntilItBuilds(), deploy.Output);
        int id = int.Parse(deploy.LeaseFiles()[0].Split('.')[2]);
        _startedByOthers.Add(id);
        Assert.NotNull(WorkLease.InTheWay(WorkLease.Asker.ABuild, deploy.Folder, Course, claim: null));

        EndById(id);

        Assert.Equal(2, deploy.LeaseFiles().Count);
        Assert.Null(WorkLease.InTheWay(WorkLease.Asker.ABuild, deploy.Folder, Course, claim: null));
        deploy.LetItGoOn();
    }

    /// <summary>
    /// The real <c>deploy.ps1</c>, copied to a working folder of its own with a
    /// built site. The runtime it is handed has no Python, so it builds again
    /// first, through the real <c>preview.bat</c>'s neighbour: a stand-in
    /// <c>preview.ps1</c> that says it has started and waits to be let go.
    /// </summary>
    private sealed class Deploy
    {
        private readonly LauncherLeaseTests _test;
        private readonly string _root;
        private readonly EventWaitHandle _goOn;
        private readonly string _goOnName = "launcher-lease-" + Guid.NewGuid().ToString("N");
        private readonly List<string> _output = new();
        private readonly TaskCompletionSource<bool> _builds = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Folder { get; }
        public string Target { get; }
        public string Activity => Path.Combine(Folder, "courses", ".internal", "activity");
        public string? HeldBy { get; set; }
        public bool BuildFails { get; init; }
        public Process Process { get; private set; } = null!;
        public string Output { get { lock (_output) return string.Join("\n", _output); } }

        public Deploy(LauncherLeaseTests test, bool unreadableStart = false)
        {
            _test = test;
            _root = Path.Combine(test._root, Guid.NewGuid().ToString("N")[..8]);
            Folder = Path.Combine(_root, "f");
            Target = Path.Combine(_root, "out");
            _goOn = new EventWaitHandle(false, EventResetMode.ManualReset, _goOnName);
            Directory.CreateDirectory(Path.Combine(Folder, "courses", Course));
            Directory.CreateDirectory(Path.Combine(_root, "runtime"));
            File.WriteAllText(Path.Combine(_root, "runtime", "manifest.json"), "{}");

            // No credential of this computer's is ever cleared: --reset-token's
            // calls to Windows Credential Manager are taken out of the copy.
            string script = File.ReadAllText(Path.Combine(RepoRoot, "deploy.ps1"));
            script = Regex.Replace(script, @"\[CredApi\]::DeleteSecret\((\$\w+)\)", "$1");
            Assert.DoesNotContain("::DeleteSecret(", script);
            // Nor is one ever read, so a share asks for a token and stops, and no website is asked.
            script = Regex.Replace(script, @"\[CredApi\]::ReadSecret\((\$\w+)\)", "$$null");
            Assert.DoesNotContain("::ReadSecret(", script);
            if (unreadableStart)
            {
                const string reads = "$me.StartTime";
                Assert.Contains(reads, script);
                script = script.Replace(reads, "$(throw 'unreadable')");
            }
            File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), script);
        }

        /// <summary>The stand-in build and the built site; answers the folder that stands for the app's data folder.</summary>
        private string Prepare()
        {
            // The wait is taken in turns because PowerShell cannot end a single
            // unbounded WaitOne on Control-C; a real build's programs do end on it.
            File.WriteAllText(Path.Combine(Folder, "preview.ps1"),
                $"$go = [Threading.EventWaitHandle]::OpenExisting('{_goOnName}')\r\nWrite-Host 'STAND-IN BUILDS'\r\n" +
                $"while (-not $go.WaitOne(200)) {{ }}\r\nexit {(BuildFails ? 1 : 0)}\r\n");
            // The real one, so that a deploy.ps1 that went through it would stop
            // at cmd.exe's "Terminate batch job (Y/N)?" here as it does for a teacher.
            File.Copy(Path.Combine(RepoRoot, "preview.bat"), Path.Combine(Folder, "preview.bat"));
            string localData = Path.Combine(_root, "local");
            string site = Path.Combine(localData, "Plantoir", "builds",
                FolderContainers.FolderIdentifier(Folder), Course, "section1", "public");
            Directory.CreateDirectory(site);
            File.WriteAllText(Path.Combine(site, "index.html"), "<html></html>");
            // The folder's form of the site, which a build leaves beside it (#849).
            string section = Path.GetDirectoryName(site)!;
            Directory.CreateDirectory(Path.Combine(section, "folder-site"));
            File.WriteAllText(Path.Combine(section, "folder-site", "index.html"), "<html></html>");
            File.WriteAllText(Path.Combine(section, ".build-id"), "a-build\n");
            File.WriteAllText(Path.Combine(section, ".folder-site-build-id"), "a-build\n");
            return localData;
        }

        /// <summary>
        /// The same run in a pseudo-terminal, as the app runs it, cancelled with
        /// the app's Control-C while it builds. Answers the leases it held then
        /// and whether it ended by itself.
        /// </summary>
        public (int Held, bool Ended) CancelInATerminal()
        {
            string localData = Prepare();
            using var terminal = ConPtyProcess.Start(
                $"powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(Folder, "deploy.ps1")}\" {Course} 1 --to-folder \"{Target}\"",
                Folder, columns: ConPtyProcess.LauncherColumns,
                extraEnvironment: new Dictionary<string, string>(LauncherEnvironment.Variables(Path.Combine(_root, "runtime"), Path.Combine(_root, "trail")))
                {
                    ["LOCALAPPDATA"] = localData,
                });
            // A thread of its own, as the product's reader has.
            var reader = new Thread(() =>
            {
                var buffer = new byte[8192];
                int count;
                while ((count = terminal.ReadOutput(buffer)) > 0)
                {
                    lock (_output) _output.Add(System.Text.Encoding.UTF8.GetString(buffer, 0, count));
                    if (string.Concat(OutputPieces()).Contains("STAND-IN BUILDS")) _builds.TrySetResult(true);
                }
            }) { IsBackground = true };
            reader.Start();
            try
            {
                Assert.True(_builds.Task.Wait(TimeSpan.FromMinutes(2)), "deploy.ps1 did not build:\n" + Output);
                int held = LeaseFiles().Count;
                terminal.WriteInput(new byte[] { 3 });
                // Under the suite's two-minute hang guard, so a run that
                // does not end is reported by this test and not cut off.
                return (held, terminal.WaitForExit(60_000));
            }
            finally
            {
                _goOn.Set();
                terminal.Kill();
                terminal.ClosePty();
            }
        }

        private string[] OutputPieces() { lock (_output) return _output.ToArray(); }

        public void Begin(IEnumerable<string> arguments, bool byAProgramThatEnds = false)
        {
            string localData = Prepare();
            var info = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            };
            string deploy = Path.Combine(Folder, "deploy.ps1");
            var words = new List<string> { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", deploy };
            words.AddRange(arguments);
            if (byAProgramThatEnds)
            {
                // The one in between starts the deploy in this same console and ends.
                string between = Path.Combine(_root, "between.ps1");
                File.WriteAllText(between, "Start-Process powershell.exe -NoNewWindow -ArgumentList '" +
                    string.Join(" ", words.Select(word => "\"" + word + "\"")) + "'\r\n");
                words = new List<string> { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", between };
            }
            foreach (string word in words) info.ArgumentList.Add(word);
            info.EnvironmentVariables["LOCALAPPDATA"] = localData;
            info.EnvironmentVariables["PLANTOIR_RUNTIME"] = Path.Combine(_root, "runtime");
            info.EnvironmentVariables["PLANTOIR_TRAIL_DIR"] = Path.Combine(_root, "trail");
            info.EnvironmentVariables.Remove("PLANTOIR_BUILD_ROOT");
            info.EnvironmentVariables.Remove(LauncherEnvironment.LeasesHeldByVariable);
            if (HeldBy is not null) info.EnvironmentVariables[LauncherEnvironment.LeasesHeldByVariable] = HeldBy;

            Process = new Process { StartInfo = info };
            DataReceivedEventHandler read = (_, line) =>
            {
                if (line.Data is null) return;
                lock (_output) _output.Add(line.Data);
                if (line.Data.Contains("STAND-IN BUILDS")) _builds.TrySetResult(true);
            };
            Process.OutputDataReceived += read;
            Process.ErrorDataReceived += read;
            Process.Start();
            _test._started.Add(Process);
            Process.BeginOutputReadLine();
            Process.BeginErrorReadLine();
            Process.StandardInput.Close();
            _between = byAProgramThatEnds;
        }

        private bool _between;

        /// <summary>True once the stand-in says it builds; false when the run ended first. Two minutes bound a run that hangs.</summary>
        public bool WaitUntilItBuilds()
        {
            var ended = _between ? Task.Delay(Timeout.Infinite) : Process.WaitForExitAsync();
            int first = Task.WaitAny(new Task[] { _builds.Task, ended }, TimeSpan.FromMinutes(2));
            Assert.True(first >= 0, "deploy.ps1 neither built nor ended:\n" + Output);
            return _builds.Task.IsCompleted;
        }

        public void LetItGoOn() => _goOn.Set();

        public void WaitForItsEnd() =>
            Assert.True(Process.WaitForExit(120_000), "deploy.ps1 did not end:\n" + Output);

        public List<string> LeaseFiles() => Directory.Exists(Activity)
            ? Directory.GetFiles(Activity).Select(file => Path.GetFileName(file)).ToList()
            : new List<string>();

        public string[] TrailLines()
        {
            string file = Path.Combine(_root, "trail", "activity.txt");
            return File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>();
        }
    }

    // ---- Processes --------------------------------------------------------

    private Process Start(string program, string arguments)
    {
        var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
        })!;
        _started.Add(process);
        return process;
    }

    /// <summary>A shell this program started, waiting for a line.</summary>
    private int AShell() => Start("cmd.exe", "/d /k").Id;

    /// <summary>A shell started by a program that has ended since.</summary>
    private int AStranger()
    {
        using var stranger = StrangerProcess.Start();
        _startedByOthers.Add(stranger.Id);
        return stranger.Id;
    }

    private int AnEndedProcess()
    {
        int id = AShell();
        EndById(id);
        return id;
    }

    private static void EndById(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            process.Kill();
            process.WaitForExit();
        }
        catch { /* it has ended */ }
    }

    private (string Name, string Start)? _gone;

    private static (string Name, string Start) Facts(int id)
    {
        using var process = Process.GetProcessById(id);
        return (process.ProcessName, WorkLease.StartMoment(process.StartTime));
    }

    private string WriteLease(string folder, string course, string kind, int id, int[]? sections = null)
    {
        (string name, string start) = _gone is { } gone && !IsRunning(id) ? gone : Facts(id);
        string activity = Path.Combine(folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        string file = Path.Combine(activity, $"{course}.{kind}.{id}.lease");
        string moment = DateTime.UtcNow.ToString("O");
        string named = sections is null ? "" : "\nsections " + string.Join(" ", sections.Select(section => $"{section}={moment}")) + "\n";
        File.WriteAllText(file, $"{id}\n{name}\n{moment}\n{start}\n{named}");
        return file;
    }

    private static bool IsRunning(int id)
    {
        try { using var process = Process.GetProcessById(id); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    private static string RepoRoot
    {
        get
        {
            string? folder = AppContext.BaseDirectory;
            while (folder is not null && !File.Exists(Path.Combine(folder, "deploy.ps1"))) folder = Path.GetDirectoryName(folder);
            return folder ?? throw new DirectoryNotFoundException("no deploy.ps1 above the tests");
        }
    }
}
