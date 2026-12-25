using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Review… on a section's page is greyed whenever the menu bar's Publish
/// Pages That Links Lead To… is (<c>linksChecklist.offeredWhen.onDemand</c>, #991).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ReviewWaitsAsItsMenuItemTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-review-waits").FullName;

    public ReviewWaitsAsItsMenuItemTests() => CourseActivity.Reset();

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, true); } catch { }
    }

    private bool Waits(string course = "ICS3U") => CourseActivity.TheHiddenPagesListWaits(_folder, course, 1);

    /// <summary>The menu bar's own answer, on the same facts.</summary>
    private bool TheMenuItemWaits() => !SubjectMenuRules.Enabled(SubjectMenuRules.WhileUndoing(new SubjectMenuRules.Situation
    {
        HasFolder = true, Row = SubjectMenuRules.Row.Section, HasLinksOffer = true,
        Deploying = CourseActivity.IsBeingDeployed(_folder, "ICS3U"),
        FolderRenameUnderWay = CourseActivity.FolderRenameUnderWayOn(SubjectMenuRules.Row.Section, _folder, "ICS3U"),
    }, CourseActivity.CourseIsBeingUndone(_folder, "ICS3U"), CourseActivity.SectionIsBeingUndone(_folder, "ICS3U", 1))).Contains(SubjectMenuRules.Item.PublishPagesLinksLeadTo);

    [Fact]
    public void ReviewWaitsForADeployOfAnySectionARenameAndARestore()
    {
        Assert.False(Waits());
        Assert.False(TheMenuItemWaits());
        foreach (Func<IDisposable> begin in new Func<IDisposable>[]
                 {
                     () => CourseActivity.BeginPublish(_folder, "ICS3U", 2),
                     () => CourseActivity.BeginFolderRename(_folder, "ICS3U")!,
                     () => CourseActivity.BeginRestore(_folder, "ICS3U"),
                 })
        {
            using (begin())
            {
                Assert.True(Waits());
                Assert.True(TheMenuItemWaits());
                Assert.False(Waits("MPM2D"));
            }
            Assert.False(Waits());
        }
    }

    /// <summary>
    /// The assistant deploys in a process of its own, so its deploy is known by
    /// the course's publish lease. A build alone is not a deploy, and greys neither.
    /// </summary>
    [Fact]
    public void ReviewWaitsForADeployByAnotherProcess()
    {
        using var other = AnotherProgram();
        try
        {
            string activity = Path.Combine(_folder, "courses", ".internal", "activity");
            Directory.CreateDirectory(activity);
            string Lease(string kind) => Path.Combine(activity, $"ICS3U.{kind}.{other.Id}.lease");
            string body = $"{other.Id}\n{other.ProcessName}\n2026-12-23T00:00:00.0000000Z\n";

            File.WriteAllText(Lease(WorkLease.Building), body);
            Assert.False(Waits());
            Assert.False(TheMenuItemWaits());

            File.WriteAllText(Lease(WorkLease.Publishing), body);
            Assert.True(Waits());
            Assert.True(TheMenuItemWaits());
            Assert.False(Waits("MPM2D"));
            // A lease that names no section holds every one (209.19).
            Assert.True(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 1));
            Assert.True(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 2));
            Assert.False(CourseActivity.SectionIsBeingDeployed(_folder, "MPM2D", 1));
            // One that names Section 2 leaves Section 1's Rebuild Preview live, and Review… still waits for any of them (#868).
            File.WriteAllText(Lease(WorkLease.Publishing), body + "\n\nsections 2=2026-12-23T00:00:00.0000000Z\n");
            Assert.True(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 2));
            Assert.False(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 1));
            Assert.True(CourseActivity.IsBeingDeployed(_folder, "ICS3U"));
            Assert.True(Waits());

            File.Delete(Lease(WorkLease.Publishing));
            Assert.False(Waits());
        }
        finally { try { other.Kill(entireProcessTree: true); } catch { } }
    }

    /// <summary>Ruling 209.19: this app's own deploy names its section, so a sibling's Rebuild Preview stays live; Rename and Add Section… wait for any of them.</summary>
    [Fact]
    public void RebuildPreviewWaitsForADeployOfItsOwnSectionOnly()
    {
        using (CourseActivity.BeginPublish(_folder, "ICS3U", 2))
        {
            Assert.True(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 2));
            Assert.False(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 1));
            Assert.True(CourseActivity.IsBeingDeployed(_folder, "ICS3U"));
        }
        Assert.False(CourseActivity.SectionIsBeingDeployed(_folder, "ICS3U", 2));
    }

    /// <summary>
    /// Every case of <c>linksChecklist.offeredWhen.deployCases</c> (#1152):
    /// Review…, its menu item, the four functions on a section row's menu and
    /// Copy a Page into the course all wait, or none does.
    /// </summary>
    [Fact]
    public void WhatChangesTheCourseWaitsAsTheContractsDeployCasesSay()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["linksChecklist"]!["offeredWhen"]!["deployCases"]!.AsArray();
        Assert.NotEmpty(cases);
        Course source = CopyAPageTests.Build(_folder, JsonNode.Parse("""{"folder":"SRC1","sharedFolders":["Concepts"],"pages":["Concepts/Fractions.md"]}""")!);
        Course destination = CopyAPageTests.Build(_folder, JsonNode.Parse("""{"folder":"ICS3U","sharedFolders":["Concepts"],"pages":[]}""")!);
        string activity = Path.Combine(_folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        using var other = AnotherProgram();
        try
        {
            foreach (JsonNode? one in cases)
            {
                string name = one!["name"]!.ToString();
                bool waits = (bool)one["waits"]!;
                IDisposable? own = one["thisAppDeploysSection"] is { } section ? CourseActivity.BeginPublish(_folder, "ICS3U", (int)section) : null;
                var leases = new List<string>();
                foreach (JsonNode? kind in one["leasesElsewhere"]!.AsArray())
                {
                    string lease = Path.Combine(activity, $"ICS3U.{kind}.{other.Id}.lease");
                    File.WriteAllText(lease, $"{other.Id}\n{other.ProcessName}\n2026-12-24T00:00:00.0000000Z\n");
                    leases.Add(lease);
                }

                Assert.True(waits == Waits(), name + ": Review…");
                Assert.True(waits == TheMenuItemWaits(), name + ": the menu item");
                var live = SubjectMenuRules.Enabled(new SubjectMenuRules.Situation
                    { HasFolder = true, Row = SubjectMenuRules.Row.Section, Deploying = CourseActivity.IsBeingDeployed(_folder, "ICS3U") });
                foreach (var item in new[]
                         {
                             SubjectMenuRules.Item.PublishPages, SubjectMenuRules.Item.HidePages,
                             SubjectMenuRules.Item.PublishClassForADate, SubjectMenuRules.Item.AddClass,
                         })
                    Assert.True(waits != live.Contains(item), $"{name}: {item}");
                string? copy = CoursePageCopy.WhyCopyWaits(_folder, source, 1, 1, destination);
                Assert.True((waits ? CopyPageWording.Say("thatCourseIsDeployingRightNow", ("course", "ICS3U")) : null) == copy, $"{name}: Copy a Page says {copy}");
                // Copying only reads the course a page comes from.
                Assert.Null(CoursePageCopy.WhyCopyWaits(_folder, destination, 1, 1, source));

                own?.Dispose();
                foreach (string lease in leases) File.Delete(lease);
                Assert.False(Waits(), name + ": Review… did not come back");
                Assert.False(TheMenuItemWaits(), name + ": the menu item did not come back");
            }
        }
        finally { try { other.Kill(entireProcessTree: true); } catch { } }
    }

    /// <summary>A live program that this one did not start: a child's lease is this program's own (#962).</summary>
    private static Process AnotherProgram() => StrangerProcess.Start();

    /// <summary>Get Ready's Go, and its Finish and Put Everything Back (#1068), wait for a deploy by any program (#1152).</summary>
    [Fact]
    public void GetReadyAsksAboutADeployByAnyProgram()
    {
        string sheet = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "StartOfYearDialog.cs"));
        Assert.DoesNotContain("CourseActivity.IsPublishing(", sheet);
        Assert.Contains("if (goIsRunning || !ChangesLeftPartWay.Current.CanBeSettledNow(change)) return;", sheet);
        string settling = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Assist", "ChangesLeftPartWay.cs"));
        Assert.Contains("return !CourseActivity.IsBeingDeployed(change.Folder, change.CourseCode);", settling);
        Assert.Contains("if (CourseActivity.IsBeingDeployed(folder, course.Code))", sheet);
    }

    /// <summary>An Undo or Redo of the section, or of the whole course, greys both.</summary>
    [Fact]
    public void ReviewWaitsForAnUndo()
    {
        foreach (int? section in new int?[] { 1, null })
        {
            var lease = new UndoStepLease(_folder, "ICS3U", section);
            CourseActivity.BeginUndoMove(lease);
            try
            {
                Assert.True(Waits());
                Assert.True(TheMenuItemWaits());
                Assert.False(Waits("MPM2D"));
            }
            finally { CourseActivity.EndUndoMove(lease); }
            Assert.False(Waits());
            Assert.False(TheMenuItemWaits());
        }
    }

    /// <summary>The menu bar gathers the facts Review… does, and the page asks again whenever another process's deploy can have begun or ended.</summary>
    [Fact]
    public void TheMenuBarGathersTheSameFactsAndThePageAsksAgain()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string menus = File.ReadAllText(Path.Combine(app, "MainWindow.Menus.cs"));
        Assert.Contains("Deploying = folder is not null && course is not null && CourseActivity.IsBeingDeployed(folder, course.Code),", menus);
        Assert.Contains("CourseActivity.FolderRenameUnderWayOn(row, folder, course.Code)", menus);
        Assert.Contains("return SubjectMenuRules.WhileUndoing(situation, aPartOfTheCourseIsUndone, theSectionIsUndone);", menus);
        string list = File.ReadAllText(Path.Combine(app, "Views", "LinksChecklistDialog.cs"));
        Assert.DoesNotContain("CourseActivity.IsPublishing(", list);

        string view = File.ReadAllText(Path.Combine(app, "Views", "SectionDetailView.xaml.cs")).Replace("\r\n", "\n");
        int activated = view.IndexOf("    private void OnWindowActivated(", StringComparison.Ordinal);
        Assert.Contains("RefreshReview();", view[activated..view.IndexOf("\n    }\n", activated, StringComparison.Ordinal)]);
        foreach (string signal in new[] { "AssistActivity.Changed", "CourseActivity.AssistChanged" })
        {
            Assert.Contains($"{signal} += OnPublishChanged;", view);
            Assert.Equal(3, view.Split($"{signal} -= OnPublishChanged;").Length);
        }
    }

    /// <summary>The Help link beside a deploy token opens the PC's page about tokens (#1189), one the web copy of Help holds.</summary>
    [Fact]
    public void TheTokensHelpLinkOpensThePCsPage()
    {
        string root = ContractLoader.RepositoryRoot;
        Assert.Contains("\"id\": \"deploy-tokens\"", File.ReadAllText(Path.Combine(root, "help", "outline.json")));
        Assert.Equal("https://plantoir.app/help/windows/deploy-tokens.html", DeployTokenWording.HelpPage);
        string website = File.ReadAllText(Path.Combine(root, "website", "build.py"));
        Assert.Contains("\"windows/publish-and-deploy\", \"windows/deploy-tokens\"", website);
    }

    /// <summary>Help ▸ Publishing and Deploying opens Help's own page (HIG D14), at the address the web copy gives a page.</summary>
    [Fact]
    public void PublishingAndDeployingOpensHelpsPage()
    {
        string root = ContractLoader.RepositoryRoot;
        string outline = File.ReadAllText(Path.Combine(root, "help", "outline.json"));
        Assert.Contains("\"id\": \"publish-and-deploy\"", outline);
        Assert.True(File.Exists(Path.Combine(root, "help", "pages", "publish-and-deploy.md")));
        Assert.Contains("`windows/<id>.html`", File.ReadAllText(Path.Combine(root, "help", "README.md")));
        Assert.Equal("https://plantoir.app/help/windows/publish-and-deploy.html", PlantoirHelp.PublishingAndDeployingPage);
        string menus = File.ReadAllText(Path.Combine(root, "windows-app", "Plantoir", "MainWindow.Menus.cs"));
        Assert.Contains("Add(help, AssistWording.PublishingAndDeployingTitle, \"helpPublishingAndDeploying\"", menus);
    }
}
