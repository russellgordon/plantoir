using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #386 (mac #381): a preview of a section cannot start while that same
/// section is being deployed. The launcher layer is
/// <see cref="LauncherRulesContractTests"/>; this is the window's and the
/// assistant's, plus the wording and the panel's explanation, against
/// <c>shared-rules.json → previewWhileItsSectionDeploys</c> and
/// <c>assist-wording.json</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public class PreviewWhileDeployingTests : IDisposable
{
    private const string Folder = @"C:\Users\t\Plantoir Here";

    public PreviewWhileDeployingTests() => CourseActivity.Reset();
    public void Dispose() => CourseActivity.Reset();

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["previewWhileItsSectionDeploys"]!;
    private static JsonObject Wording => ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();

    /// <summary>
    /// The window-layer cases, through the one question every way into a
    /// preview asks first. On Windows the in-app assistant's windowless deploy
    /// runs in plantoir-mcp.exe, ANOTHER process, so it is the lease layer's
    /// (#289) to refuse, not this in-process record's — skipped here by name.
    /// </summary>
    [Fact]
    public void TheWindowAsksThisAppsOwnPublishRecordForTheSection()
    {
        int ran = 0;
        foreach (var c in Rule["cases"]!.AsArray().Where(c => c!["layer"]!.ToString() == "window"))
        {
            string deployer = c!["deployer"]!.ToString();
            if (deployer == "inAppAssistant") continue;   // another process on Windows: the lease layer
            CourseActivity.Reset();
            int deploying = c["section"]!.ToString() == "same" ? 2 : 3;
            using var publish = CourseActivity.BeginPublish(Folder, "ICS4U", deploying);
            bool refused = CourseActivity.IsPublishingSection(Folder, "ICS4U", 2);
            Assert.True(refused == (c["expect"]!.ToString() == "refused"), c["name"]!.ToString());
            ran++;
        }
        Assert.True(ran >= 2, "the contract lost its window cases");
    }

    /// <summary>
    /// #769 item 1: a section deploying under one spelling of its folder
    /// refuses a preview asked under another (upper case, a trailing
    /// separator) — one folder however it is spelled, as the Mac (#189).
    /// </summary>
    [Fact]
    public void ADeployUnderOneSpellingRefusesAPreviewAskedUnderAnother()
    {
        using var publish = CourseActivity.BeginPublish(Folder, "ICS4U", 2);
        string respelled = Folder.ToUpperInvariant() + System.IO.Path.DirectorySeparatorChar;
        Assert.True(CourseActivity.IsPublishingSection(respelled, "ICS4U", 2));
        Assert.False(CourseActivity.IsPublishingSection(respelled, "ICS4U", 3));
    }

    private sealed class NoModel : IChatModel
    {
        public System.Threading.Tasks.Task<ModelReply?> Ask(JsonArray messages, JsonArray tools,
                                                            System.Threading.CancellationToken cancellation) =>
            System.Threading.Tasks.Task.FromResult<ModelReply?>(null);
    }

    private sealed class NoTools : IToolServer
    {
        public int Calls;
        public System.Threading.Tasks.Task<AssistToolAnswer> CallTool(string name, JsonObject arguments,
            Action<string>? progress = null, System.Threading.CancellationToken cancellation = default)
        {
            Calls++;
            throw new InvalidOperationException("no tool should run while the section is being deployed");
        }
    }

    /// <summary>
    /// The contract's layer-<c>assistant</c> case: the in-app assistant asks
    /// the same publish record FIRST, and says so, rather than telling the
    /// teacher the preview is on its way while the window refuses it.
    /// </summary>
    [Theory]
    [InlineData("preview")]
    [InlineData("rebuild the preview")]
    public async System.Threading.Tasks.Task TheAssistantAsksBeforeOpeningAPreview(string said)
    {
        var assistantCase = Rule["cases"]!.AsArray().Single(c => c!["layer"]!.ToString() == "assistant")!;
        Assert.Equal("refused", assistantCase["expect"]!.ToString());
        int opened = 0;
        var tools = new NoTools();
        var agent = new AssistAgent(new NoModel(), tools, new JsonArray(), "ICS4U", 2)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            ShowPreviewInApp = () => opened++,
            SectionIsBeingDeployed = () => true,
        };
        var lines = await agent.Say(said, System.Threading.CancellationToken.None);
        Assert.Equal(0, opened);
        Assert.Equal(0, tools.Calls);
        Assert.Contains(lines, line => line.Text == AssistWording.SectionIsBeingDeployed("ICS4U", "2"));
    }

    [Fact]
    public void ThePublishRecordEndsWithTheDeploy()
    {
        var publish = CourseActivity.BeginPublish(Folder, "ICS4U", 2);
        Assert.True(CourseActivity.IsPublishingSection(Folder, "ICS4U", 2));
        publish.Dispose();
        Assert.False(CourseActivity.IsPublishingSection(Folder, "ICS4U", 2));
    }

    [Fact]
    public void TheSentencesAreTheContracts()
    {
        Assert.Equal(Wording["sectionIsBeingDeployed"]!.ToString(), AssistWording.SectionIsBeingDeployed("{course}", "{section}"));
        Assert.Equal(Wording["deployNeedsAnAnswer"]!.ToString(), AssistWording.DeployNeedsAnAnswer("{course}", "{section}"));
        Assert.Equal(Wording["deployNeedsAnAnswerAt"]!.ToString(),
                     AssistWording.DeployNeedsAnAnswerAt("{course}", "{section}", "{destinations}"));
        Assert.Equal(Wording["deployWentOutTo"]!.ToString(), AssistWording.DeployWentOutTo("{destinations}"));
        Assert.Equal(Wording["previewBuildNeedsAnAnswer"]!.ToString(), AssistWording.PreviewBuildNeedsAnAnswer("{course}", "{section}"));
        Assert.Equal("Cannot Preview Yet", Rule["sentences"]!["windowTitle"]!.ToString());
    }

    /// <summary>
    /// What Cannot Preview Yet says once another program's lease declined the
    /// preview: every case of <c>leaseCases</c>, and as the leases are read in
    /// the other order.
    /// </summary>
    [Fact]
    public void EveryLeaseCaseIsTheSentenceCannotPreviewYetShows()
    {
        Assert.Contains("windows", Rule["leaseCasesAppliesOn"]!.AsArray().Select(on => on!.ToString()));
        JsonArray cases = Rule["leaseCases"]!.AsArray();
        Assert.True(cases.Count >= 5, $"only {cases.Count} cases");
        const string moment = "2026-12-24T00:00:00.0000000Z";
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString();
            int section = one["section"]!.GetValue<int>();
            var others = new List<WorkLease.Other>();
            foreach (JsonNode? lease in one["others"]!.AsArray())
            {
                List<WorkLease.SectionEntry>? sections = lease!["sections"] is JsonArray named
                    ? named.Select(number => new WorkLease.SectionEntry(number!.GetValue<int>(), moment)).ToList()
                    : null;
                others.Add(new WorkLease.Other("ICS4U", lease["kind"]!.ToString(), lease["pid"]!.GetValue<int>(), moment, Alive: true, Sections: sections));
            }
            WorkLease.Other inTheWay = others[one["inTheWay"]!.GetValue<int>()];
            string expected = Wording[one["expect"]!.ToString()]!.ToString().Replace("{course}", "ICS4U").Replace("{section}", section.ToString());
            string Said() => WorkLease.PreviewDeclinedInTheWindow("ICS4U", section, inTheWay, others);
            Assert.True(Said() == expected, $"{name}: said {Said()}");
            others.Reverse();
            Assert.True(Said() == expected, $"{name}, read in the other order: said {Said()}");
        }
        var copy = new WorkLease.Other("ICS4U", WorkLease.Copying, 4321, moment, Alive: true);
        Assert.Equal(AssistWording.CourseIsBeingCopied("ICS4U"), WorkLease.PreviewDeclinedInTheWindow("ICS4U", 2, copy, new[] { copy }));
        // Another course's deploy of its own Section 2 says nothing here.
        var here = new WorkLease.Other("ICS4U", WorkLease.Building, 4321, moment, Alive: true);
        var elsewhere = new WorkLease.Other("MPM2D", WorkLease.Publishing, 4322, moment, Alive: true, Sections: [new WorkLease.SectionEntry(2, moment)]);
        Assert.Equal(AssistWording.CourseIsBeingBuiltElsewhere("ICS4U"), WorkLease.PreviewDeclinedInTheWindow("ICS4U", 2, here, new[] { here, elsewhere }));
    }

    /// <summary>
    /// #868: every look a section's page, an assistant's build and a deploy set
    /// for later takes at the leases is for its own section; and only a
    /// preview says the preview's sentences.
    /// </summary>
    [Fact]
    public void EveryLookForASectionsWorkNamesTheSection()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        void EveryCallNames(string file, string call, string section, int calls)
        {
            string text = File.ReadAllText(Path.Combine(app, file)).Replace("\r\n", "\n");
            int met = 0;
            for (int at = text.IndexOf(call, StringComparison.Ordinal); at >= 0; at = text.IndexOf(call, at + 1, StringComparison.Ordinal))
            {
                string line = text[at..text.IndexOf('\n', at)];
                Assert.True(line.Contains(section, StringComparison.Ordinal), $"{file} asks for the whole course: {line}");
                met++;
            }
            Assert.True(met == calls, $"{file}: {met} calls of {call}");
        }
        string page = Path.Combine("Plantoir", "Views", "SectionDetailView.xaml.cs");
        EveryCallNames(page, "WorkLease.InTheWay(", "_sectionNumber)", 5);
        EveryCallNames(page, "WorkLease.IsHeld(", "Building, section)", 1);
        EveryCallNames(page, "CourseActivity.IsBuildingElsewhere(", "_sectionNumber)", 2);
        EveryCallNames(page, "WorkLease.DeclineTrailLine(", "_sectionNumber)", 4);
        EveryCallNames(Path.Combine("Plantoir.Core", "Assist", "AssistWorkspace.cs"), "WorkLease.InTheWay(", "section)", 2);
        EveryCallNames(Path.Combine("Plantoir.Core", "Assist", "AssistWorkspace.cs"), "WorkLease.WhatAnOutsideChangeMeets(", "section)", 3);
        EveryCallNames(Path.Combine("Plantoir.Core", "Assist", "ScheduledRun.cs"), "WorkLease.InTheWay(", "job.Section)", 2);
        string view = File.ReadAllText(Path.Combine(app, page));
        Assert.Contains("AnotherProgramStandsInTheWay(\"Preview\", \"Cannot Preview Yet\", aPreview: true)", view);
        Assert.Contains("AnotherProgramStandsInTheWay(\"Deploy\", \"Cannot Deploy Yet\", aPreview: false)", view);
    }

    /// <summary>
    /// Another program's deploy greys Preview, with the help the contract gives
    /// (<c>layers.button</c>, ruling 202, #1152); a preview already running
    /// keeps its Stop, and a build alone keeps its own reason.
    /// </summary>
    [Fact]
    public void AnotherProgramsDeployGreysPreviewAndSaysWhy()
    {
        Assert.Contains("\"" + CourseActivity.AvailableOnceDeployCompleted + "\"", Rule["layers"]!["button"]!.ToString());
        SectionButtons.Look Preview(bool running, bool building, string? notReady, bool deploying) => SectionButtons.Preview(
            running: running, busy: running, building: building, notReady: notReady, renamingAFolder: false, copying: false,
            courseCode: "ICS4U", deployingElsewhere: deploying);

        // A deploy holds a build too: the deploy is what is said.
        foreach (bool building in new[] { true, false })
            Assert.Equal(new SectionButtons.Look(false, CourseActivity.AvailableOnceDeployCompleted, CourseActivity.AvailableOnceDeployCompleted),
                         Preview(running: false, building, notReady: null, deploying: true));
        Assert.Equal(new SectionButtons.Look(false, SectionButtons.BuildingElsewhere("ICS4U"), ""), Preview(running: false, building: true, notReady: null, deploying: false));
        Assert.Equal("not ready", Preview(running: false, building: true, notReady: "not ready", deploying: true).Tip);
        Assert.Equal(new SectionButtons.Look(true, SectionButtons.StopPreviewHelp, ""), Preview(running: true, building: true, notReady: null, deploying: true));
        Assert.Equal(new SectionButtons.Look(true, SectionButtons.PreviewOrdinaryHelp, ""), Preview(running: false, building: false, notReady: null, deploying: false));
    }

    /// <summary>This app's own deploy of ANOTHER section is not another program's, and leaves Preview live.</summary>
    [Fact]
    public void ThisAppsDeployOfAnotherSectionLeavesPreviewLive()
    {
        using var deploying = CourseActivity.BeginPublish(Folder, "ICS4U", 1);
        Assert.True(CourseActivity.IsBeingDeployed(Folder, "ICS4U"));
        Assert.False(CourseActivity.IsBeingDeployedElsewhere(Folder, "ICS4U"));
    }

    /// <summary>The page asks about another program's deploy as it draws, and draws again when one can have begun or ended.</summary>
    [Fact]
    public void ThePageFollowsAnotherProgramsDeploy()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string view = File.ReadAllText(Path.Combine(app, "Views", "SectionDetailView.xaml.cs")).Replace("\r\n", "\n");
        string MethodIn(string text, string signature)
        {
            int start = text.IndexOf(signature, StringComparison.Ordinal);
            Assert.True(start >= 0, signature + " is gone");
            return text[start..text.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        }
        Assert.Contains("CourseActivity.IsBeingDeployedElsewhere(deployedIn, _course.Code, _sectionNumber);", MethodIn(view, "    private void RefreshChrome("));
        Assert.Contains("CourseActivity.IsBuildingElsewhere(folder, _course.Code, _sectionNumber);", MethodIn(view, "    private void RefreshChrome("));
        Assert.Contains("LeaseWatcher.Changed += OnLeasesChanged;", MethodIn(view, "    private void OnLoaded("));
        Assert.Contains("LeaseWatcher.Changed -= OnLeasesChanged;", MethodIn(view, "    private void OnUnloaded("));
        Assert.Contains("private void OnLeasesChanged() => _leasesRedraw.Ask();", view);
        Assert.Contains("DrawWhatTheLeasesHold);", MethodIn(view, "    public SectionDetailView("));
        string heard = MethodIn(view, "    private void DrawWhatTheLeasesHold(");
        int drawn = heard.IndexOf("RefreshChrome();", StringComparison.Ordinal);
        Assert.True(drawn >= 0 && heard.IndexOf("_window.ApplyMenuEnablement();", StringComparison.Ordinal) > drawn, "the menu is not set after the buttons it reads: " + heard);

        string window = File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs"));
        Assert.Contains("LeaseWatcher.Changed += ActivityChanged;", window);
        Assert.Contains("LeaseWatcher.Changed -= ActivityChanged;", window);
        Assert.Contains("if (args.PropertyName is nameof(WorkspaceViewModel.WorkspacePath)) WatchTheLeases();", window);
        Assert.Contains("_leaseWatch?.Dispose();", window);
        Assert.Contains("LeaseWatcher.LookAgain();", window);
    }

    [Fact]
    public void ThePanelLiftsTheLaunchersFirstLine()
    {
        foreach (var c in Rule["failureExplanationCases"]!.AsArray())
            Assert.Equal(c!["expect"]!.ToString(), FailureExplainer.Explanation(c["output"]!.ToString()));
    }

    [Fact]
    public void TheLaunchersSentenceIsTheContracts()
    {
        // preview.ps1 builds the first line from a format and a code point
        // (no BOM, so no non-ASCII in its strings); the words are pinned here.
        string source = System.IO.File.ReadAllText(System.IO.Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"));
        var lines = Rule["sentences"]!["launcher"]!.AsArray().Select(l => l!.ToString()).ToList();
        string first = lines[0].Replace("\u274C ", "").Replace("{course}", "{1}").Replace("{section}", "{2}");
        Assert.Contains("\"{0} " + first + "\"", source);
        Assert.Contains("Write-Host \"" + lines[1] + "\"", source);
    }
}
