using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// The tokens and the Cloudflare account the deploy itself uses (#1071 D3a2,
/// the mac's <c>UndoWebsiteSecrets</c>): Windows Credential Manager's generic
/// credentials, under deploy.ps1's own targets, read in this process (never a
/// child process, never a command line). Each is read at most once per
/// instance, and an instance lives for one Undo or Redo only (the menu makes a
/// new host for every move); the answers sit behind one lock.
/// </summary>
internal sealed class UndoWebsiteSecrets
{
    // MARK: - Stored properties

    /// <summary>deploy.ps1's <c>$KEY_TARGET</c>.</summary>
    internal const string NetlifyTokenTarget = "containerized-quartz-netlify";

    /// <summary>deploy.ps1's <c>$CF_KEY_TARGET</c>.</summary>
    internal const string CloudflareTokenTarget = "containerized-quartz-cloudflare";

    /// <summary>deploy.ps1's <c>$GITHUB_KEY_TARGET</c>.</summary>
    internal const string GitHubTokenTarget = "containerized-quartz-github";

    /// <summary>deploy.ps1's <c>$CF_ACCT_TARGET</c>.</summary>
    internal const string CloudflareAccountTarget = "containerized-quartz-cloudflare-account";

    private readonly Func<string, string?> _read;
    private readonly object _guard = new();
    private readonly Dictionary<string, string?> _answers = new(StringComparer.Ordinal);

    // MARK: - Initializer

    /// <param name="read">Reads one target; Credential Manager when null (tests pass their own).</param>
    internal UndoWebsiteSecrets(Func<string, string?>? read = null)
    {
        _read = read ?? UndoCredentialManager.ReadGeneric;
    }

    // MARK: - Functions

    /// <summary>The secret under <paramref name="target"/>, trimmed, or null when there is none.</summary>
    internal string? Secret(string target)
    {
        lock (_guard)
        {
            if (_answers.TryGetValue(target, out string? known)) return known;
        }
        string? found;
        try
        {
            found = _read(target)?.Trim();
        }
        catch (Exception)
        {
            found = null;
        }
        if (string.IsNullOrEmpty(found)) found = null;
        lock (_guard)
        {
            _answers[target] = found;
        }
        return found;
    }
}

/// <summary>deploy.ps1's <c>ReadSecret</c> (its <c>CredRead</c> P/Invoke), in C#: a generic credential's blob as UTF-8.</summary>
internal static class UndoCredentialManager
{
    // MARK: - Stored properties

    private const int CredTypeGeneric = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string TargetAlias;
        public string UserName;
    }

    // MARK: - Functions

    [DllImport("advapi32", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int reservedFlag, out IntPtr credential);

    [DllImport("advapi32", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);

    /// <summary>Credential Manager's "Element not found".</summary>
    private const int ErrorNotFound = 1168;

    /// <summary>
    /// #1071 D5a: whether a generic credential is there and holds anything,
    /// its blob never copied (presence only); null when it cannot be told
    /// (not Windows, or the store answered with another error).
    /// </summary>
    internal static bool? IsSaved(string target)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (!CredRead(target, CredTypeGeneric, 0, out IntPtr pointer))
            return Marshal.GetLastWin32Error() == ErrorNotFound ? false : null;
        try
        {
            Credential credential = Marshal.PtrToStructure<Credential>(pointer);
            return credential.CredentialBlob != IntPtr.Zero && credential.CredentialBlobSize > 0;
        }
        finally
        {
            CredFree(pointer);
        }
    }

    /// <summary>The secret, or null when there is none or it cannot be read (not Windows included).</summary>
    internal static string? ReadGeneric(string target)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (!CredRead(target, CredTypeGeneric, 0, out IntPtr pointer)) return null;
        try
        {
            Credential credential = Marshal.PtrToStructure<Credential>(pointer);
            if (credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0) return null;
            byte[] bytes = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, bytes, 0, (int)credential.CredentialBlobSize);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CredFree(pointer);
        }
    }
}

