using ModelContextProtocol.Protocol;

namespace Plantoir.Mcp;

/// <summary>
/// The changes an assistant sends are carried out one at a time (#1096). The
/// server's library starts every call at once, side by side, and one
/// <see cref="Plantoir.Core.Assist.AssistWorkspace"/> answers them all: two
/// changes together landed in one entry under the first one's name, so "undo
/// that" took back both. The mac gives each change its own entry too; it
/// records a finished change in one piece on its main actor.
/// </summary>
/// <remarks>
/// <para><b>A question never waits</b>: a read-only tool runs at once, whatever
/// change or deploy is under way.</para>
/// <para>The turn is awaited, never blocked on, and is held for the whole
/// change: the checks in front of the tool, the tool, and what is said after
/// it, so each is judged with the change before it finished. A call cancelled
/// while it waits leaves with nothing done.</para>
/// </remarks>
public sealed class ChangesInTurn
{
    /// <summary>
    /// Not marked read-only, and still a question: "what does publishing
    /// mean?" writes no file, only that this conversation has been told.
    /// </summary>
    public static readonly IReadOnlySet<string> StillAQuestion =
        new HashSet<string>(StringComparer.Ordinal) { "explain_publishing" };

    /// <summary>The tools that never wait, off each tool's own ReadOnly flag: a tool added later waits until it says it only reads.</summary>
    private static readonly Lazy<IReadOnlySet<string>> Questions = new(() =>
        ReferenceWriteGate.ServedTools().Where(tool => tool.Value).Select(tool => tool.Key)
            .Concat(StillAQuestion).ToHashSet(StringComparer.Ordinal));

    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>Whether <paramref name="tool"/> waits its turn.</summary>
    public static bool IsAChange(string? tool) => tool is null || !Questions.Value.Contains(tool);

    /// <summary>Runs one call: a question at once, a change when every change before it has finished.</summary>
    public async Task<CallToolResult> Answer(string? tool, Func<Task<CallToolResult>> work, CancellationToken cancellation)
    {
        if (!IsAChange(tool)) return await work();
        await _turn.WaitAsync(cancellation);
        try
        {
            // Cancelled at the moment its turn came: most tools do not look at the token themselves.
            cancellation.ThrowIfCancellationRequested();
            return await work();
        }
        finally { _turn.Release(); }
    }
}
