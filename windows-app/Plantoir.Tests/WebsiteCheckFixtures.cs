using System.Text.Json;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>A website, its host and a browser that a test answers for: nothing goes to the internet and no page is opened.</summary>
internal sealed class WebsiteCheckStandIn : IWebsiteCheckReaching, IWebsiteCheckBrowsing
{
    /// <summary>What a page says, by its place and how many times it was opened before.</summary>
    public Func<string, int, WebsiteCheckPageResult> Says { get; set; } =
        (place, _) => WebsiteCheckContractTests.Page(place, new WebsiteCheckItem("diagram", 1, "ok"));

    /// <summary>What the website serves for each ask, the last for ever.</summary>
    public Queue<string?> Serves { get; } = new();

    public bool IsConnected { get; init; } = true;
    public bool HasABrowser { get; init; } = true;

    /// <summary>When set, no page answers until the check is stopped.</summary>
    public bool NeverAnswers { get; init; }

    public List<string> Opened { get; } = new();
    public int Asked { get; private set; }

    public WebsiteCheckRun.Tools Tools(double seconds = 20) =>
        new(this, this) { ForTheNewVersion = TimeSpan.FromSeconds(seconds), BetweenAsks = TimeSpan.FromMilliseconds(5) };

    public Task<bool> AnswersAsync(Uri address, CancellationToken stop) => Task.FromResult(IsConnected);

    public Task<string?> HtmlAsync(Uri address, CancellationToken stop)
    {
        Asked++;
        return Task.FromResult(Serves.Count > 1 ? Serves.Dequeue() : Serves.TryPeek(out string? last) ? last : null);
    }

    public Task<int?> VideoStatusAsync(Uri address, CancellationToken stop) => Task.FromResult<int?>(null);

    public Task<IWebsiteCheckPages?> OpenAsync(int tries, CancellationToken stop) =>
        Task.FromResult<IWebsiteCheckPages?>(HasABrowser ? new Pages(this, tries) : null);

    private sealed class Pages(WebsiteCheckStandIn website, int tries) : IWebsiteCheckPages
    {
        public async Task<WebsiteCheckPageResult> CheckAsync(WebsiteCheckPlan.Page page, CancellationToken stop)
        {
            website.Opened.Add(page.Place);
            if (website.NeverAnswers)
            {
                var stopped = new TaskCompletionSource();
                using var _ = stop.Register(() => stopped.TrySetResult());
                await stopped.Task;
            }
            return website.Says(page.Place, tries);
        }

        public void Dispose() { }
    }
}

/// <summary>A made-up course with a deployed website, its built pages and its records, all under a folder of its own.</summary>
internal sealed class WebsiteCheckCourse : IDisposable
{
    public const string Deploy = "20261228T140000Z-netlify";
    public const string Diagram = "<code class=\"mermaid\">pie</code>";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-website-check-" + Guid.NewGuid().ToString("N")[..8]);

    public string Folder => Path.Combine(_root, "Work");
    public string Builds => Path.Combine(_root, "builds");
    public string CourseFolder => Path.Combine(Folder, "courses", "MPM2D");
    public string SectionOutput(int section = 1) => BuildOutputLocation.ForSection(Builds, "MPM2D", section);
    public string RecordPath(int section = 1) => WebsiteCheckRecord.PathFor(SectionOutput(section));

    public WebsiteCheckCourse(params (string Place, string Body)[] pages)
    {
        Write(Path.Combine(CourseFolder, "course_config.json"),
              """{"course_code": "MPM2D", "course_name": "Maths", "section_numbers": [1, 2], "num_sections": 2}""");
        Build(1, pages);
        Build(2);
        foreach (int section in new[] { 1, 2 })
            Write(Path.Combine(CourseFolder, ".netlify_sites", $"section{section}.json"), """{"ssl_url": "https://website.invalid"}""");
    }

    public Course Course => new("MPM2D", CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));

    public WebsiteCheckPlan.Website Website => new(Deploy, new Uri("https://website.invalid/"));

    public static string Html(string body) => $"<!doctype html><html><head></head><body><article>{body}</article></body></html>";

    public void Build(int section, params (string Place, string Body)[] pages)
    {
        var sources = new Dictionary<string, object>();
        foreach (var (place, body) in pages)
        {
            string slug = place.Replace(' ', '-');
            sources[slug] = new { source = place + ".md", hidden = false };
            Write(Path.Combine(SectionOutput(section), "public", slug.Replace('/', Path.DirectorySeparatorChar) + ".html"), Html(body));
        }
        Write(Path.Combine(SectionOutput(section), PreviewedPageSource.ListFileName), JsonSerializer.Serialize(new { pages = sources }));
    }

    /// <summary>What a deploy that reached its host leaves.</summary>
    public void Deployed(string name, int section = 1, params string[] places) =>
        Write(Path.Combine(CourseFolder, ".publish_state", $"section{section}.published-pages", name + ".json"), JsonSerializer.Serialize(new { places }));

    public WebsiteCheckRun.Request Request(WebsiteCheckReason why = WebsiteCheckReason.Command) =>
        new(CourseFolder, SectionOutput(), "MPM2D", "MPM2D", 1, Website, why);

    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}
