namespace Plantoir.Core.Models;

/// <summary>The staged whole-course restore (#873, the mac's #909). Tests-first stub.</summary>
public static class RestoreSwap
{
    public const string RestoringName = "restoring";
    public const string UnpackName = "backup";
    public const string AsideName = "as-it-was";
    public const string SettingsFileName = "course_config.json";

    public static IReadOnlyList<string> KeptInPlace => throw new NotImplementedException();

    public sealed record Move(string From, string To, bool Out);

    public sealed record Hooks(Action<string, string> Move, Action<string, string> MoveBack)
    {
        public static readonly Hooks Real = new(CourseRestorer.MoveEntry, CourseRestorer.MoveEntry);
    }

    public abstract class Failure(string message) : Exception(message)
    {
        public sealed class LeftAsItWas(string reason) : Failure(reason) { public string Reason { get; } = reason; }
        public sealed class Unreadable(string reason) : Failure(reason) { public string Reason { get; } = reason; }
    }

    public static void Restore(string zipPath, string courseCode, string coursesDirectory, Hooks hooks) =>
        throw new NotImplementedException();

    public static string ReasonWithoutStagingPaths(Exception error) => throw new NotImplementedException();

    public static bool MentionsStaging(string text) => throw new NotImplementedException();
}
