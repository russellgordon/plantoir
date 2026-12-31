using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

public class ProblemReportBuilder
{
    public enum AssistantPrompts
    {
        None,
        Excluded,
        Included,
    }

    public ProblemReportStore Store { get; }

    public const string FolderName = "Plantoir problem report";
    public const string AboutFileName = "what is in this report.txt";
    public const string TrailFileName = "what you were doing.txt";
    public const string CrashReportsFolderName = "crash reports";
    public const string SupportEmail = "support@plantoir.app";
    public static readonly Uri SupportMailUri = new("mailto:support@plantoir.app?subject=Plantoir%20problem%20report");
    public const string IncludePromptsLabel = "Include what I typed to the local AI assistant";

    /// <summary>
    /// What is left out of a report about the deploy services (ruling 312), as the dialog says it
    /// (<c>problemReportDialog.wording.usualParagraphs</c>) and as the report's own list does.
    /// </summary>
    public const string SignInDetailsLeftOut = "your sign-in details for Netlify, Cloudflare, or GitHub";

    public ProblemReportBuilder(ProblemReportStore? store = null)
    {
        Store = store ?? ProblemReportStore.Standard;
    }

    public static string Stamp(DateTime now) =>
        DateText.Invariant(now, "yyyy-MM-dd 'at' HH.mm.ss");

    public static string StampedFolderName(DateTime now) =>
        $"{FolderName} {Stamp(now)}";

    public static string SuggestedFileName(DateTime now) =>
        $"{StampedFolderName(now)}.zip";

    public static string TaskCountPhrase(int count) =>
        count == 1 ? "the last task Plantoir ran for you" : $"the last {count} tasks Plantoir ran for you";

    public static AssistantPrompts PromptState(bool hasAny, bool including)
    {
        if (!hasAny) return AssistantPrompts.None;
        return including ? AssistantPrompts.Included : AssistantPrompts.Excluded;
    }

    /// <summary>Ruling 148 (2026-12-23), letter for letter: the installer's log, listed only when it is in the report (#781).</summary>
    public const string InstallerLogLine = "What the installer did the last time Plantoir was updated";

    public static string About(int recordCount, AssistantPrompts assistantPrompts, DateTime now, bool hasInstallerLog = false)
    {
        var lines = new List<string>
        {
            "What is in this report",
            "======================",
            "",
            $"Made on {DateText.Invariant(now, "yyyy-MM-dd HH:mm:ss zzz")}.",
            "",
            "Everything here is plain text. Open any of it and read it before you",
            "send it — that is what it is for.",
            "",
            $"When you are ready, email this file to {SupportEmail}.",
            "",
            "IN THIS REPORT",
            "  · a list of what you did in Plantoir, in order, with the time of each",
            $"  · {TaskCountPhrase(recordCount)}, and everything",
            "    each one showed on screen while it worked",
            "  · your course codes, section numbers and where your course folders sit",
            "  · the NAMES of your pages — your website builder lists each one as it",
            "    works, so they appear in what it printed",
            "  · which version of Plantoir you are using, and what kind of Windows this is",
            // Round 35 number 2 of 2026-12-12-RULINGS-pm (2026-12-17), letter for letter.
            "  · The computer's own record of the crash, if there was one, with your account name taken out.",
        };

        if (hasInstallerLog) lines.Add("  · " + InstallerLogLine);

        if (assistantPrompts == AssistantPrompts.Included)
        {
            lines.Add("  · what you typed to the local AI assistant, because you asked for it");
            lines.Add("    to be included");
        }

        lines.Add("");
        lines.Add("NOT IN THIS REPORT");
        lines.Add("  · what you have WRITTEN on your pages — only their names appear");
        lines.Add("  · " + SignInDetailsLeftOut);
        lines.Add("  · your name, your email address, or your account name on this Windows PC");

        if (assistantPrompts == AssistantPrompts.Excluded)
        {
            lines.Add("  · what you typed to the local AI assistant");
        }

        lines.Add("");
        lines.Add("Where something was taken out, it says so in square brackets, like this:");
        lines.Add("  " + LogRedactor.RemovedToken);

        return string.Join("\n", lines) + "\n";
    }

