using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// New Course claims its course's name before it writes anything (#899
/// night-5, #912 night-5w; the mac's <c>prepareTheStagedCourse</c>). When
/// another window or another copy of Plantoir is already making ICS3U, the
/// course is made as "ICS3U 2", the Finder's way: the folder AND the course
/// code (Russell, Round 3: "Folder and code"), with nothing shown. The claim
/// is given back last on every path. An existing FOLDER at the plain name is
/// still refused with the wizard's sentence, before anything is claimed.
/// </summary>
[Collection(ReferenceDiskCollection.Name)]
public sealed class NewCourseClaimTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-new-course-claim").FullName;

    public NewCourseClaimTests()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        Directory.CreateDirectory(Courses);
    }

    public void Dispose()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        ReferenceFixtures.Remove(_root);
    }

    private string Workspace => _root;
    private string Courses => Path.Combine(_root, "courses");

    private void Setup(string body) => File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);

    private static NewCourseCreator Creator() => new(new ScriptRunner(new SynchronizationContext()));

    /// <summary>Whether nobody holds the claim on <paramref name="name"/> now: claimed, then given straight back.</summary>
    private bool NameIsFree(string name)
    {
        var claim = ReferenceStaging.TryClaim(Courses, name, refusalSentence: "taken");
        if (claim.Outcome == ReferenceStaging.Outcome.Claimed)
        {
            ReferenceStaging.Remove(Path.Combine(Courses, ReferenceStaging.StagingName(name)));
            ReferenceStaging.GiveBack(Courses, name);
            return true;
        }
        return false;
    }

    [Fact]
    public async Task ASecondNewCourseOfICS3ULandsAsICS3U2WithThatCode()
    {
        Setup("exit 0");
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U");
        var creator = Creator();

        await creator.CreateCourse(new JObject { ["course_code"] = "ICS3U" }, Workspace);

        Assert.Null(creator.PreparationProblem);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        string config = Path.Combine(Courses, "ICS3U 2", "course_config.json");
        Assert.True(File.Exists(config));
        Assert.Equal("ICS3U 2", CourseConfiguration.Load(config).CourseCode);
        // The wizard opens the course it made, read from the creator, never the field typed.
        Assert.Equal("ICS3U 2", creator.CourseCode);
    }

    [Fact]
    public async Task TheClaimIsGivenBackAfterARunThatSucceeded()
    {
        Setup("exit 0");
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U");
        var creator = Creator();

        await creator.CreateCourse(new JObject { ["course_code"] = "ICS3U" }, Workspace);

        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U 2")));
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U 2"))));
        Assert.True(NameIsFree("ICS3U 2"));
    }

    [Fact]
    public async Task TheClaimIsGivenBackAfterARunThatFailed()
    {
        Setup("exit 1");
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U");
        var creator = Creator();

        await creator.CreateCourse(new JObject { ["course_code"] = "ICS3U" }, Workspace);

        Assert.False(creator.Runner.LastRunSucceeded);
        // A failed run lands nothing (#899 Win-6): no course, no staged folder.
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U 2")));
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U 2"))));
        Assert.True(NameIsFree("ICS3U 2"));
    }

    [Fact]
    public async Task AnExistingFolderIsRefusedWithTheWizardsSentenceAndClaimsNothing()
    {
        Setup("exit 0");
        Directory.CreateDirectory(Path.Combine(Courses, "ICS3U"));
        var creator = Creator();

        await creator.CreateCourse(new JObject { ["course_code"] = "ICS3U" }, Workspace);

        Assert.Equal(
            "A course with the code ICS3U already exists. If that’s last year’s, keep a copy of it for reference and then remove it.",
            creator.PreparationProblem);
        Assert.Null(creator.Runner.StartedAt);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U 2")));
        Assert.False(File.Exists(Path.Combine(Courses, "ICS3U", "course_config.json")));
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U"))));
        Assert.True(NameIsFree("ICS3U"));
    }
}
