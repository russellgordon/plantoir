using System.Diagnostics;
using System.Text;

namespace Plantoir.Tests;

/// <summary>
/// The Windows tool of the skill plantoir-app-recordings (#1138), built as its
/// own first lines say: what an assistant will type is what is tried here.
/// Shared with Plantoir.UiTests.
/// </summary>
internal static class OneWindowTool
{
    private const string WindowsFolder = "%WINDIR%";

    public static string RepositoryRoot
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "Dockerfile"))) return folder.FullName;
            throw new DirectoryNotFoundException("Could not find repository root containing Dockerfile.");
        }
    }

    private static string Sources => Path.Combine(RepositoryRoot, "support", "agent_guidance", "skills", "plantoir-app-recordings", "tools-windows");

    /// <summary>The command in window.cs's first lines, from the compiler's path to the last source, as one line.</summary>
    private static string Command()
    {
        var command = new StringBuilder();
        foreach (string line in File.ReadAllLines(Path.Combine(Sources, "window.cs")))
        {
            bool inside = command.Length > 0;
            if (!inside && !line.StartsWith("//   " + WindowsFolder, StringComparison.Ordinal)) continue;
            if (inside && !line.StartsWith("//   ", StringComparison.Ordinal)) break;
            command.Append(line[5..]).Append(' ');
        }
        if (command.Length == 0) throw new InvalidOperationException("window.cs no longer says how it is built.");
        return command.ToString().Replace(WindowsFolder, Environment.GetFolderPath(Environment.SpecialFolder.Windows)).Trim();
    }

    /// <summary>Builds window.exe in a folder of the caller's own; a warning fails it. What the compiler said is in the exception.</summary>
    public static string Build(string folder)
    {
        foreach (string name in new[] { "window.cs", "pointer.cs" })
            File.Copy(Path.Combine(Sources, name), Path.Combine(folder, name), overwrite: true);
        string command = Command();
        int end = command.IndexOf(' ');
        var (code, said) = Run(command[..end], "-warnaserror+ " + command[(end + 1)..], folder);
        string program = Path.Combine(folder, "window.exe");
        if (code != 0 || !File.Exists(program)) throw new InvalidOperationException("window.exe did not build: " + Complaints(said));
        return program;
    }

    /// <summary>
    /// Every place the compiler complained of, on one line, then the first
    /// complaint whole: a proof shows only the beginning of a message.
    /// </summary>
    private static string Complaints(string said)
    {
        var places = new List<string>();
        string first = "";
        foreach (string line in said.Split('\n'))
        {
            var complaint = System.Text.RegularExpressions.Regex.Match(line, @"(\w+\.cs\(\d+),\d+\): (?:error|warning) (CS\d+)");
            if (!complaint.Success) continue;
            if (first.Length == 0) first = line.Trim();
            string place = complaint.Groups[1].Value + ") " + complaint.Groups[2].Value;
            if (!places.Contains(place)) places.Add(place);
        }
        return places.Count == 0 ? said : string.Join(", ", places) + "; " + first;
    }

    /// <summary>Runs a program to its end, with no window of its own.</summary>
    public static (int Code, string Said) Run(string program, string arguments, string folder)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        })!;
        Task<string> said = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill();
            throw new TimeoutException($"{program} {arguments} did not end in two minutes");
        }
        return (process.ExitCode, said.GetAwaiter().GetResult().Trim());
    }
}
