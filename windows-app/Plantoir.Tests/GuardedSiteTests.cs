using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The Planning tab's guarded web view on the REAL WebView2 runtime (790 plan
/// review M1): <c>Plantoir.GuardProbe</c> compiles the app's own
/// <c>GuardedSite.cs</c> and drives it on a Form that is never shown, with a
/// plan folder made here, and these facts read what it printed. It FAILS,
/// never skips, when the probe cannot run: a guard nobody measures is the
/// thing this exists to prevent (a lost line in <c>GuardedSite.Attach</c> stays
/// green otherwise). #811's Coverage tab reuses <see cref="GuardProbe"/> with
/// its own root and host.
/// </summary>
/// <remarks>
/// "The internet" is a <see cref="TcpListener"/> on 127.0.0.1 that counts the
/// connections it accepts. Two runs: the local pages' own environment (its dead
/// proxy, <c>LocalPagesEnvironment.BrowserArguments</c>), which must accept
/// NONE; and the same pages with no proxy, which must accept SOME, so the first
/// run's zero is shown to be the proxy's doing (the plan review measured a
/// preconnect and a meta refresh opening sockets no event sees).
/// </remarks>
public sealed class GuardedSiteTests : IClassFixture<GuardedSiteTests.Runs>
{
    private readonly Runs _runs;

    public GuardedSiteTests(Runs runs) => _runs = runs;

    [Fact]
    public void ThePageLoadsWithItsOwnStylesheetFontAndPictureServed()
    {
        var page = _runs.Proxied.Step("show=" + _runs.Plan.UnitPage);
        Assert.Contains(page, line => line.StartsWith("DONE True 200"));
        Assert.Contains(page, line => line == "REQ served " + _runs.Plan.Address("assets/plan.css"));
        Assert.Contains(page, line => line == "REQ served " + _runs.Plan.Address("assets/fonts/p.woff2"));
        Assert.Contains(page, line => line == "REQ served " + _runs.Plan.Address("unit-1/pic.png") + "?beside");
        // A folder link that stays inside the plan is followed and served.
        Assert.Contains(page, line => line == "REQ served " + _runs.Plan.Address("unit-1/shared/plan.css") + "?through-junction");
        // A frame of the plan, and its own picture.
        Assert.Contains(page, line => line == "REQ served " + _runs.Plan.Address("unit-1/frame.html"));
        Assert.Contains(page, line => line == "REQ served " + _runs.Plan.Address("unit-1/pic.png") + "?frame");
    }

    [Fact]
    public void ScriptsDoNotRun()
    {
        // An inline script, an onload attribute, a srcdoc frame's script and an
        // SVG script each try to change the title; a javascript: link is there
        // to be found. The title is the page's own.
        // Measured twice: with the page policy (which forbids script too) and
        // with no policy at all, where only IsScriptEnabled stands between the
        // page and its scripts.
        Assert.Contains("TITLE plan", _runs.Proxied.Step("title"));
        Assert.Contains("TITLE plan", _runs.HandlerAlone.Step("title"));
    }

    [Fact]
    public void NothingOutsideThePlanningFolderIsRead()
    {
        var page = _runs.Proxied.Step("show=" + _runs.Plan.UnitPage);
        foreach (string outside in new[] { "../../../course_config.json?up", "../../../picture.png?three-up", "shortcut/picture.png?junction-out" })
        {
            string address = new Uri(new Uri(_runs.Plan.Address("unit-1/index.html")), outside).AbsoluteUri;
            Assert.DoesNotContain(page, line => line == "REQ served " + address);
            Assert.Contains(page, line => line == "REQ refused " + address);
        }
        Assert.DoesNotContain(_runs.Proxied.All, line => line.StartsWith("REQ served") && line.Contains("course_config.json"));
    }

    [Fact]
    public void NoRequestToAnotherHostIsEverServed()
    {
        foreach (var run in new[] { _runs.Proxied, _runs.HandlerAlone })
            Assert.DoesNotContain(run.All, line => line.StartsWith("REQ served") && !line.Contains(LocalSiteGuard.PlansHost));
    }

