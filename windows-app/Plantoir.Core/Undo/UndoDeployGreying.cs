using System.Globalization;
using System.Reflection;

namespace Plantoir.Core.Undo;

/// <summary>What the network says now, as the menu reads it (the mac's <c>NWPathMonitor</c> status).</summary>
internal enum UndoNetworkReading { NoConnection, Connected, CannotTell }

/// <summary>
/// #1071 D5a (the mac's <c>UndoDeployFacts</c>): what is known on this PC when
/// the Edit menu's state is worked out, each fact null when it cannot be told
/// (a fact that cannot be told never greys). Read off the UI thread, at the
/// refresh points only. A token is asked by presence alone, never read.
/// </summary>
internal sealed record UndoDeployFacts(
    Func<bool?> IsConnected,
    Func<string, string?, bool?> HasToken,
    Func<DateTimeOffset?> Now)
{
    // ---- Computed properties ---------------------------------------------------------

    /// <summary>Every fact "cannot tell": nothing is greyed by them.</summary>
    internal static UndoDeployFacts KnowsNothing => new(() => null, (destination, root) => null, () => null);

    /// <summary>
    /// The app's own: the network, Credential Manager's deploy credentials
    /// (presence only) and the clock. Under the test host it knows nothing,
    /// so no test reads this PC's credentials or network.
    /// </summary>
    internal static UndoDeployFacts Live => IsTheTestHost
        ? KnowsNothing
        : new(UndoDeployNetwork.IsConnected, UndoDeployTokens.IsSaved, () => DateTimeOffset.UtcNow);

    /// <summary>Whether this process is the test host (xUnit loaded), as the mac's <c>RealHome.isInsideTestBundle</c>.</summary>
    internal static bool IsTheTestHost
    {
        get
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string? name = assembly.GetName().Name;
                if (name is not null && name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}

/// <summary>
/// #1071 D5a (the mac's <c>UndoDeployGreying</c>): the reason line under a
/// greyed Undo Deploy or Redo Deploy, from the facts known now
/// (<c>undo.deployStep.greyed</c>): the first web-host leg in op order that
/// has one gives the one line; a folder leg needs none of these.
/// </summary>
internal static class UndoDeployGreying
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>The line for <paramref name="step"/> going that way, or null when nothing known beforehand stops it (and for any step that is not a deploy).</summary>
    internal static string? Reason(UndoStep step, bool backward, UndoDeployFacts facts, string? root)
    {
        if (step.ActionKey != UndoDeployOffer.DeployActionKey) return null;
        bool redo = !backward;
        // Asked once for the step, and only when a web-host leg needs it.
        bool? connected = null;
        bool connectedAsked = false;
        DateTimeOffset? now = null;
        bool nowAsked = false;
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.External || op.Target is not { } target) continue;
            if (UndoDeployStep.DestinationOf(target) is not { } destination || !UndoDeployStep.WebHosts.Contains(destination)) continue;
            int section = UndoDeployStep.SectionNumberOf(target) ?? (step.Section is { } number ? (int)number : 1);
            if (!connectedAsked)
            {
                connected = facts.IsConnected();
                connectedAsked = true;
            }
            // The token is asked only when connected: offline says so first.
            bool tokenInSettings = true;
            if (connected != false) tokenInSettings = facts.HasToken(destination, root) ?? true;
            if (!nowAsked)
            {
                now = facts.Now();
                nowAsked = true;
            }
            // With no time known, the earlier version's age is not judged.
            DateTimeOffset? beforeCreated = now is null ? null : MadeAt(op.BeforeCreated);
            var situation = new UndoDeploySituation(
                Connected: connected ?? true,
                TokenInSettings: tokenInSettings,
                BeforeCreated: beforeCreated,
                // Known only by reading the host, which the menu never does (D5b).
                ChangedAfterTheUndo: false,
                Now: now ?? DateTimeOffset.UtcNow);
            if (UndoDeployStep.GreyedReason(destination, redo, section, situation) is { } line) return line;
        }
        return null;
    }

    /// <summary>The date deploy.py wrote for Netlify's earlier version (ISO 8601, with or without fractions of a second), or null.</summary>
    internal static DateTimeOffset? MadeAt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] forms = ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];
        if (DateTimeOffset.TryParseExact(text, forms, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset made)) return made;
        return null;
    }
}

/// <summary>#1071 D5a (the mac's <c>UndoDeployNetwork</c>): whether this PC has a network connection.</summary>
internal static class UndoDeployNetwork
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>Only "no connection" reads as offline; a reading that cannot be told is null.</summary>
    internal static bool? Connected(UndoNetworkReading reading) => reading switch
    {
        UndoNetworkReading.NoConnection => false,
        UndoNetworkReading.Connected => true,
        _ => null,
    };

    /// <summary>The system's answer now: no network interface up is no connection (a captive portal reads as connected, and the move finds the truth).</summary>
    internal static UndoNetworkReading Read()
    {
        try
        {
            return System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() ? UndoNetworkReading.Connected : UndoNetworkReading.NoConnection;
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            return UndoNetworkReading.CannotTell;
        }
    }

    /// <summary>The app's fact: connected, offline, or null when it cannot tell.</summary>
    internal static bool? IsConnected() => Connected(Read());
}

/// <summary>
/// #1071 D5a (the mac's <c>UndoDeployTokens</c>): whether the deploy token for
/// a host is saved, by presence alone: Credential Manager is asked whether the
/// credential is there and holds anything; the secret is never copied, kept,
/// logged, compared or passed on.
/// </summary>
internal static class UndoDeployTokens
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// True when the token is saved; false when it is not; null when it cannot
    /// be told (not Windows, a store that cannot be read). A Netlify token is
    /// also present while the working folder still has deploy.ps1's legacy
    /// <c>courses\.internal\tokens.json</c>, which the next deploy reads and
    /// moves into Credential Manager.
    /// </summary>
    internal static bool? IsSaved(string destination, string? root)
    {
        string? target = destination switch
        {
            "netlify" => UndoWebsiteSecrets.NetlifyTokenTarget,
            "cloudflare_pages" => UndoWebsiteSecrets.CloudflareTokenTarget,
            UndoDeployStep.GitHubPages => UndoWebsiteSecrets.GitHubTokenTarget,
            _ => null,
        };
        if (target is null) return null;
        bool? saved = UndoCredentialManager.IsSaved(target);
        if (saved != false) return saved;
        if (destination == "netlify" && root is not null && LegacyTokensFileIsThere(root)) return true;
        return false;
    }

    private static bool LegacyTokensFileIsThere(string root)
    {
        try
        {
            return File.Exists(Path.Combine(root, "courses", ".internal", "tokens.json"));
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
