namespace Plantoir.Core.Assist;

/// <summary>
/// How a lease file is read, for both kinds: a course's work lease
/// (<see cref="WorkLease"/>) and an import's (<c>ReferenceStaging</c>).
/// </summary>
internal static class LeaseFiles
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>What a test may watch, for its own flow of calls only.</summary>
    internal sealed class Seams
    {
        /// <summary>Called with the lease open for reading.</summary>
        internal Action<string>? LeaseIsOpen { get; init; }
    }

    internal static readonly AsyncLocal<Seams?> OfATest = new();

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A lease's text.</summary>
    internal static string Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        OfATest.Value?.LeaseIsOpen?.Invoke(path);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
