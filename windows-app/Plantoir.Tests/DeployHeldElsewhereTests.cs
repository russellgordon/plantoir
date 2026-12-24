using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #828: Deploy is greyed exactly when another program's lease would have its
/// press refused, and says why (<c>shared-rules.json</c> →
/// <c>returningToASectionMidDeploy.heldElsewhere</c>). The contract's cases,
/// with real processes, are in <see cref="LauncherLeaseTests"/>; that the
/// answer follows a lease coming and going is in <see cref="LeaseWatcherTests"/>.
/// </summary>
public sealed class DeployHeldElsewhereTests
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Course = "ICS3U";
    private const int Assistant = 1_000_000_001;
    private const int Stranger = 1_000_000_002;

    private static readonly string Help = ContractLoader.LoadJson("shared-rules.json")
        ["returningToASectionMidDeploy"]!["heldElsewhere"]!["help"]!.ToString().Replace("{course}", Course);

    private static readonly string HelpForSectionTwo = ContractLoader.LoadJson("shared-rules.json")
        ["returningToASectionMidDeploy"]!["heldElsewhere"]!["helpForASection"]!.ToString().Replace("{course}", Course).Replace("{section}", "2");

    // ---- Functions -----------------------------------------------------------------

    private static SectionButtons.Look Deploy(DeployHold held, bool underWay = false, string? notReady = null, bool renaming = false,
                                              bool copying = false, bool foldersUsable = true, DeployAccountNeed? need = null) =>
        SectionButtons.Deploy(underWay, held, notReady, renaming, copying, Course, deployFoldersAreUsable: foldersUsable, accountNeed: need);

    private static SectionButtons.Look Grey(string said) => new(false, said, said);

    private static WorkLease.Other Lease(string kind, int processId, string course = Course, bool alive = true) =>
        new(course, kind, processId, "2026-12-24T00:00:00.0000000Z", alive);

    private static DeployHold HoldOf(params WorkLease.Other[] leases) =>
        DeployHolds.Of(Course, leases, processId => processId == Assistant);

    [Fact]
    public void TheButtonGreysForEveryHoldAndSaysWhich()
    {
        Assert.Equal(new SectionButtons.Look(true, SectionButtons.DeployOrdinaryHelp, ""), Deploy(DeployHold.Nothing));
        Assert.Equal(Grey(Help), Deploy(DeployHold.AnotherProgram));
        Assert.Equal(Grey(SectionButtons.BuildingElsewhere(Course)), Deploy(DeployHold.ThisAppsAssistant));
        Assert.Equal(new SectionButtons.Look(false, SectionButtons.DeployOrdinaryHelp, ""), Deploy(DeployHold.ACopyBeingSaved));
    }

    /// <summary>The folder's readiness and a rename are said before the hold, a deploy folder that is gone after it; nothing un-greys what another reason greys.</summary>
    [Fact]
    public void TheHoldIsSaidInItsPlace()
    {
        Assert.Equal(Grey("not ready"), Deploy(DeployHold.AnotherProgram, notReady: "not ready"));
        // The rename's own words are pinned in SpecialFolderRenamerTests only.
        SectionButtons.Look renaming = Grey(SpecialNames.RenameFolderUnderWayMenuReason);
        Assert.Equal(renaming, Deploy(DeployHold.AnotherProgram, renaming: true));
        Assert.Equal(Grey(Help), Deploy(DeployHold.AnotherProgram, foldersUsable: false));
        Assert.Equal(Grey(CourseSettingsWording.DeployFolderGone), Deploy(DeployHold.Nothing, foldersUsable: false));
        Assert.False(Deploy(DeployHold.Nothing, underWay: true).Enabled);
        Assert.False(Deploy(DeployHold.Nothing, copying: true).Enabled);
    }

    /// <summary>
    /// Another program's hold and an account or a token that is short (#1129)
    /// each grey Deploy alone. Together the hold is said, then a folder that is
    /// gone, then the account: the order of the mac's <c>deployHelp</c>.
    /// </summary>
    [Fact]
    public void AHoldAndAMissingAccountEachGreyDeployAndTheHoldIsSaidFirst()
    {
        var need = new DeployAccountNeed(DeployAccountNeed.Kind.AccountIDMissing, DeployTokenDestination.Cloudflare);
        Assert.Equal(Grey(need.Title), Deploy(DeployHold.Nothing, need: need));
        Assert.Equal(Grey(Help), Deploy(DeployHold.AnotherProgram, need: need));
        Assert.Equal(Grey(SectionButtons.BuildingElsewhere(Course)), Deploy(DeployHold.ThisAppsAssistant, need: need));
        Assert.Equal(Grey(need.Title), Deploy(DeployHold.ACopyBeingSaved, need: need));
        Assert.Equal(Grey(CourseSettingsWording.DeployFolderGone), Deploy(DeployHold.Nothing, foldersUsable: false, need: need));
    }

    /// <summary>
    /// What Deploy's help says when more than one thing greys it, and that each
    /// greys it: every case of <c>deployTokens.deployGreyed.helpOrderCases</c>.
    /// </summary>
    [Fact]
    public void EveryHelpOrderCaseIsSaidAsTheContractSays()
    {
        const string notReady = "The folder is not ready.";
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["deployTokens"]!["deployGreyed"]!["helpOrderCases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"only {cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString();
            DeployAccountNeed? need = one["banner"] is { } banner
                ? new DeployAccountNeed(Enum.Parse<DeployAccountNeed.Kind>(banner.ToString(), ignoreCase: true), DeployTokenDestination.Cloudflare)
                : null;
            string expected = one["help"]!.ToString() switch
            {
                "notReady" => notReady,
                "heldElsewhere" => Help,
                "deployFolderGone" => CourseSettingsWording.DeployFolderGone,
                "bannerTitle" => need!.Title,
                string other => throw new InvalidOperationException($"{name}: no such help as {other}"),
            };
            SectionButtons.Look look = Deploy(
                one["heldElsewhere"]!.GetValue<bool>() ? DeployHold.AnotherProgram : DeployHold.Nothing,
                notReady: one["notReady"]!.GetValue<bool>() ? notReady : null,
                foldersUsable: one["foldersUsable"]!.GetValue<bool>(), need: need);
            Assert.True(look.Enabled == one["deployAvailable"]!.GetValue<bool>(), name);
            Assert.True(look.Tip == expected && look.HelpText == expected, $"{name}: said {look.Tip}");
        }
    }

    [Fact]
    public void TheKindsThatHoldDeployAreThoseThatRefuseItsPress()
    {
        foreach (string kind in new[] { WorkLease.Building, WorkLease.Publishing, WorkLease.Previewing })
        {
            Assert.Equal(DeployHold.AnotherProgram, HoldOf(Lease(kind, Stranger)));
            Assert.Equal(DeployHold.ThisAppsAssistant, HoldOf(Lease(kind, Assistant)));
        }
        Assert.Equal(DeployHold.ACopyBeingSaved, HoldOf(Lease(WorkLease.Copying, Stranger)));
        Assert.Equal(DeployHold.Nothing, HoldOf());
        Assert.Equal(DeployHold.Nothing, HoldOf(Lease(WorkLease.Assisting, Stranger)));
        Assert.Equal(DeployHold.Nothing, HoldOf(Lease(WorkLease.Building, Stranger, course: "OTHER")));
        Assert.Equal(DeployHold.Nothing, HoldOf(Lease(WorkLease.Building, Stranger, alive: false)));
        Assert.Equal(DeployHold.Nothing, HoldOf(Lease(WorkLease.Building, Environment.ProcessId)));
    }

    /// <summary>Whatever order the leases are read in, a program outside this app is the one that is said.</summary>
    [Fact]
    public void AnotherProgramIsSaidBeforeThisAppsAssistantAndACopy()
    {
        WorkLease.Other assistant = Lease(WorkLease.Building, Assistant);
        WorkLease.Other copy = Lease(WorkLease.Copying, Stranger);
        WorkLease.Other stranger = Lease(WorkLease.Publishing, Stranger);
        Assert.Equal(DeployHold.AnotherProgram, HoldOf(assistant, copy, stranger));
        Assert.Equal(DeployHold.AnotherProgram, HoldOf(stranger, copy, assistant));
        Assert.Equal(DeployHold.ThisAppsAssistant, HoldOf(copy, assistant));
        Assert.Equal(DeployHold.ThisAppsAssistant, HoldOf(assistant, copy));
    }

    /// <summary>
    /// #868: a lease that names another section leaves this one's Deploy live.
    /// The section is said only while every lease of another program in the way
    /// names it: one that names none greys the whole course.
    /// </summary>
    [Fact]
    public void ALeaseGreysTheSectionsItNamesAndTheHelpNamesTheSection()
    {
        const string moment = "2026-12-24T00:00:00.0000000Z";
        WorkLease.Other Naming(int section, int processId = Stranger) =>
            Lease(WorkLease.Building, processId) with { Sections = [new WorkLease.SectionEntry(section, moment)] };
        DeployHold SectionTwo(params WorkLease.Other[] leases) =>
            DeployHolds.Of(Course, leases, processId => processId == Assistant, section: 2);

        Assert.Equal(DeployHold.Nothing, SectionTwo(Naming(1)));
        Assert.Equal(DeployHold.Nothing, SectionTwo(Naming(1, Assistant)));
        Assert.Equal(DeployHold.ThisAppsAssistant, SectionTwo(Naming(2, Assistant)));
        Assert.Equal(DeployHold.AnotherProgramOnThisSection, SectionTwo(Naming(1), Naming(2), Naming(2, Assistant)));
        WorkLease.Other course = Lease(WorkLease.Publishing, Stranger);
        Assert.Equal(DeployHold.AnotherProgram, SectionTwo(Naming(2), course));
        Assert.Equal(DeployHold.AnotherProgram, SectionTwo(course, Naming(2)));
        Assert.Equal(DeployHold.AnotherProgram, HoldOf(Naming(1)));

        Assert.Equal(Grey(HelpForSectionTwo), SectionButtons.Deploy(false, DeployHold.AnotherProgramOnThisSection, null, false, false, Course, section: 2));
        Assert.Equal(Grey(Help), SectionButtons.Deploy(false, DeployHold.AnotherProgram, null, false, false, Course, section: 2));
    }

    /// <summary>
    /// The button, and the offer to deploy after an Undo, give the rule the same
    /// answer; Section ▸ Deploy… reads the button; the pointer reaching Deploy,
    /// or a menu opening, has the leases looked at again.
    /// </summary>
    [Fact]
    public void BothCallersPassTheWatchersAnswerAndTheMenuReadsTheButton()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string view = File.ReadAllText(Path.Combine(app, "Views", "SectionDetailView.xaml.cs")).Replace("\r\n", "\n");
        string MethodIn(string signature)
        {
            int start = view.IndexOf(signature, StringComparison.Ordinal);
            Assert.True(start >= 0, signature + " is gone");
            return view[start..view.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        }
        string drawn = MethodIn("    private void RefreshChrome(");
        Assert.Contains("LeaseWatcher.HoldOn(heldIn, _course.Code, _sectionNumber)", drawn);
        Assert.Contains("SectionButtons.Deploy(DeployIsUnderWay || _isReadingTheTokens, heldElsewhere,", drawn);
        Assert.Contains("accountNeed, _sectionNumber);", drawn);
        string offered = MethodIn("    internal static bool DeployIsGreyedFor(");
        Assert.Contains("DeployHold heldElsewhere = LeaseWatcher.HoldOn(folder, course.Code, section);", offered);
        Assert.Contains("SectionButtons.Deploy(underWay, heldElsewhere,", offered);
        Assert.Contains("DeployFrame.PointerEntered += (_, _) => LeaseWatcher.LookAgain();", MethodIn("    public SectionDetailView("));

        string menus = File.ReadAllText(Path.Combine(app, "MainWindow.Menus.cs")).Replace("\r\n", "\n");
        Assert.Contains("DeployButtonEnabled = detail?.DeployButtonIsEnabled == true,", menus);
        int opening = menus.IndexOf("    private void MenuIsOpening()", StringComparison.Ordinal);
        Assert.Contains("LeaseWatcher.LookAgain();", menus[opening..menus.IndexOf("\n    }\n", opening, StringComparison.Ordinal)]);
        Assert.Contains("if (!DeployButtonIsEnabled) return false;", MethodIn("    internal bool PressDeploy("));
    }
}
