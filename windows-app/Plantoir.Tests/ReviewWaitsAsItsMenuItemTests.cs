using System;
using System.IO;
using Plantoir.Core.Models;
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
    private bool TheMenuItemWaits() => !SubjectMenuRules.Enabled(new SubjectMenuRules.Situation
    {
        HasFolder = true, Row = SubjectMenuRules.Row.Section, HasLinksOffer = true,
        Deploying = CourseActivity.IsPublishing(_folder, "ICS3U"),
        FolderRenameUnderWay = CourseActivity.FolderRenameUnderWayOn(SubjectMenuRules.Row.Section, _folder, "ICS3U"),
    }).Contains(SubjectMenuRules.Item.PublishPagesLinksLeadTo);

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