    [Fact]
    public void WithNoPagePolicyEveryKindOfRequestStillReachesTheHandlerAndIsRefused()
    {
        // The header is defence in depth: behind it the page's own policy
        // stops most outside requests before they are made. With it taken off,
        // each kind (the plan review's M2 list) arrives at the handler, which
        // refuses it, and the proxy still lets nothing out.
        var outside = _runs.HandlerAlone.All.Where(line => line.StartsWith("REQ ") && line.Contains("127.0.0.1")).ToList();
        Assert.All(outside, line => Assert.StartsWith("REQ refused ", line));
        var missing = new[] { "/img", "/srcset", "/source", "/poster", "/import.css", "/bg.png", "/frameimg", "/icon", "/prefetch", "/object", "/embed" }
            .Where(kind => !outside.Any(line => line.Contains(":" + _runs.Port + kind + " ") || line.EndsWith(":" + _runs.Port + kind)))
            .ToList();
        Assert.True(missing.Count == 0, "never reached the handler: " + string.Join(", ", missing) + "\n" + string.Join("\n", outside));
        Assert.Equal(0, _runs.HandlerAloneConnections);
    }

    /// <summary>
    /// The page policy fails closed (790b implementation review M1): every
    /// kind a plan uses today is named, so a kind it does NOT name is made by
    /// running the shipped policy with <c>img-src</c> taken out; the page's
    /// own picture, inside the plan, is then never even asked for, because
    /// <c>default-src 'none'</c> stands for the missing directive. (Measured
    /// first with a prefetch, which Chromium does not hold to a page policy:
    /// it was asked for either way.)
    /// </summary>
    [Fact]
    public void AKindThePolicyDoesNotNameIsRefused()
    {
        string picture = _runs.Plan.Address("unit-1/pic.png") + "?beside";
        Assert.Contains(_runs.Proxied.All, line => line == "REQ served " + picture);
        Assert.DoesNotContain(_runs.UnnamedKind.All, line => line.EndsWith(" " + picture));
        Assert.Contains(_runs.UnnamedKind.All, line => line.StartsWith("DONE True 200"));
        Assert.StartsWith("default-src 'none'; ", LocalSiteGuard.PlansContentSecurityPolicy);
    }

    [Fact]
    public void TheLocalPagesEnvironmentReachesNoNetworkAndAPlainOneDoes()
    {
        Assert.Equal(0, _runs.ProxiedConnections);
        Assert.True(_runs.PlainConnections > 0,
            "With no proxy the same pages should open a connection (a preconnect, a meta refresh), or this test cannot tell the proxy is doing the work.");
    }

    [Fact]
    public void ARefreshToTheWebOrOutsideTheFolderIsRefused()
    {
        var web = _runs.Proxied.Step("show=" + _runs.Plan.Folder("unit-1", "refresh.html"));
        Assert.Contains(web, line => line.StartsWith("DECIDE Refuse https://127.0.0.1:" + _runs.Port + "/refresh"));
        var up = _runs.Proxied.Step("show=" + _runs.Plan.Folder("unit-1", "refresh-up.html"));
        Assert.Contains(up, line => line.StartsWith("DECIDE Refuse") && line.Contains("course_config.json"));
        Assert.DoesNotContain(_runs.Proxied.All, line => line.StartsWith("OUTSIDE https://127.0.0.1"));
    }

    [Fact]
    public void AClickToTheWebOrToMailGoesOutsideOnceAndNeverThroughTheSystemPrompt()
    {
        Assert.Single(_runs.Proxied.All, line => line == "OUTSIDE https://example.invalid/web");
        Assert.Single(_runs.Proxied.All, line => line == "OUTSIDE mailto:teacher@example.invalid");
        Assert.DoesNotContain(_runs.Proxied.All, line => line.StartsWith("EXTERNAL") && !line.EndsWith("cancelled=True"));
    }

    [Fact]
    public void AClickOutsideThePlanIsRefusedAndThePageStays()
    {
        var click = _runs.Proxied.StepAfter("click=60,260");
        Assert.Contains(click, line => line.StartsWith("DECIDE Refuse") && line.Contains("course_config.json"));
        Assert.Contains(_runs.Proxied.StepAfter("click=60,260", 1), line => line.EndsWith("clicks.html"));
    }