/// <summary>
/// The real web host (#1071 D3a2, the mac's <c>UndoWebsiteHostOverHTTPS</c>):
/// what a site shows live and the host's own roll-back, through Netlify's and
/// Cloudflare's APIs with the token the deploy uses. Every request is limited
/// to <see cref="RequestLimit"/>; any failure (no token, no account, no
/// internet, a timeout, an error status, an answer it cannot read) is no answer
/// or false, never thrown. The token goes only into the request's
/// Authorization header: never a trail line, a log, an exception or a child
/// process. The synchronous <see cref="Live"/> and <see cref="MakeLive"/> run
/// on the move's own background thread, never the UI thread.
/// </summary>
internal sealed partial class UndoWebsiteHostOverHttps : IUndoWebsiteHost
{
    // MARK: - Stored properties

    /// <summary>The mac's <c>requestSeconds</c>.</summary>
    internal static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(10);

    /// <summary>One client for the app, never changed after it is made: no cookies, no cache, the limit as its own timeout too.</summary>
    private static readonly HttpClient TheAppsClient = new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
    {
        Timeout = RequestLimit,
    };

    private readonly Func<string> _cloudflareAccountId;
    private readonly UndoWebsiteSecrets _secrets;
    private readonly HttpClient _client;
    private readonly TimeSpan _limit;
    private readonly UndoOnePageLauncher? _launcher;

    // MARK: - Initializer

    /// <param name="cloudflareAccountId">Settings' Cloudflare Account ID; empty means the credential's.</param>
    /// <param name="client">The app's client when null; tests pass one over a stand-in handler.</param>
    /// <param name="limit"><see cref="RequestLimit"/> when null.</param>
    /// <param name="launcher">What uploads a first deploy's one page (#1071 D4c1); null uploads nothing (the app passes deploy.ps1's).</param>
    internal UndoWebsiteHostOverHttps(Func<string> cloudflareAccountId, UndoWebsiteSecrets? secrets = null, HttpClient? client = null, TimeSpan? limit = null,
                                      UndoOnePageLauncher? launcher = null)
    {
        _launcher = launcher;
        _cloudflareAccountId = cloudflareAccountId;
        _secrets = secrets ?? new UndoWebsiteSecrets();
        _client = client ?? TheAppsClient;
        _limit = limit ?? RequestLimit;
    }

    // MARK: - Functions

    /// <summary>The app's host: Settings' account read when asked, the credentials from Credential Manager.</summary>
    internal static UndoWebsiteHostOverHttps ForTheApp() =>
        new(() => AppSettings.Load().CloudflareAccountId, launcher: UndoOnePageLauncher.ForTheApp());

    /// <summary>
    /// #1071 D4c1 (the mac's real host's <c>standIn</c>): the working folder's
    /// deploy.ps1 run with <c>--one-page</c>; the version its line names, or
    /// null. Returns once the launcher and every process it started have ended.
    /// The token is never passed: deploy.ps1 reads its own.
    /// </summary>
    public string? StandIn(string destination, string site, UndoOnePage page)
    {
        if (_launcher is null || !UndoDeployStep.WebHosts.Contains(destination)) return null;
        string? account = destination == "cloudflare_pages" ? Account() : null;
        return _launcher.StandIn(page, destination, site, account);
    }

    /// <summary><see cref="StandIn"/> on a thread of its own, so the read-ahead holds none while the upload runs.</summary>
    public Task<string?> StandInAheadAsync(string destination, string site, UndoOnePage page) =>
        Task.Factory.StartNew(() => StandIn(destination, site, page), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public UndoWebsiteLive Live(string destination, string site) =>
        LiveAheadAsync(destination, site).GetAwaiter().GetResult();

    public async Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site)
    {
        if (TokenFor(destination) is not { } token || LiveAddress(destination, site) is not { } address) return new UndoWebsiteLive.NotAnswered();
        (HttpStatusCode Status, string Body)? answer = await SendAsync(HttpMethod.Get, address, token).ConfigureAwait(false);
        return Reading(answer, destination);
    }

    public UndoWebsiteReadBack ReadBack(string destination, string site) =>
        ReadBackAsync(destination, site).GetAwaiter().GetResult();

