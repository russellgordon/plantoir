using System.Net;
using System.Net.Sockets;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Help's pages in the REAL web view, through <c>Plantoir.GuardProbe</c> (#886):
/// the search runs, a page's own files are served, and nothing on a page
/// reaches the network, its scripts included. The plans' own pages still run no
/// script: <see cref="GuardedSiteTests"/>.
/// </summary>
/// <remarks>"The internet" is a listener on 127.0.0.1, as in <see cref="GuardedSiteTests"/>.</remarks>
public sealed class HelpInTheGuardedViewTests : IClassFixture<HelpInTheGuardedViewTests.Run>
{
    // MARK: - Stored properties

    private readonly Run _run;

    // MARK: - Initializer

    public HelpInTheGuardedViewTests(Run run) => _run = run;

    // MARK: - Functions

    /// <summary>The contents page asked with words lists the pages that match, by the book's own script.</summary>
    [Fact]
    public void ASearchShowsItsResults()
    {
        Assert.Contains("STYLE none", _run.Output.StepAfter("navigate=" + _run.Book.ContentsAddress, 1));
        Assert.Contains("STYLE block", _run.Output.StepAfter("navigate=" + _run.Book.SearchAddress("snow day"), 1));
    }

    /// <summary>
    /// A page that is not in the book ends as a load that failed, which is what
    /// the Help window waits to hear (<c>HelpCannotBeShownTests</c>); one that is there does not.
    /// </summary>
    [Fact]
    public void APageThatIsNotThereIsALoadThatFailed()
    {
        Assert.Contains("DONE False 403", _run.NoPolicy.Step("navigate=" + _run.Book.PageAddress("gone")));
        Assert.Contains("DONE True 200", _run.NoPolicy.Step("navigate=" + _run.Book.PageAddress("deploy")));
    }

    /// <summary>A script written into a page itself does not run: only the book's files may.</summary>
    [Fact]
    public void AScriptInsideAPageDoesNotRun() => Assert.Contains("TITLE deploy", _run.Output.Step("title"));

    [Fact]
    public void NoPageReachesTheNetwork()
    {
        Assert.Contains(_run.Output.All, line => line == "REQ served " + _run.Asset("out.js"));
        Assert.DoesNotContain(_run.Output.All, line => line.StartsWith("REQ served", StringComparison.Ordinal) && !line.Contains(HelpBook.Host));
        Assert.False(_run.SomethingConnected, "a page of Help opened a connection");
    }

    /// <summary>
    /// Behind the page policy: with none at all a page's scripts run and ask
    /// for what they like, and each request still comes to the app's handler,
    /// which refuses it, and nothing connects.
    /// </summary>
    [Fact]
    public void WithNoPagePolicyARunningScriptStillReachesNothing()
    {
        Assert.Contains("TITLE scripted", _run.NoPolicy.Step("title"));   // the scripts did run
        Assert.Contains(_run.NoPolicy.All, line => line == "REQ refused " + _run.Web + "/fetched");
        Assert.Contains(_run.NoPolicy.All, line => line == "REQ refused " + _run.Web + "/image");
        Assert.False(_run.SomethingConnectedWithNoPolicy, "a script opened a connection");
    }

    /// <summary>A link to the web opens in the teacher's browser, once, and the page stays; Back returns after a link in the book.</summary>
    [Fact]
    public void AWebLinkOpensOutsideAndABooksLinkLoadsHere()
    {
        Assert.Single(_run.Output.All, line => line == "OUTSIDE https://example.invalid/web");
        Assert.Contains(_run.Output.StepAfter("click=60,160", 1), line => line.StartsWith("SOURCE", StringComparison.Ordinal) && line.EndsWith("index.html", StringComparison.Ordinal));
        Assert.Contains("CANGOBACK True", _run.Output.Step("back"));
    }

    // MARK: - The run

    /// <summary>A small book with Help's own search script, and two runs of the probe over it: as shipped, and with no page policy.</summary>
    public sealed class Run : IDisposable
    {
        // MARK: - Stored properties