    [Fact]
    public void ANewWindowLinkLoadsHereAndBackReturns()
    {
        var click = _runs.Proxied.StepAfter("click=60,360");
        Assert.Contains(click, line => line.StartsWith("NEWWINDOW") && line.Contains("unit-2/index.html"));
        Assert.Contains(click, line => line.StartsWith("DECIDE LoadHere") && line.Contains("unit-2/index.html"));
        Assert.Contains(_runs.Proxied.StepAfter("click=60,360", 1), line => line.StartsWith("SOURCE") && line.EndsWith("unit-2/index.html"));
        var back = _runs.Proxied.StepAfter("click=60,360", 2);
        Assert.Contains("CANGOBACK True", back);
        Assert.Contains(_runs.Proxied.StepAfter("click=60,360", 3), line => line.StartsWith("SOURCE") && line.EndsWith("clicks.html"));
    }

    [Fact]
    public void APdfOfThePlanIsServedAsAPdf()
    {
        var click = _runs.Proxied.StepAfter("click=60,460");
        Assert.Contains(click, line => line == "REQ served " + _runs.Plan.Address("unit-1/notes.pdf"));
        Assert.Contains(click, line => line.StartsWith("DONE True 200"));
    }

    /// <summary>
    /// A handout is a PDF behind a link that opens a new window, and it is
    /// DRAWN: serving its bytes shows nothing about that, since the browser's
    /// PDF viewer is itself a page with scripts, and scripts are off here (the
    /// review of slices 1 to 3, M1). Every page of the handout is one red
    /// rectangle, so the red in the view's own picture is the PDF. A red web
    /// page comes first: if that is not seen, no picture can be taken here and
    /// the run says nothing about the PDF.
    /// </summary>
    [Fact]
    public void AHandoutIsDrawnAndBackReturns()
    {
        string said = string.Join("\n", _runs.Handout.All);
        static int Red(IReadOnlyList<string> step) =>
            int.TryParse(Assert.Single(step, line => line.StartsWith("PIXELS "))["PIXELS ".Length..], out int count) ? count : -1;
        Assert.True(Red(_runs.Handout.StepAfter("pixels=", 0)) > 10_000, "no picture of a red page either, so this says nothing of a PDF:\n" + said);
        var click = _runs.Handout.StepAfter("click=");
        Assert.Contains(click, line => line == "REQ served " + _runs.Plan.Address("unit-1/handout.pdf"));
        Assert.True(Red(_runs.Handout.StepAfter("click=", 2)) > 10_000,
            "the PDF was served and not drawn. Look below for a REQ refused or a DECIDE Refuse of the viewer's own address:\n" + said);
        Assert.Contains(_runs.Handout.StepAfter("click=", 4), line => line.StartsWith("SOURCE") && line.EndsWith("handouts.html"));
    }

    /// <summary>
    /// A frame that names the web, or a file outside the planning folder, is
    /// refused as a navigation, before its request is ever answered: with no
    /// page policy, which would stop it first.
    /// </summary>
    [Fact]
    public void AFrameOutOfTheFolderIsRefused()
    {
        var page = _runs.HandlerAlone.Step("show=" + _runs.Plan.Folder("unit-1", "frames.html"));
        Assert.Contains(page, line => line == "DECIDE Refuse https://127.0.0.1:" + _runs.Port + "/frame-out");
        Assert.Contains(page, line => line.StartsWith("DECIDE Refuse") && line.EndsWith("course_config.json?frame-up"));
        Assert.Contains(page, line => line == "DECIDE Load " + _runs.Plan.Address("unit-1/frame.html") + "?frame-in");
        Assert.DoesNotContain(page, line => line.StartsWith("REQ served") && line.Contains("course_config.json"));
    }

    [Fact]
    public void AFileOfAnotherTypeIsNotServedAndNothingIsDownloaded()
    {
        var click = _runs.Proxied.StepAfter("click=60,560");
        Assert.Contains(click, line => line == "REQ refused " + _runs.Plan.Address("unit-1/archive.zip"));
        Assert.DoesNotContain(_runs.Proxied.All, line => line.StartsWith("DOWNLOAD") && !line.EndsWith("cancelled=True"));
    }

