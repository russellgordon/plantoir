using System.Net;
using System.Text.Json;

namespace Plantoir.Core.Undo;

/// <summary>
/// The real web host's GitHub Pages half (#669: <c>shared-rules.json</c>,
/// <c>githubPages.undoDeploy</c>): a kept version sent again by the working
/// folder's own launcher, the one page known by its message, and a new
/// website's repository deleted after a deploy's own two checks.
/// </summary>
internal sealed partial class UndoWebsiteHostOverHttps
{
    // ---- Stored properties -----------------------------------------------------------

    private const string GitHubApi = "https://api.github.com/";

    /// <summary><c>scripts/github_pages.py</c>'s <c>API_VERSION</c>.</summary>
    private const string GitHubApiVersion = "2022-11-28";

    // ---- Types -----------------------------------------------------------------------

    /// <summary>What GitHub's answers leave to do about a repository.</summary>
    internal enum RepositoryDeletion
    {
        Delete,

        /// <summary>It is gone from the account it was made in.</summary>
        CountsAsDeleted,

        NotDeleted,
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The kept version sent again by <c>deploy.ps1 --put-back-version</c>,
    /// which reads its own token. Returns once the launcher and every process
    /// it started have ended.
    /// </summary>
    public bool PutBack(UndoPutBackRequest request) => _launcher is not null && _launcher.PutBack(request);

    /// <summary>GitHub's address for a repository (<c>owner/name</c>), or null when the text names none.</summary>
    private static string? RepositoryAddress(string repository)
    {
        string[] parts = repository.Split('/');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0) return null;
        return GitHubApi + "repos/" + Escaped(parts[0]) + "/" + Escaped(parts[1]);
    }

    /// <summary>The website's last commit read once: what is live, and whether its message is the one page's.</summary>
    private async Task<UndoWebsiteReadBack> ReadBackOnGitHubAsync(string site)
    {
        if (TokenFor(UndoDeployStep.GitHubPages) is not { } token || RepositoryAddress(site) is not { } repository)
            return new(new UndoWebsiteLive.NotAnswered(), false);
        (HttpStatusCode Status, string Body)? answer = await SendAsync(HttpMethod.Get, repository + "/commits/site", token).ConfigureAwait(false);
        if (answer is not { } given) return new(new UndoWebsiteLive.NotAnswered(), false);
        if (given.Status == HttpStatusCode.NotFound) return new(new UndoWebsiteLive.Nothing(), false);
        if (given.Status != HttpStatusCode.OK) return new(new UndoWebsiteLive.NotAnswered(), false);
        return LastCommitIn(given.Body);
    }

    /// <summary>GitHub's answer about one commit: its id, and whether it carries the one page's message, compared whole.</summary>
    internal static UndoWebsiteReadBack LastCommitIn(string body)
    {
        if (ObjectIn(body) is not { } read || TextIn(read, "sha") is not { } version) return new(new UndoWebsiteLive.NotAnswered(), false);
        string? message = read.TryGetProperty("commit", out JsonElement commit) && commit.ValueKind == JsonValueKind.Object ? TextIn(commit, "message") : null;
        return new(new UndoWebsiteLive.Version(version), string.Equals(message?.Trim(), UndoOnePage.CloudflareMessage, StringComparison.Ordinal));
    }

    /// <summary>
    /// The repository a new website is in, deleted on GitHub only after the two
    /// checks a deploy makes (<c>removingTheWebsite</c>): the token's account is
    /// the repository's owner, and the repository still has the number in the
    /// section's record. Null when deleted; else why not, for the support log.
    /// </summary>
    public async Task<string?> WhyTheRepositoryWasNotDeletedAsync(string repository, long number)
    {
        string? token = TokenFor(UndoDeployStep.GitHubPages);
        string? address = RepositoryAddress(repository);
        if (token is null || address is null) return WhyNotDeleted(hasToken: token is not null, hasAddress: address is not null, status: null);
        (HttpStatusCode Status, string Body)? account = await SendAsync(HttpMethod.Get, GitHubApi + "user", token).ConfigureAwait(false);
        if (account is not { Status: HttpStatusCode.OK } signedIn)
            return account is { } refused ? "the host answered " + Number((int)refused.Status) : "did not answer";
        (HttpStatusCode Status, string Body)? found = await SendAsync(HttpMethod.Get, address, token).ConfigureAwait(false);
        (RepositoryDeletion next, string? why) = DeletionOf(
            owner: repository.Split('/')[0], tokenIsFor: AccountIn(signedIn.Body), number: number,
            status: found is { } said ? (int)said.Status : null, foundNumber: found is { } one ? RepositoryNumberIn(one.Body) : null);
        if (next != RepositoryDeletion.Delete) return why;
        (HttpStatusCode Status, string Body)? deleted = await SendAsync(HttpMethod.Delete, address, token).ConfigureAwait(false);
        return WhyNotDeleted(hasToken: true, hasAddress: true, status: deleted is { } answered ? (int)answered.Status : null);
    }

    /// <summary>
    /// The account first, then the repository's number: either one wrong
    /// deletes nothing (<c>removingTheWebsiteCases</c>).
    /// <paramref name="status"/> is GitHub's answer about the repository, null for none.
    /// </summary>
    internal static (RepositoryDeletion Next, string? Why) DeletionOf(string owner, string? tokenIsFor, long number, int? status, long? foundNumber)
    {
        if (!string.Equals(owner, tokenIsFor, StringComparison.OrdinalIgnoreCase)) return (RepositoryDeletion.NotDeleted, "the token is for another account");
        if (status is not { } answered) return (RepositoryDeletion.NotDeleted, "did not answer");
        if (answered == 404) return (RepositoryDeletion.CountsAsDeleted, null);
        if (answered != 200) return (RepositoryDeletion.NotDeleted, "the host answered " + Number(answered));
        if (foundNumber != number) return (RepositoryDeletion.NotDeleted, "it is not the repository Plantoir made");
        return (RepositoryDeletion.Delete, null);
    }

    /// <summary>The account a token signs in as, in GitHub's answer about it.</summary>
    internal static string? AccountIn(string body) => ObjectIn(body) is { } read ? TextIn(read, "login") : null;

    /// <summary>The number GitHub gives a repository, in its answer about one or in a section's record.</summary>
    internal static long? RepositoryNumberIn(string body) =>
        ObjectIn(body) is { } read && read.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out long number)
            ? number
            : null;

    private static JsonElement? ObjectIn(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? TextIn(JsonElement read, string key) =>
        read.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static string Number(int status) => status.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
