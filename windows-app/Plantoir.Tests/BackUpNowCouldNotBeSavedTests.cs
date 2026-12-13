using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 W9 (the mac's #785 MP3, <c>BackUpNowCouldNotBeSavedTests</c> 78 to 150): a Back Up
/// Now that fails plainly says Russell's approved title and message
/// (<c>backups.sharedMedia.wording.backupCouldNotBeSavedTitle</c> over
/// <c>backupCouldNotBeSaved</c>), told apart by the error's TYPE through
/// <see cref="CourseArchiver.IsAPlainBackUpFailure"/>; a failure that names a picture or a count
/// keeps "Could not back up {CODE}" over its own sentence; and a failure that is not the store's
/// writes <c>backup could not be saved</c> with the error's own words, which the alert never
/// carries.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class BackUpNowCouldNotBeSavedTests : IDisposable
{
    // MARK: - Stored properties

    private readonly SectionSwapFixture _fixture = new();

    // MARK: - Initializer

    public BackUpNowCouldNotBeSavedTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        _fixture.Dispose();
    }

    // MARK: - Functions: the door

    /// <summary>
    /// The course's backups folder is a FILE, so the zip cannot be written: the system's own
    /// error, the plain failure. The approved pair, the course byte for byte as it was, and one
    /// trail line naming the course and "a backup" with the error's own words.
    /// </summary>
    [Fact]
    public void APlainFailureSaysTheApprovedPairAndChangesNothing()
    {
        string backups = Path.Combine(_fixture.CoursesDir, "_backups");
        Directory.CreateDirectory(backups);
        File.WriteAllText(Path.Combine(backups, "ICS3U"), "a file where the course's backups folder would be\n");
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);

        Exception error = Assert.ThrowsAny<Exception>(() => CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.TeacherPressedBackUp()));
        (string title, string message) = CourseArchiver.AlertForAFailedBackUpNow("ICS3U", error);

        Assert.Equal(SharedMediaWording.BackupCouldNotBeSavedTitle, title);
        Assert.Equal(SharedMediaWording.BackupCouldNotBeSaved, message);
        Assert.Equal("The backup could not be saved.", title);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));

        var lines = new List<string>();
        foreach (string line in _fixture.Trail().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Contains("ICS3U · could not save a backup: ", StringComparison.Ordinal))
                lines.Add(line.TrimEnd('\r'));
        }
        string only = Assert.Single(lines);
        string words = error.Message.Trim();
        string lastWords = words.Length > 20 ? words[^20..] : words;
        Assert.EndsWith(lastWords, only, StringComparison.Ordinal);
    }

    // MARK: - Functions: the rule

    /// <summary>The plain failures are the store's <c>CouldNotSave</c> and any error that is not the store's; every other store case is not.</summary>
    [Fact]
    public void ThePlainFailuresAreCouldNotSaveAndAnyOtherError()
    {
        Assert.True(CourseArchiver.IsAPlainBackUpFailure(SharedMediaProblem.CouldNotSave("zip exited 15")));
        Assert.True(CourseArchiver.IsAPlainBackUpFailure(new IOException("Could not write the archive")));
        Assert.True(CourseArchiver.IsAPlainBackUpFailure(new UnauthorizedAccessException("Access to the path is denied.")));

        int asked = 0;
        foreach (SharedMediaProblemCase problemCase in Enum.GetValues<SharedMediaProblemCase>())
        {
            if (problemCase == SharedMediaProblemCase.CouldNotSave) continue;
            SharedMediaProblem problem = OneOf(problemCase);
            Assert.Equal(problemCase, problem.Case);
            Assert.False(CourseArchiver.IsAPlainBackUpFailure(problem), problemCase + " is not the plain failure");
            asked++;
        }
        Assert.Equal(Enum.GetValues<SharedMediaProblemCase>().Length - 1, asked);
    }

    /// <summary>A failure that names a picture or a count keeps "Could not back up ICS3U" over its own sentence.</summary>
    [Fact]
    public void AFailureNamingAPictureOrACountKeepsItsOwnSentenceAndTitle()
    {
        SharedMediaProblem picture = SharedMediaProblem.MediaUnreadable("Media/a.png");
        (string pictureTitle, string pictureMessage) = CourseArchiver.AlertForAFailedBackUpNow("ICS3U", picture);
        Assert.Equal(BackupProblemTitle.BackingUp("ICS3U"), pictureTitle);
        Assert.Equal("Could not back up ICS3U", pictureTitle);
        Assert.Equal(picture.Message, pictureMessage);

        SharedMediaProblem count = SharedMediaProblem.MediaHasTooManyEntries(200000);
        (string countTitle, string countMessage) = CourseArchiver.AlertForAFailedBackUpNow("ICS3U", count);
        Assert.Equal(BackupProblemTitle.BackingUp("ICS3U"), countTitle);
        Assert.Equal(count.Message, countMessage);
    }

    /// <summary>
    /// The doors (source): Back Up Now's catch calls <see cref="CourseArchiver.AlertForAFailedBackUpNow"/>
    /// and Restore…'s calls <see cref="RestoreWholeCourseWording.AlertForARefusedRestore"/>; neither
    /// builds a title with <see cref="BackupProblemTitle"/> beside it any more.
    /// </summary>
    [Fact]
    public void TheDoorsCallTheRules()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));

        string backUp = MethodBody(source, "private async Task BackUpCourse(Course course)");
        Assert.Contains("CourseArchiver.AlertForAFailedBackUpNow(", backUp);
        Assert.DoesNotContain("BackupProblemTitle", backUp);

        string restore = MethodBody(source, "private async Task RestoreWholeCourse(BackupItem item)");
        Assert.Contains("RestoreWholeCourseWording.AlertForARefusedRestore(", restore);
        Assert.DoesNotContain("BackupProblemTitle", restore);
    }

    // MARK: - Functions: helpers

    /// <summary>From the signature to the method's closing brace at the class's member indent.</summary>
    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + signature);
        string normalised = source.Replace("\r\n", "\n");
        start = normalised.IndexOf(signature, StringComparison.Ordinal);
        int end = normalised.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, "no end for: " + signature);
        return normalised[start..end];
    }

    /// <summary>One problem of each case, made through its own factory.</summary>
    private static SharedMediaProblem OneOf(SharedMediaProblemCase problemCase)
    {
        switch (problemCase)
        {
            case SharedMediaProblemCase.NotASmallBackupName: return SharedMediaProblem.NotASmallBackupName("x.zip");
            case SharedMediaProblemCase.NameAlreadyTaken: return SharedMediaProblem.NameAlreadyTaken("x.zip");
            case SharedMediaProblemCase.MediaUnreadable: return SharedMediaProblem.MediaUnreadable("Media/a.png");
            case SharedMediaProblemCase.MediaFolderUnreadable: return SharedMediaProblem.MediaFolderUnreadable("Media/unit 2");
            case SharedMediaProblemCase.MediaNameCannotBeKept: return SharedMediaProblem.MediaNameCannotBeKept("Media/a.png");
            case SharedMediaProblemCase.MediaChangedWhileBeingSaved: return SharedMediaProblem.MediaChangedWhileBeingSaved("Media/a.png");
            case SharedMediaProblemCase.StoreCopyDidNotMatch: return SharedMediaProblem.StoreCopyDidNotMatch("Media/a.png");
            case SharedMediaProblemCase.MediaHasTooManyEntries: return SharedMediaProblem.MediaHasTooManyEntries(200000);
            case SharedMediaProblemCase.CouldNotSave: return SharedMediaProblem.CouldNotSave("zip exited 15");
            case SharedMediaProblemCase.BackupFolderUnreadable: return SharedMediaProblem.BackupFolderUnreadable();
            case SharedMediaProblemCase.BackupDidNotReadBack: return SharedMediaProblem.BackupDidNotReadBack();
            case SharedMediaProblemCase.RestoreFolderUnreadable: return SharedMediaProblem.RestoreFolderUnreadable();
            case SharedMediaProblemCase.CouldNotMakeAFolder: return SharedMediaProblem.CouldNotMakeAFolder("Media/unit 2");
            case SharedMediaProblemCase.ListUnreadable: return SharedMediaProblem.ListUnreadable("x.zip");
            case SharedMediaProblemCase.CouldNotKeepForUndo: return SharedMediaProblem.CouldNotKeepForUndo("words");
            case SharedMediaProblemCase.MediaNotPutBack: return SharedMediaProblem.MediaNotPutBack("x.zip");
            default: throw new InvalidOperationException("a case this test does not make: " + problemCase);
        }
    }
}
