using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Mcp;

// plantoir-mcp — an MCP server over one Plantoir working folder.
//
//   plantoir-mcp --folder "C:\Users\me\Documents\Teaching"
//
// The folder is fixed at startup and never changes afterwards. A server that
// could be pointed anywhere mid-session would make every path check meaningless.

string? folder = null;
string? course = null;
// `--state-dir` FIRST, before anything resolves a path (#641): Plantoir's own
// window passes it when it was itself started with one (the UI tests), so the
// server's trail lines, settings and build-output root follow the window's
// rather than landing in this PC's real %LOCALAPPDATA%\Plantoir. No outside
// door passes it. The space-separated form only (AppDataRoot.StateDirFrom).
if (Plantoir.Core.Models.AppDataRoot.StateDirFrom(args) is { } stateDir)
    Plantoir.Core.Models.AppDataRoot.RedirectTo(stateDir);
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == Plantoir.Core.Models.AppDataRoot.StateDirFlag && i + 1 < args.Length) { i++; continue; }
    if ((args[i] == "--folder" || args[i] == "-f") && i + 1 < args.Length) folder = args[++i];
    else if (args[i].StartsWith("--folder=", StringComparison.Ordinal)) folder = args[i]["--folder=".Length..];
    else if ((args[i] == "--course" || args[i] == "-c") && i + 1 < args.Length) course = args[++i];
    // outsideAgents.serverArguments: `--mcp-stdio <folder>`, the shape the
    // contract gives every door, and the one the Codex door passes (#210).
    else if (args[i] == "--mcp-stdio" && i + 1 < args.Length) folder = args[++i];
    else if (args[i].StartsWith("--course=", StringComparison.Ordinal)) course = args[i]["--course=".Length..];
}

// No window here reads the token store, so a deploy asks it itself (#1129).
Plantoir.Core.Models.DeployTokenStates.AskTheRealLauncher();
// A token the app knows not to work is refused here too (ruling 209). Read
// afresh each time, and never written: the app's own copy is the one saved.
Plantoir.Core.Models.DeployTokenStates.Shared.RememberIn(new(() => Plantoir.Core.Models.AppSettings.Load(), writing: null));

folder ??= Environment.GetEnvironmentVariable("PLANTOIR_FOLDER");
course ??= Environment.GetEnvironmentVariable("PLANTOIR_COURSE");

if (string.IsNullOrWhiteSpace(folder))
{
    // stderr, not stdout: stdout belongs to the protocol.
    await Console.Error.WriteLineAsync(
        "plantoir-mcp needs the working folder to serve.\n\n" +
        "  plantoir-mcp --folder \"<path to your Plantoir working folder>\"\n\n" +
        "That is the folder holding your courses — the one Plantoir opens.");
    return 2;
}

// Only the app removes a backup by itself (#1063, #1145): this program cannot see
// what the app's windows hold, so it prunes nothing and starts no space pass.
Plantoir.Core.Models.BackupSpaceKeeper.ThisProcessServesAnAssistant();

AssistWorkspace workspace;
try
{
    // --course locks the session to one course. Only Plantoir's OWN assistant
    // window passes it now (McpClient, with PLANTOIR_LOCAL_WINDOW=1): since
    // v1.4.3 (#430) both outside doors pass `--mcp-stdio <folder>` and name
    // the course in their greeting only (app-rules.json → outsideAgents.
    // courseIsNamedInTheGreetingOnly), so an outside session can reach every
    // course in the folder. Both doors still name their course in
    // DoorCourseVariable (the Codex door since #468), and the `assist` lease
    // below is taken on that course without locking to it.
    // The undo history lives for the life of this process, which is the life
    // of the teacher's conversation — so "undo that" works for as long as they
    // are talking, and nothing accumulates on disk afterwards.
    workspace = new AssistWorkspace(folder, new LauncherRunner(), course, new UndoHistory())
    {
        // The Section menu's server (#489) sets PLANTOIR_SURFACE=menu and no
        // --course and no door variable, so it takes no assist lease below.
        Surface = AssistWorkspace.SurfaceFrom(
            Environment.GetEnvironmentVariable(AssistWorkspace.SurfaceVariable),
            Environment.GetEnvironmentVariable(AssistWorkspace.LocalWindowVariable)),
        RecordsHeldBackups = true,
#if DEBUG
        // A UI test's (#1068, 224-B): a change of several pages stops part way. No Release build has it.
        StopsPartWayForUiTestsUntil = Environment.GetEnvironmentVariable(AssistWorkspace.StopsPartWayVariable),
#endif
    };
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync(error.Message);
    return 2;
}