    [Fact]
    public void ReloadReadsTheDiskAgain()
    {
        var before = _runs.Proxied.StepAfter("copy=", -1);
        var after = _runs.Proxied.StepAfter("copy=", 2);
        Assert.Contains("STYLE rgb(10, 20, 30)", before);
        Assert.Contains("STYLE rgb(200, 0, 0)", after);
    }

    [Fact]
    public void NothingTheViewShowedIsKeptInItsDataFolder()
    {
        // InPrivate, with a profile of its own (whatAPageMayRead: "no website
        // data kept between views"): the browser writes its empty databases,
        // and not one file in the folder names the plan's host or its course,
        // in UTF-8 or UTF-16. A file that cannot be read FAILS the test, by
        // name: unread is not clean (790b implementation review L3).
        string folder = _runs.Plan.UserData("proxied");
        Assert.True(Directory.Exists(Path.Combine(folder, "EBWebView")), "the run made no user-data folder at " + folder);
        var needles = new[] { LocalSiteGuard.PlansHost, "SNC2D" }
            .SelectMany(text => new[] { System.Text.Encoding.UTF8.GetBytes(text), System.Text.Encoding.Unicode.GetBytes(text) })
            .ToList();
        var naming = new List<string>();
        var unread = new List<string>();
        // The browser lets go of its folder a moment after the probe exits; in
        // a full suite on this PC that moment was measured longer than one
        // second (its lock files still held), so files still held are asked
        // again for up to a minute, and only then reported, by name.
        var deadline = DateTime.UtcNow.AddSeconds(60);
        var toRead = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList();
        while (true)
        {
            unread.Clear();
            foreach (string file in toRead)
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(file); }
                catch (IOException) { unread.Add(file); continue; }
                catch (UnauthorizedAccessException) { unread.Add(file); continue; }
                if (needles.Any(needle => bytes.AsSpan().IndexOf(needle) >= 0)) naming.Add(file);
            }
            if (unread.Count == 0 || DateTime.UtcNow > deadline) break;
            toRead = unread.ToList();
            Thread.Sleep(1000);
        }
        Assert.True(unread.Count == 0, "could not be read, so not shown clean: " + string.Join(", ", unread));
        Assert.True(naming.Count == 0, "names the plan: " + string.Join(", ", naming));
    }

    /// <summary>
    /// The section preview (#913) and a plan in one process, whichever is made
    /// first: each environment starts, on its own folder, in a browser process
    /// of its own, and the preview's folder is named again afterwards.
    /// </summary>
    [Theory]
    [InlineData("preview-first")]
    [InlineData("local-first")]
    public void ThePreviewAndThePlansEachHaveTheirOwnBrowser(string order)
    {
        string preview = _runs.Plan.UserData(order + "-preview"), local = _runs.Plan.UserData(order + "-local");
        var lines = GuardProbe.RunWith(new[] { "--env-check", preview, local, order });
        string Said(string what) => Assert.Single(lines, line => line.StartsWith(what + " ", StringComparison.Ordinal))[(what.Length + 1)..];
        // The runtime puts its files in a folder of its own inside the one it is given.
        Assert.StartsWith(preview, Said("PREVIEW FOLDER"), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(local, Said("LOCAL FOLDER"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(preview, Said("VARIABLE"));
        Assert.NotEqual(Said("PREVIEW PID"), Said("LOCAL PID"));

        // The teacher goes to a section, the plans' browser ends, and the course is
        // chosen again: another browser from the same environment, still not the
        // preview's, though the variable names the preview's folder now.
        Assert.Equal(2, lines.Count(line => line == "LOCAL ENDED"));
        Assert.NotEqual(Said("LOCAL PID"), Said("LOCAL AGAIN PID"));
        Assert.NotEqual(Said("PREVIEW PID"), Said("LOCAL AGAIN PID"));
        // A browser that stopped by itself: Reload makes another.
        Assert.NotEqual(Said("LOCAL AGAIN PID"), Said("LOCAL AFTER A STOP PID"));
        Assert.NotEqual(Said("PREVIEW PID"), Said("LOCAL AFTER A STOP PID"));
    }

    /// <summary>
    /// What only the source can show, because a run without a crash, or without
    /// a page off this computer, sends nothing either way: #913's two settings
    /// hold for the plans too, and the app makes its environment through the
    /// options and the call the probe measures.
    /// </summary>
    [Fact]
    public void ThePlansKeepThePreviewsPrivacySettings()
    {
        static string Source(string file) =>
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");
        Assert.Contains("        IsCustomCrashReportingEnabled = true,\n", Source("LocalPagesEnvironment.Arguments.cs"));
        Assert.Contains("settings.IsReputationCheckingRequired = false;", Source("GuardedSite.cs"));
        string environment = Source("LocalPagesEnvironment.cs");
        Assert.Contains("WithoutThePreviewsFolder(() =>", environment);
        Assert.Contains("AppDataRoot.Combine(UserDataFolderName), Options())", environment);
    }

    // ---- The runs ------------------------------------------------------------

    /// <summary>One plan folder and two probe runs over it, made once for the class.</summary>
    public sealed class Runs : IDisposable
    {
        public PlanFixture Plan { get; }
        public int Port { get; }
        public GuardProbe.Output Proxied { get; private set; } = null!;
        public GuardProbe.Output Plain { get; private set; } = null!;
        public GuardProbe.Output HandlerAlone { get; private set; } = null!;
        public GuardProbe.Output UnnamedKind { get; private set; } = null!;
        public GuardProbe.Output Handout { get; private set; } = null!;
        public int ProxiedConnections { get; private set; }
        public int HandlerAloneConnections { get; private set; }
        public int PlainConnections { get; private set; }

        private readonly TcpListener _listener;
        private int _accepted;

        public Runs()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptForeverAsync();
            Plan = new PlanFixture(Port);
            try { RunTheProbe(); }
            catch
            {
                // xUnit never disposes a fixture whose constructor threw: tidy
                // the folders now, or they stay in %TEMP% (review L4).
                Dispose();
                throw;
            }
        }

        private void RunTheProbe()
        {

            // First, before the run below changes plan.css on disk.
            HandlerAlone = GuardProbe.Run(Plan.PlanningFolder, "proxy", Plan.UserData("handler"), new[]
            {
                "show=" + Plan.UnitPage, "title",
                "show=" + Plan.Folder("unit-1", "frames.html"),
            }, csp: "none");
            HandlerAloneConnections = Interlocked.Exchange(ref _accepted, 0);

            // The shipped policy with one kind it names taken out.
            UnnamedKind = GuardProbe.Run(Plan.PlanningFolder, "proxy", Plan.UserData("unnamed"), new[]
            {
                "show=" + Plan.UnitPage,
            }, csp: LocalSiteGuard.PlansContentSecurityPolicy.Replace("img-src 'self' data:; ", ""));
            Assert.DoesNotContain("img-src", LocalSiteGuard.PlansContentSecurityPolicy.Replace("img-src 'self' data:; ", ""));
            Interlocked.Exchange(ref _accepted, 0);

            string clicks = Plan.Folder("unit-1", "clicks.html");
            Proxied = GuardProbe.Run(Plan.PlanningFolder, "proxy", Plan.UserData("proxied"), new[]
            {
                "show=" + Plan.UnitPage, "title",
                "show=" + Plan.Folder("unit-1", "refresh.html"),
                "show=" + Plan.Folder("unit-1", "refresh-up.html"),
                "show=" + clicks, "click=60,60",
                "show=" + clicks, "click=60,160",
                "show=" + clicks, "click=60,260", "source",
                "show=" + clicks, "click=60,360", "source", "back", "source",
                "show=" + clicks, "click=60,460",
                "show=" + clicks, "click=60,560",
                "show=" + Plan.UnitPage, "style=body|color",
                "copy=" + Plan.Folder("assets", "plan-red.css") + "|" + Plan.Folder("assets", "plan.css"),
                "reload", "style=body|color",
            });
            ProxiedConnections = Interlocked.Exchange(ref _accepted, 0);

            Handout = GuardProbe.Run(Plan.PlanningFolder, "proxy", Plan.UserData("handout"), new[]
            {
                "show=" + Plan.Folder("unit-1", "red.html"), "pixels=255,0,0",
                "show=" + Plan.Folder("unit-1", "handouts.html"), "click=60,60", "wait=3000", "pixels=255,0,0", "back", "source",
            });
            Interlocked.Exchange(ref _accepted, 0);

            Plain = GuardProbe.Run(Plan.PlanningFolder, "plain", Plan.UserData("plain"), new[]
            {
                "show=" + Plan.UnitPage,
                "show=" + Plan.Folder("unit-1", "refresh.html"),
            });
            Thread.Sleep(500);
            PlainConnections = Interlocked.Exchange(ref _accepted, 0);
        }

        private async Task AcceptForeverAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    Interlocked.Increment(ref _accepted);
                }
            }
            catch { /* stopped */ }
        }

        public void Dispose()
        {
            _listener.Stop();
            Plan.Dispose();
        }
    }
}

