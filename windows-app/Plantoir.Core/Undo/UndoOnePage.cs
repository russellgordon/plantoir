using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// #1071 D4c1 (the mac's <c>UndoOnePage</c>): the one page an Undo of a
/// section's first deploy stands in place of the class site (Round 9 Q1,
/// Round 12 R2): every address, and the browser tab, read the one sentence.
/// Made in the working folder's builds folder, handed to
/// <c>deploy.ps1 --one-page</c>, and removed once the launcher and every
/// process it started have ended.
/// </summary>
internal sealed class UndoOnePage
{
    // MARK: - Stored properties

    /// <summary>The sentence every address shows, and the tab's title.</summary>
    internal const string Sentence = "This class website is not available right now.";

    /// <summary>#1071 D4c3: the message the one page carries on Cloudflare Pages and GitHub Pages (the mac's <c>cloudflareMessage</c>, <c>deploy.py</c>'s ONE_PAGE_COMMIT_MESSAGE, letter for letter).</summary>
    internal const string CloudflareMessage = "Plantoir one page";

    /// <summary>The files the page is: the address asked for, and every other.</summary>
    internal static readonly IReadOnlyList<string> FileNames = ["index.html", "404.html"];

    internal string WorkingFolder { get; }

    internal string CourseCode { get; }

    internal int Section { get; }

    internal string Folder { get; }

    /// <summary>Where the class website it takes the place of is kept, for Redo: GitHub Pages only (#669).</summary>
    internal string? KeptIn { get; set; }

    /// <summary>The builds folder the page's folder must lie directly inside (D4c1's review, LOW 4).</summary>
    private readonly string _builds;

    // MARK: - Initializer

    private UndoOnePage(string workingFolder, string courseCode, int section, string folder, string builds)
    {
        _builds = builds;
        WorkingFolder = workingFolder;
        CourseCode = courseCode;
        Section = section;
        Folder = folder;
    }

    // MARK: - Computed properties

    internal static string Html
    {
        get
        {
            var lines = new List<string>
            {
                "<!DOCTYPE html>",
                "<html lang=\"en\">",
                "<head>",
                "<meta charset=\"utf-8\">",
                "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">",
                "<title>" + Sentence + "</title>",
                "</head>",
                "<body>",
                "<p>" + Sentence + "</p>",
                "</body>",
                "</html>",
            };
            return string.Join("\n", lines) + "\n";
        }
    }

    // MARK: - Functions

    /// <summary>For the first deploy <paramref name="target"/> names, in <paramref name="workingFolder"/>'s builds folder; null when it names no course and section.</summary>
    /// <param name="buildsRootFor">The builds folder of a working folder (the app's <see cref="BuildOutputLocation.BuildsRootFor"/>; a test passes its own).</param>
    internal static UndoOnePage? For(string target, string workingFolder, Func<string, string>? buildsRootFor = null)
    {
        if (UndoDeployStep.SectionNumberOf(target) is not { } section) return null;
        string[] parts = target[(UndoDeployStep.Family.Length + 1)..].Split('/');
        if (parts.Length != 3 || parts[0].Length == 0) return null;
        string builds = (buildsRootFor ?? BuildOutputLocation.BuildsRootFor)(workingFolder);
        string folder = Path.Combine(builds, $".one-page-{parts[0]}-section{section}-{Guid.NewGuid():D}");
        var page = new UndoOnePage(workingFolder, parts[0], section, folder, builds);
        return page.LiesInsideTheBuildsFolder() ? page : null;
    }

