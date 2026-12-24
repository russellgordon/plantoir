using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// Revise With ▸ GitHub Copilot… (#884, the mac's #783): the third outside
/// door. Finds GitHub's own <c>copilot</c> (<see cref="CopilotIdentity"/>),
/// writes Plantoir's server into a file for this one session, and starts
/// Copilot in the working folder with that file and the greeting
/// (<c>contracts/app-rules.json</c> → <c>outsideAgents.agents[copilot]</c>).
/// </summary>
/// <remarks>
/// <para><b>No permission flag.</b> Copilot asks the teacher in its own window
/// before a change, as the other two doors' assistants do
/// (<c>argumentsNote</c>).</para>
///
/// <para><b>Nothing is added to its environment.</b> Copilot signs in from
/// <c>COPILOT_GITHUB_TOKEN</c>, <c>GH_TOKEN</c> or <c>GITHUB_TOKEN</c> ahead
/// of the teacher's own stored sign-in (<c>onWindows</c>). It is started
/// through the shell, which takes no environment, and Plantoir sets none of
/// the three for itself.</para>
///
/// <para><b>Its file is its own</b>, <c>mcp-{course}-copilot.json</c>: two
/// doors opened seconds apart must not write over the file the other's window
/// has yet to read.</para>
/// </remarks>
public static class CopilotLauncher
{
    /// <summary>The item's title inside Revise With ▸ (<c>menuItem</c>).</summary>
    public const string MenuItemTitle = "GitHub Copilot…";

    /// <summary>This door's agent key, written as <see cref="AssistWorkspace.DoorAssistantVariable"/>.</summary>
    internal const string DoorKey = "copilot";

    /// <summary><c>trailLine</c>, before the course.</summary>
    internal const string TrailLinePrefix = "started GitHub Copilot for ";

    /// <summary><c>connectionFile</c>'s timeout, in milliseconds: a first deploy takes minutes, and Copilot's own is one (<c>timeoutWhy</c>).</summary>
    internal const int TimeoutMilliseconds = 1_800_000;

    /// <summary><c>stoppedAtOnce.withinSeconds</c>.</summary>
    public static readonly TimeSpan StoppedAtOnceWithin = TimeSpan.FromSeconds(10);

    /// <summary>Both halves: GitHub's assistant, and the server it drives. Reads the program's signature, so never asked while a menu draws (<see cref="OutsideAssistantPresence"/>).</summary>
    public static bool IsAvailable => FindCopilot() is not null && ClaudeCodeLauncher.FindServer() is not null;

    private static readonly object Gate = new();

    /// <summary>What the last search found, the places it searched, and the program as it was then. Under <see cref="Gate"/>.</summary>
    private static (string Searched, string Program, CopilotIdentity.Mark Mark)? _found;