/// <summary>
/// A course folder with a planning folder made to test a guarded view: a
/// unit's page asking for everything a page can ask for, inside and outside,
/// and a page of links at fixed places to click.
/// </summary>
public sealed class PlanFixture : IDisposable
{
    public string Root { get; }
    public string CourseFolder { get; }
    public string PlanningFolder { get; }
    public string UnitPage => Folder("unit-1", "index.html");

    public PlanFixture(int port)
    {
        Root = Directory.CreateTempSubdirectory("plantoir-guard-").FullName;
        CourseFolder = Path.Combine(Root, "courses", "SNC2D");
        PlanningFolder = Path.Combine(CourseFolder, ".internal", "planning");
        string web = "https://127.0.0.1:" + port;

        Write(Path.Combine(CourseFolder, "course_config.json"), "{}");
        Write(Path.Combine(CourseFolder, "picture.png"), "outside");
        Write(Folder("index.html"), "<!doctype html><title>All Plans</title><p>plans</p>");
        Write(Folder("assets", "plan.css"),
            $"@import url('{web}/import.css');\n"
            + "@font-face { font-family: p; src: url('fonts/p.woff2') format('woff2'); }\n"
            + $"body {{ color: rgb(10, 20, 30); font-family: p; background: url('{web}/bg.png'); }}\n");
        Write(Folder("assets", "plan-red.css"), "body { color: rgb(200, 0, 0); }\n");
        Write(Folder("assets", "fonts", "p.woff2"), "wOF2");
        Write(Folder("unit-1", "pic.png"), "png");
        Write(Folder("unit-1", "notes.pdf"), MinimalPdf);
        Write(Folder("unit-1", "archive.zip"), "PK");
        Write(Folder("unit-1", "handout.pdf"), RedPdf(pages: 3));
        Write(Folder("unit-1", "red.html"), "<!doctype html><title>red</title><body style='margin:0;background:rgb(255,0,0)'></body>");
        Write(Folder("unit-1", "handouts.html"), "<!doctype html><title>handouts</title><body style='margin:0'>"
            + "<a target=_blank href='handout.pdf' style='display:block;width:300px;height:300px;background:#ccc'>Handout</a></body>");
        Write(Folder("unit-1", "frames.html"), "<!doctype html><title>frames</title>"
            + $"<iframe src='{web}/frame-out'></iframe><iframe src='../../../course_config.json?frame-up'></iframe><iframe src='frame.html?frame-in'></iframe>");
        Write(Folder("unit-2", "index.html"), "<!doctype html><title>Unit 2</title><p>two</p>");
        ReferenceFixtures.Junction(Folder("unit-1", "shortcut"), CourseFolder);
        ReferenceFixtures.Junction(Folder("unit-1", "shared"), Folder("assets"));

        Write(UnitPage, "<!doctype html><html><head><title>plan</title>"
            + "<link rel=stylesheet href='../assets/plan.css'>"
            + "<link rel=stylesheet href='shared/plan.css?through-junction'>"
            + $"<link rel=preconnect href='{web}/'><link rel=dns-prefetch href='{web}/'>"
            + $"<link rel=prefetch href='{web}/prefetch'><link rel=icon href='{web}/icon'>"
            + "<script>document.title='scripted'</script></head>"
            + "<body onload=\"document.title='onload'\">"
            + "<img src='pic.png?beside'><img src='../../../course_config.json?up'>"
            + "<img src='../../../picture.png?three-up'><img src='shortcut/picture.png?junction-out'>"
            + $"<img src='{web}/img'><img srcset='{web}/srcset 2x'><picture><source srcset='{web}/source'><img src='pic.png?picture'></picture>"
            + $"<video poster='{web}/poster'></video><object data='{web}/object'></object><embed src='{web}/embed'>"
            + "<iframe src='frame.html'></iframe>"
            + "<iframe srcdoc=\"<script>parent.document.title='srcdoc'</script>\"></iframe>"
            + "<svg><script>document.title='svg'</script></svg>"
            + "<a href=\"javascript:document.title='js'\">j</a>"
            + "</body></html>");
        Write(Folder("unit-1", "frame.html"), $"<img src='{web}/frameimg'><img src='pic.png?frame'>");
        Write(Folder("unit-1", "refresh.html"), $"<meta http-equiv=refresh content='0;url={web}/refresh'><title>r</title>");
        Write(Folder("unit-1", "refresh-up.html"), "<meta http-equiv=refresh content='0;url=../../../course_config.json'><title>r</title>");

        string Block(int top, string href, string extra = "") =>
            $"<a {extra} href='{href}' style='position:absolute;left:0;top:{top}px;width:300px;height:60px;display:block;background:#ccc'>x</a>";
        Write(Folder("unit-1", "clicks.html"), "<!doctype html><title>clicks</title><body style='margin:0'>"
            + Block(30, "https://example.invalid/web")
            + Block(130, "mailto:teacher@example.invalid")
            + Block(230, "../../../course_config.json")
            + Block(330, "../unit-2/index.html", "target=_blank")
            + Block(430, "notes.pdf")
            + Block(530, "archive.zip")
            + "</body>");
    }