        private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-help-view-").FullName;
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public HelpBook Book { get; }
        public GuardProbe.Output Output { get; }
        public GuardProbe.Output NoPolicy { get; }
        public bool SomethingConnected { get; }
        public bool SomethingConnectedWithNoPolicy { get; }

        /// <summary>"The internet": the listener's address.</summary>
        public string Web { get; }

        // MARK: - Initializer

        public Run()
        {
            string help = Path.Combine(_folder, "Help");
            Directory.CreateDirectory(Path.Combine(help, "assets"));
            Book = new HelpBook(help);
            _listener.Start();
            Web = "https://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;

            File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "help", "assets", "search.js"), Path.Combine(help, "assets", "search.js"));
            File.WriteAllText(Path.Combine(help, "assets", "search-index.js"),
                "window.PLANTOIR_HELP_WORDS = {\"resultsHeading\": \"Search results\", \"noMatch\": \"No page matches.\"};\n"
                + "window.PLANTOIR_HELP_INDEX = [{\"id\": \"redate\", \"title\": \"Re-date classes\", \"question\": \"\", "
                + "\"keywords\": [\"snow day\"], \"description\": \"After a snow day.\", \"text\": \"snow\"}];\n");
            File.WriteAllText(Path.Combine(help, "assets", "out.js"),
                $"fetch('{Web}/fetched').catch(function () {{}});\nnew Image().src = '{Web}/image';\n");
            File.WriteAllText(Path.Combine(help, "assets", "place.css"),
                "body { margin: 0; } a { position: absolute; left: 0; width: 300px; height: 60px; display: block; } .web { top: 30px; } .in { top: 130px; }\n");
            File.WriteAllText(Path.Combine(help, "index.html"),
                "<!DOCTYPE html><meta charset=\"utf-8\"><title>contents</title><section id=\"help-results\" hidden></section>"
                + "<script src=\"assets/search-index.js\"></script><script src=\"assets/search.js\"></script>");
            File.WriteAllText(Path.Combine(help, "deploy.html"),
                "<!DOCTYPE html><meta charset=\"utf-8\"><title>deploy</title><link rel=\"stylesheet\" href=\"assets/place.css\">"
                + $"<link rel=\"preconnect\" href=\"{Web}\"><img src=\"{Web}/img\" alt=\"\">"
                + "<script>document.title = 'scripted'</script><script src=\"assets/out.js\"></script>"
                + "<a class=\"web\" href=\"https://example.invalid/web\">web</a><a class=\"in\" href=\"index.html\">contents</a>");

            try
            {
                Output = GuardProbe.Run(help, "proxy", Path.Combine(_folder, "webview"), new[]
                {
                    "navigate=" + Book.ContentsAddress, "style=#help-results|display",
                    "navigate=" + Book.SearchAddress("snow day"), "style=#help-results|display",
                    "navigate=" + Book.PageAddress("deploy"), "title",
                    "click=60,60", "click=60,160", "source", "back",
                }, helpBook: true);
                SomethingConnected = _listener.Pending();

                NoPolicy = GuardProbe.Run(help, "proxy", Path.Combine(_folder, "webview-no-policy"), new[]
                {
                    "navigate=" + Book.PageAddress("deploy"), "title", "navigate=" + Book.PageAddress("gone"),
                }, csp: "none", helpBook: true);
                SomethingConnectedWithNoPolicy = _listener.Pending();
            }
            catch
            {
                // xUnit never disposes a fixture whose constructor threw.
                Dispose();
                throw;
            }
        }

        // MARK: - Functions

        public string Asset(string name) => Book.Guard.AddressOf(Path.Combine(Book.Folder, "assets", name))!;

        public void Dispose()
        {
            _listener.Stop();
            // The browser lets go of its folder a while after the probe exits (PlanFixture.Dispose).
            for (int attempt = 0; attempt < 60; attempt++)
            {
                try { Directory.Delete(_folder, recursive: true); return; }
                catch (Exception held) when (held is IOException or UnauthorizedAccessException) { Thread.Sleep(1000); }
            }
        }
    }
}