    /// <summary>How a save asked for by a teacher ended.</summary>
    public enum SaveEnding
    {
        Saved,
        NothingToReport,
        CouldNotBeSaved,
    }

    /// <summary>
    /// The report saved at the place a teacher chose. One that could not be
    /// written (the disk is full, the file is in use, the place may not be
    /// written to) is an answer and not an error, and leaves nothing behind:
    /// not even the empty file Windows' save panel makes at the place chosen.
    /// A report already there stays as it was.
    /// </summary>
    public SaveEnding SaveAt(string destinationZipPath, bool includingAssistantPrompts)
    {
        SaveEnding ending;
        try
        {
            ending = BuildZip(destinationZipPath, includingAssistantPrompts) ? SaveEnding.Saved : SaveEnding.NothingToReport;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            ending = SaveEnding.CouldNotBeSaved;
        }
        if (ending != SaveEnding.Saved) RemoveIfEmpty(destinationZipPath);
        return ending;
    }

    private static void RemoveIfEmpty(string path)
    {
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: 0 }) File.Delete(path);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Written whole beside <paramref name="destinationZipPath"/>, then put in
    /// its place, so one that stops part way leaves no half of a report there.
    /// </summary>
    /// <returns>False when there is nothing to put in it.</returns>
    public bool BuildZip(string destinationZipPath, bool includingAssistantPrompts, DateTime? moment = null)
    {
        DateTime now = moment ?? DateTime.Now;
        var runPaths = Store.RunFilePaths();
        string trail = Store.ActivityText(includingAssistantPrompts);

        if (runPaths.Count == 0 && string.IsNullOrWhiteSpace(trail))
            return false;

        string rootFolderName = StampedFolderName(now);
        var promptState = PromptState(Store.HasAssistantPrompts, includingAssistantPrompts);
        FileInfo? installerLog = InstallerLogForReport.Newest(Store.LogsDirectory, now.ToUniversalTime());
        string? installerText = installerLog is null ? null : InstallerLogForReport.Read(installerLog);
        string aboutContent = About(runPaths.Count, promptState, now, hasInstallerLog: installerText is not null);

        string? dir = Path.GetDirectoryName(destinationZipPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        string partial = destinationZipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            WriteZip(partial, rootFolderName, aboutContent, trail, runPaths, installerLog, installerText);
            HeldFiles.Replace(partial, destinationZipPath, () => File.Move(partial, destinationZipPath, overwrite: true));
        }
        catch
        {
            try { File.Delete(partial); }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return true;
    }

    private void WriteZip(string zipPath, string rootFolderName, string aboutContent, string trail,
                          IReadOnlyList<string> runPaths, FileInfo? installerLog, string? installerText)
    {
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var aboutEntry = zip.CreateEntry($"{rootFolderName}/{AboutFileName}");
            using (var stream = aboutEntry.Open())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(aboutContent);
            }

            if (!string.IsNullOrWhiteSpace(trail))
            {
                var trailEntry = zip.CreateEntry($"{rootFolderName}/{TrailFileName}");
                using (var stream = trailEntry.Open())
                using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    writer.Write(trail);
                }
            }

            foreach (var runPath in runPaths)
            {
                string fileName = Path.GetFileName(runPath);
                zip.CreateEntryFromFile(runPath, $"{rootFolderName}/tasks/{fileName}");
            }

            // #1084: each crash record the trail names (Plantoir's own and Windows'), cleaned as the trail is.
            foreach (string recordName in EndedByItself.CrashRecordNames(trail))
            {
                string recordPath = Path.Combine(Store.LogsDirectory, recordName);
                string recordText;
                try { recordText = File.ReadAllText(recordPath); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                var recordEntry = zip.CreateEntry($"{rootFolderName}/{CrashReportsFolderName}/{recordName}");
                using var stream = recordEntry.Open();
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(LogRedactor.Redacting(recordText));
            }

            if (installerLog is not null && installerText is not null)
            {
                var installerEntry = zip.CreateEntry($"{rootFolderName}/{installerLog.Name}");
                using var stream = installerEntry.Open();
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(installerText);
            }
        }
    }
}