// Tell the app this course is being worked on, so Preview, Publish and Add
// Section decline while the session is open — otherwise both would build into
// the same output folder. Only when locked to a course: an unrestricted
// session has no single course to claim.
// Both doors name the course they were opened from in DoorCourseVariable
// (fix round ruling 3; the Codex door since #468): held, never locked, so
// #283's backup protection, the second-session guard and the hold on
// structural work survive #430.
// The door's own key goes on the lease with it (#884), so the app's busy
// sentences name the assistant; and a DOOR's session says so on the trail
// (#468, "outside session held a course").
IDisposable? lease = workspace.HoldForTheConversation(
    Environment.GetEnvironmentVariable(AssistWorkspace.DoorCourseVariable),
    Environment.GetEnvironmentVariable(AssistWorkspace.DoorAssistantVariable));
// Its own work stops BEFORE any lease goes (#289): a build this server started
// must not keep writing the section's folder after the course reads as free.
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    LauncherRunner.StopEverythingItStarted();
    Plantoir.Core.Models.HeldBackups.ForgetRecords(workspace.FolderPath);
    lease?.Dispose();
};

// Undo's list (#899 W4): recovery at launch, on a thread of its own, after
// --state-dir is applied (above), so this server finds the same list as the
// window that started it, or the default list when an outside door started
// it with none. It never writes to stdout, never stops or slows the server,
// and with the switch off only records what it finds.
_ = Plantoir.Core.Undo.UndoAtLaunch.Recover();

var builder = Host.CreateApplicationBuilder();