    /// <summary>#1071 D4c3 (the mac's <c>onePageLive</c>): Cloudflare's project read once, its live deployment and whether its message is the one page's.</summary>
    public async Task<UndoWebsiteReadBack> ReadBackAsync(string destination, string site)
    {
        if (destination == UndoDeployStep.GitHubPages) return await ReadBackOnGitHubAsync(site).ConfigureAwait(false);
        if (TokenFor(destination) is not { } token || LiveAddress(destination, site) is not { } address) return new(new UndoWebsiteLive.NotAnswered(), false);
        (HttpStatusCode Status, string Body)? answer = await SendAsync(HttpMethod.Get, address, token).ConfigureAwait(false);
        UndoWebsiteLive live = Reading(answer, destination);
        return new(live, destination != "netlify" && live is UndoWebsiteLive.Version && OnePageVersion(answer!.Value.Body) is not null);
    }

    /// <summary>
    /// The live deployment's id in Cloudflare's answer when its
    /// <c>deployment_trigger.metadata.commit_message</c> is the one page's
    /// message, compared whole (the mac's <c>onePageVersion(in:)</c>); else null.
    /// </summary>
    internal static string? OnePageVersion(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("result", out JsonElement result) || result.ValueKind != JsonValueKind.Object
                || !result.TryGetProperty("canonical_deployment", out JsonElement canonical) || canonical.ValueKind != JsonValueKind.Object
                || !canonical.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 } version
                || !canonical.TryGetProperty("deployment_trigger", out JsonElement trigger) || trigger.ValueKind != JsonValueKind.Object
                || !trigger.TryGetProperty("metadata", out JsonElement metadata) || metadata.ValueKind != JsonValueKind.Object
                || !metadata.TryGetProperty("commit_message", out JsonElement message) || message.ValueKind != JsonValueKind.String)
                return null;
            return string.Equals(message.GetString()!.Trim(), UndoOnePage.CloudflareMessage, StringComparison.Ordinal) ? version : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public bool MakeLive(string destination, string site, string version)
    {
        // GitHub Pages has no roll-back: PutBack sends the kept version (#669).
        if (destination == UndoDeployStep.GitHubPages) return false;
        if (TokenFor(destination) is not { } token) return false;
        string address;
        if (destination == "netlify")
        {
            address = "https://api.netlify.com/api/v1/sites/" + Escaped(site) + "/deploys/" + Escaped(version) + "/restore";
        }
        else
        {
            if (Account() is not { } account) return false;
            address = "https://api.cloudflare.com/client/v4/accounts/" + Escaped(account) + "/pages/projects/"
                      + Escaped(site) + "/deployments/" + Escaped(version) + "/rollback";
        }
        (HttpStatusCode Status, string Body)? answer = SendAsync(HttpMethod.Post, address, token).GetAwaiter().GetResult();
        return answer is { } given && (int)given.Status >= 200 && (int)given.Status <= 299;
    }

    /// <summary>
    /// #949 S7c1 (the mac's <c>whyTheSiteWasNotDeleted</c>): a DELETE, with no
    /// body, to the address the live version is read from; null when deleted
    /// (2xx, or 404: already gone), else <see cref="WhyNotDeleted"/>.
    /// </summary>
    public async Task<string?> WhyTheSiteWasNotDeletedAsync(string destination, string site) =>
        (await DeletedAsync(destination, site).ConfigureAwait(false)).Why;

    /// <summary>The one DELETE of a whole website: why it was not deleted, null when it was, and the host's answer when there was one.</summary>
    private async Task<(string? Why, (HttpStatusCode Status, string Body)? Answer)> DeletedAsync(string destination, string site)
    {
        // A repository is never deleted on its name alone (#669, WhyTheRepositoryWasNotDeletedAsync).
        if (destination == UndoDeployStep.GitHubPages) return ("its record has no number", null);
        string? token = TokenFor(destination);
        if (token is null) return (WhyNotDeleted(hasToken: false, hasAddress: false, status: null), null);
        if (LiveAddress(destination, site) is not { } address) return (WhyNotDeleted(hasToken: true, hasAddress: false, status: null), null);
        (HttpStatusCode Status, string Body)? answer = await SendAsync(HttpMethod.Delete, address, token).ConfigureAwait(false);
        return (WhyNotDeleted(hasToken: true, hasAddress: true, status: answer is { } given ? (int)given.Status : null), answer);
    }

    /// <summary>
    /// Why a website was not deleted, in the support log's words (the mac's
    /// <c>whyNotDeleted</c>): "no token", "no account", "did not answer", or
    /// "the host answered {status}"; null for 2xx or 404. Never a token, a
    /// site id or an address.
    /// </summary>
    internal static string? WhyNotDeleted(bool hasToken, bool hasAddress, int? status)
    {
        if (!hasToken) return "no token";
        if (!hasAddress) return "no account";
        if (status is not { } answered) return "did not answer";
        if (answered == 404 || (answered >= 200 && answered <= 299)) return null;
        return "the host answered " + answered.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The live version in a host's answer: 404 is nothing; Netlify's <c>published_deploy.id</c>; Cloudflare's <c>result.canonical_deployment.id</c>; GitHub's <c>object.sha</c>.</summary>
    internal static UndoWebsiteLive Reading((HttpStatusCode Status, string Body)? answer, string destination)
    {
        if (answer is not { } given) return new UndoWebsiteLive.NotAnswered();
        if (given.Status == HttpStatusCode.NotFound) return new UndoWebsiteLive.Nothing();
        if ((int)given.Status < 200 || (int)given.Status > 299) return new UndoWebsiteLive.NotAnswered();
        try
        {
            using JsonDocument document = JsonDocument.Parse(given.Body);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new UndoWebsiteLive.NotAnswered();
            if (destination == UndoDeployStep.GitHubPages)
            {
                return root.TryGetProperty("object", out JsonElement shown) && shown.ValueKind == JsonValueKind.Object
                       && shown.TryGetProperty("sha", out JsonElement sha) && sha.ValueKind == JsonValueKind.String && sha.GetString() is { Length: > 0 } commit
                    ? new UndoWebsiteLive.Version(commit)
                    : new UndoWebsiteLive.NotAnswered();
            }
            JsonElement holder = root;
            string field = "published_deploy";
            if (destination != "netlify")
            {
                if (!root.TryGetProperty("result", out holder) || holder.ValueKind != JsonValueKind.Object) return new UndoWebsiteLive.NotAnswered();
                field = "canonical_deployment";
            }
            if (holder.TryGetProperty(field, out JsonElement live) && live.ValueKind == JsonValueKind.Object
                && live.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String
                && id.GetString() is { Length: > 0 } version)
                return new UndoWebsiteLive.Version(version);
            return new UndoWebsiteLive.Nothing();
        }
        catch (JsonException)
        {
            return new UndoWebsiteLive.NotAnswered();
        }
    }

    private string? LiveAddress(string destination, string site)
    {
        if (destination == "netlify") return "https://api.netlify.com/api/v1/sites/" + Escaped(site);
        if (destination == UndoDeployStep.GitHubPages) return RepositoryAddress(site) is { } repository ? repository + "/git/ref/heads/site" : null;
        if (Account() is not { } account) return null;
        return "https://api.cloudflare.com/client/v4/accounts/" + Escaped(account) + "/pages/projects/" + Escaped(site);
    }

    private static string Escaped(string part) => Uri.EscapeDataString(part);

    private string? TokenFor(string destination) =>
        _secrets.Secret(destination switch
        {
            "netlify" => UndoWebsiteSecrets.NetlifyTokenTarget,
            UndoDeployStep.GitHubPages => UndoWebsiteSecrets.GitHubTokenTarget,
            _ => UndoWebsiteSecrets.CloudflareTokenTarget,
        });

    private string? Account()
    {
        string given;
        try
        {
            given = (_cloudflareAccountId() ?? "").Trim();
        }
        catch (Exception)
        {
            given = "";
        }
        return given.Length > 0 ? given : _secrets.Secret(UndoWebsiteSecrets.CloudflareAccountTarget);
    }

    /// <summary>One request under the limit; null on any failure, which is never thrown and never says what was sent.</summary>
    private async Task<(HttpStatusCode Status, string Body)?> SendAsync(HttpMethod method, string address, string token)
    {
        try
        {
            using var limit = new CancellationTokenSource(_limit);
            using var request = new HttpRequestMessage(method, address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (address.StartsWith(GitHubApi, StringComparison.Ordinal))
            {
                // GitHub turns down a request that names no program.
                request.Headers.UserAgent.Add(new ProductInfoHeaderValue(new ProductHeaderValue("Plantoir")));
                request.Headers.Add("X-GitHub-Api-Version", GitHubApiVersion);
            }
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
            if (method == HttpMethod.Post) request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseContentRead, limit.Token).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
            return (response.StatusCode, body);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