    private static IReadOnlyList<string> CandidatesHere() =>
        Candidates(Environment.GetEnvironmentVariable("PATH") ?? "",
                   Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                   Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                   Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>
    /// Where GitHub's Copilot is, or null. A <c>copilot</c> that is not
    /// GitHub's is passed over and the search goes on. Searches again and
    /// remembers the answer: it can read whole programs, so never on the
    /// interface thread.
    /// </summary>
    public static string? FindCopilot()
    {
        var candidates = CandidatesHere();
        string? program = FirstOfGitHubs(candidates, CopilotIdentity.IsGitHubs);
        CopilotIdentity.Mark? mark = program is null ? null : CopilotIdentity.MarkOf(program);
        lock (Gate)
            _found = program is not null && mark is { } known ? (string.Join("\n", candidates), program, known) : null;
        return program;
    }

    /// <summary>The last search's answer (<see cref="OutsideAssistantPresence.Refresh"/> makes one at launch and at each return) while the program is as it was then; else a search.</summary>
    internal static string? CopilotToStart()
    {
        (string Searched, string Program, CopilotIdentity.Mark Mark)? found;
        lock (Gate) found = _found;
        if (found is { } last && last.Searched == string.Join("\n", CandidatesHere()) && CopilotIdentity.MarkOf(last.Program) == last.Mark)
            return last.Program;
        return FindCopilot();
    }

    /// <summary>The first that is there and is GitHub's.</summary>
    internal static string? FirstOfGitHubs(IEnumerable<string> candidates, Func<string, bool> isGitHubs)
    {
        foreach (string candidate in candidates)
            if (File.Exists(candidate) && isGitHubs(candidate)) return candidate;
        return null;
    }

    /// <summary>
    /// Everywhere a <c>copilot</c> is looked for, in order
    /// (<c>identity.onWindows.searchedForInOrder</c>): PATH, then winget's own
    /// Links folder, which a Plantoir already running does not see on PATH,
    /// then npm's folder and <c>.local\bin</c>.
    /// </summary>
    internal static IReadOnlyList<string> Candidates(string path, string localAppData, string appData, string home)
    {
        var candidates = new List<string>();
        string[] directories = path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string name in new[] { "copilot.exe", "copilot.cmd", "copilot.bat" })
            foreach (string directory in directories)
                candidates.Add(Path.Combine(directory, name));
        candidates.Add(Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "copilot.exe"));
        candidates.Add(Path.Combine(appData, "npm", "copilot.cmd"));
        candidates.Add(Path.Combine(home, ".local", "bin", "copilot.exe"));
        return candidates;
    }

    /// <summary><see cref="Open"/> off the interface thread: a Copilot that has updated itself since the last search is read whole again.</summary>
    public static Task<OutsideDoor.Opening> OpenAsync(string workspacePath, string courseCode, string courseName, string? greeting = null,
                                                      UnitPlans.Reading? unitPlans = null) =>
        Task.Run(() => Open(workspacePath, courseCode, courseName, greeting, unitPlans));

    /// <summary><see cref="Fits"/> off the interface thread, for the same reason.</summary>
    public static Task<Func<string, bool>?> FitsAsync(string courseCode) => Task.Run(() => Fits(courseCode));

    /// <summary>
    /// Open a session for one course. <see cref="OutsideDoor.Opening.Opened"/>
    /// is false when it could not be started, so the caller can say
    /// <c>couldNotStart</c>; <see cref="OutsideDoor.Opening.StoppedAtOnce"/>
    /// then tells it whether Copilot stopped as soon as it started.
    /// <paramref name="greeting"/> is Fix with…'s or Plan a Unit's message;
    /// null is Revise With ▸'s plain greeting, told about
    /// <paramref name="unitPlans"/>.
    /// </summary>
    public static OutsideDoor.Opening Open(string workspacePath, string courseCode, string courseName, string? greeting = null,
                                           UnitPlans.Reading? unitPlans = null, DateOnly? today = null)
    {
        if (CopilotToStart() is not { } copilot || ClaudeCodeLauncher.FindServer() is not { } server) return OutsideDoor.Opening.DidNotOpen;

        string configPath;
        try { configPath = WriteConfig(workspacePath, courseCode, server); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return OutsideDoor.Opening.DidNotOpen; }

        // Read at the click, as ClaudeCodeLauncher.Open does (#856).
        var referenceCourses = greeting is null
            ? ReferenceCoursesToMention.ReadFor(workspacePath, courseCode, today ?? DateOnly.FromDateTime(DateTime.Now))
            : null;
        var session = Prepare(configPath, courseCode, courseName, unitPlans, greeting, copilot, referenceCourses);
        if (!OutsideDoor.WithinCommandLineLimit(copilot, session.Arguments)) return OutsideDoor.Opening.DidNotOpen;
        var opening = OutsideDoor.StartAndTell(OutsideDoor.StartInfo(copilot, session.Arguments, workspacePath), StoppedAtOnceWithin);
        if (opening.Opened) ActivityTrail.Note(ActivityTrail.Event.AssistantOpened, session.TrailText);
        return opening;
    }

    /// <summary>What <see cref="Open"/> hands to <c>copilot</c> and writes on the trail, with nothing started: the same rule as <see cref="ClaudeCodeLauncher.Prepare"/>.</summary>
    public static OutsideDoor.Session Prepare(string configPath, string courseCode, string courseName,
                                              UnitPlans.Reading? unitPlans, string? openingMessage, string? program = null,
                                              IReadOnlyList<string>? referenceCourses = null)
    {
        string trail = TrailLinePrefix + courseCode;
        if (openingMessage is not null) return new OutsideDoor.Session(Arguments(configPath, openingMessage), trail);
        if (unitPlans is not null) trail += UnitPlans.TrailClause(unitPlans);
        var arguments = OutsideDoor.GreetingThatFits(program, unitPlans,
            named => Arguments(configPath, ClaudeCodeLauncher.Greeting(courseCode, courseName, unitPlans, named, referenceCourses)));
        return new OutsideDoor.Session(arguments, trail);
    }

    /// <summary>Whether a message would keep this door's whole command line within its bound (<c>fixWith.charactersAre</c>); null when the door is not here.</summary>
    public static Func<string, bool>? Fits(string courseCode)
    {
        if (CopilotToStart() is not { } copilot) return null;
        string config = ConfigPath(courseCode);
        return message => OutsideDoor.WithinCommandLineLimit(copilot, Arguments(config, message));
    }

    /// <summary>
    /// The argv the contract states: Plantoir's server for this session, GitHub's
    /// own servers and its desktop-control one turned off, and the greeting as
    /// the first message of a session that stays open.
    /// </summary>
    internal static IReadOnlyList<string> Arguments(string configPath, string greeting) => new[]
    {
        "--additional-mcp-config", "@" + configPath,
        "--disable-builtin-mcps",
        "--disable-mcp-server", "computer-use",
        "-i", greeting,
    };

    /// <summary>Where <see cref="WriteConfig"/> writes a course's connection (<c>writesForTheConnection</c>).</summary>
    internal static string ConfigPath(string courseCode) =>
        Path.Combine(AppDataRoot.Combine("assist"), $"mcp-{courseCode}-copilot.json");

    private static string WriteConfig(string workspacePath, string courseCode, string server)
    {
        Directory.CreateDirectory(AppDataRoot.Combine("assist"));
        string path = ConfigPath(courseCode);
        File.WriteAllText(path, ConfigText(workspacePath, server, courseCode));
        return path;
    }

    /// <summary><c>connectionFile</c>, filled in.</summary>
    internal static string ConfigText(string workspacePath, string server, string courseCode)
    {
        var arguments = new JsonArray();
        foreach (string argument in ClaudeCodeLauncher.ServerArguments(workspacePath)) arguments.Add(JsonValue.Create(argument));
        var config = new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                ["plantoir"] = new JsonObject
                {
                    ["type"] = "local",
                    ["command"] = server,
                    ["args"] = arguments,
                    ["env"] = new JsonObject
                    {
                        [AssistWorkspace.DoorCourseVariable] = courseCode,
                        [AssistWorkspace.DoorAssistantVariable] = DoorKey,
                    },
                    ["tools"] = new JsonArray(JsonValue.Create("*")),
                    ["timeout"] = TimeoutMilliseconds,
                },
            },
        };
        return config.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}
