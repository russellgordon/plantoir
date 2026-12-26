using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>Says how many websites the Cloudflare account has; null when it cannot be learned. Never throws.</summary>
public interface ICloudflareWebsiteCount
{
    Task<int?> HowManyAsync();
}

/// <summary>
/// The Cloudflare row of Roll Over's last step (#723, ruling 244.2), as one
/// dialog holds it: the account's count is asked for once, as the dialog
/// opens, and the row is there when the answer is. Nothing waits for it, and
/// when there is no answer nothing is said. In the contract as
/// <c>shared-rules.json</c> → <c>fullCloudflareAccount.rollOverRow</c>.
/// </summary>
public sealed class RollOverCloudflareRow
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>In a run that keeps its state elsewhere (a UI test's), Cloudflare's answer is read from this file of that folder.</summary>
    public const string AnswerOfATestRun = "cloudflare-websites.json";

    private readonly bool _deploysToCloudflare;
    private readonly Task<int?> _websites;

    // ---- Computed properties -------------------------------------------------------

    /// <summary>Whether the answer is in, or none will come: <see cref="RowFor"/> then has the row at once, and before that it is late.</summary>
    public bool HasItsAnswer => _websites.IsCompleted;

    // ---- Initializer ---------------------------------------------------------------

    /// <summary>Asks at once, off the caller's thread: reading the token can wait on Windows. A course that does not deploy to Cloudflare asks nothing.</summary>
    internal RollOverCloudflareRow(Course course, ICloudflareWebsiteCount count)
    {
        _deploysToCloudflare = RollOverFromTheMenu.DeploysToCloudflare(course);
        _websites = _deploysToCloudflare ? Task.Run(() => count.HowManyAsync()) : Task.FromResult<int?>(null);
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The app's: Cloudflare itself, but never from a UI test's run.</summary>
    public static RollOverCloudflareRow AskedFor(Course course) =>
        new(course, AppDataRoot.IsRedirected
            ? new ACountInAFile(Path.Combine(AppDataRoot.Current, AnswerOfATestRun))
            : UndoWebsiteHostOverHttps.ForTheApp());

    /// <summary>The row for a rollover that sends <paramref name="websiteSent"/>, once the answer is in; null for none.</summary>
    public async Task<RollOverLastStep.Row?> RowFor(string? websiteSent) =>
        RollOverLastStep.CloudflareRow(await _websites, websiteSent == RollOverFromTheMenu.StartANewWebsite, _deploysToCloudflare);

    // ---- Types ------------------------------------------------------------------------

    private sealed class ACountInAFile(string path) : ICloudflareWebsiteCount
    {
        public Task<int?> HowManyAsync() =>
            Task.FromResult(File.Exists(path) ? UndoWebsiteHostOverHttps.CountIn(File.ReadAllText(path)) : null);
    }
}
