using System;
using System.Diagnostics;
using System.IO;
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
        using var other = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true })!;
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
            Assert.Equal(CourseActivity.AvailableOnceDeployCompleted, CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
            Assert.False(Waits("MPM2D"));

            File.Delete(Lease(WorkLease.Publishing));
            Assert.False(Waits());
            Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
        }
        finally { try { other.Kill(entireProcessTree: true); } catch { } }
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

    /// <summary>Help ▸ Publishing and Deploying opens Help's own page (HIG D14), at the address the web copy gives a page.</summary>
    [Fact]
    public void PublishingAndDeployingOpensHelpsPage()
    {
        string root = ContractLoader.RepositoryRoot;
        string outline = File.ReadAllText(Path.Combine(root, "help", "outline.json"));
        Assert.Contains("\"id\": \"publish-and-deploy\"", outline);
        Assert.True(File.Exists(Path.Combine(root, "help", "pages", "publish-and-deploy.md")));
        Assert.Contains("`/help/<id>.html`", File.ReadAllText(Path.Combine(root, "help", "README.md")));
        Assert.Equal("https://plantoir.app/help/publish-and-deploy.html", PlantoirHelp.PublishingAndDeployingPage);
        string menus = File.ReadAllText(Path.Combine(root, "windows-app", "Plantoir", "MainWindow.Menus.cs"));
        Assert.Contains("Add(help, AssistWording.PublishingAndDeployingTitle, \"helpPublishingAndDeploying\"", menus);
        Assert.DoesNotContain("PublishingAndDeployingExplained", menus);
    }
}