    /// <summary>Writes the page's files; false when they could not be written (nothing left behind).</summary>
    internal bool Make()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            byte[] bytes = new UTF8Encoding(false).GetBytes(Html);
            foreach (string fileName in FileNames) File.WriteAllBytes(Path.Combine(Folder, fileName), bytes);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Remove();
            return false;
        }
    }

    /// <summary>Whether the page's folder is a folder directly inside the builds folder, so nothing else is ever made or removed.</summary>
    internal bool LiesInsideTheBuildsFolder()
    {
        try
        {
            string builds = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_builds));
            string parent = Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(Folder)) ?? "");
            return string.Equals(parent, builds, StringComparison.OrdinalIgnoreCase)
                   && Path.GetFileName(Path.GetFullPath(Folder)).StartsWith(".one-page-", StringComparison.Ordinal);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    internal void Remove()
    {
        if (!LiesInsideTheBuildsFolder()) return;
        try
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>
/// #1071 D4c1 (the mac's <c>UndoStandIns</c>, less D4c2's recording): the
/// one-page versions of one move: each first deploy's working folder and site,
/// Netlify's drafts uploaded before the list's lock was taken, and what this
/// move made live. The read-ahead and the move's thread both reach it, so
/// every read and write goes through one lock.
/// </summary>
internal sealed class UndoStandIns
{
    // MARK: - Stored properties

    internal sealed record FirstDeploy(string WorkingFolder, string Site, string Version, string? KeptIn = null);

    private readonly object _guard = new();
    private readonly Dictionary<string, FirstDeploy> _firstDeploys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UndoJson> _drafts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UndoJson> _made = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UndoJson> _recorded = new(StringComparer.Ordinal);
    private Action<IReadOnlyDictionary<string, UndoJson>>? _atTheUpload;

    // MARK: - Functions

    /// <summary>The one pages the step's lines already name (#1071 D4c2), read by a Redo and by the check.</summary>
    internal void NoteRecorded(IReadOnlyDictionary<string, UndoJson> recorded)
    {
        lock (_guard)
        {
            foreach ((string target, UndoJson version) in recorded) _recorded[target] = version;
        }
    }

    /// <summary>The version made by this move, else the one the step's lines name, else null.</summary>
    internal UndoJson? StoodIn(string target)
    {
        lock (_guard)
        {
            if (_made.TryGetValue(target, out UndoJson? made)) return made;
            return _recorded.TryGetValue(target, out UndoJson? recorded) ? recorded : null;
        }
    }

    /// <summary>Netlify's drafts, by target: named on the <c>undoing</c> line, known before the swap.</summary>
    internal Dictionary<string, UndoJson> Drafts()
    {
        lock (_guard) return new Dictionary<string, UndoJson>(_drafts, StringComparer.Ordinal);
    }

    /// <summary>Every version this move made live, by target: named on the <c>undone</c> line.</summary>
    internal Dictionary<string, UndoJson> EveryMade()
    {
        lock (_guard) return new Dictionary<string, UndoJson>(_made, StringComparer.Ordinal);
    }

    /// <summary>What writes the second <c>undoing</c> line at a Cloudflare upload (the door's); null writes none.</summary>
    internal void WriteAtTheUpload(Action<IReadOnlyDictionary<string, UndoJson>>? write)
    {
        lock (_guard) _atTheUpload = write;
    }

    /// <summary>The second <c>undoing</c> line written for <paramref name="target"/>'s upload, outside this object's lock.</summary>
    internal void NamedAtTheUpload(string target, UndoJson version)
    {
        Action<IReadOnlyDictionary<string, UndoJson>>? write;
        lock (_guard) write = _atTheUpload;
        write?.Invoke(new Dictionary<string, UndoJson>(StringComparer.Ordinal) { [target] = version });
    }

    internal void NoteFirstDeploy(string target, FirstDeploy firstDeploy)
    {
        lock (_guard) _firstDeploys[target] = firstDeploy;
    }

    internal FirstDeploy? FirstDeployOf(string target)
    {
        lock (_guard) return _firstDeploys.TryGetValue(target, out FirstDeploy? found) ? found : null;
    }

    internal void NoteDraft(string target, UndoJson version)
    {
        lock (_guard) _drafts[target] = version;
    }

    internal UndoJson? Draft(string target)
    {
        lock (_guard) return _drafts.TryGetValue(target, out UndoJson? found) ? found : null;
    }

    internal void NoteMade(string target, UndoJson version)
    {
        lock (_guard) _made[target] = version;
    }

    /// <summary>The version this move made live for <paramref name="target"/>'s first deploy, or null.</summary>
    internal UndoJson? Made(string target)
    {
        lock (_guard) return _made.TryGetValue(target, out UndoJson? found) ? found : null;
    }
}

/// <summary>
/// #1071 D4c1 (the mac's real host's <c>standIn</c>): runs the working folder's
/// launcher with <c>--one-page</c>, reads the version it made from its
/// <c>PLANTOIR_DEPLOY_REPLACED:</c> line, and returns only once the launcher
/// and every process it started have ended (D4e MEDIUM 1 (a): no cap, no
/// timed wait): a Job Object holds the tree, and the output is read to its
/// end, which comes only when every process holding it has let go.
/// </summary>
internal sealed class UndoOnePageLauncher
{
    // MARK: - Stored properties

    private readonly string _program;
    private readonly IReadOnlyList<string> _before;
    private readonly Action<string, string> _refused;
    private readonly Action<string, string>? _putBackRefused;

    // MARK: - Initializer

    /// <param name="program">The program run; the app's is powershell.exe (a test passes its stub).</param>
    /// <param name="before">The arguments before the launcher's own (the app's: <c>-NoProfile ... -File deploy.ps1</c>); <c>{launcher}</c> is the working folder's deploy.ps1.</param>
    /// <param name="refused">Where the launcher's refusal goes (destination, refusal): the support log in the app.</param>
    /// <param name="putBackRefused">The same for a kept website put back (#669).</param>
    internal UndoOnePageLauncher(string program, IReadOnlyList<string> before, Action<string, string> refused,
                                 Action<string, string>? putBackRefused = null)
    {
        _program = program;
        _before = before;
        _refused = refused;
        _putBackRefused = putBackRefused;
    }

    // MARK: - Computed properties

    internal const string LauncherMark = "{launcher}";

    /// <summary>The app's: Windows PowerShell running the working folder's deploy.ps1, the refusal to the support log without a path.</summary>
    internal static UndoOnePageLauncher ForTheApp() =>
        new("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", LauncherMark],
            (destination, refusal) => NoteARefusal("uploading the one page", destination, refusal),
            (destination, refusal) => NoteARefusal("putting the kept website back", destination, refusal));

    // MARK: - Functions

    private static void NoteARefusal(string step, string destination, string refusal) =>
        Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.ActionMetAnError,
            Scripting.ActivityTrail.ActionMetAnErrorWords("Undo", step, destination, null, refusal));

    /// <summary>The launcher's own arguments for a kept version (#669: <c>githubPages.undoDeploy.undo</c>).</summary>
    internal static List<string> LauncherArguments(UndoPutBackRequest request) =>
    [
        request.CourseCode, request.Section.ToString(System.Globalization.CultureInfo.InvariantCulture), "--non-interactive",
        "--target", "github", "--put-back-version", request.Version, "--replacing", request.Replacing,
        "--keep-replaced-in", request.KeptIn.TrimEnd('\\', '/'),
    ];

    /// <summary>The launcher's own arguments for <paramref name="page"/> (the mac's 728-800); the folder with no trailing separator (Windows PowerShell 5.1 mangles one after a space).</summary>
    internal static List<string> LauncherArguments(UndoOnePage page, string destination, string? cloudflareAccount)
    {
        var arguments = new List<string> { page.CourseCode, page.Section.ToString(System.Globalization.CultureInfo.InvariantCulture), "--non-interactive", "--target" };
        if (destination == "netlify") arguments.Add("netlify");
        else if (destination == UndoDeployStep.GitHubPages)
        {
            arguments.Add("github");
            if (page.KeptIn is { } keptIn)
            {
                arguments.Add("--keep-replaced-in");
                arguments.Add(keptIn.TrimEnd('\\', '/'));
            }
        }
        else
        {
            arguments.Add("cloudflare");
            if (cloudflareAccount is { Length: > 0 } account)
            {
                arguments.Add("--account");
                arguments.Add(account);
            }
        }
        arguments.Add("--one-page");
        arguments.Add(page.Folder.TrimEnd('\\', '/'));
        return arguments;
    }

    /// <summary>The version the run made on <paramref name="site"/>, or null; returns after the whole tree has ended.</summary>
    internal string? StandIn(UndoOnePage page, string destination, string site, string? cloudflareAccount) =>
        Run(page.WorkingFolder, LauncherArguments(page, destination, cloudflareAccount)) is { } ran
            ? Answer(ran.Output, ran.Status, destination, site)
            : null;

    /// <summary>The kept version sent to GitHub again (#669): true when the launcher says so; returns after the whole tree has ended.</summary>
    internal bool PutBack(UndoPutBackRequest request)
    {
        if (Run(request.WorkingFolder, LauncherArguments(request)) is not { } ran) return false;
        if (Refusal(ran.Output) is { } refusal) _putBackRefused?.Invoke(UndoDeployStep.GitHubPages, refusal);
        return ran.Status == 0;
    }

    /// <summary>One run of the working folder's launcher: everything it said and its exit code, once the whole tree has ended; null when it could not be started.</summary>
    private (string Output, int Status)? Run(string workingFolder, List<string> arguments)
    {
        var start = new ProcessStartInfo(_program)
        {
            WorkingDirectory = workingFolder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // As every launcher (#962): without it this app's own upload is written
        // on the trail as a deploy running outside Plantoir.
        LauncherEnvironment.Apply(start);
        string launcher = Path.Combine(workingFolder, "deploy.ps1");
        foreach (string argument in _before) start.ArgumentList.Add(argument == LauncherMark ? launcher : argument);
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        string output;
        int status;
        using (var tree = new UndoProcessTree())
        {
            Process? process;
            try { process = Process.Start(start); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                return null;
            }
            if (process is null) return null;
            using (process)
            {
                tree.Hold(process);
                process.StandardInput.Close();
                // Each stream read to its end on its own, so neither blocks the other.
                Task<string> error = Task.Run(() => process.StandardError.ReadToEnd());
                output = process.StandardOutput.ReadToEnd();
                string errorText = error.GetAwaiter().GetResult();
                process.WaitForExit();
                status = process.ExitCode;
                output = output + "\n" + errorText;
            }
            tree.WaitUntilEveryProcessHasEnded();
        }
        return (output, status);
    }

    /// <summary>The version the run's line names for <paramref name="site"/>; its refusal, if it gave one, to <c>_refused</c> without a path.</summary>
    internal string? Answer(string output, int status, string destination, string site)
    {
        if (Refusal(output) is { } refusal) _refused(destination, refusal);
        if (status != 0) return null;
        string[] lines = output.Replace("\r", "").Split('\n');
        foreach (string line in lines)
        {
            if (!UndoDeployRecord.IsTheLine(line)) continue;
            System.Text.Json.Nodes.JsonObject? read;
            try { read = System.Text.Json.Nodes.JsonNode.Parse(line.Trim()[(UndoDeployRecord.MarkerPrefix.Length + 1)..]) as System.Text.Json.Nodes.JsonObject; }
            catch (System.Text.Json.JsonException) { continue; }
            if (read is null || TextOf(read, "destination") != destination) continue;
            if (TextOf(read, UndoWebsitePlace.SiteKey(destination)) != site) continue;
            if (TextOf(read, "after") is { Length: > 0 } after) return after;
        }
        return null;
    }

    private static string? TextOf(System.Text.Json.Nodes.JsonObject read, string key) =>
        read[key] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static readonly Regex APathFollows = new(@" at ([A-Za-z]:[\\/]|\\\\|/|\.)", RegexOptions.CultureInvariant);

    /// <summary>The launcher's refusal: its "❌" line, or deploy.ps1's own "Nothing was uploaded." line, cut before any path.</summary>
    internal static string? Refusal(string output)
    {
        string[] lines = output.Replace("\r", "").Split('\n');
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            string words;
            if (line.StartsWith('❌')) words = line[1..].Trim();
            else if (line.EndsWith("Nothing was uploaded.", StringComparison.Ordinal)) words = line;
            else continue;
            Match found = APathFollows.Match(words);
            return found.Success ? words[..found.Index] + "." : words;
        }
        return null;
    }
}

