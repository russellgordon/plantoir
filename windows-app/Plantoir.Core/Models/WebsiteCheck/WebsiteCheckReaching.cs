using System.Text;

namespace Plantoir.Core.Models;

/// <summary>What a website check asks over the internet, beside the pages themselves; a test gives its own.</summary>
public interface IWebsiteCheckReaching
{
    /// <summary>Whether anything answers at the class website's own address: any answer counts, an error page included.</summary>
    Task<bool> AnswersAsync(Uri address, CancellationToken stop);

    /// <summary>What the website serves for a page, as plain text with nothing kept; null for no answer.</summary>
    Task<string?> HtmlAsync(Uri address, CancellationToken stop);

    /// <summary>The number a video's host answered with at its public address, or null for no answer.</summary>
    Task<int?> VideoStatusAsync(Uri address, CancellationToken stop);
}

/// <summary>The real one: no cookie, nothing kept, and nothing sent but the address asked for.</summary>
public sealed class WebsiteCheckReachingOverHttps : IWebsiteCheckReaching
{
    private static readonly HttpClient TheClient = MadeOnce();

    private static HttpClient MadeOnce()
    {
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
        {
            Timeout = Timeout.InfiniteTimeSpan,   // each ask has a limit of its own
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Plantoir");
        client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        return client;
    }

    public async Task<bool> AnswersAsync(Uri address, CancellationToken stop) =>
        await Ask(address, 30, (_, _) => Task.FromResult<object?>(true), stop) is not null;

    public async Task<string?> HtmlAsync(Uri address, CancellationToken stop) =>
        await Ask(address, 30, async (answer, limit) => Encoding.UTF8.GetString(await answer.Content.ReadAsByteArrayAsync(limit)), stop) as string;

    public async Task<int?> VideoStatusAsync(Uri address, CancellationToken stop) =>
        await Ask(address, 20, (answer, _) => Task.FromResult<object?>((int)answer.StatusCode), stop) as int?;

    /// <summary>Null when there was no answer within <paramref name="seconds"/>, or the check was stopped.</summary>
    private static async Task<object?> Ask(Uri address, int seconds, Func<HttpResponseMessage, CancellationToken, Task<object?>> read, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            using var answer = await TheClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            return await read(answer, limit.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or NotSupportedException) { return null; }
    }
}

/// <summary>
/// Opens pages of a class website out of the teacher's sight. The app's own is
/// <c>WebsiteCheckBrowser</c>, on WebView2, which this library does not know.
/// </summary>
public interface IWebsiteCheckBrowsing
{
    /// <summary>
    /// A place to open pages in that share what they fetch and leave nothing
    /// behind. <paramref name="tries"/> is how many times the pages have been
    /// opened before: a second try has nothing of the first. Null when no
    /// page can be opened on this computer.
    /// </summary>
    Task<IWebsiteCheckPages?> OpenAsync(int tries, CancellationToken stop);
}

/// <summary>One try's pages; disposing it lets go of everything they fetched.</summary>
public interface IWebsiteCheckPages : IDisposable
{
    /// <summary>Opens a page and answers what it says, at the limit at the latest; at once when stopped.</summary>
    Task<WebsiteCheckPageResult> CheckAsync(WebsiteCheckPlan.Page page, CancellationToken stop);
}
