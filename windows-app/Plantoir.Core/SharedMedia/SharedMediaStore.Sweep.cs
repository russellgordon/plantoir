namespace Plantoir.Core.SharedMedia;

/// <summary>The sweep (#912 W7a): stubs for the tests-first commit.</summary>
public sealed partial class SharedMediaStore
{
    public sealed record SweepResult(SharedMediaSweepRule.KeptEverything? KeptEverything, int FilesDeleted,
                                     int ListsRemoved, int FilesFoundUnneededForTheFirstTime, int LeftoversRemoved);

    public sealed record SweepRecord
    {
        public IReadOnlyDictionary<string, DateTimeOffset> UnneededSince { get; init; } =
            new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        public bool Shared { get; init; }

        public IReadOnlyDictionary<string, DateTimeOffset> ListsFirstSeen { get; init; } =
            new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        public static SweepRecord Read(byte[]? data) => throw new NotImplementedException();

        public static byte[] Encode(SharedMediaSweepRule.Decision decision, string computer) => throw new NotImplementedException();
    }

    public string SweepRecordPath => Path.Combine(StoreFolder, SharedMediaNames.SweepRecordOf(_computer));

    public SweepResult Sweep() => throw new NotImplementedException();
}
