namespace Plantoir.Core.SharedMedia;

/// <summary>Which kind of hold a list in the store is (#912 W1): the mac's <c>SharedMediaHold.Kind</c>.</summary>
public enum SharedMediaHoldKind
{
    /// <summary>A backup being written (<c>pending/</c>), or one that finished a moment ago.</summary>
    Pending,

    /// <summary>A step on the Undo list (<c>lists/undo-&lt;step&gt;.json</c>).</summary>
    Undo,
}

/// <summary>
/// A pending or Undo list of the shared Media store (#912 W1): the fields of
/// the mac's <c>SharedMediaHold</c> (<c>SharedMediaList.swift</c> 300 to 345),
/// one for one. Fields only: reading and writing it are W2's.
/// </summary>
public sealed record SharedMediaHold
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Pending (a backup being written) or Undo (a step on the Undo list).</summary>
    public required SharedMediaHoldKind Kind { get; init; }

    /// <summary>The backup's or step's identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The moment the list says it was written, in UTC.</summary>
    public required DateTimeOffset WrittenAt { get; init; }

    /// <summary>The computer that wrote it.</summary>
    public required string Host { get; init; }

    /// <summary>The process that wrote it, on <see cref="Host"/>.</summary>
    public required int Pid { get; init; }

    /// <summary>The checksums it keeps.</summary>
    public required IReadOnlySet<string> Checksums { get; init; }

    /// <summary>For a pending list: when its backup finished, or null while it is being written.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    public byte[] Encode() => throw new NotImplementedException();

    public static SharedMediaHold Decode(byte[] data) => throw new NotImplementedException();
}
