namespace Plantoir.Core.Undo;

/// <summary>
/// What a web host shows live for one site now (#1071 D3a1, the mac's
/// <c>UndoWebsiteLive</c>): a version, nothing (the site is gone), or no
/// answer (no token, no internet, the host down).
/// </summary>
internal abstract record UndoWebsiteLive
{
    private UndoWebsiteLive() { }

    internal sealed record Version(string Id) : UndoWebsiteLive;

    internal sealed record Nothing : UndoWebsiteLive;

    internal sealed record NotAnswered : UndoWebsiteLive;
}

/// <summary>
/// The one seam to a web host (#1071 D3a1, the mac's <c>UndoWebsiteHost</c>):
/// what a site shows live, and making an earlier version live by the host's
/// own roll-back. <see cref="LiveAheadAsync"/> is the reading taken before the
/// list's lock, awaited, never blocking a thread. No test reaches a real host:
/// the default is <see cref="UndoNoWebsiteHost"/>; the real host is D3a2's.
/// </summary>
internal interface IUndoWebsiteHost
{
    UndoWebsiteLive Live(string destination, string site);

    /// <summary>True only when the host says the version is live now.</summary>
    bool MakeLive(string destination, string site, string version);

    Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site);

    /// <summary>
    /// #949 S7c1 (the mac's <c>whyTheSiteWasNotDeleted</c>): asks the host to
    /// delete the site; null when it is deleted (one already gone counts),
    /// else why not for the support log, never a token or an address. A host
    /// that cannot delete calls nothing and says "the host did not delete it".
    /// </summary>
    Task<string?> WhyTheSiteWasNotDeletedAsync(string destination, string site) =>
        Task.FromResult<string?>("the host did not delete it");
}

/// <summary>No host: it answers nothing and calls nothing, so every website op is cannot tell and its Undo is refused, the list kept.</summary>
internal sealed class UndoNoWebsiteHost : IUndoWebsiteHost
{
    public UndoWebsiteLive Live(string destination, string site) => new UndoWebsiteLive.NotAnswered();

    public bool MakeLive(string destination, string site, string version) => false;

    public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) =>
        Task.FromResult<UndoWebsiteLive>(new UndoWebsiteLive.NotAnswered());

    public Task<string?> WhyTheSiteWasNotDeletedAsync(string destination, string site) => Task.FromResult<string?>("did not answer");
}

/// <summary>
/// What each site was read to show before the list's lock was taken, and after
/// each roll-back this move made (the mac's <c>UndoWebsiteReadings</c>).
/// Shared between the read-ahead and the move's thread, so every read and
/// write goes through one lock.
/// </summary>
internal sealed class UndoWebsiteReadings
{
    // MARK: - Stored properties

    private readonly object _guard = new();
    private readonly Dictionary<string, UndoWebsiteLive> _shows = new(StringComparer.Ordinal);

    // MARK: - Functions

    internal UndoWebsiteLive? Reading(string destination, string site)
    {
        lock (_guard)
        {
            return _shows.TryGetValue(destination + "/" + site, out UndoWebsiteLive? live) ? live : null;
        }
    }

    /// <summary>Null forgets the reading: what the site shows now is not known.</summary>
    internal void Note(string destination, string site, UndoWebsiteLive? live)
    {
        lock (_guard)
        {
            if (live is null) _shows.Remove(destination + "/" + site);
            else _shows[destination + "/" + site] = live;
        }
    }
}

/// <summary>
/// The host as the check and the swap see it inside the lock (the mac's
/// <c>UndoWebsiteReadAheadHost</c>): a site read ahead answers from the
/// reading, never the host; a roll-back the host takes is noted as the version
/// made live, one it turns down forgets the reading. Only a site never read
/// ahead (recovery of a step cut off) is read from the host there.
/// </summary>
internal sealed class UndoWebsiteReadAheadHost(IUndoWebsiteHost host, UndoWebsiteReadings readings) : IUndoWebsiteHost
{
    // MARK: - Functions

    public UndoWebsiteLive Live(string destination, string site) =>
        readings.Reading(destination, site) ?? host.Live(destination, site);

    public bool MakeLive(string destination, string site, string version)
    {
        bool made = host.MakeLive(destination, site, version);
        readings.Note(destination, site, made ? new UndoWebsiteLive.Version(version) : null);
        return made;
    }

    public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) => host.LiveAheadAsync(destination, site);
}

/// <summary>A <c>website:</c> target read and set through the host (the mac's <c>UndoWebsitePlace</c>).</summary>
internal static class UndoWebsitePlace
{
    // MARK: - Functions

    internal static string SiteKey(string destination) => destination == "netlify" ? "site" : "project";