    /// <summary>A path inside the planning folder.</summary>
    public string Folder(params string[] parts) => Path.Combine(new[] { PlanningFolder }.Concat(parts).ToArray());

    /// <summary>The served address of a path inside the planning folder, written with '/'.</summary>
    public string Address(string relative) =>
        new LocalSiteGuard(PlanningFolder, LocalSiteGuard.PlansHost, LocalSiteGuard.PlanContentTypes)
            .AddressOf(Path.Combine(PlanningFolder, relative.Replace('/', '\\')))!;

    /// <summary>A user-data folder for one run, inside this fixture so it goes with it.</summary>
    public string UserData(string name) => Path.Combine(Root, "webview-" + name);

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>A handout of several pages, whole, each page one red rectangle.</summary>
    private static string RedPdf(int pages)
    {
        const string paint = "1 0 0 rg 0 0 612 792 re f";
        var objects = new List<string> { "<</Type/Catalog/Pages 2 0 R>>" };
        string kids = string.Join(" ", Enumerable.Range(0, pages).Select(page => $"{4 + page} 0 R"));
        objects.Add($"<</Type/Pages/Kids[{kids}]/Count {pages}>>");
        objects.Add($"<</Length {paint.Length}>>\nstream\n{paint}\nendstream");
        for (int page = 0; page < pages; page++)
            objects.Add("<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Resources<<>>/Contents 3 0 R>>");
        var text = new System.Text.StringBuilder("%PDF-1.4\n");
        var starts = new List<int>();
        for (int at = 0; at < objects.Count; at++)
        {
            starts.Add(text.Length);
            text.Append(at + 1).Append(" 0 obj\n").Append(objects[at]).Append("\nendobj\n");
        }
        int table = text.Length;
        text.Append("xref\n0 ").Append(objects.Count + 1).Append("\n0000000000 65535 f \n");
        foreach (int start in starts) text.Append(start.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<</Size ").Append(objects.Count + 1).Append("/Root 1 0 R>>\nstartxref\n").Append(table).Append("\n%%EOF\n");
        return text.ToString();
    }

    /// <summary>The smallest PDF Chromium will take as one.</summary>
    private const string MinimalPdf =
        "%PDF-1.1\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n"
        + "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n";

    public void Dispose()
    {
        // Junctions first, so deleting the tree never walks into what they point at.
        foreach (string link in new[] { Folder("unit-1", "shortcut"), Folder("unit-1", "shared") })
            try { Directory.Delete(link); } catch { }
        // The browser lets go of its user-data folder a while after the probe
        // exits (more than a second under a full suite): up to a minute.
        for (int attempt = 0; attempt < 60; attempt++)
        {
            try { Directory.Delete(Root, recursive: true); return; }
            catch { Thread.Sleep(1000); }
        }
    }
}

/// <summary>
/// Runs <c>Plantoir.GuardProbe.exe</c> (built beside this project by its
/// project reference) and splits what it printed by step.
/// </summary>
public static class GuardProbe
{
    /// <summary>What one run printed: every line, and each step's lines.</summary>
    public sealed class Output
    {
        public IReadOnlyList<string> All { get; }
        private readonly List<(string Step, List<string> Lines)> _steps = new();