// Every log line goes to stderr. stdout carries JSON-RPC frames and nothing
// else; one stray line on it corrupts the session for the whole client.
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddSingleton(workspace);
var assistantHasGone = new CancellationTokenSource();
var changesInTurn = new ChangesInTurn(workspace, assistantHasGone.Token);
builder.Services.AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation { Name = "plantoir", Version = "0.1.0" };
        // The procedure the tool descriptions used to carry (#352): read by an
        // outside assistant, never by the local router. Which courses are kept
        // for reference is part of it (theMCPSurface).
        options.ServerInstructions = McpInstructions.For(workspace, DateOnly.FromDateTime(DateTime.Now));
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    // Nothing writes to a course kept for reference (#241), asked BEFORE the
    // tool is dispatched: ReferenceWriteGate.
    // Changes one at a time, everything else at once (#1096): the library
    // starts every call side by side. ChangesInTurn.
    .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellation) =>
        await changesInTurn.Answer(context.Params?.Name, async () =>
    {
        var arguments = context.Params?.Arguments is { } given
            ? new Dictionary<string, System.Text.Json.JsonElement>(given) : null;
        // In order (MissingArguments.InFrontOfTheTool): a one-section course's
        // section is SUPPLIED first (#885), so the gates and AfterCall read the
        // section the tool will run with; then ReferenceWriteGate (nothing
        // writes to a course kept for reference) and OutsideChangeGate (an
        // outside change while the course is being BUILT is held back, #436);
        // and only then the filter's own refusal for a section, unit or count
        // nobody named, as the mac answers its two gates before locate.
        if (context.Params is { Name: { } called } calling)
        {
            var front = MissingArguments.InFrontOfTheTool(called, arguments, workspace);
            if (!ReferenceEquals(front.Arguments, arguments))
            {
                arguments = front.Arguments;
                calling.Arguments = arguments;
            }
            if (front.Refusal is { } refusal)
                return new CallToolResult { Content = [new TextContentBlock { Text = refusal }] };
        }
        var topBefore = workspace.TopOfTheUndoList;
        // #990: the window names the menu its item is in, in the call's _meta,
        // so the copy saved before it names Section or Classes. These five are
        // this call's alone (#1096), and forgotten after it.
        workspace.MenuOfTheChange = AssistWorkspace.MenuNamed(
            AssistWorkspace.MetaText(context.Params?.Meta, AssistWorkspace.MenuMetaKey));
        // #1027: the selected section's course, for a sentence with no course of its own.
        workspace.MenuCourseOfTheCall = AssistWorkspace.MetaText(context.Params?.Meta, AssistWorkspace.CourseMetaKey);
        // #1068: Try Again uses the copy of the course the stopped attempt saved, or saves one in its place.
        string? tryingAgain = AssistWorkspace.MetaText(context.Params?.Meta, AssistWorkspace.TryingAgainMetaKey);
        workspace.IsTryingAgain = tryingAgain is AssistWorkspace.TryingAgainWithItsCopy or AssistWorkspace.TryingAgainWithANewCopy;
        if (tryingAgain == AssistWorkspace.TryingAgainWithANewCopy) workspace.TheStoppedCopyMissesAChange();
        // #1068: the classes unticked at Deploy are never called the pages ticked.
        workspace.HidesWhatWasUntickedAtDeploy = AssistWorkspace.MetaText(context.Params?.Meta, AssistWorkspace.UntickedAtDeployMetaKey) == "yes";
        // #1068: the changes left part way that the window still shows. Only
        // from Plantoir's own windows: an outside assistant's is never heard.
        if (workspace.ServesTheLocalWindow) ChangesLeftPartWay.HearFrom(context.Params?.Meta?[ChangesLeftPartWay.MetaKey]);
        // #1175: a front page the window put right with Try Again is no longer refused.
        if (workspace.ServesTheLocalWindow)
            workspace.HearOfFrontPagesPutRight(context.Params?.Meta?[AssistWorkspace.FrontPagesPutRightMetaKey]);
        // #957: what the Roll Over dialog chose for each custom domain, in an
        // argument no schema declares.
        workspace.MenuDomainsOfTheCall = AssistWorkspace.MenuDomainsIn(arguments);
        CallToolResult result;
        try
        {
            // #927: Classes ▸ Add Class…, as a copy, names its source in an
            // argument no schema declares, read here before the binder drops it.
            result = context.Params is { Name: { } tool }
                     && new PlantoirTools(workspace).FromTheMenuIfACopy(tool, arguments) is { } copy
                ? copy
                : await next(context, cancellation);
        }
        finally
        {
            workspace.MenuOfTheChange = Plantoir.Core.Models.SubjectMenuLayout.Menu.Section;
            workspace.MenuCourseOfTheCall = null;
            workspace.IsTryingAgain = false;
            workspace.HidesWhatWasUntickedAtDeploy = false;
            workspace.MenuDomainsOfTheCall = null;
        }
        return PlantoirTools.AfterCall(workspace, topBefore, result, ChangesInTurn.WaitsItsTurn(context.Params?.Name));
    }, cancellation)));

var host = builder.Build();
// Its last message read and its side closed: a change still waiting is not
// made (#1096). The library itself cancels nothing, and waits for them all.
_ = host.Services.GetRequiredService<ITransport>().MessageReader.Completion.ContinueWith(
    _ => assistantHasGone.Cancel(), TaskScheduler.Default);

try { await host.RunAsync(); }
finally
{
    LauncherRunner.StopEverythingItStarted();
    Plantoir.Core.Models.HeldBackups.ForgetRecords(workspace.FolderPath);
    lease?.Dispose();
}
return 0;
