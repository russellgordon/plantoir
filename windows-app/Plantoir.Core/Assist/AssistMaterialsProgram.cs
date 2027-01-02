using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// The real <c>typeset.py</c> (#1254), on the Python in Plantoir's own runtime
/// folder, with Tectonic, its typesetting files, Pygments and Poppler from
/// <c>runtime\vendor</c>. Run from the app's own copy of the toolchain beside
/// this program, as <c>read_guide</c> reads the guides there: it needs nothing
/// of the working folder's.
/// </summary>
/// <param name="runtime">The runtime folder, or null when this copy of Plantoir has none.</param>
/// <param name="toolchain">The folder that holds <c>scripts</c> and <c>contracts</c>.</param>
public sealed class AssistMaterialsProgram(string? runtime, string toolchain) : IAssistMaterialsProgram
{
    // MARK: - Stored properties

    private const string Script = "typeset.py";

    // MARK: - Initializer

    public AssistMaterialsProgram()
        : this(NativeRuntime.Directory, Path.Combine(AppContext.BaseDirectory, "Toolchain")) { }

    // MARK: - Functions

    /// <summary>How the program is started, or null when this copy of Plantoir cannot run it.</summary>
    internal ProcessStartInfo? StartOf(IReadOnlyList<string> arguments)
    {
        if (runtime is null) return null;
        string python = Path.Combine(runtime, "python", "python.exe");
        string script = Path.Combine(toolchain, "scripts", Script);
        if (!File.Exists(python) || !File.Exists(script)) return null;
        var info = new ProcessStartInfo
        {
            FileName = python,
            // Not the folder for materials, which a program running in it would hold open.
            WorkingDirectory = Path.GetTempPath(),
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // -X utf8: this Python takes no PYTHON… variable, and would say the
        // sentences in the PC's own code page. -B: no compiled files beside the app.
        foreach (string argument in new[] { "-X", "utf8", "-B", script, "--" }) info.ArgumentList.Add(argument);
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        info.Environment["PLANTOIR_VENDOR_DIR"] = Path.Combine(runtime, "vendor");
        info.Environment["PLANTOIR_CONTRACTS_DIR"] = Path.Combine(toolchain, "contracts");
        return info;
    }

    public async Task<AssistMaterialsRun?> Run(IReadOnlyList<string> arguments, string madeAt, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (StartOf(arguments) is not { } info)
        {
            ActivityTrail.NoteRunCouldNotBeLaunched(Script, "this copy of Plantoir has no website builder");
            return null;
        }
        var clock = new Stopwatch();
        using var process = new Process { StartInfo = info };
        try
        {
            // Every program it starts goes with it: when the call is cancelled,
            // and when this server ends.
            using var tree = new LauncherTree();
            process.Start();
            if (!tree.Hold(process.SafeHandle))
            {
                process.Kill(entireProcessTree: true);
                ActivityTrail.NoteRunCouldNotBeLaunched(Script, "its programs could not be held together");
                return null;
            }
            clock.Start();
            // What is made, never which file: a handout's name is the teacher's.
            ActivityTrail.Note(ActivityTrail.Event.TaskStarted, ActivityTrail.TaskStartedWords(Script, [arguments[0]]));
            using CancellationTokenRegistration whenCancelled = cancellation.Register(tree.End);
            process.StandardInput.Close();
            Task made = KeepWhatIsMade(process.StandardOutput.BaseStream, madeAt);
            Task<IReadOnlyList<string>> said = LinesForTheAssistant(process.StandardError);
            await process.WaitForExitAsync(CancellationToken.None);
            int code = process.ExitCode;
            // Nothing it started works on, or holds its output open.
            tree.EndAndWait();
            await made;
            IReadOnlyList<string> lines = await said;
            ActivityTrail.Note(ActivityTrail.Event.TaskFinished, ActivityTrail.TaskFinishedWords(Script,
                cancellation.IsCancellationRequested ? ActivityTrail.StoppedBeforeItFinished : ActivityTrail.HeadlessOutcome(code),
                clock.Elapsed));
            cancellation.ThrowIfCancellationRequested();
            return new AssistMaterialsRun(code, lines);
        }
        catch (Win32Exception error)
        {
            ActivityTrail.NoteRunCouldNotBeLaunched(Script, ActivityTrail.WhatTheSystemSaid(error));
            return null;
        }
    }

    private static async Task KeepWhatIsMade(Stream output, string madeAt)
    {
        try
        {
            await using var file = new FileStream(madeAt, FileMode.Create, FileAccess.Write);
            await output.CopyToAsync(file, CancellationToken.None);
        }
        catch (IOException)
        {
            // Read to its end all the same, or the program would wait for ever.
            await output.CopyToAsync(Stream.Null, CancellationToken.None);
            throw;
        }
    }

    private static async Task<IReadOnlyList<string>> LinesForTheAssistant(StreamReader output)
    {
        var said = new List<string>();
        while (await output.ReadLineAsync(CancellationToken.None) is { } line)
            if (line.StartsWith(AssistMaterials.SaidAfter, StringComparison.Ordinal)) said.Add(line[AssistMaterials.SaidAfter.Length..]);
        return said;
    }
}
