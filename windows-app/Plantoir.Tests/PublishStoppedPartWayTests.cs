using ModelContextProtocol;
using Plantoir.Core.Assist;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #165: a publish that fails part way ANSWERS, says what was only partly
/// done, and names the copy that puts it back -- like every other changing
/// tool, instead of leaving the tool as a protocol error.
/// </summary>
public class PublishStoppedPartWayTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-part-way").FullName;

    public PublishStoppedPartWayTests()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        string directory = Path.Combine(_folder, "courses", "ICS3U");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2", "Unit 1, Day 3" })
        {
            string full = Path.Combine(directory, "section1", "All Classes", title + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "---\npublish: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        }
        // On a day of its own, so a publish by date names one class.
        string dayThree = Page("Unit 1, Day 3");
        File.WriteAllText(dayThree, File.ReadAllText(dayThree).Replace("2026-09-08", "2026-09-14"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string Page(string title) =>
        Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", title + ".md");

    /// <summary>
    /// The contract's sentence (#436, mac #412: <c>wording.publishStoppedPartWay</c>),
    /// "{what}" being the unit asked for or "the pages you named". The pointer
    /// to Restore Section (<c>wording.restoreSectionPutsItBack</c>) is said
    /// ONLY in Plantoir's own window, which has that button — never to an
    /// outside assistant (director's ruling, as on the mac).
    /// </summary>
    /// <remarks>
    /// Since #899 W7a a publish is ONE step through the door, a page list and
    /// a whole unit alike: all of it or none. So the only way it stops part
    /// way is the door's own: Day 2 refuses (read-only) and Day 1, already
    /// swapped in, cannot be put back, not then and not by Plantoir's own
    /// tries (#1068: another program holds it open). A whole unit and
    /// the pages named each have words of their own
    /// (<c>whenPuttingBackFails</c>), which name no hidden file; one page by
    /// itself keeps the sentence (the test after this).
    /// A refusal that put everything back says "Nothing was changed" (the
    /// next test).
    /// </remarks>
    [Theory]
    [InlineData("Unit 1", "Unit 1", false)]
    [InlineData("Unit 1, Day 1|Unit 1, Day 2", "the pages you named", false)]
    [InlineData("Unit 1", "Unit 1", true)]
    [InlineData("Unit 1, Day 1|Unit 1, Day 2", "the pages you named", true)]
    public async Task APageThatCannotBeWrittenIsAnsweredAndTheCopyIsNamedOnlyInTheWindow(
        string asked, string what, bool inTheWindow)
    {
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = inTheWindow ? AssistSurface.LocalWindow : AssistSurface.Outside,
            Patience = EverythingStaysInUse.Brief,
            UndoSeams = inUse.Seams,
        };
        var tools = new PlantoirTools(workspace);
        var progress = new Progress<ProgressNotificationValue>(_ => { });

        // The page can be read and planned, and not written: the failure comes
        // AFTER the copy is taken, which is when the pointer has a copy to name.
        File.SetAttributes(Page("Unit 1, Day 2"), FileAttributes.ReadOnly);
        try
        {
            var answer = await tools.PublishPages("ICS3U", 1, progress, default,
                                                  asked.Split('|'), preview: false);
            string said = answer.Summary();
            Assert.NotNull(workspace.ConversationBackupPath);
            Assert.DoesNotContain("Nothing was", said);
            // True to the disk: Day 1 holds the new content, Day 2 the old.
            Assert.Contains("publish: true", File.ReadAllText(Page("Unit 1, Day 1")));
            Assert.Contains("publish: false", File.ReadAllText(Page("Unit 1, Day 2")));
            string title = asked == what ? ChangeLeftPartWay.OnlySomePublished.Replace("{what}", what) : ChangeLeftPartWay.OnlySomeNamedPublished;
            Assert.StartsWith(title + " ", said);
            Assert.Contains($"{ChangeLeftPartWay.PublishedLabel}: Unit 1, Day 1. ", said);
            Assert.Equal(inTheWindow, said.Contains(ChangeLeftPartWay.CanPutBackOrFinish));
            Assert.EndsWith($"{ChangeLeftPartWay.LikelyCause}: {ChangeLeftPartWay.DriveOrAnotherProgram}.", said);
            Assert.DoesNotContain(".plantoir-undo-", said);
            Assert.DoesNotContain("Restore Section", said);
        }
        finally { File.SetAttributes(Page("Unit 1, Day 2"), FileAttributes.Normal); }
    }

    /// <summary>
    /// One page asked for by itself, with a page it links to going out too,
    /// has no title of its own (<c>saidForNote</c>), and keeps the contract's
    /// sentence and its pointer.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnePageByItselfKeepsItsSentence(bool inTheWindow)
    {
        string linked = Path.Combine(_folder, "courses", "ICS3U", "section1", "Concepts", "Variables.md");
        Directory.CreateDirectory(Path.GetDirectoryName(linked)!);
        File.WriteAllText(linked, "---\npublish: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        File.AppendAllText(Page("Unit 1, Day 1"), "[[Variables]]\n");
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = inTheWindow ? AssistSurface.LocalWindow : AssistSurface.Outside,
            Patience = EverythingStaysInUse.Brief,
            UndoSeams = inUse.Seams,
        };
        var changing = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1" }).Changing.ToList();
        Assert.Equal(2, changing.Count);
        // The second page the step writes cannot be written, and the first cannot be put back.
        string first = Path.Combine(_folder, changing[0].RelativePath), second = Path.Combine(_folder, changing[1].RelativePath);
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            string said = (await new PlantoirTools(workspace).PublishPages("ICS3U", 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                                                          new[] { "Unit 1, Day 1" }, preview: false)).Summary();
            Assert.Contains("publish: true", File.ReadAllText(first));
            Assert.Contains("publish: false", File.ReadAllText(second));
            Assert.StartsWith(AssistWording.PublishStoppedPartWay("the pages you named", ""), said);
            // Plantoir's own tries removed the copy kept beside the page, which the list holds: never named once it is gone.
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(first)!, ".*.plantoir-undo-*-orig"));
            Assert.DoesNotContain(".plantoir-undo-", said);
            if (inTheWindow)
                Assert.EndsWith(AssistWording.RestoreSectionPutsItBack("1"), said);
            else
                Assert.DoesNotContain("Restore Section", said);
        }
        finally { File.SetAttributes(second, FileAttributes.Normal); }
    }

    /// <summary>
    /// #1027's review, low 3: a copy from the menu whose page could not be
    /// made says the mac's "Nothing was created: …" with the reason in a
    /// teacher's words: a permission said plainly, never the .NET message.
    /// MUST FAIL with the exception's own message put back.
    /// </summary>
    [Fact]
    public void ACopyThatCouldNotBeMadeSaysWhyInPlainWords()
    {
        var denied = new UnauthorizedAccessException("Access to the path 'C:\\x\\Week 5.md' is denied.");
        Assert.Equal("Nothing was created: " + AssistWorkspace.ReasonItStopped(denied), AssistWorkspace.NothingWasCreated(denied));
        Assert.DoesNotContain("Access to the path", AssistWorkspace.NothingWasCreated(denied));
        var other = new IOException("The network path was not found.");
        Assert.Equal("Nothing was created: The network path was not found.", AssistWorkspace.NothingWasCreated(other));
    }

    /// <summary>
    /// A publish whose FIRST write fails changed nothing, and says the mac's
    /// "Nothing was changed: …" — never "Only part of … was changed", and no
    /// pointer at a copy, since there is nothing to put back (#550). On every
    /// tool that marks pages: a page list, a whole unit, and a class by date.
    /// </summary>
    [Fact]
    public async Task APublishWhoseFirstWriteFailsSaysNothingWasChanged()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow };
        var tools = new PlantoirTools(workspace);
        var progress = new Progress<ProgressNotificationValue>(_ => { });
        // Day 2 on its own day, so "the class on 2026-09-08" is Day 1 alone.
        File.WriteAllText(Page("Unit 1, Day 2"), "---\npublish: false\ncreated: 2026-09-10T07:00:00.000-0400\n---\nBody.\n");

        File.SetAttributes(Page("Unit 1, Day 1"), FileAttributes.ReadOnly);
        try
        {
            string named = (await tools.PublishPages("ICS3U", 1, progress, default,
                                                     new[] { "Unit 1, Day 1" }, preview: false)).Summary();
            string unit = (await tools.PublishPages("ICS3U", 1, progress, default,
                                                    new[] { "Unit 1" }, preview: false)).Summary();
            string byDate = (await tools.PublishClassOn("ICS3U", 1, "2026-09-08", progress, default, preview: false)).Summary();

            string because = " Nothing was changed. " + SaveThatStoppedTests.AskAgainWhenReadOnly("Unit 1, Day 1");
            Assert.Equal("Unit 1, Day 1 was not published." + because, named);
            Assert.Equal("Unit 1 was not published." + because, unit);
            Assert.Equal("Unit 1, Day 1 was not published." + because, byDate);
            Assert.Contains("publish: false", File.ReadAllText(Page("Unit 1, Day 2")));
        }
        finally { File.SetAttributes(Page("Unit 1, Day 1"), FileAttributes.Normal); }
    }
}
