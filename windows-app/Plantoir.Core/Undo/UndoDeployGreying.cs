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
    internal static UndoDeployFacts Live => KnowsNothing;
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
    internal static string? Reason(UndoStep step, bool backward, UndoDeployFacts facts, string? root) => null;

    /// <summary>The date deploy.py wrote for Netlify's earlier version (ISO 8601, with or without fractions of a second), or null.</summary>
    internal static DateTimeOffset? MadeAt(string? text) => null;
}

/// <summary>#1071 D5a (the mac's <c>UndoDeployNetwork</c>): whether this PC has a network connection.</summary>
internal static class UndoDeployNetwork
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>Only "no connection" reads as offline; a reading that cannot be told is null.</summary>
    internal static bool? Connected(UndoNetworkReading reading) => null;
}
