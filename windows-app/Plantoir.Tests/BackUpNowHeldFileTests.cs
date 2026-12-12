using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 F (Russell's ruling of 2026-12-12, "Name the open file"): Back Up Now refused
/// because another program holds a file of the course open names that file by its own
/// name and offers Try Again, as Restore does. Title <c>backupCouldNotBeSavedTitle</c>;
/// message <c>backups.backUpNow.wording.heldByAnotherProgram</c>; nothing in the course
/// changes and no zip is left. Every other failure is said as #912 W9 left it, and the
/// trail keeps its <c>backup could not be saved</c> line naming "a backup". The file is
/// held by this test with <see cref="FileShare.None"/> and released in tear-down.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class BackUpNowHeldFileTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    private readonly SectionSwapFixture _fixture = new();

    /// <summary>The file another program holds open, while the test holds it.</summary>
    private FileStream? _held;

    // MARK: - Computed properties

    private string HeldPath => Path.Combine(_fixture.CourseDir, "section1", "unit 2 notes.md");

    private string BackupsFolder => CourseArchiver.BackupsDirectory(_fixture.CoursesDir, Code);

    // MARK: - Initializer

    public BackUpNowHeldFileTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
        Directory.CreateDirectory(Path.GetDirectoryName(HeldPath)!);
        File.WriteAllText(HeldPath, "Notes for unit 2.\n");
    }

    public void Dispose()
    {
        Release();
        ActivityTrail.SetCustomLogPathForTesting(null);
        CourseActivity.Reset();
        _fixture.Dispose();
    }

    // MARK: - Functions

    /// <summary>Test 1: the held file is named by its own name, under the approved title, and Try Again is offered. Red on the base.</summary>
    [Fact]
    public void AHeldFileIsNamedAndOffersTryAgain()
    {
        Exception error = BackUpWhileHeld();

        Assert.IsType<FileHeldOpenException>(error);
        BackUpNowAlert alert = CourseArchiver.AlertForAFailedBackUpNow(Code, error);

        Assert.Equal(SharedMediaWording.BackupCouldNotBeSavedTitle, alert.Title);
        Assert.Equal(ContractSentence("unit 2 notes.md", Code), alert.Message);
        Assert.Contains("unit 2 notes.md", alert.Message);
        Assert.DoesNotContain("\\", alert.Message);
        Assert.DoesNotContain("section1", alert.Message);
        Assert.True(alert.OffersTryAgain, "a held file offers Try Again");
    }

    /// <summary>Test 2 (guard): after the refusal no zip and no temporary file is left in the course's backups, and the course is as it was.</summary>
    [Fact]
    public void NothingIsLeftAfterAHeldFile()
    {
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);

        BackUpWhileHeld();

        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        List<string> leftBehind = new();
        if (Directory.Exists(BackupsFolder))
        {
            foreach (string file in Directory.EnumerateFiles(BackupsFolder, "*", SearchOption.AllDirectories))
            {
                leftBehind.Add(file);
            }
        }
        Assert.True(leftBehind.Count == 0, "left behind:\n" + string.Join("\n", leftBehind));
    }

    /// <summary>Test 3 (guard): a plain failure says the approved pair and a store problem its own sentence, neither offering Try Again.</summary>
    [Fact]
    public void EveryOtherFailureIsSaidAsToday()
    {
        BackUpNowAlert plain = CourseArchiver.AlertForAFailedBackUpNow(Code, new IOException("Could not write the archive"));
        Assert.Equal(SharedMediaWording.BackupCouldNotBeSavedTitle, plain.Title);
        Assert.Equal(SharedMediaWording.BackupCouldNotBeSaved, plain.Message);
        Assert.False(plain.OffersTryAgain);

        SharedMediaProblem picture = SharedMediaProblem.MediaUnreadable("Media/a.png");
        BackUpNowAlert named = CourseArchiver.AlertForAFailedBackUpNow(Code, picture);
        Assert.Equal("Could not back up ICS3U", named.Title);
        Assert.Equal(picture.Message, named.Message);
        Assert.False(named.OffersTryAgain);
    }

    /// <summary>Test 4 (guard): the held-file case still writes one <c>backup could not be saved</c> line naming "a backup".</summary>
    [Fact]
    public void TheTrailLineIsAsToday()
    {
        Exception error = BackUpWhileHeld();

        CourseArchiver.AlertForAFailedBackUpNow(Code, error);

        var lines = new List<string>();
        foreach (string line in _fixture.Trail().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Contains("ICS3U · could not save a backup: ", StringComparison.Ordinal))
                lines.Add(line.TrimEnd('\r'));
        }
        Assert.Single(lines);
    }

    /// <summary>Test 5: the Windows sentence is the contract's key, filled, three paragraphs with a blank line between. Red on the base.</summary>
    [Fact]
    public void TheHeldFileSentenceIsTheContractsOwn()
    {
        string template = ContractTemplate();
        Assert.Equal(template, SharedMediaWording.BackUpNowTemplateFor("heldByAnotherProgram"));
        Assert.Equal(ContractSentence("notes.docx", Code), SharedMediaWording.HeldByAnotherProgram(Code, "notes.docx"));
        Assert.Equal(3, SharedMediaWording.HeldByAnotherProgram(Code, "notes.docx").Split("\n\n").Length);
    }

    /// <summary>Test 6: Back Up Now's catch shows Restore's held-file alert when the decision offers Try Again, and backs up again on Try Again. Red on the base.</summary>
    [Fact]
    public void BackUpNowsHeldFileAlertIsRestoresAlert()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        string backUp = MethodBody(source, "private async Task BackUpCourse(Course course)");

        int caught = backUp.IndexOf("catch (Exception error)", StringComparison.Ordinal);
        Assert.True(caught >= 0, "no catch in BackUpCourse");
        string handler = backUp[caught..];
        Assert.Contains("CourseArchiver.AlertForAFailedBackUpNow(", handler);
        Assert.Contains(".OffersTryAgain", handler);
        Assert.Contains("AskToTryAgainAfterAHeldFile(", handler);
        Assert.Contains("await BackUpCourse(course)", handler);
    }

    // MARK: - Functions: helpers

    /// <summary>Back Up Now while the file is held; the file is released before returning.</summary>
    private Exception BackUpWhileHeld()
    {
        Hold();
        Exception error = Assert.ThrowsAny<Exception>(
            () => CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.TeacherPressedBackUp()));
        Release();
        return error;
    }

    private void Hold() => _held = new FileStream(HeldPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private void Release()
    {
        _held?.Dispose();
        _held = null;
    }

    private static string ContractTemplate() =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["backUpNow"]!["wording"]!["heldByAnotherProgram"]!.GetValue<string>();

    private static string ContractSentence(string name, string code) =>
        ContractTemplate().Replace("{NAME}", name, StringComparison.Ordinal).Replace("{CODE}", code, StringComparison.Ordinal);

    /// <summary>From the signature to the method's closing brace at the class's member indent.</summary>
    private static string MethodBody(string source, string signature)
    {
        string normalised = source.Replace("\r\n", "\n");
        int start = normalised.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + signature);
        int end = normalised.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, "no end for: " + signature);
        return normalised[start..end];
    }
}
