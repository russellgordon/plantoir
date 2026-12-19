using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D4c1 (the mac's <c>UndoFirstDeployStandInTests</c>, the Undo half):
/// Edit ▸ Undo of a section's first deploy stands the one page in. No test
/// reaches a real host or runs a real deploy: the host is
/// <see cref="FakeWebsiteHost"/>, and the launcher test runs a stub.
/// </summary>
public sealed class UndoFirstDeployStandInTests : IDisposable
{
    private const string Netlify = "website:TST1O/section1/netlify";
    private const string Cloudflare = "website:TST1O/section1/cloudflare_pages";

    private readonly UndoScribe _scribe = new();
    private readonly FakeWebsiteHost _host = new() { StandInVersion = "one-page" };
    private readonly string _builds = Path.Combine(Path.GetTempPath(), "plantoir-d4c1-" + Guid.NewGuid().ToString("N"), "Mr O'Brien's café builds");

    public void Dispose()
    {
        _scribe.Dispose();
        string top = Path.GetDirectoryName(_builds)!;
        if (Directory.Exists(top)) Directory.Delete(top, recursive: true);
    }

    // ---- The step and the move ------------------------------------------------------

    private static JsonObject Version(string key, string site, string version) => new() { [key] = site, ["version"] = version };

    private static JsonObject FirstDeploy(string target, string key, string site, string after) => new()
    {
        ["kind"] = "external", ["target"] = target, ["before"] = null, ["after"] = Version(key, site, after),
    };

    private void Deployed(params JsonObject[] websiteOps)
    {
        // The working folder is there, as a deploy's always is.
        _scribe.WritePage("A", "courses/TST1O/Section 1/Classes/first.md", "---\ntitle: first\n---\nnew\n"u8.ToArray());
        var ops = new JsonArray();
        foreach (JsonObject op in websiteOps) ops.Add(op);
        _scribe.Append(_scribe.BeginLine(1, ops, "A"));
        _scribe.Event(1, "applied");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
        _host.Show("cloudflare_pages", "p-1", new UndoWebsiteLive.Version("cf-new"));
    }

    private UndoJournal AnotherProcessesList() =>
        new(_scribe.JournalFolder, _scribe.Clock, process => true, step => true, memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    private bool TheLockIsFree()
    {
        try
        {
            AnotherProcessesList().WithLock(_ => { }, wait: TimeSpan.Zero);
            return true;
        }
        catch (UndoJournalException error) when (error.Failure == UndoJournalFailure.LockBusy)
        {
            return false;
        }
    }

    /// <summary>As the Edit menu's move: read ahead (standing in when undoing) before the lock, then the door.</summary>
    private async Task<UndoOutcome> Undo()
    {
        var places = new UndoMovePlaces(_scribe.Places, _host, folder => _builds);
        await places.ReadAheadAsync(_scribe.Fold().Steps[1].Step, standingIn: true);
        return new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: places).Undo();
    }

    private bool StepIsOnTheList() => _scribe.Fold().Steps.TryGetValue(1, out UndoFoldedStep? step) && step.IsOnTheList;

    private bool NoPageIsLeft() => !Directory.Exists(_builds) || Directory.GetFileSystemEntries(_builds).Length == 0;

    // ---- The page ---------------------------------------------------------------------

    [Fact]
    public void TheOnePageHoldsTheRuledSentenceAtEveryAddress()
    {
        UndoOnePage page = UndoOnePage.For(Netlify, _scribe.FullPath("A", "."), folder => _builds)!;
        Assert.True(page.Make());
        Assert.StartsWith(".one-page-TST1O-section1-", Path.GetFileName(page.Folder), StringComparison.Ordinal);
        Assert.Equal(["404.html", "index.html"], Directory.GetFiles(page.Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        foreach (string name in new[] { "index.html", "404.html" })
        {
            string html = File.ReadAllText(Path.Combine(page.Folder, name));
            Assert.Contains("<title>This class website is not available right now.</title>", html, StringComparison.Ordinal);
            Assert.Contains("<p>This class website is not available right now.</p>", html, StringComparison.Ordinal);
        }
        page.Remove();
        Assert.False(Directory.Exists(page.Folder));
    }

    // ---- Netlify: a draft before the lock, made live inside it ------------------------

    [Fact]
    public async Task NetlifyFirstDeployUndoStandsTheOnePageIn()
    {
        Deployed(FirstDeploy(Netlify, "site", "s-1", "d-new"));
        UndoOutcome outcome = await Undo();
        Assert.Equal(UndoOutcomeKind.Undone, outcome.Kind);
        Assert.Equal(new UndoWebsiteLive.Version("one-page"), _host.Shown("netlify", "s-1"));
        Assert.Equal(["makeLive netlify s-1 one-page"], _host.RollBacks());
        Assert.Single(_host.PagesUploaded);
        Assert.Equal(2, _host.PagesUploaded[0].Count);
        Assert.True(NoPageIsLeft());
    }

    [Fact]
    public async Task TheDraftIsUploadedBeforeTheLock()
    {
        Deployed(FirstDeploy(Netlify, "site", "s-1", "d-new"));
        _scribe.Journal.WithLock(_ => Assert.False(TheLockIsFree()));
        _host.LockIsFree = TheLockIsFree;
        var inFlightAtTheUpload = new List<bool>();
        _host.AtEveryStandIn = () => inFlightAtTheUpload.Add(_scribe.Fold().Steps[1].IsInFlight);
        Assert.Equal(UndoOutcomeKind.Undone, (await Undo()).Kind);
        Assert.Contains("standIn netlify s-1", _host.Calls());
        Assert.Equal(0, _host.StandInsWhileTheLockWasHeld);
        Assert.Equal([false], inFlightAtTheUpload);
    }

    // ---- Cloudflare: uploaded inside the swap, after the legs before it ---------------

    [Fact]
    public async Task CloudflareFirstDeployUndoUploadsInTheSwap()
    {
        JsonObject netlifyLeg = new()
        {
            ["kind"] = "external", ["target"] = Netlify, ["before"] = Version("site", "s-1", "d-old"), ["after"] = Version("site", "s-1", "d-new"),
        };
        Deployed(netlifyLeg, FirstDeploy(Cloudflare, "project", "p-1", "cf-new"));
        // Inside the swap: the step is already in flight (its undoing line
        // written) when the page is uploaded; Windows' swap runs under the
        // step's lease with the list's lock let go, as every swap does.
        var inFlightAtTheUpload = new List<bool>();
        _host.AtEveryStandIn = () => inFlightAtTheUpload.Add(_scribe.Fold().Steps[1].IsInFlight);
        Assert.Equal(UndoOutcomeKind.Undone, (await Undo()).Kind);
        Assert.Equal(new UndoWebsiteLive.Version("one-page"), _host.Shown("cloudflare_pages", "p-1"));
        Assert.Equal([true], inFlightAtTheUpload);
        List<string> calls = _host.Calls();
        int rolled = calls.IndexOf("makeLive netlify s-1 d-old");
        int uploaded = calls.IndexOf("standIn cloudflare_pages p-1");
        Assert.True(rolled >= 0 && uploaded > rolled, string.Join(", ", calls));
        Assert.Equal(["makeLive netlify s-1 d-old"], _host.RollBacks());
        Assert.True(NoPageIsLeft());
    }

    // ---- Refused, nothing uploaded ---------------------------------------------------

    [Fact]
    public async Task AFirstDeployChangedSinceUploadsNothing()
    {
        Deployed(FirstDeploy(Netlify, "site", "s-1", "d-new"), FirstDeploy(Cloudflare, "project", "p-1", "cf-new"));
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-later"));
        _host.Show("cloudflare_pages", "p-1", new UndoWebsiteLive.Version("cf-later"));
        UndoOutcome outcome = await Undo();
        Assert.Equal(UndoRefusalKind.ChangedSince, outcome.Refusal?.Kind);
        Assert.Empty(_host.PagesUploaded);
        Assert.Empty(_host.RollBacks());
        Assert.True(NoPageIsLeft());
    }

    [Fact]
    public async Task ALauncherThatMadeNothingIsTheHostAlertAndKeepsTheList()
    {
        _host.StandInVersion = null;
        Deployed(FirstDeploy(Cloudflare, "project", "p-1", "cf-new"));
        UndoOutcome outcome = await Undo();
        Assert.False(outcome.ClearedTheList);
        Assert.True(StepIsOnTheList());
        (string Title, string Message) words = UndoDeployStep.AlertWords(UndoDeployAlert.HostDidNotAnswer, redo: false, Cloudflare)!.Value;
        EditUndoSaid? said = EditUndoWording.WhatToSay(outcome, true,
            new UndoMenuJudged { Backward = true, IsEnabled = true, Name = "Deploy", Seq = 1, Course = "TST1O", Section = 1 });
        Assert.Equal(new EditUndoSaid(words.Title, words.Message), said);
        Assert.Equal(new UndoWebsiteLive.Version("cf-new"), _host.Shown("cloudflare_pages", "p-1"));
        Assert.True(NoPageIsLeft());
    }

    [Fact]
    public void AFinishedUndoOfAFirstDeployIsNotSettledAgain()
    {
        // D3b's settling reads only steps cut off in flight: a stood-in site
        // of a finished Undo is never read by it as a deploy made since.
        Deployed(FirstDeploy(Netlify, "site", "s-1", "d-new"));
        _scribe.Event(1, "undoing");
        _scribe.Event(1, "undone");
        Assert.Empty(UndoWebsiteRecovery.CutOffWebsiteSteps(_scribe.Journal));
    }

    // ---- The real host's launcher -------------------------------------------------

    [Fact]
    public void TheLaunchersRefusalIsTakenWithoutAPath()
    {
        var refused = new List<string>();
        var launcher = new UndoOnePageLauncher("unused", [], (destination, refusal) => refused.Add(destination + ": " + refusal));
        string? made = launcher.Answer("Deploying...\r\n❌ No page to upload at C:\\Users\\Teacher\\AppData\\Local\\Plantoir\\builds\\x\\.one-page-TST1O-section1-1. Nothing was uploaded.\r\n",
                                       1, "netlify", "s-1");
        Assert.Null(made);
        Assert.Equal(["netlify: No page to upload."], refused);
        refused.Clear();
        Assert.Null(launcher.Answer("--one-page goes to a website: give it with --target netlify or --target cloudflare. Nothing was uploaded.\n", 1, "cloudflare_pages", "p-1"));
        Assert.Equal(["cloudflare_pages: --one-page goes to a website: give it with --target netlify or --target cloudflare. Nothing was uploaded."], refused);
        refused.Clear();
        string line = UndoDeployRecord.MarkerPrefix + " {\"destination\":\"netlify\",\"site\":\"s-1\",\"after\":\"draft-9\",\"before\":null}";
        Assert.Equal("draft-9", launcher.Answer("ok\n" + line + "\n", 0, "netlify", "s-1"));
        Assert.Empty(refused);
    }

    [Fact]
    public void TheFolderIsHandedOnWithNoTrailingSeparator()
    {
        UndoOnePage page = UndoOnePage.For(Cloudflare, _scribe.FullPath("A", "."), folder => _builds + Path.DirectorySeparatorChar)!;
        List<string> arguments = UndoOnePageLauncher.LauncherArguments(page, "cloudflare_pages", "acct-1");
        Assert.Equal(["TST1O", "1", "--non-interactive", "--target", "cloudflare", "--account", "acct-1", "--one-page"], arguments.Take(8).ToArray());
        Assert.False(arguments[^1].EndsWith('\\') || arguments[^1].EndsWith('/'));
        Assert.Contains("Mr O'Brien's café builds", arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheRealHostWaitsForTheWholeUploadBeforeThePageGoes()
    {
        if (!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(_builds);
        string marker = Path.Combine(Path.GetDirectoryName(_builds)!, "child-saw-the-page.txt");
        string stub = Path.Combine(Path.GetDirectoryName(_builds)!, "stub-launcher.cmd");
        // The stub starts a child of its own that outlives it: the child looks
        // for the page only after the stub has exited, and writes what it saw.
        File.WriteAllText(stub, string.Join("\r\n",
            "@echo off",
            "set \"ONEPAGE=%~7\"",
            "set \"MARKER=" + marker + "\"",
            "start \"\" /b powershell -NoProfile -NonInteractive -Command \"$stub = (Get-CimInstance Win32_Process -Filter ('ProcessId=' + $PID)).ParentProcessId; Wait-Process -Id $stub -ErrorAction SilentlyContinue; if (Test-Path -LiteralPath (Join-Path $env:ONEPAGE 'index.html')) { Set-Content -LiteralPath $env:MARKER -Value 'held' } else { Set-Content -LiteralPath $env:MARKER -Value 'gone' }\"",
            "echo " + UndoDeployRecord.MarkerPrefix + " {\"destination\":\"netlify\",\"site\":\"s-1\",\"after\":\"draft-1\",\"before\":null}",
            "exit /b 0",
            ""));
        var host = new UndoWebsiteHostOverHttps(() => "", new UndoWebsiteSecrets(target => null),
                                                launcher: new UndoOnePageLauncher("cmd.exe", ["/d", "/c", stub], (destination, refusal) => { }));
        UndoOnePage page = UndoOnePage.For(Netlify, _scribe.FullPath("A", "."), folder => _builds)!;
        Assert.True(page.Make());
        string? made;
        try
        {
            made = host.StandIn("netlify", "s-1", page);
            Assert.True(File.Exists(marker), "the host returned before the stub's child had ended");
        }
        finally
        {
            page.Remove();
        }
        Assert.Equal("draft-1", made);
        Assert.Equal("held", File.ReadAllText(marker).Trim());
    }

    // ---- #1071 D4c2: the one page is recorded, and Redo judges by it ---------------

    /// <summary>As the Edit menu's Redo: read ahead (nothing stood in) before the lock, then the door.</summary>
    private async Task<UndoOutcome> Redo()
    {
        var places = new UndoMovePlaces(_scribe.Places, _host, folder => _builds);
        await places.ReadAheadAsync(_scribe.Fold().Steps[1].Step, standingIn: false);
        return new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: places).Redo();
    }

    /// <summary>Each line on the list, as written, in order.</summary>
    private List<JsonObject> LinesWritten()
    {
        var lines = new List<JsonObject>();
        foreach (string text in File.ReadAllLines(_scribe.SegmentPath))
        {
            if (text.Length > 0) lines.Add(JsonNode.Parse(text)!.AsObject());
        }
        return lines;
    }

    private static string? StoodInOf(JsonObject line) => line["stoodIn"]?.ToJsonString();

    [Fact]
    public async Task NetlifyFirstDeployUndoThenRedoBringsTheSiteBack()
    {
        Deployed(FirstDeploy(Netlify, "site", "s-1", "d-new"));
        Assert.Equal(UndoOutcomeKind.Undone, (await Undo()).Kind);
        string named = new JsonObject { [Netlify] = Version("site", "s-1", "one-page") }.ToJsonString();
        List<JsonObject> lines = LinesWritten();
        JsonObject undoing = lines.Single(line => (string?)line["event"] == "undoing");
        JsonObject undone = lines.Single(line => (string?)line["event"] == "undone");
        Assert.Equal(named, StoodInOf(undoing));
        Assert.Equal(named, StoodInOf(undone));
        Assert.Equal(named, JsonSerializerOf(_scribe.Fold().Steps[1].StoodIn));

        // The menu's asking and the move agree: Redo Deploy is offered, and moves.
        Assert.Null(await UndoRedoChangedSince.ReasonFromTheHostAsync(_scribe.Fold().Steps[1], _host));
        Assert.Equal(UndoOutcomeKind.Redone, (await Redo()).Kind);
        Assert.Equal(new UndoWebsiteLive.Version("d-new"), _host.Shown("netlify", "s-1"));
    }

    [Fact]
    public async Task RedoIsGreyedWhenTheWebsiteIsNeitherTheDeployNorTheOnePage()
    {
        Deployed(FirstDeploy(Netlify, "site", "s-1", "d-new"));
        Assert.Equal(UndoOutcomeKind.Undone, (await Undo()).Kind);
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-teacher"));
        Assert.NotNull(await UndoRedoChangedSince.ReasonFromTheHostAsync(_scribe.Fold().Steps[1], _host));
        Assert.Equal(UndoOutcomeKind.Refused, (await Redo()).Kind);
    }

    [Fact]
    public async Task CloudflareFirstDeployNamesItAtTheUpload()
    {
        Deployed(FirstDeploy(Cloudflare, "project", "p-1", "cf-new"));
        Assert.Equal(UndoOutcomeKind.Undone, (await Undo()).Kind);
        string named = new JsonObject { [Cloudflare] = Version("project", "p-1", "one-page") }.ToJsonString();
        List<JsonObject> undoings = LinesWritten().Where(line => (string?)line["event"] == "undoing").ToList();
        Assert.Equal(2, undoings.Count);
        Assert.Null(StoodInOf(undoings[0]));
        Assert.Equal(named, StoodInOf(undoings[1]));
        Assert.Equal(named, StoodInOf(LinesWritten().Single(line => (string?)line["event"] == "undone")));
        Assert.Equal(UndoStepState.Undone, _scribe.Fold().Steps[1].State);
        Assert.Equal(UndoOutcomeKind.Redone, (await Redo()).Kind);
        Assert.Equal(new UndoWebsiteLive.Version("cf-new"), _host.Shown("cloudflare_pages", "p-1"));
    }

    [Fact]
    public void TheStoodInCasesFoldAsTheContractSays()
    {
        JsonElement cases = UndoContract.Undo.GetProperty("stoodInCases");
        Assert.Equal(4, cases.GetArrayLength());
        foreach (JsonElement row in cases.EnumerateArray())
        {
            string name = row.GetProperty("name").GetString()!;
            using var scribe = new UndoScribe();
            foreach (JsonElement line in row.GetProperty("lines").EnumerateArray()) scribe.AppendRaw(line.GetRawText());
            UndoFoldedStep step = scribe.Fold().Steps[1];
            Assert.True(Enum.Parse<UndoStepState>(row.GetProperty("phase").GetString()!, ignoreCase: true) == step.State, "phase: " + name);
            Assert.True(JsonNode.Parse(row.GetProperty("stoodIn").GetRawText())!.ToJsonString() == JsonSerializerOf(step.StoodIn), "stoodIn: " + name);
        }
    }

    [Fact]
    public void AReaderPassesOverStoodIn()
    {
        // stoodIn on a line that does not carry it (applied), and an undoing
        // without it, as every line before #1071 D4d: read, and folded as ever.
        UndoLine applied = UndoFormat.Parse("{\"v\":1,\"seq\":1,\"event\":\"applied\",\"stoodIn\":{\"website:A/section1/netlify\":{\"site\":\"s\",\"version\":\"v\"}}}");
        Assert.True(applied.Readable);
        Assert.Null(applied.StoodIn);
        UndoLine undoing = UndoFormat.Parse("{\"v\":1,\"seq\":1,\"event\":\"undoing\"}");
        Assert.True(undoing.Readable);
        Assert.Null(undoing.StoodIn);
        UndoLine named = UndoFormat.Parse("{\"v\":1,\"seq\":1,\"event\":\"undone\",\"stoodIn\":{\"website:A/section1/netlify\":{\"site\":\"s\",\"version\":\"v\"}}}");
        Assert.True(named.Readable);
        Assert.Equal("{\"site\":\"s\",\"version\":\"v\"}", named.StoodIn!["website:A/section1/netlify"].Spelled());
    }

    private static string JsonSerializerOf(IReadOnlyDictionary<string, UndoJson> stoodIn)
    {
        var json = new JsonObject();
        foreach ((string target, UndoJson version) in stoodIn) json[target] = JsonNode.Parse(version.Spelled()!);
        return json.ToJsonString();
    }

    [Fact]
    public void TheLaunchersJobEndsItsTreeWhenPlantoirQuits()
    {
        using var tree = new UndoProcessTree();
        Assert.True(tree.KillsOnClose);
    }

    [Fact]
    public void APageFolderOutsideTheBuildsFolderIsNeverMadeOrRemoved()
    {
        Assert.Null(UndoOnePage.For("website:..\\..\\elsewhere/section1/netlify", _scribe.FullPath("A", "."), folder => _builds));
        UndoOnePage page = UndoOnePage.For(Netlify, _scribe.FullPath("A", "."), folder => _builds)!;
        Assert.True(page.LiesInsideTheBuildsFolder());
    }

    [Fact]
    public void TheFoldKeepsTheNewestOnePagePerTarget()
    {
        Deployed(FirstDeploy(Cloudflare, "project", "p-1", "cf-new"));
        _scribe.Event(1, "undoing", new JsonObject { ["stoodIn"] = new JsonObject { [Cloudflare] = Version("project", "p-1", "older") } });
        _scribe.Event(1, "undone", new JsonObject { ["stoodIn"] = new JsonObject { [Cloudflare] = Version("project", "p-1", "newer") } });
        Assert.Equal("{\"project\":\"p-1\",\"version\":\"newer\"}", _scribe.Fold().Steps[1].StoodIn[Cloudflare].Spelled());
    }

    [Fact]
    public void TheLineForANamingNotWrittenIsTheMacs()
    {
        Assert.Equal("Undo met an error naming the one page at its upload: IOException. The undone line names it instead.",
                     UndoDoor.NamingAtTheUploadFailedWords("IOException"));
    }
}
