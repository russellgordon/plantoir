using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Plantoir.Core.Models;

namespace Plantoir.Services;

/// <summary>
/// Speaks MCP to Plantoir's own server, over stdio, from inside the app.
///
/// The built-in assistant drives **the same `plantoir-mcp` that Claude Code
/// drives** rather than a second copy of the tool definitions. That matters
/// more than it saves: the tool descriptions are where the safety rules live —
/// publish and hide as separate verbs, plan before write, nothing destructive,
/// the course lock — and two copies of those would drift, quietly, in the
/// direction of whichever one somebody edited last.
///
/// It also means the built-in assistant inherits the lease protocol and the
/// course lock for free, and that a teacher gets the same answers whichever
/// assistant they use.
/// </summary>
public sealed class McpClient : Plantoir.Core.Assist.IToolServer, Plantoir.Core.Assist.IHearsTheMenu, IAsyncDisposable
{
    private readonly Process _server;
    private readonly StreamWriter _to;
    private readonly StreamReader _from;
    private readonly IDisposable _registered;
    private readonly string _coursesDirectory;
    private int _nextId = 1;

    private McpClient(Process server, IDisposable registered, string workspacePath)
    {
        _coursesDirectory = Plantoir.Core.Models.Workspace.CoursesDirectory(workspacePath);
        _server = server;
        _registered = registered;
        _to = server.StandardInput;
        _from = server.StandardOutput;
    }

    /// <summary>
    /// Start the server for one course and complete the MCP handshake.
    /// Returns null when the server could not be started at all.
    /// </summary>
    public static async Task<McpClient?> Start(string serverPath, string workspacePath, string courseCode,
                                               int sectionNumber, CancellationToken cancellation = default)
    {
        // This server answers PLANTOIR'S OWN window, not an outside door: its
        // list_courses carries no How I Teach line (#340,
        // howITeachPage.listCoursesLine) — the local assistant neither reads
        // nor drafts that page.
        var info = ServerStartInfo(serverPath);
        foreach (string argument in new[] { "--folder", workspacePath, "--course", courseCode })
            info.ArgumentList.Add(argument);
        info.Environment[Plantoir.Core.Assist.AssistWorkspace.LocalWindowVariable] = "1";
        return await Launch(info, server =>
            // This server is the WINDOW's (#468): its assist lease keeps every
            // hold an outside session's does, and is told apart from one only so
            // the teacher reads the window's own words, never an outside
            // session's. Registered the moment it exists, since it takes its lease
            // at start-up; forgotten in DisposeAsync once it has exited.
            Plantoir.Core.Assist.WindowServers.Register(server.Id, courseCode, sectionNumber), workspacePath, cancellation);
    }

    /// <summary>
    /// Start the server the Section menu's functions run through (#489):
    /// ONE per main window, started on first use, over the whole working
    /// folder. No <c>--course</c> and no door variable, so it takes NO assist
    /// lease (a menu change holds the course only while it runs, through the
    /// tools' own leases); <c>PLANTOIR_SURFACE=menu</c>, so it speaks in the
    /// menu's words and saves a copy before every change. NOT registered in
    /// <see cref="Plantoir.Core.Assist.WindowServers"/>: that list tells the
    /// assistant window's lease apart from an outside session's, and this
    /// server holds none. Edit ▸ Undo takes its changes back; it has no undo of its own in the window.
    /// </summary>
    public static async Task<McpClient?> StartForTheMenu(string serverPath, string workspacePath,
                                                         CancellationToken cancellation = default)
    {
        var info = ServerStartInfo(serverPath);
        foreach (string argument in new[] { "--folder", workspacePath })
            info.ArgumentList.Add(argument);
        info.Environment[Plantoir.Core.Assist.AssistWorkspace.SurfaceVariable] = "menu";
        return await Launch(info, _ => NothingRegistered.Instance, workspacePath, cancellation);
    }

    private sealed class NothingRegistered : IDisposable
    {
        public static readonly NothingRegistered Instance = new();
        public void Dispose() { }
    }

