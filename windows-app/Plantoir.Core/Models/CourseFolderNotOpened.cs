using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// A deploy or a preview that stopped because Plantoir could not open one of
/// the course's folders (#870, rulings 209.23, 211.3, 211.4 and 213.7; the
/// mac's <c>CourseFolderNotOpened</c>), read from the line the shared build
/// prints, and the words a teacher reads for it
/// (<c>contracts/shared-rules.json</c> → <c>folderNotOpened</c>).
///
/// <para>The build looks into every folder the website is made from before it
/// changes anything, so nothing was built or sent: the website is as it was.</para>
/// </summary>
public sealed record CourseFolderNotOpened
{
    // MARK: - Stored properties

    /// <summary>What the build was for: the marker's <c>for</c>.</summary>
    public enum Purpose { Deploy, Preview }

    /// <summary><c>folderNotOpened.marker.prefix</c>. The line is machinery and never shown.</summary>
    public const string Marker = "PLANTOIR_FOLDER_NOT_OPENED:";

    /// <summary><c>folderNotOpened.marker.trailLine</c>: never the folder's name, which is the teacher's.</summary>
    public const string TrailSentence = "could not open one of the course's folders, so the website was not built";

    /// <summary>Every reason is in two parts, the folder's name between them.</summary>
    public const string ReasonStart = "Plantoir could not open the folder “";

    /// <summary><c>words.showInFileManager.windows</c>.</summary>
    public const string ShowInFileExplorer = "Show in File Explorer";

    /// <summary><c>words.done</c>.</summary>
    public const string Done = "Done";

    // Around the folder's name in the progress of a run plantoir-mcp starts,
    // in letters that read the same whatever encoding the run's text was read in.
    private const string ReasonStartInPlainLetters = "Plantoir could not open the folder ";
    private const string DeployReasonEndInPlainLetters = ", so the website was left as it was.";

    /// <summary>
    /// What stopped: the marker's word, except for a preview an assistant
    /// rebuilds, which is a <c>--build-only</c> run (<see cref="ForAPreview"/>).
    /// </summary>
    public required Purpose For { get; init; }

    /// <summary>The course's folder name, and the section being built.</summary>
    public required string Course { get; init; }
    public required int Section { get; init; }

    /// <summary>The folder's place in the course, with "/" between names.</summary>
    public required string Folder { get; init; }

    // MARK: - Computed properties

    /// <summary>The folder's own name: a teacher is never shown a path.</summary>
    public string FolderName => Folder[(Folder.LastIndexOf('/') + 1)..];

    /// <summary>What happened, in one sentence.</summary>
    public string Reason => ReasonStart + FolderName + ReasonEnd(For);

    /// <summary>What to do about it.</summary>
    public string Advice => AdviceFor(For);

    /// <summary>What happened and what to do, for the places that say it in a line.</summary>
    public string Explanation => Reason + " " + Advice;

    // MARK: - Functions

    private static string ReasonEnd(Purpose purpose) =>
        purpose == Purpose.Deploy ? "”, so the website was left as it was." : "”.";

    private static string AdviceFor(Purpose purpose) =>
        "In File Explorer, right-click the folder and choose Properties. On the Security tab, give yourself Modify. "
        + (purpose == Purpose.Deploy ? "Then deploy again." : "Then preview again.");

    /// <summary>The dialog's title, with the course as a teacher knows it.</summary>
    public string Title(string course, string section) =>
        For == Purpose.Deploy
            ? $"{course} Section {section} was not deployed."
            : $"{course} Section {section} could not be previewed.";

    /// <summary>
    /// All of it in one paragraph: what an assistant that asked is told, and
    /// what is said of a deploy set for later
    /// (<c>folderNotOpened.scheduled.sentence</c>).
    /// </summary>
    public string Answer(string course, string section) => Title(course, section) + " " + Explanation;

    /// <summary>
    /// The same folder, said as a preview's: an assistant's rebuild runs as a
    /// deploy's build does, and only its caller knows it was not one.
    /// </summary>
    public CourseFolderNotOpened ForAPreview() => this with { For = Purpose.Preview };