    internal static (string Site, string Version)? PartsOf(UndoJson? value, string destination)
    {
        if (value is not UndoJson.Members members || !UndoDeployStep.IsAVersion(value, SiteKey(destination))) return null;
        string site = ((UndoJson.Text)members.Items[SiteKey(destination)]).Value;
        string version = ((UndoJson.Text)members.Items["version"]).Value;
        return (site, version);
    }

    private static string? WebHostOf(string target) =>
        UndoDeployStep.DestinationOf(target) is { } destination && UndoDeployStep.WebHosts.Contains(destination) ? destination : null;

    /// <summary>The live version of the site <paramref name="value"/> names, in the op's own shape; no answer is cannot tell, a site gone is not set.</summary>
    internal static UndoExternalReading Read(string target, UndoJson? value, IUndoWebsiteHost host)
    {
        if (WebHostOf(target) is not { } destination || PartsOf(value, destination) is not { } named) return UndoExternalReading.Unknown;
        return host.Live(destination, named.Site) switch
        {
            UndoWebsiteLive.Version live => UndoExternalReading.Holding(VersionOf(live.Id, named.Site, destination)),
            UndoWebsiteLive.Nothing => UndoExternalReading.Unset,
            _ => UndoExternalReading.Unknown,
        };
    }

    internal static UndoJson VersionOf(string version, string site, string destination) =>
        new UndoJson.Members(new Dictionary<string, UndoJson>(StringComparer.Ordinal)
        {
            [SiteKey(destination)] = new UndoJson.Text(site),
            ["version"] = new UndoJson.Text(version),
        });

    internal static bool Write(string target, UndoJson? value, IUndoWebsiteHost host)
    {
        if (WebHostOf(target) is not { } destination || PartsOf(value, destination) is not { } named) return false;
        return host.MakeLive(destination, named.Site, named.Version);
    }
}

/// <summary>
/// The places one Undo or Redo moves through (the mac's <c>UndoMovePlaces</c>):
/// the app's own (<see cref="UndoAppExternalPlaces"/>) for every other family,
/// and the <c>website:</c> family through the host. Its websites are read
/// ahead (<see cref="ReadAheadAsync"/>) before the list's lock is taken; inside
/// it, the check and the swap read them through <see cref="UndoWebsiteReadAheadHost"/>.
/// </summary>
internal sealed class UndoMovePlaces : IUndoExternalPlaces
{
    // MARK: - Stored properties

    private readonly IUndoExternalPlaces _base;
    private readonly IUndoWebsiteHost _website;
    private readonly UndoWebsiteReadings _readings = new();

    // MARK: - Initializer

    internal UndoMovePlaces(IUndoExternalPlaces? basePlaces, IUndoWebsiteHost website)
    {
        _base = basePlaces ?? new UndoAppExternalPlaces();
        _website = website;
    }

    // MARK: - Computed properties

    /// <summary>The places of every other family (a settling started from inside a move uses them, not the move's readings).</summary>
    internal IUndoExternalPlaces Base => _base;

    private IUndoWebsiteHost HostInsideTheLock => new UndoWebsiteReadAheadHost(_website, _readings);

    // MARK: - Functions

    /// <summary>Each web host's site the step names, read once, before the lock (#1071 D3a1; D4b's MEDIUM 2).</summary>
    internal async Task ReadAheadAsync(UndoStep step)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.External || op.Target is not { } target || !UndoDeployStep.IsWebsiteTarget(target)) continue;
            if (UndoDeployStep.DestinationOf(target) is not { } destination || !UndoDeployStep.WebHosts.Contains(destination)) continue;
            (string Site, string Version)? named = UndoWebsitePlace.PartsOf(op.ValueAfter, destination) ?? UndoWebsitePlace.PartsOf(op.ValueBefore, destination);
            if (named is not { } site || _readings.Reading(destination, site.Site) is not null) continue;
            UndoWebsiteLive live = await _website.LiveAheadAsync(destination, site.Site).ConfigureAwait(false);
            _readings.Note(destination, site.Site, live);
        }
    }

    /// <summary>A website is read only with the site its op names (<see cref="ReadWebsite"/>).</summary>
    public UndoExternalReading Read(string target) =>
        UndoDeployStep.IsWebsiteTarget(target) ? UndoExternalReading.Unknown : _base.Read(target);

    public UndoExternalReading ReadWebsite(string target, UndoJson? expecting) => UndoWebsitePlace.Read(target, expecting, HostInsideTheLock);

    public bool Write(string target, UndoJson? value) =>
        UndoDeployStep.IsWebsiteTarget(target) ? UndoWebsitePlace.Write(target, value, HostInsideTheLock) : _base.Write(target, value);
}
