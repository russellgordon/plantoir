using System.Text.Json.Nodes;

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
/// one for one; read and written as the mac's <c>encoded</c> and
/// <c>decoded</c> (345 to 425) since W2.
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

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Equal when every field is, the checksums as a set.</summary>
    public bool Equals(SharedMediaHold? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Kind == other.Kind
            && string.Equals(Id, other.Id, StringComparison.Ordinal)
            && WrittenAt == other.WrittenAt
            && string.Equals(Host, other.Host, StringComparison.Ordinal)
            && Pid == other.Pid
            && Checksums.SetEquals(other.Checksums)
            && FinishedAt == other.FinishedAt;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, Id, WrittenAt, Host, Pid, Checksums.Count, FinishedAt);
    }

    /// <summary>
    /// The hold as the JSON both apps write (#912 W2, the mac's <c>SharedMediaHold.encoded</c>):
    /// keys in ordinal order, checksums sorted, <c>pid</c> and <c>finishedAt</c> for a pending list only.
    /// </summary>
    public byte[] Encode()
    {
        List<string> sorted = [];
        foreach (string checksum in Checksums)
        {
            sorted.Add(checksum);
        }
        sorted.Sort(StringComparer.Ordinal);
        JsonArray checksums = [];
        foreach (string checksum in sorted)
        {
            checksums.Add(checksum);
        }
        JsonObject hold = new()
        {
            ["format"] = SharedMediaList.FormatNumber,
            ["kind"] = KindText(Kind),
            ["id"] = Id,
            ["writtenAt"] = SharedMediaMoments.Text(WrittenAt),
            ["host"] = Host,
            ["sha256"] = checksums,
        };
        if (Kind == SharedMediaHoldKind.Pending)
        {
            hold["pid"] = Pid;
            if (FinishedAt is DateTimeOffset finished)
            {
                hold["finishedAt"] = SharedMediaMoments.Text(finished);
            }
        }
        return SharedMediaList.Written(hold);
    }

    /// <summary>
    /// Reads a pending or Undo list (#912 W2, the mac's <c>SharedMediaHold.decoded</c>), refusing
    /// another format number, an unknown kind, a missing field or a checksum that is not one.
    /// An Undo list's pid is 0.
    /// </summary>
    public static SharedMediaHold Decode(byte[] data)
    {
        JsonObject hold = SharedMediaList.ObjectIn(data);
        SharedMediaList.RequireFormat(hold);
        string? kindText = SharedMediaList.TextOf(hold, "kind");
        SharedMediaHoldKind kind;
        if (kindText == "pending")
        {
            kind = SharedMediaHoldKind.Pending;
        }
        else if (kindText == "undo")
        {
            kind = SharedMediaHoldKind.Undo;
        }
        else
        {
            throw SharedMediaList.Missing("kind");
        }
        string id = SharedMediaList.TextOf(hold, "id") ?? throw SharedMediaList.Missing("id");
        DateTimeOffset writtenAt = SharedMediaList.MomentOf(hold, "writtenAt") ?? throw SharedMediaList.Missing("writtenAt");
        string host = SharedMediaList.TextOf(hold, "host") ?? throw SharedMediaList.Missing("host");
        if (hold["sha256"] is not JsonArray checksumList)
        {
            throw SharedMediaList.Missing("sha256");
        }
        HashSet<string> checksums = new(StringComparer.Ordinal);
        foreach (JsonNode? node in checksumList)
        {
            if (node is not JsonValue value || !value.TryGetValue(out string? checksum))
            {
                throw SharedMediaList.Missing("sha256");
            }
            if (!SharedMediaList.IsChecksum(checksum))
            {
                throw new SharedMediaListException(SharedMediaListProblem.BadChecksum, checksum);
            }
            checksums.Add(checksum);
        }
        int pid = 0;
        DateTimeOffset? finishedAt = null;
        if (kind == SharedMediaHoldKind.Pending)
        {
            if (hold["pid"] is not JsonValue pidValue || !pidValue.TryGetValue(out long number))
            {
                throw SharedMediaList.Missing("pid");
            }
            pid = unchecked((int)number);
            if (SharedMediaList.TextOf(hold, "finishedAt") is string finishedText)
            {
                finishedAt = SharedMediaMoments.Read(finishedText) ?? throw SharedMediaList.Missing("finishedAt");
            }
        }
        return new SharedMediaHold
        {
            Kind = kind,
            Id = id,
            WrittenAt = writtenAt,
            Host = host,
            Pid = pid,
            Checksums = checksums,
            FinishedAt = finishedAt,
        };
    }

    private static string KindText(SharedMediaHoldKind kind)
    {
        return kind == SharedMediaHoldKind.Pending ? "pending" : "undo";
    }
}
