using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-34 (the mac's U4d-8 with U4d-78fix's sweep half): New Course and
/// Install Example Course stage under the same hidden
/// <c>.plantoir-importing-</c> name an import uses, so the leftover sweep
/// meets their leftovers too. The activity record names each for what it was
/// (Russell, Q-L1, 2026-12-12): "tidied away a new course that was not
/// finished — HIST1O"; "tidied away the example course, which was not
/// finished". An import's leftover keeps today's words, in one line for all
/// of them. The sweep removes exactly what it removed before. Driven through
/// <see cref="ReferenceCourseUpkeep.BringUpToDate"/>, what reading a working
/// folder runs. The in-app claims are never cleared here: the classes in
/// the reference-disk collection run alongside and rely on theirs, and every
/// folder here is under a temp folder of its own, so no claim is ever ours.
/// </summary>
[Collection(SharedActivityState.Name)]
public class UnfinishedStagingTrailTests : IDisposable
{
    // ---- Stored properties ------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-unfinished-staging").FullName;
    private readonly string _workingFolder;
    private readonly string _courses;
    private readonly string _trailPath;

    private const string NewCourseLineStart = "tidied away a new course that was not finished — ";
    private const string ExampleLine = "tidied away the example course, which was not finished";
    private const string OneImportLineStart = "tidied away an unfinished import left behind by an earlier run — ";
    private const string ImportsLineStart = "tidied away unfinished imports left behind by an earlier run — ";

    // ---- Initializer ------------------------------------------------------------

