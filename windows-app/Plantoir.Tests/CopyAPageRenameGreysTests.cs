using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1067 W2 (Russell, 2026-12-07: "Copy a Page refuses and greys BOTH ways
/// while a Rename Folder holds a course"; the mac's <c>CopyPageSheet.refusal</c>
/// after #1067 M3): while a Rename folder holds the course the page comes
/// from, or the course it goes to, the dialog's first stage greys Copy and its
/// note says <see cref="CourseActivity.FolderRenameRefusal"/> for that course.
/// The source is asked FIRST, before every other reason; the destination's
/// rename LAST, after "nowhere to put it". A press, and the moment before the
/// write, refuse for either course before anything is planned or written.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CopyAPageRenameGreysTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-copy-a-page-rename-greys-");

    private const string DialogFile = "Plantoir/Views/CopyAPageDialog.cs";
    private const string SourceAsked = "CourseActivity.FolderRenameRefusal(_workspacePath, _source.Code)";
    private const string DestinationAsked = "CourseActivity.FolderRenameRefusal(_workspacePath, destination.Code)";

    // MARK: - Computed properties

    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    // MARK: - Initializer

    public CopyAPageRenameGreysTests()
    {
        CourseActivity.Reset();
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private Course Build(string code, bool withPages, bool withFolders)
    {
        var shared = new JsonArray();
        if (withFolders) shared.Add("Concepts");
        var pages = new JsonArray();
        if (withPages) pages.Add("Concepts/Fractions.md");
        var side = new JsonObject { ["folder"] = code, ["sharedFolders"] = shared, ["pages"] = pages };
        return CopyAPageTests.Build(_root, side);
    }

    private string? Why(Course source, Course? destination, int destinationsOffered = 1) =>
        CoursePageCopy.WhyCopyWaits(_root, source, CoursePageCopy.Offered(source).Count, destinationsOffered, destination);

    [Fact]
    public void NoRename_TodaysAnswersStand()
    {
        var source = Build("SRC1", withPages: true, withFolders: true);
        var destination = Build("DST1", withPages: false, withFolders: true);
        Assert.Null(Why(source, destination));

        var empty = Build("SRC2", withPages: false, withFolders: true);
        Assert.Equal(CopyPageWording.Say("thisCourseHasNoPagesToCopy", ("course", ReferenceCourse.ShownCode(empty))), Why(empty, destination));
        Assert.Equal(CopyPageWording.Say("thereIsNoCourseToCopyInto"), Why(source, null, destinationsOffered: 0));

        var nowhere = Build("DST2", withPages: false, withFolders: false);
        Assert.Equal(CopyPageWording.Say("thatCourseHasNowhereToPutIt", ("course", ReferenceCourse.ShownCode(nowhere))), Why(source, nowhere));
    }

    [Fact]
    public void ARenameOfTheSource_IsSaidFirst_EvenWithNoPages()
    {
        var source = Build("SRC1", withPages: true, withFolders: true);
        var empty = Build("SRC2", withPages: false, withFolders: true);
        var destination = Build("DST1", withPages: false, withFolders: true);
        using var claim = CourseActivity.BeginFolderRename(_root, "SRC1");
        using var second = CourseActivity.BeginFolderRename(_root, "SRC2");
        Assert.NotNull(claim);
        Assert.NotNull(second);

        Assert.Equal(CourseActivity.FolderRenameRefusal(_root, "SRC1"), Why(source, destination));
        Assert.Equal(CourseActivity.FolderRenameRefusal(_root, "SRC1"), Why(source, null, destinationsOffered: 0));
        Assert.Equal(CourseActivity.FolderRenameRefusal(_root, "SRC2"), Why(empty, destination));
    }

    [Fact]
    public void ARenameOfTheDestination_IsSaidLast()
    {
        var source = Build("SRC1", withPages: true, withFolders: true);
        var destination = Build("DST1", withPages: false, withFolders: true);
        var nowhere = Build("DST2", withPages: false, withFolders: false);
        using var claim = CourseActivity.BeginFolderRename(_root, "DST1");
        using var second = CourseActivity.BeginFolderRename(_root, "DST2");
        Assert.NotNull(claim);
        Assert.NotNull(second);

        Assert.Equal(CourseActivity.FolderRenameRefusal(_root, "DST1"), Why(source, destination));
        // "Nowhere to put it" is asked before the destination's rename (the mac's order).
        Assert.Equal(CopyPageWording.Say("thatCourseHasNowhereToPutIt", ("course", ReferenceCourse.ShownCode(nowhere))), Why(source, nowhere));
    }

    [Fact]
    public void ARenameThatEnds_GivesCopyBack()
    {
        var source = Build("SRC1", withPages: true, withFolders: true);
        var destination = Build("DST1", withPages: false, withFolders: true);
        var claim = CourseActivity.BeginFolderRename(_root, "DST1");
        Assert.NotNull(claim);
        Assert.NotNull(Why(source, destination));
        claim!.Dispose();
        Assert.Null(Why(source, destination));
    }

    /// <summary>
    /// #1152: a deploy of the destination greys Copy with the sentence the
    /// write refuses with, after "nowhere to put it"; a deploy of the source
    /// does not. The dialog draws again as one begins and ends.
    /// </summary>
    [Fact]
    public void ADeployOfTheDestinationGreysCopyAndOneOfTheSourceDoesNot()
    {
        var source = Build("SRC1", withPages: true, withFolders: true);
        var destination = Build("DST1", withPages: false, withFolders: true);
        var nowhere = Build("DST2", withPages: false, withFolders: false);
        using (CourseActivity.BeginPublish(_root, "SRC1", 1)) Assert.Null(Why(source, destination));
        using (CourseActivity.BeginPublish(_root, "DST1", 1))
        using (CourseActivity.BeginPublish(_root, "DST2", 1))
        {
            Assert.Equal(CopyPageWording.Say("thatCourseIsDeployingRightNow", ("course", ReferenceCourse.ShownCode(destination))), Why(source, destination));
            Assert.Equal(CopyPageWording.Say("thatCourseHasNowhereToPutIt", ("course", ReferenceCourse.ShownCode(nowhere))), Why(source, nowhere));
        }
        Assert.Null(Why(source, destination));

        string text = File.ReadAllText(Path.Combine(WindowsApp, DialogFile));
        string letGo = MethodBody(text, "private void LetGo(");
        foreach (string signal in new[] { "CourseActivity.PublishChanged", "LeaseWatcher.Changed" })
        {
            Assert.Contains(signal + " += DeployChanged;", text);
            Assert.Contains(signal + " -= DeployChanged;", letGo);
        }
    }

    /// <summary>
    /// Source reading: the note asks <see cref="CoursePageCopy.WhyCopyWaits"/>,
    /// and the press and the moment before the write each ask the SOURCE's
    /// rename and then the destination's, before the plan and before the write.
    /// </summary>
    [Fact]
    public void ThePressAndTheWriteAskBothCourses_SourceFirst_BeforeAnythingIsPlannedOrWritten()
    {
        string text = File.ReadAllText(Path.Combine(WindowsApp, DialogFile));
        Assert.Contains("CoursePageCopy.WhyCopyWaits(", MethodBody(text, "private void RefreshAsk("));

        string pressed = MethodBody(text, "private async Task PrimaryPressed(");
        AssertAskedInOrder(pressed, "PrimaryPressed", "CoursePageCopy.MakePlan(");

        string copyNow = MethodBody(text, "private async Task CopyNow(");
        AssertAskedInOrder(copyNow, "CopyNow", "CourseActivity.IsPublishing(");
        AssertAskedInOrder(copyNow, "CopyNow", "Task.Run(");
        AssertAskedInOrder(copyNow, "CopyNow", "savingACopyFirst");
    }

    private static void AssertAskedInOrder(string body, string method, string before)
    {
        int source = body.IndexOf(SourceAsked, StringComparison.Ordinal);
        int destination = body.IndexOf(DestinationAsked, StringComparison.Ordinal);
        int acts = body.IndexOf(before, StringComparison.Ordinal);
        Assert.True(source >= 0, $"{method} never asks the source's rename");
        Assert.True(destination >= 0, $"{method} never asks the destination's rename");
        Assert.True(acts >= 0, $"{method} has no {before}");
        Assert.True(source < destination, $"{method} asks the destination's rename before the source's");
        Assert.True(destination < acts, $"{method} asks a rename after {before}");
    }

    private static string MethodBody(string text, string method)
    {
        int start = text.IndexOf(method, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{method} is not in {DialogFile}");
        int end = text.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        if (end < 0) end = text.IndexOf("\n    }\r\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"{method} in {DialogFile} has no end");
        return text.Substring(start, end - start);
    }
}
