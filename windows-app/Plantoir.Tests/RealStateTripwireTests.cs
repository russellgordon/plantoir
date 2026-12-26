using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #285's tripwire. The module-initializer redirect only covers code that asks
/// <c>AppDataRoot</c>; anything that computes a per-user folder for itself
/// slips past it and lands in the teacher's real state. So product code may
/// name a per-user folder only in <c>AppDataRoot.cs</c> or on a line this
/// allow-list counts — per file, per occurrence, each with a reason. A stale
/// allowance fails too, so the list cannot rot into a blanket pass.
/// </summary>
public class RealStateTripwireTests
{
    private static readonly Regex Pattern = new(
        @"Environment\.GetFolderPath\(|GetEnvironmentVariable\(""(LOCALAPPDATA|APPDATA|USERPROFILE)""\)|ExpandEnvironmentVariables|Environment\.SpecialFolder\.|\$env:LOCALAPPDATA|\$env:APPDATA|%LOCALAPPDATA%|%APPDATA%",
        RegexOptions.Compiled);

    /// <summary>File name → (occurrences allowed, why).</summary>
    private static readonly Dictionary<string, (int Count, string Why)> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ClaudeCodeLauncher.cs"] = (2, "finds the user's own Claude Code install (home folder, LOCALAPPDATA Programs); read-only"),
        ["CodexLauncher.cs"] = (2, "finds the user's own Codex install (home folder, npm under APPDATA); read-only"),
        ["CopilotLauncher.cs"] = (3, "finds the user's own GitHub Copilot install (winget's Links under LOCALAPPDATA, npm under APPDATA, home folder); read-only"),
        ["TaskScheduling.cs"] = (4, "the installed exe path; the wrapper's runtime line; StateDirExpression, the one place $healthDir and $pendingDir name LOCALAPPDATA (#179: overridable by PLANTOIR_TEST_WRAPPER_STATE_DIR inside TEMP only); and the wrapper's $buildsRoot (#799), where the LAUNCHERS build, from the real LOCALAPPDATA as Enter-NativeRuntime computes it, read-only, so the question reads the site deploy.ps1 sends (tests move LOCALAPPDATA in the child)"),
        ["BuildBeforeDeployingQuestion.cs"] = (1, "deploy.ps1's Write-TrailLine, copied byte for byte into the scheduled wrapper (#799): its default trail folder when PLANTOIR_TRAIL_DIR is not handed over, which the app always hands the wrapper (LauncherEnvironment)"),
        ["FolderActions.cs"] = (1, "reads Obsidian's vault registry under APPDATA; never written by tests"),
        ["BuildOutputLocation.cs"] = (1, "the home folder, to say whether a builds root is under it; a parameter in tests"),
        ["App.xaml.cs"] = (1, "LOCALAPPDATA for the per-user install check (#337): where the INSTALLER put the app, not where state is kept"),
        ["MachineWork.cs"] = (1, "the REAL settings path, on purpose: the busy check before a kill or an install must not read a redirected one (#155/#337)"),
        ["SetUpRecipe.cs"] = (2, "SetUpPlaces.Live (#903): the home and roaming folders, where an assistant's own maker puts it and looks for it, so Plantoir cannot move them; what Plantoir keeps itself (State) is under AppDataRoot, and tests hand in a SetUpPlaces of their own"),
        ["SetUpRecord.cs"] = (1, "expands one part of the search path the set-up's world read, to compare it; reads and writes nothing by itself"),
        ["SetUpRunner.cs"] = (3, "Windows, ProgramData and Program Files, the PC's own folders and no account's, for the set-up's child environment; the account's come from its SetUpPlaces"),
        ["SectionPublishState.cs"] = (1, "expands a teacher-typed publish folder path; reads nothing by itself"),
    };

    private static IEnumerable<(string File, int Line, string Text)> Hits()
    {
        string root = RepoRoot;
        string[] projects = { "Plantoir", "Plantoir.Core", "Plantoir.Mcp" };
        foreach (string project in projects)
        {
            string dir = Path.Combine(root, "windows-app", project);
            var files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                         && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                         && !Path.GetFileName(f).Equals("AppDataRoot.cs", StringComparison.OrdinalIgnoreCase));
            foreach (string file in files)
            {
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].TrimStart();
                    if (trimmed.StartsWith("//") || trimmed.StartsWith("*") || trimmed.StartsWith("/*")) continue;
                    if (Pattern.IsMatch(lines[i]))
                        yield return (file, i + 1, trimmed);
                }
            }
        }
    }

    [Fact]
    public void NoProductCodeReachesAPerUserFolderExceptThroughAppDataRoot()
    {
        var byFile = Hits().GroupBy(h => Path.GetFileName(h.File), StringComparer.OrdinalIgnoreCase).ToList();
        var problems = byFile
            .Where(g => !Allowed.TryGetValue(g.Key, out var allowance) || g.Count() > allowance.Count)
            .SelectMany(g => g.Select(h => $"{h.File}:{h.Line}: {h.Text}"))
            .ToList();
        Assert.True(problems.Count == 0,
            "Product code names a per-user folder outside AppDataRoot, which the test redirect cannot catch. " +
            "Go through AppDataRoot, or add an allowance with its reason:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void EveryAllowanceIsStillUsedExactly()
    {
        var counts = Hits().GroupBy(h => Path.GetFileName(h.File), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var stale = Allowed
            .Where(a => !counts.TryGetValue(a.Key, out int n) || n < a.Value.Count)
            .Select(a => $"{a.Key}: allowed {a.Value.Count}, found {(counts.TryGetValue(a.Key, out int n) ? n : 0)}")
            .ToList();
        Assert.True(stale.Count == 0, "Stale allowance (lower it or remove it):\n" + string.Join("\n", stale));
    }

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Dockerfile"))) return dir.FullName;
            throw new DirectoryNotFoundException("Could not find repository root containing Dockerfile.");
        }
    }
}
