using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The newest installer log, as a problem report carries it (#781, Russell,
/// 2026-11-13): only the newest, only under 30 days old, redacted as the trail
/// is, and the thousands of lines Inno Setup writes one file at a time
/// collapsed into a count. A file that did NOT go as usual keeps every line:
/// it is what the report is read for.
/// </summary>
/// <remarks>
/// The log's wording was read in Inno Setup 6.7.3's own source
/// (<c>Setup.Install.pas</c>, <c>Setup.InstFunc.pas</c>,
/// <c>Setup.LoggingFunc.pas</c>). A line this does not know is kept, never
/// dropped, so another version of Inno can only make the report longer.
/// documentation/12-windows-app.md, "The installer's log in a problem report".
/// </remarks>
public static class InstallerLogForReport
{
    /// <summary>A log this old or older says nothing about what the teacher is reporting.</summary>
    public static readonly TimeSpan LongestAge = TimeSpan.FromDays(30);

    private const string FileEntry = "-- File entry --";

    /// <summary>What Inno says of every file that installs as it should.</summary>
    private static readonly string[] UsualForAFile =
    {
        "Dest filename: ", "Non-default bitness: ", "Time stamp of our file: ", "Time stamp of existing file: ",
        "Version of our file: ", "Version of existing file: ", "Dest file exists.", "Installing the file.",
        "Successfully installed the file.", "Creating directory: ",
    };

    /// <summary>One line for one file or folder, outside a file entry.</summary>
    private static readonly string[] OneLineEach = { "Deleting file: ", "Deleting directory: ", "Creating directory: " };

    private static readonly Regex Stamped = new(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}   )(.*)$", RegexOptions.CultureInvariant);

    /// <summary>The newest installer log in <paramref name="logsDirectory"/>, or null when there is none under 30 days old.</summary>
    public static FileInfo? Newest(string logsDirectory, DateTime utcNow)
    {
        try
        {
            var folder = new DirectoryInfo(logsDirectory);
            if (!folder.Exists) return null;
            var newest = folder.GetFiles(AppUpdates.InstallerLogPrefix + "*.log").OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault();
            return newest is not null && utcNow - newest.LastWriteTimeUtc < LongestAge ? newest : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>The log at <paramref name="file"/> as the report carries it, or null when it cannot be read.</summary>
    public static string? Read(FileInfo file)
    {
        try { return LogRedactor.Redacting(Collapsing(File.ReadAllText(file.FullName))); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// The log with its usual one-file-at-a-time lines counted instead of
    /// listed: <c>-- File entry -- (2,301)</c>. The last deletion of a run is
    /// kept whole, because a failure is written on the line after it.
    /// </summary>
    internal static string Collapsing(string log)
    {
        var kept = new List<string>();
        var files = new List<List<string>>();       // usual file entries, waiting to be counted
        List<string>? entry = null;                 // the file entry being read
        bool usual = true;
        var singles = new List<string>();           // a run of one-line entries

        void CountFiles()
        {
            if (files.Count == 1) kept.AddRange(files[0]);
            else if (files.Count > 1) kept.Add(Counted(files[0][0], files.Count));
            files.Clear();
        }
        void CloseEntry()
        {
            if (entry is null) return;
            if (usual) files.Add(entry);
            else
            {
                CountFiles();
                kept.AddRange(entry);
            }
            entry = null;
            usual = true;
        }
        void CountSingles()
        {
            if (singles.Count == 0) return;
            string last = singles[^1];
            foreach (string kind in OneLineEach)
            {
                var ofThisKind = singles.Take(singles.Count - 1).Where(line => TextOf(line).StartsWith(kind, StringComparison.Ordinal)).ToList();
                if (ofThisKind.Count == 1) kept.Add(ofThisKind[0]);
                else if (ofThisKind.Count > 1) kept.Add(Counted(StampOf(ofThisKind[0]) + kind.TrimEnd(), ofThisKind.Count));
            }
            kept.Add(last);
            singles.Clear();
        }

        foreach (string line in log.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
        {
            string text = TextOf(line);
            if (text == FileEntry)
            {
                CountSingles();
                CloseEntry();
                entry = new List<string> { line };
                continue;
            }
            if (entry is not null && !text.StartsWith("-- ", StringComparison.Ordinal))
            {
                if (!UsualForAFile.Any(start => text.StartsWith(start, StringComparison.Ordinal))) usual = false;
                entry.Add(line);
                continue;
            }
            CloseEntry();
            CountFiles();
            if (OneLineEach.Any(start => text.StartsWith(start, StringComparison.Ordinal)))
            {
                singles.Add(line);
                continue;
            }
            CountSingles();
            kept.Add(line);
        }
        CountSingles();
        CloseEntry();
        CountFiles();
        return string.Join("\n", kept) + "\n";
    }

    private static string Counted(string line, int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{line} ({count:N0})");

    private static string StampOf(string line) => Stamped.Match(line) is { Success: true } match ? match.Groups[1].Value : "";
    private static string TextOf(string line) => Stamped.Match(line) is { Success: true } match ? match.Groups[2].Value : line;
}