    /// <summary>The same folder, said as a deploy's: a scheduled run is never anything else.</summary>
    public CourseFolderNotOpened ForADeploy() => this with { For = Purpose.Deploy };

    /// <summary>Where the folder is on this PC.</summary>
    public string FolderPath(string courseDirectory) =>
        Path.Combine(courseDirectory, Folder.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The trouble one line carries, or null when it carries none. A line that
    /// is not whole is not read.
    /// </summary>
    public static CourseFolderNotOpened? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        int at = line.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0) return null;
        try
        {
            if (JsonNode.Parse(line[(at + Marker.Length)..].Trim()) is not JsonObject read) return null;
            Purpose purpose;
            switch (Text(read, "for"))
            {
                case "deploy": purpose = Purpose.Deploy; break;
                case "preview": purpose = Purpose.Preview; break;
                default: return null;
            }
            if (Text(read, "course") is not { } course) return null;
            if (read["section"] is not JsonValue number || !number.TryGetValue(out int section)) return null;
            if (Text(read, "folder") is not { Length: > 0 } folder) return null;
            return new CourseFolderNotOpened { For = purpose, Course = course, Section = section, Folder = folder };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The same, read from the sentence the build printed: the console, and a
    /// kept transcript, hold that line and not the machine one. The advice is
    /// this computer's.
    /// </summary>
    public static string? ExplanationIn(string output)
    {
        foreach (string line in output.Replace("\r", "").Split('\n'))
        {
            if (!line.Contains(ReasonStart, StringComparison.Ordinal)) continue;
            string sentence = FailureExplainer.LiftedLine(line);
            // A deploy's first: its ending is the longer of the two.
            foreach (Purpose purpose in new[] { Purpose.Deploy, Purpose.Preview })
            {
                if (sentence.EndsWith(ReasonEnd(purpose), StringComparison.Ordinal))
                    return sentence + " " + AdviceFor(purpose);
            }
        }
        return null;
    }

    /// <summary>
    /// The trouble a run ended at: never for one still running, or stopped on
    /// purpose, or that got through.
    /// </summary>
    public static CourseFolderNotOpened? Reading(ScriptRunner theEndOf)
    {
        if (theEndOf.IsRunning || theEndOf.IsBetweenPhases || theEndOf.LastExitCode is null or 0) return null;
        if (theEndOf.WasCancelled || theEndOf.WasStoppedByUser || theEndOf.WasClosedForADeploy) return null;
        return theEndOf.FolderNotOpened;
    }

    /// <summary>
    /// Writes the stop on the trail, dated <paramref name="moment"/> when given
    /// (a scheduled record's time).
    /// </summary>
    public void Record(DateTime? moment = null) =>
        ActivityTrail.Note(ActivityTrail.Event.FolderCouldNotBeOpenedForABuild, TrailSentence, Course, Section, moment);

    /// <summary>
    /// A line an assistant's rebuild printed, said as a preview's: the build
    /// prints a deploy's words, and an assistant that reads "Then deploy
    /// again." may tell the teacher to deploy. Any other line is unchanged.
    /// </summary>
    public static string SaidAsAPreview(string line)
    {
        string end = line.TrimEnd();
        if (line.Contains(ReasonStartInPlainLetters, StringComparison.Ordinal)
            && end.EndsWith(DeployReasonEndInPlainLetters, StringComparison.Ordinal))
            return end[..^DeployReasonEndInPlainLetters.Length] + ".";
        string deploys = AdviceFor(Purpose.Deploy);
        return end.EndsWith(deploys, StringComparison.Ordinal)
            ? end[..^deploys.Length] + AdviceFor(Purpose.Preview)
            : line;
    }

    /// <summary>
    /// <paramref name="progress"/> with every line through
    /// <see cref="SaidAsAPreview"/>; null for none. Its lines go on in the
    /// order they come, on the thread they come on.
    /// </summary>
    public static IProgress<string>? InAPreviewsWords(IProgress<string>? progress) =>
        progress is null ? null : new PreviewsWords(progress);

    private sealed class PreviewsWords(IProgress<string> goesTo) : IProgress<string>
    {
        public void Report(string value) => goesTo.Report(SaidAsAPreview(value));
    }

    private static string? Text(JsonObject read, string key) =>
        read[key] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
