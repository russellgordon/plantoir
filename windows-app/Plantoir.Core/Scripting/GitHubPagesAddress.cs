namespace Plantoir.Core.Scripting;

/// <summary>
/// How a website's address on GitHub Pages is shown to a teacher (#669:
/// <c>contracts/shared-rules.json</c>,
/// <c>githubPages.repository.addressRule</c>): the account in small letters,
/// without https:// and without the last slash. The mac's <c>GitHubPagesAddress</c>.
/// </summary>
public static class GitHubPagesAddress
{
    public static string Of(string owner, string repository) => owner.ToLowerInvariant() + ".github.io/" + repository;

    /// <summary>A finished deploy's address as it is shown: GitHub's by its rule, any other as it is.</summary>
    public static string Shown(string address)
    {
        const string start = "https://";
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? read) || !read.Host.EndsWith(".github.io", StringComparison.OrdinalIgnoreCase)
            || !address.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return address;
        return address[start.Length..].TrimEnd('/');
    }
}