    private static ProcessStartInfo ServerStartInfo(string serverPath)
    {
        var info = new ProcessStartInfo
        {
            FileName = serverPath,
            // Its own folder, never the teacher's (#1152): a program keeps the
            // folder it works in open, and Windows would refuse to rename that
            // one, or any above it, for as long as the server ran. The server
            // is told the working folder in its arguments.
            WorkingDirectory = Path.GetDirectoryName(serverPath) ?? "",
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Which Plantoir a deploy the server schedules should start when it
        // runs (#347): this one. In a development build the server is not
        // beside the app, so it could not find it on its own.
        if (Environment.ProcessPath is { } app) info.Environment["PLANTOIR_APP_PATH"] = app;
        // A run keeping its state somewhere of its own (--state-dir, the UI
        // tests) hands that to its server too (#641): AppDataRoot is
        // per-process, so without it every trail line the window's server
        // wrote (a Section menu backup, a rollover, a launcher's outcome)
        // went to this PC's REAL trail.
        foreach (string argument in Plantoir.Core.Models.AppDataRoot.ArgumentsToHandOn)
            info.ArgumentList.Add(argument);
        return info;
    }

    private static async Task<McpClient?> Launch(ProcessStartInfo info, Func<Process, IDisposable> register, string workspacePath,
                                                 CancellationToken cancellation)
    {
        Process? server;
        try { server = Process.Start(info); }
        catch { return null; }
        if (server is null) return null;

        // stderr carries the server's own logging. Drained so a full pipe can
        // never block it mid-answer.
        server.ErrorDataReceived += (_, _) => { };
        server.BeginErrorReadLine();

        var registered = register(server);
        var client = new McpClient(server, registered, workspacePath);
        try
        {
            await client.Call("initialize", new JsonObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "plantoir", ["version"] = "1.0" },
            }, cancellation);
            // Once it answers it has taken its lease (#1076): an open menu reads again.
            await client.Notify("notifications/initialized");
            Plantoir.Core.Assist.WindowServers.Answering(server.Id);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            return null;
        }
    }

    /// <summary>The tools the server offers, as the model needs to see them.</summary>
    public async Task<JsonArray> Tools(CancellationToken cancellation = default)
    {
        var result = await Call("tools/list", new JsonObject(), cancellation);
        var tools = new JsonArray();
        if (result?["tools"] is not JsonArray listed) return tools;

        foreach (var tool in listed)
        {
            if (tool is not JsonObject entry) continue;
            tools.Add(new JsonObject
            {
                ["type"] = "function",
                // The server's own annotations, carried through unchanged for
                // any client logic that wants them. The model never sees them:
                // llama.cpp parses tools into {name, description, parameters}
                // and drops the rest. (The approval gate read readOnlyHint
                // from here once; it gates only deploys now, by name.)
                ["annotations"] = entry["annotations"]?.DeepClone(),
                ["function"] = new JsonObject
                {
                    ["name"] = entry["name"]?.DeepClone(),
                    ["description"] = entry["description"]?.DeepClone(),
                    ["parameters"] = entry["inputSchema"]?.DeepClone(),
                },
            });
        }
        return tools;
    }

    /// <summary>
    /// Run a tool and return what it said, in its two halves.
    ///
    /// The server answers a refusal as ordinary text rather than an error, so
    /// the model reads the reason and can correct itself — the same behaviour
    /// Claude Code gets.
    ///
    /// The TEXT is the model's half, unchanged, which is why Claude Code is
    /// unaffected by any of this. The teacher's one-line half rides in the
    /// result's <c>_meta</c>; a tool that says the same thing to both sends
    /// none, and the fall-back below is what that absence means.
    /// </summary>
    /// <summary>
    /// The menu the next calls come from (#990), sent in each call's
    /// <c>_meta</c> while set; the menu's own server reads it.
    /// </summary>
    public string? MenuOfTheNextCalls { get; set; }

    /// <summary>The course of the section the next calls are for (#1027), sent in each call's <c>_meta</c> while set.</summary>
    public string? CourseOfTheNextCalls { get; set; }

    /// <summary>How the next calls are a Try Again (#1068), sent in each call's <c>_meta</c> while set.</summary>
    public string? TheNextCallsTryAgain { get; set; }

    /// <summary>Whether the next calls hide the classes unticked at Deploy (#1068), sent in each call's <c>_meta</c> while set.</summary>
    public bool TheNextCallsHideWhatWasUnticked { get; set; }

    /// <summary>The front pages the window has put right, or was refused by itself, since the last call (#1175), in that order, sent in the next call's <c>_meta</c>.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<JsonNode> _frontPagesPutRight = new();

    public void TheFrontPageWasPutRight(string courseCode, int section) =>
        _frontPagesPutRight.Enqueue(Plantoir.Core.Assist.AssistWorkspace.FrontPagePutRight(courseCode, section));

    public void TheFrontPageWasRefused(string courseCode, int section, string stillShows, bool isWrittenDown) =>
        _frontPagesPutRight.Enqueue(Plantoir.Core.Assist.AssistWorkspace.FrontPageRefused(courseCode, section, stillShows, isWrittenDown));

    public async Task<Plantoir.Core.Assist.AssistToolAnswer> CallTool(
        string name, JsonObject arguments,
        Action<string>? progress = null,
        CancellationToken cancellation = default)
    {
        // The built-in assistant's start-of-year run is marked for its whole
        // call, its copy included, so the last window's close waits for it and
        // asks nothing, as for the sheet's Go (#912 n9w, round 7 Q8).
        using IDisposable? assistantsRun = StartOfYearGoing.BeginForTool(name);
        // The server saves its copies itself but removes none (#1145), so the
        // app does that for it once the call has ended, however it ended.
        var copies = await Task.Run(() => Plantoir.Core.Models.BackupSpaceKeeper.CopiesSavedByAServer.Before(_coursesDirectory));
        JsonNode? result = null;
        try
        {
            result = await Call("tools/call",
                new JsonObject { ["name"] = name, ["arguments"] = arguments }, cancellation, progress);
        }
        catch (Exception error)
        {
            return Plantoir.Core.Assist.AssistToolAnswer.Same($"That tool couldn’t be run: {error.Message}");
        }
        finally
        {
            // The copy its new one took the place of (#1068) goes the same way.
            string? replaced = result?["_meta"]?[Plantoir.Core.Assist.AssistToolAnswer.ReplacedCopyKey]?.GetValue<string>();
            _ = Task.Run(() => copies.StartTheirPasses(replaced));
        }

        if (result?["content"] is not JsonArray content)
            return Plantoir.Core.Assist.AssistToolAnswer.Same("");
        var text = new System.Text.StringBuilder();
        foreach (var block in content)
            if (block?["text"]?.GetValue<string>() is { } piece) text.AppendLine(piece);
        string detail = text.ToString().TrimEnd();

        return Plantoir.Core.Assist.AssistToolAnswer.FromResult(detail, result["_meta"]);
    }

    // ---- JSON-RPC --------------------------------------------------------

    private async Task<JsonNode?> Call(string method, JsonObject parameters, CancellationToken cancellation,
                                       Action<string>? onProgress = null)
    {
        int id = _nextId++;

        // The server only narrates when asked. Sending a progress token is the
        // asking; without one the SDK hands each tool a no-op IProgress and
        // every milestone line the toolchain writes is thrown away — which is
        // how a rebuild that recreates its container and re-installs the
        // toolchain came to look exactly like a hang, for minutes, in front of
        // a teacher who had just been told the assistant was working.
        if (onProgress is not null)
            parameters["_meta"] = new JsonObject { ["progressToken"] = id };
        // A command that finds a page right already sets it aside from a change
        // left part way, whichever process made that one (#1068).
        if (method == "tools/call" && Plantoir.Core.Assist.ChangesLeftPartWay.Current.ToMeta() is { } stillLeft)
        {
            var meta = parameters["_meta"] as JsonObject ?? new JsonObject();
            meta[Plantoir.Core.Assist.ChangesLeftPartWay.MetaKey] = stillLeft;
            parameters["_meta"] = meta;
        }
        if (method == "tools/call" && !_frontPagesPutRight.IsEmpty)
        {
            var putRight = new JsonArray();
            while (_frontPagesPutRight.TryDequeue(out JsonNode? page)) putRight.Add(page);
            var meta = parameters["_meta"] as JsonObject ?? new JsonObject();
            meta[Plantoir.Core.Assist.AssistWorkspace.FrontPagesPutRightMetaKey] = putRight;
            parameters["_meta"] = meta;
        }
        if (method == "tools/call" && MenuOfTheNextCalls is { } menu)
        {
            var meta = parameters["_meta"] as JsonObject ?? new JsonObject();
            meta[Plantoir.Core.Assist.AssistWorkspace.MenuMetaKey] = menu;
            if (CourseOfTheNextCalls is { } course)
                meta[Plantoir.Core.Assist.AssistWorkspace.CourseMetaKey] = course;
            if (TheNextCallsTryAgain is { } again)
                meta[Plantoir.Core.Assist.AssistWorkspace.TryingAgainMetaKey] = again;
            if (TheNextCallsHideWhatWasUnticked)
                meta[Plantoir.Core.Assist.AssistWorkspace.UntickedAtDeployMetaKey] = "yes";
            parameters["_meta"] = meta;
        }

        var request = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
            ["params"] = parameters,
        };
        await _to.WriteLineAsync(request.ToJsonString());
        await _to.FlushAsync();

        // Notifications arrive on the same stream. Progress for THIS request
        // is passed along; everything else is skipped until the answer turns up.
        while (true)
        {
            string? line = await _from.ReadLineAsync(cancellation);
            if (line is null) throw new IOException("The Plantoir tools stopped responding.");
            if (line.Trim().Length == 0) continue;

            JsonNode? message;
            try { message = JsonNode.Parse(line); } catch { continue; }

            if (onProgress is not null &&
                message?["method"]?.GetValue<string>() == "notifications/progress" &&
                message["params"]?["progressToken"] is JsonValue token &&
                token.TryGetValue(out int tokenId) && tokenId == id &&
                message["params"]?["message"]?.GetValue<string>() is { Length: > 0 } note)
            {
                onProgress(note);
                continue;
            }

            if (message?["id"]?.GetValue<int>() != id) continue;

            if (message["error"] is { } failure)
                throw new IOException(failure["message"]?.GetValue<string>() ?? "The tool failed.");
            return message["result"];
        }
    }

    private async Task Notify(string method)
    {
        var message = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = method,
            ["params"] = new JsonObject(),
        };
        await _to.WriteLineAsync(message.ToJsonString());
        await _to.FlushAsync();
    }

    /// <summary>Closing stdin is how an MCP server is asked to stop.</summary>
    public async ValueTask DisposeAsync()
    {
        try { _to.Close(); } catch { }
        try
        {
            if (!_server.WaitForExit(3000)) _server.Kill(entireProcessTree: true);
        }
        catch { }
        // Forgotten only once it is gone: a server still alive would hold a
        // lease the app then read as an outside session's.
        try { if (_server.HasExited || _server.WaitForExit(2000)) _registered.Dispose(); } catch { }
        try { _server.Dispose(); } catch { }
        await Task.CompletedTask;
    }
}