    public UnfinishedStagingTrailTests()
    {
        _workingFolder = Path.Combine(_root, "workspace");
        _courses = Directory.CreateDirectory(Workspace.CoursesDirectory(_workingFolder)).FullName;
        _trailPath = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "trail")).FullName, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trailPath);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions --------------------------------------------------------------

    /// <summary>A staged folder a crash left, holding the settings text given (or none).</summary>
    private string LeaveAStagedFolder(string folderName, string? settingsText)
    {
        string staging = Directory.CreateDirectory(Path.Combine(_courses, ReferenceStaging.StagingName(folderName))).FullName;
        File.WriteAllText(Path.Combine(staging, "Unit 1.md"), "x");
        if (settingsText is not null)
            File.WriteAllText(Path.Combine(staging, "course_config.json"), settingsText);
        return staging;
    }

    private static string Settings(string courseCode, string? keptForReference) =>
        keptForReference is null
            ? $"{{\"course_code\": \"{courseCode}\"}}"
            : $"{{\"course_code\": \"{courseCode}\", \"kept_for_reference\": {keptForReference}}}";

    private void ReadTheWorkingFolder() =>
        ReferenceCourseUpkeep.BringUpToDate(_workingFolder, Array.Empty<Course>());

    private string TrailText() => File.Exists(_trailPath) ? File.ReadAllText(_trailPath) : "";

    private static int CountOfSweepLines(string text)
    {
        int count = 0;
        foreach (string line in text.Split('\n'))
        {
            if (line.Contains("tidied away ")) count++;
        }
        return count;
    }

    // ---- Tests ------------------------------------------------------------------

    /// <summary>1. A New Course's leftover: its folder is exactly its code, upper-cased, and it is not kept for reference.</summary>
    [Fact]
    public void ALeftoverNewCourseIsNamedAsOne()
    {
        string staging = LeaveAStagedFolder("HIST1O", Settings("HIST1O", keptForReference: null));

        ReadTheWorkingFolder();

        Assert.False(Directory.Exists(staging));
        string text = TrailText();
        Assert.Contains(NewCourseLineStart + "HIST1O", text);
        Assert.DoesNotContain("unfinished import", text);
        Assert.Equal(1, CountOfSweepLines(text));
    }

    /// <summary>
    /// 1b. kept_for_reference is read strictly, as <c>IsKeptForReference</c>
    /// reads it: a <c>false</c>, or a <c>1</c> that is not a JSON true, is not
    /// kept, so the folder named its code is a new course.
    /// </summary>
    [Fact]
    public void KeptForReferenceIsReadStrictly()
    {
        LeaveAStagedFolder("HIST1O", Settings("HIST1O", keptForReference: "false"));
        LeaveAStagedFolder("SCH3U", Settings("SCH3U", keptForReference: "1"));

        ReadTheWorkingFolder();

        string text = TrailText();
        Assert.Contains(NewCourseLineStart + "HIST1O", text);
        Assert.Contains(NewCourseLineStart + "SCH3U", text);
        Assert.Equal(2, CountOfSweepLines(text));
    }

    /// <summary>2. The example's leftover is named as the example, never by its claim name.</summary>
    [Fact]
    public void ALeftoverExampleCourseIsNamedAsTheExample()
    {
        string staging = LeaveAStagedFolder("example_1a2b3c4d", Settings("ICS3U", keptForReference: null));

        ReadTheWorkingFolder();

        Assert.False(Directory.Exists(staging));
        string text = TrailText();
        Assert.Contains(ExampleLine, text);
        Assert.DoesNotContain("example_", text);
        Assert.DoesNotContain(NewCourseLineStart, text);
        Assert.Equal(1, CountOfSweepLines(text));
    }

    /// <summary>3. An import's leftover keeps today's words, letter for letter.</summary>
    [Fact]
    public void ALeftoverImportKeepsTodaysWords()
    {
        string staging = LeaveAStagedFolder("ICS4U-2025", Settings("ICS4U", keptForReference: "true"));

        ReadTheWorkingFolder();

        Assert.False(Directory.Exists(staging));
        string text = TrailText();
        Assert.Contains(OneImportLineStart + "ICS4U-2025", text);
        Assert.Equal(1, CountOfSweepLines(text));
    }

    /// <summary>4. One of each: three lines, and the imports together in one.</summary>
    [Fact]
    public void OneOfEachLeavesThreeLinesAndTheImportsShareOne()
    {
        string newCourse = LeaveAStagedFolder("HIST1O", Settings("HIST1O", keptForReference: null));
        string example = LeaveAStagedFolder("example_1a2b3c4d", null);
        string firstImport = LeaveAStagedFolder("ICS4U-2025", Settings("ICS4U", keptForReference: "true"));
        string secondImport = LeaveAStagedFolder("ICS3U-REF", Settings("ICS3U", keptForReference: "true"));

        ReadTheWorkingFolder();

        Assert.False(Directory.Exists(newCourse));
        Assert.False(Directory.Exists(example));
        Assert.False(Directory.Exists(firstImport));
        Assert.False(Directory.Exists(secondImport));
        string text = TrailText();
        Assert.Contains(NewCourseLineStart + "HIST1O", text);
        Assert.Contains(ExampleLine, text);
        Assert.Contains(ImportsLineStart, text);
        Assert.Contains("ICS4U-2025", text);
        Assert.Contains("ICS3U-REF", text);
        Assert.Equal(3, CountOfSweepLines(text));
    }

    /// <summary>
    /// 5. (U4d-78fix) A copy or import kept for reference that stopped part
    /// way still holds the live course's settings, not yet marked (the mark is
    /// written last). Its staged folder is the name ProposedFolderName gives
    /// (a year or -REF), or the name of the reference course it replaces,
    /// never exactly its code, so it is an import and never a new course.
    /// </summary>
    [Fact]
    public void AnUnfinishedReferenceCopyIsNeverCalledANewCourse()
    {
        string withAYear = ReferenceCourse.ProposedFolderName("ICS3U", 2025, new[] { "ICS3U" });
        string withNoYear = ReferenceCourse.ProposedFolderName("SCH3U", null, new[] { "SCH3U" });
        const string replacedCourse = "MPM2D-2019";
        LeaveAStagedFolder(withAYear, Settings("ICS3U", keptForReference: null));
        LeaveAStagedFolder(withNoYear, Settings("SCH3U", keptForReference: "false"));
        LeaveAStagedFolder(replacedCourse, Settings("MPM2D", keptForReference: null));
        LeaveAStagedFolder("HIST1O", Settings("HIST1O", keptForReference: null));

        ReadTheWorkingFolder();

        string text = TrailText();
        Assert.DoesNotContain(NewCourseLineStart + withAYear, text);
        Assert.DoesNotContain(NewCourseLineStart + withNoYear, text);
        Assert.DoesNotContain(NewCourseLineStart + replacedCourse, text);
        Assert.Contains(ImportsLineStart, text);
        Assert.Contains(withAYear, text);
        Assert.Contains(withNoYear, text);
        Assert.Contains(replacedCourse, text);
        Assert.Contains(NewCourseLineStart + "HIST1O", text);
        Assert.Equal(2, CountOfSweepLines(text));
    }

    /// <summary>6. Settings that cannot be read, or none at all, make an import: today's line, never skipped.</summary>
    [Fact]
    public void UnreadableSettingsIsAnImport()
    {
        string garbled = LeaveAStagedFolder("HIST1O", "this is not JSON");
        string none = LeaveAStagedFolder("SCH3U", null);

        ReadTheWorkingFolder();

        Assert.False(Directory.Exists(garbled));
        Assert.False(Directory.Exists(none));
        string text = TrailText();
        Assert.DoesNotContain(NewCourseLineStart, text);
        Assert.Contains(ImportsLineStart, text);
        Assert.Contains("HIST1O", text);
        Assert.Contains("SCH3U", text);
        Assert.Equal(1, CountOfSweepLines(text));
    }
}