/// <summary>
/// A Job Object holding a launcher and every process it starts, and the wait
/// until the last of them has ended, by the job's own completion message (no
/// timed wait). One per run; never shared.
/// </summary>
internal sealed class UndoProcessTree : IDisposable
{
    // MARK: - Stored properties

    private readonly IntPtr _job;
    private readonly IntPtr _port;
    private bool _held;

    private const int JobObjectAssociateCompletionPortInformation = 7;
    private const uint JobObjectMsgActiveProcessZero = 4;
    private const uint Infinite = 0xFFFFFFFF;

    [StructLayout(LayoutKind.Sequential)]
    private struct AssociateCompletionPort
    {
        public IntPtr CompletionKey;
        public IntPtr CompletionPort;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateIoCompletionPort(IntPtr file, IntPtr existing, IntPtr key, uint threads);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref AssociateCompletionPort info, uint length);

    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "SetInformationJobObject")]
    private static extern bool SetLimits(IntPtr job, int infoClass, ref ExtendedLimitInformation info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, out ExtendedLimitInformation info, uint length, out uint returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetQueuedCompletionStatus(IntPtr port, out uint bytes, out IntPtr key, out IntPtr overlapped, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    // MARK: - Initializer

    internal UndoProcessTree()
    {
        _job = CreateJobObjectW(IntPtr.Zero, null);
        _port = _job == IntPtr.Zero ? IntPtr.Zero : CreateIoCompletionPort(new IntPtr(-1), IntPtr.Zero, IntPtr.Zero, 1);
        if (_job == IntPtr.Zero || _port == IntPtr.Zero) return;
        // Plantoir quit mid-upload: its handle closes, and the launcher and
        // everything it started end with it (D4c1's review, LOW 1).
        var limits = new ExtendedLimitInformation();
        limits.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
        bool taken = SetLimits(_job, JobObjectExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimitInformation>());
        // Not taken: the upload goes on, and the support log says so (D4c2's review, LOW 4).
        if (LineWhenTheLimitsAre(taken) is { } line) ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, line);
        var info = new AssociateCompletionPort { CompletionKey = _job, CompletionPort = _port };
        if (!SetInformationJobObject(_job, JobObjectAssociateCompletionPortInformation, ref info, (uint)Marshal.SizeOf<AssociateCompletionPort>()))
        {
            CloseHandle(_port);
            _port = IntPtr.Zero;
        }
    }

    // MARK: - Functions

    /// <summary>The support log's line when the job would not take kill-on-close, or null when it did.</summary>
    internal static string? LineWhenTheLimitsAre(bool taken) => taken ? null : "Undo could not make the upload end with Plantoir.";

    /// <summary>Whether the job ends every process in it when its last handle closes (read back from the job itself).</summary>
    internal bool KillsOnClose =>
        _job != IntPtr.Zero
        && QueryInformationJobObject(_job, JobObjectExtendedLimitInformation, out ExtendedLimitInformation limits, (uint)Marshal.SizeOf<ExtendedLimitInformation>(), out _)
        && (limits.BasicLimitInformation.LimitFlags & JobObjectLimitKillOnJobClose) != 0;

    /// <summary>Puts <paramref name="process"/>, and so every process it starts from now, in the job.</summary>
    internal void Hold(Process process)
    {
        if (_job == IntPtr.Zero || _port == IntPtr.Zero) return;
        try { _held = AssignProcessToJobObject(_job, process.Handle); }
        catch (InvalidOperationException) { _held = false; }
    }

    /// <summary>
    /// Returns once no process is left in the job. A launcher that ended
    /// before it was held leaves nothing to wait for here: its children hold
    /// its output, which the caller has already read to its end.
    /// </summary>
    internal void WaitUntilEveryProcessHasEnded()
    {
        if (!_held) return;
        while (GetQueuedCompletionStatus(_port, out uint message, out IntPtr key, out _, Infinite))
        {
            if (key == _job && message == JobObjectMsgActiveProcessZero) return;
        }
    }

    public void Dispose()
    {
        if (_port != IntPtr.Zero) CloseHandle(_port);
        if (_job != IntPtr.Zero) CloseHandle(_job);
    }
}
