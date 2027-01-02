using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;

namespace Plantoir.Mcp;

/// <summary>
/// The changes an assistant sends are carried out one at a time (#1096). The
/// server's library starts every call at once, side by side, and one
/// <see cref="AssistWorkspace"/> answers them all: two changes together landed
/// in one entry under the first one's name, so "undo that" took back both. The
/// mac gives each change its own entry too; it records a finished change in
/// one piece on its main actor.
/// </summary>
/// <remarks>
/// <para><b>Held only while the change writes.</b> The turn covers the checks
/// in front of the tool, the change and its entry. A preview built after it is
/// built with the turn given back (<see cref="AssistTurn"/>), and a deploy or
/// a rebuild never takes it, so "undo that" and calling off a deploy are
/// carried out while one runs, as on the mac.</para>
/// <para><b>A question never waits.</b> The turn is awaited, never blocked on.
/// A change still waiting when its call is cancelled, or when the assistant
/// has gone, leaves with nothing done.</para>
/// </remarks>
/// <param name="assistantHasGone">Cancelled when the assistant's side of the connection closes: the library then waits for the calls it has started, and cancels none.</param>
public sealed class ChangesInTurn(AssistWorkspace workspace, CancellationToken assistantHasGone = default)
{
    /// <summary>
    /// Not marked read-only, and never waiting: "what does publishing mean?"
    /// writes no file, and a deploy and a rebuild change no page and make no
    /// entry. Two builds of one section are the launchers' own to refuse.
    /// <c>typeset_pdf</c> makes a PDF outside every course, for up to minutes
    /// (#1254).
    /// </summary>
    public static readonly IReadOnlySet<string> NeedsNoTurn =
        new HashSet<string>(StringComparer.Ordinal) { "explain_publishing", "deploy_section", "rebuild_preview", "typeset_pdf" };

    /// <summary>The tools that never wait: each one whose own flag says it only reads, and the four above. A tool added later waits.</summary>
    private static readonly Lazy<IReadOnlySet<string>> NeverWaits = new(() =>
        ReferenceWriteGate.ServedTools().Where(tool => tool.Value).Select(tool => tool.Key)
            .Concat(NeedsNoTurn).ToHashSet(StringComparer.Ordinal));

    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>A test's, called between a change's turn coming and its last look at whether it was cancelled; null in the server.</summary>
    internal Action? AsItsTurnComes { get; init; }

    /// <summary>Whether <paramref name="tool"/> waits its turn.</summary>
    public static bool WaitsItsTurn(string? tool) => tool is null || !NeverWaits.Value.Contains(tool);

    /// <summary>Runs one call: a change when every change before it has been made, anything else at once.</summary>
    public async Task<CallToolResult> Answer(string? tool, Func<Task<CallToolResult>> work, CancellationToken cancellation)
    {
        if (!WaitsItsTurn(tool)) return await work();
        // Only a change that has to wait is given up when the assistant goes:
        // one whose turn is free is made, as it always was.
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(cancellation, assistantHasGone);
        CancellationToken stops = cancellation;
        if (!await _turn.WaitAsync(0, cancellation))
        {
            stops = leaving.Token;
            await _turn.WaitAsync(stops);
        }
        var turn = new AssistTurn(workspace, () => _turn.Release());
        try
        {
            AsItsTurnComes?.Invoke();
            // Cancelled at the moment its turn came: most tools do not look at the token themselves.
            stops.ThrowIfCancellationRequested();
            workspace.TurnOfTheCall = turn;
            return await work();
        }
        finally { turn.GiveBack(); }
    }
}