        public Output(IReadOnlyList<string> lines)
        {
            All = lines;
            foreach (string line in lines)
            {
                if (line.StartsWith("STEP ", StringComparison.Ordinal))
                {
                    string rest = line[5..];
                    _steps.Add((rest[(rest.IndexOf(' ') + 1)..], new List<string>()));
                }
                else if (_steps.Count > 0) _steps[^1].Lines.Add(line);
            }
        }

        /// <summary>The lines of the FIRST step written exactly <paramref name="step"/>.</summary>
        public IReadOnlyList<string> Step(string step) =>
            _steps.First(s => s.Step == step).Lines;

        /// <summary>The lines of the step <paramref name="offset"/> after the first that starts with <paramref name="prefix"/>.</summary>
        public IReadOnlyList<string> StepAfter(string prefix, int offset = 0)
        {
            int at = _steps.FindIndex(s => s.Step.StartsWith(prefix, StringComparison.Ordinal));
            Assert.True(at >= 0, "no step starts with " + prefix);
            return _steps[at + offset].Lines;
        }
    }

    /// <summary>The probe, built by this project's reference to it.</summary>
    public static string Executable
    {
        get
        {
            // The configuration this test assembly was built in, so a stale
            // build of the other one is never the one measured (review L9).
            string configuration = AppContext.BaseDirectory.Contains(@"\Release\", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
            string bin = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.GuardProbe", "bin", configuration);
            var found = Directory.Exists(bin)
                ? Directory.EnumerateFiles(bin, "Plantoir.GuardProbe.exe", SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null;
            Assert.True(found is not null, "Plantoir.GuardProbe.exe was not built: Plantoir.Tests.csproj references it so the gate builds it.");
            return found!;
        }
    }

    /// <summary>Runs the probe over <paramref name="root"/> and returns what it printed; fails on a run that did not finish.</summary>
    public static Output Run(string root, string mode, string userData, IEnumerable<string> steps, string? host = null, bool hand = false,
                             string? csp = null, bool helpBook = false)
    {
        var arguments = new List<string> { "--root", root, "--udf", userData, "--mode", mode };
        if (host is not null) arguments.AddRange(new[] { "--host", host });
        if (hand) arguments.Add("--hand");
        if (helpBook) arguments.Add("--help-book");
        if (csp is not null) arguments.AddRange(new[] { "--csp", csp });
        arguments.AddRange(steps);
        var lines = RunWith(arguments);
        Assert.Contains("ATTACHED", lines);
        return new Output(lines);
    }

    /// <summary>Runs the probe with exactly these arguments; fails on a run that did not reach its end, or that says ERROR.</summary>
    public static IReadOnlyList<string> RunWith(IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        // The app's own preview folder must not be the probe's.
        start.Environment.Remove("WEBVIEW2_USER_DATA_FOLDER");

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(180_000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            // The browsers it started have gone with it, so what it said can be read to its end.
            string said = stdout.Wait(10_000) ? stdout.Result : "(what it said could not be read)";
            Assert.Fail("The guard probe did not finish in three minutes. It had said:\n" + said);
        }
        var lines = stdout.Result.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0).ToList();
        Assert.True(lines.Contains("END"),
            "The guard probe did not run to its end (exit " + process.ExitCode + "):\n" + string.Join("\n", lines) + "\n" + stderr.Result);
        Assert.DoesNotContain(lines, line => line.StartsWith("ERROR"));
        return lines;
    }
}
