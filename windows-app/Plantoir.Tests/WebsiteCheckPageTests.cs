using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The website check's own hidden browser on real pages (#1233): every saved
/// page of <c>browser-checks/fixtures/website-check-pages.json</c>, healthy and
/// broken, says here what the mac's <c>WebsiteCheckPageTests</c> hears it say.
/// <see cref="GuardProbe"/> runs the app's <c>WebsiteCheckBrowser.cs</c> on the
/// real WebView2 runtime, in no window. Each page is served from this PC;
/// YouTube and Vimeo are a stand-in, so nothing goes to the internet.
/// </summary>
[Collection(DeployedFolderTimings.Name)]
public sealed class WebsiteCheckPageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-website-pages-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly List<DeployedFolderServer> _servers = new();

    public void Dispose()
    {
        foreach (var server in _servers) server.Dispose();
        try { Directory.Delete(_root, true); } catch { }
    }

    private static JsonArray Cases => JsonNode.Parse(File.ReadAllText(
        Path.Combine(ContractLoader.RepositoryRoot, "browser-checks", "fixtures", "website-check-pages.json")))!["cases"]!.AsArray();

    private Uri Serve(string folder)
    {
        var candidates = Enumerable.Range(0, 10).Select(_ => Random.Shared.Next(49_500, 64_000)).ToList();
        var server = DeployedFolderServer.Start(folder, candidates).Server!;
        _servers.Add(server);
        return new Uri($"http://127.0.0.1:{server.Port}/");
    }

    /// <summary>Runs the hidden browser over <paramref name="pages"/> and gives what each said, by name.</summary>
    private Dictionary<string, JsonObject> Checked(IEnumerable<object> pages) =>
        Printed(pages).Where(line => line.StartsWith("PAGE ", StringComparison.Ordinal))
            .Select(line => JsonNode.Parse(line["PAGE ".Length..])!.AsObject()).ToDictionary(page => page["name"]!.ToString());

    /// <summary>Every line the hidden browser's run over <paramref name="pages"/> printed.</summary>
    /// <param name="opensOnly">The browser is only started and closed, as Plantoir's next preview starts it.</param>
    private IReadOnlyList<string> Printed(IEnumerable<object> pages, bool opensOnly = false)
    {
        Directory.CreateDirectory(_root);
        string list = Path.Combine(_root, "list.json");
        File.WriteAllText(list, JsonSerializer.Serialize(new
        {
            udf = Path.Combine(_root, "browser"),
            scripts = Path.Combine(ContractLoader.RepositoryRoot, "website-check"),
            pages,
            opensOnly,
        }));
        return GuardProbe.RunWith(new[] { "--website-check", list });
    }

    /// <summary>Waits until the browser that a run started has ended, a little after the run itself: what starts next then starts a browser of its own.</summary>
    private static void WaitForItsBrowserToEnd(IReadOnlyList<string> printed)
    {
        const string said = "BROWSER-PROCESS ";
        string saying = Assert.Single(printed, line => line.StartsWith(said, StringComparison.Ordinal));
        try
        {
            using var browser = System.Diagnostics.Process.GetProcessById(int.Parse(saying[said.Length..], System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(browser.WaitForExit(30_000), "the browser did not end");
        }
        catch (ArgumentException) { }   // it has ended already
    }

    private static string Described(JsonNode item, string outcome) =>
        $"{item["kind"]} {item["number"]} {outcome} {item["language"]} {item["line"] ?? 0} {item["text"]} {item["host"]}";

    /// <summary>Writes and serves the saved page <paramref name="one"/>, and gives the probe's own words for it.</summary>
    private object Served(JsonNode one, int index)
    {
        string folder = Path.Combine(_root, "page" + index);
        WebsiteCheckCourse.Write(Path.Combine(folder, "index.html"),
            "<!doctype html><html><head><meta charset=\"utf-8\"><script src=\"./postscript.js\"></script></head>"
            + $"<body><article>{one["body"]}</article></body></html>");
        WebsiteCheckCourse.Write(Path.Combine(folder, "postscript.js"), "");
        foreach (var (path, text) in one["files"]!.AsObject()) WebsiteCheckCourse.Write(Path.Combine(folder, path), text!.ToString());
        foreach (var (path, text) in one["filesBase64"]!.AsObject())
        {
            WebsiteCheckCourse.Write(Path.Combine(folder, path), "");
            File.WriteAllBytes(Path.Combine(folder, path), Convert.FromBase64String(text!.ToString()));
        }
        return new
        {
            name = one["name"]!.ToString(),
            address = Serve(folder).AbsoluteUri,
            seconds = one["runsOutOfTime"]?.GetValue<bool>() == true ? 3 : 20,
            secondsBeforeAskingForFiles = 0.2,
            videoHostAnswers = one["videoHostAnswers"]?.GetValue<int>(),
        };
    }

    [Fact]
    public void EverySavedPageIsJudgedAsItIs()
    {
        var cases = Cases;
        var said = Checked(cases.Select((one, index) => Served(one!, index)).ToList());
        var wrong = new List<string>();
        foreach (var one in cases.Select(one => one!))
        {
            string name = one["name"]!.ToString();
            var result = said[name];
            var expected = one["expect"]!.AsArray().Select(item => Described(item!, item!["outcome"]!.ToString())).Order(StringComparer.Ordinal).ToList();
            var found = result["items"]!.AsArray().Select(item => Described(item!, WebsiteCheckRules.OutcomeOf(item!["state"]!.ToString()).ToString().ToLowerInvariant()))
                .Order(StringComparer.Ordinal).ToList();
            if (!expected.SequenceEqual(found) || !result["reached"]!.GetValue<bool>()
                || one["couldNotBeChecked"] is { } couldNot && couldNot.GetValue<bool>() != result["couldNotBeChecked"]!.GetValue<bool>())
                wrong.Add($"{name}\n  expected: {string.Join("; ", expected)}\n  it said: {result.ToJsonString()}");
        }
        Assert.True(cases.Count >= 25, $"only {cases.Count} saved pages");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>
    /// The judgements are made in the page's own frame. One saved page of its
    /// own: were they made nowhere, every page above would run to its limit,
    /// and all of them together take longer than a proof run waits for a test.
    /// </summary>
    [Fact]
    public void TheJudgementsAreMadeInThePageItself()
    {
        const string name = "a diagram drawn";
        var one = Cases.Single(saved => saved!["name"]!.ToString() == name)!;
        var item = Assert.Single(Checked(new[] { Served(one, 0) })[name]["items"]!.AsArray());
        Assert.Equal("diagram", item!["kind"]!.ToString());
        Assert.Equal(WebsiteCheckOutcome.Ok, WebsiteCheckRules.OutcomeOf(item["state"]!.ToString()));
    }

    /// <summary>Cancel holds while the browser itself is being made, too: the check waits for it no longer, and opens no page.</summary>
    [Fact]
    public void ACheckCancelledWhileItsBrowserIsMadeOpensNoPage()
    {
        var printed = Printed(new object[]
        {
            new { name = "cancelled", address = "http://127.0.0.1:9/", seconds = 20, secondsBeforeAskingForFiles = 0.2, stopped = true },
        });
        Assert.Contains("STOPPED cancelled", printed);
        Assert.DoesNotContain(printed, line => line.StartsWith("PAGE ", StringComparison.Ordinal));
    }

    /// <summary>
    /// A check deletes the browser profile it made. WebView2 removes the folder as
    /// its own process ends; what is still open then (on a real PC, a database or
    /// two of the browser's own) it removes "at all future browser process starts
    /// until successful"
    /// (https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2profile.delete).
    /// So the browser is started again, three times at the most. One that no
    /// check deleted stays through every start.
    /// It puts a word of its own before the profile's name (WV2Profile_).
    /// </summary>
    [Fact]
    public void ACheckLeavesNoProfileOnTheDisk()
    {
        const string name = "a diagram drawn";
        var printed = Printed(new[] { Served(Cases.Single(saved => saved!["name"]!.ToString() == name)!, 0) });
        Assert.Single(printed, line => line.StartsWith("PAGE ", StringComparison.Ordinal));
        WaitForItsBrowserToEnd(printed);
        string browser = Path.Combine(_root, "browser");
        Assert.NotEmpty(Directory.GetDirectories(browser));
        var left = new List<string>();
        bool AreGone() => SpinWait.SpinUntil(() =>
        {
            try { left = Directory.GetDirectories(browser, "*" + WebsiteCheckProfiles.Beginning + "*", SearchOption.AllDirectories).ToList(); }
            catch (IOException) { return false; }   // a folder went while the list was read
            catch (UnauthorizedAccessException) { return false; }   // one is being removed now
            return left.Count == 0;
        }, TimeSpan.FromSeconds(5));
        bool isGone = AreGone();
        for (int start = 0; start < 3 && !isGone; start++)
        {
            WaitForItsBrowserToEnd(Printed(Array.Empty<object>(), opensOnly: true));
            isGone = AreGone();
        }
        Assert.True(isGone, "left on the disk: " + string.Join(", ", left));
    }

    /// <summary>
    /// The first check after Plantoir is opened again begins its names again, and
    /// the profile of that name may not have gone yet: its pages are opened all the same.
    /// </summary>
    [Fact]
    public void TheNextOpeningsFirstCheckOpensItsPages()
    {
        const string name = "a diagram drawn";
        var page = Served(Cases.Single(saved => saved!["name"]!.ToString() == name)!, 0);
        for (int opening = 0; opening < 3; opening++)
        {
            var printed = Printed(new[] { page });
            Assert.Single(printed, line => line.StartsWith("PAGE ", StringComparison.Ordinal));
            WaitForItsBrowserToEnd(printed);
        }
    }

    /// <summary>A page the website answers with an error is unknown, never broken; an address nothing answers was not reached.</summary>
    [Fact]
    public void APageThatIsNotThereCouldNotBeChecked()
    {
        string folder = Path.Combine(_root, "empty");
        Directory.CreateDirectory(folder);
        var gone = DeployedFolderServer.Start(folder, Enumerable.Range(0, 10).Select(_ => Random.Shared.Next(49_500, 64_000)).ToList()).Server!;
        int nobody = gone.Port;
        gone.Dispose();
        var said = Checked(new object[]
        {
            new { name = "missing", address = Serve(folder).AbsoluteUri, seconds = 20, secondsBeforeAskingForFiles = 0.2 },
            new { name = "nobody", address = $"http://127.0.0.1:{nobody}/", seconds = 20, secondsBeforeAskingForFiles = 0.2 },
        });
        Assert.True(said["missing"]["reached"]!.GetValue<bool>());
        Assert.False(said["nobody"]["reached"]!.GetValue<bool>());
        foreach (var page in said.Values)
        {
            Assert.True(page["couldNotBeChecked"]!.GetValue<bool>());
            Assert.Empty(page["items"]!.AsArray());
        }
    }
}
