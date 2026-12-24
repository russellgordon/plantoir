using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// Which deploy of each section a teacher has already seen (#1089), so the
/// checkmark on its row stays until they go there, or leave when they were
/// already there: <c>sidebarRowMarks.seen</c>, the mac's <c>SectionVisits</c>.
/// </summary>
/// <remarks>
/// What is kept is the deploy's OWN time, never the time of the visit: a
/// stamp written by a computer whose clock is ahead is still seen once looked
/// at. Kept in the app's own state folder, for each working folder, course and
/// section. A file that is there and cannot be read when Plantoir opens is
/// never written over (#1037): what is seen then is held until Plantoir quits,
/// and the file keeps the times it had. Safe on any thread.
/// </remarks>
public sealed class SectionVisits
{
    private sealed record Seen(string Folder, string Course, int Section, DateTime PublishedAt);

    private sealed record Kept(DateTime KeptSince, List<Seen> SeenDeploys);

    private static readonly Lazy<SectionVisits> TheApps = new(() => new SectionVisits(AppDataRoot.Combine("section-visits.json"), DateTime.UtcNow));

    /// <summary>The app's own, for every window.</summary>
    public static SectionVisits Shared => TheApps.Value;

    /// <summary>A deploy has been seen, or a renamed course's times were copied. Raised outside the lock; a subscriber lets go on close.</summary>
    public event Action? Changed;

    private readonly string _file;
    private readonly object _gate = new();

    /// <summary>The file was there and refused when it was read, so nothing may write it whole.</summary>
    private readonly bool _couldNotBeRead;

    /// <summary>The latest deploy seen of each section. Under <see cref="_gate"/>.</summary>
    private readonly Dictionary<SectionKey, DateTime> _seen = new();

    /// <summary>When these times were first kept on this computer: a deploy before then is not news.</summary>
    public DateTime KeptSince { get; }

    public SectionVisits(string file, DateTime now)
    {
        _file = file;
        Kept? kept = null;
        try
        {
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(file);
            _couldNotBeRead = read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow;
            if (read.Outcome == HeldFiles.ReadOutcome.Read) kept = JsonSerializer.Deserialize<Kept>(HeldFiles.TextOf(read.Data!));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        KeptSince = (kept?.KeptSince ?? now).ToUniversalTime();
        foreach (Seen one in kept?.SeenDeploys ?? new List<Seen>())
            _seen[SectionKey.For(one.Folder, one.Course, one.Section)] = one.PublishedAt.ToUniversalTime();
        if (kept is null)
        {
            lock (_gate) Save();
        }
    }

    /// <summary>The latest deploy of the section that is not news.</summary>
    public DateTime SeenDeploy(string workingFolder, string courseCode, int section)
    {
        lock (_gate) return SeenUnderTheLock(SectionKey.For(workingFolder, courseCode, section));
    }

    private DateTime SeenUnderTheLock(SectionKey key) =>
        _seen.TryGetValue(key, out DateTime seen) && seen > KeptSince ? seen : KeptSince;

    /// <summary>A teacher has gone to the section, or left it: its last deploy is seen.</summary>
    public void NoteSeen(string workingFolder, string courseCode, string courseDirectory, int section)
    {
        if (SectionPublishState.ReadStamp(courseDirectory, section)?.PublishedAt.ToUniversalTime() is not { } published) return;
        SectionKey key = SectionKey.For(workingFolder, courseCode, section);
        lock (_gate)
        {
            if (published <= SeenUnderTheLock(key)) return;
            _seen[key] = published;
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>A renamed course keeps what was seen of its sections. The old code's times stay too, for an Undo of the rename.</summary>
    public void FollowRename(string workingFolder, string oldCode, string newCode, IEnumerable<int> sections)
    {
        lock (_gate)
        {
            foreach (int section in sections)
            {
                SectionKey now = SectionKey.For(workingFolder, newCode, section);
                if (_seen.TryGetValue(SectionKey.For(workingFolder, oldCode, section), out DateTime seen)) _seen[now] = seen;
                else _seen.Remove(now);
            }
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>Whole or not at all. One that cannot be written is still held until Plantoir quits. Under <see cref="_gate"/>.</summary>
    private void Save()
    {
        if (_couldNotBeRead) return;
        var seen = new List<Seen>();
        foreach (var (key, published) in _seen) seen.Add(new Seen(key.Folder, key.Course, key.Section, published));
        try
        {
            if (Path.GetDirectoryName(_file) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            AgentGuidance.WriteAtomically(_file, JsonSerializer.Serialize(new Kept(KeptSince, seen)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
