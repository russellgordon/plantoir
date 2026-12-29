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

/// <summary>One read of a site (#1071 D4c3): what it shows live, and whether that version carries the one page's message.</summary>
internal sealed record UndoWebsiteReadBack(UndoWebsiteLive Live, bool CarriesTheOnePagesMessage)
{
    /// <summary>The version of the one page live on the site, or null: something else is live, or the host did not answer.</summary>
    internal string? OnePage => CarriesTheOnePagesMessage && Live is UndoWebsiteLive.Version { Id: { Length: > 0 } id } ? id : null;
}

/// <summary>
/// One version of a GitHub Pages website to send again, and what is needed to
/// (#669, the mac's <c>UndoPutBackRequest</c>): GitHub keeps no earlier version,
/// so it comes from the folder the deploy kept it in.
/// </summary>
/// <param name="Repository">The repository, <c>owner/name</c>.</param>
/// <param name="Replacing">The version the website shows now, which this one takes the place of.</param>
/// <param name="KeptIn">The full path of the folder the deploy kept what it replaced in.</param>
internal sealed record UndoPutBackRequest(string WorkingFolder, string CourseCode, int Section, string Repository,
                                          string Version, string Replacing, string KeptIn);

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

    /// <summary>
    /// #669 (the mac's <c>putBack</c>): sends the version kept on this PC to
    /// GitHub Pages again. True only when GitHub has it. The default sends nothing.
    /// </summary>
    bool PutBack(UndoPutBackRequest request) => false;

    Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site);

    /// <summary>
    /// #1071 D4c1 (the mac's <c>standIn</c>): uploads the one page
    /// <paramref name="page"/> holds to <paramref name="site"/>, keeping its
    /// address, and answers the version it made, or null when it could not.
    /// Netlify's upload is a draft that <see cref="MakeLive"/> makes live;
    /// Cloudflare Pages' is live at once. The default makes nothing.
    /// </summary>
    string? StandIn(string destination, string site, UndoOnePage page) => null;

    /// <summary>#1071 D4c1 (the mac's <c>standInAhead</c>): <see cref="StandIn"/>, awaited: Netlify's draft, uploaded before the list's lock.</summary>
    Task<string?> StandInAheadAsync(string destination, string site, UndoOnePage page) =>
        Task.FromResult(StandIn(destination, site, page));

    /// <summary>
    /// #1071 D4c3 (the mac's <c>onePageLive</c>): what <paramref name="site"/>
    /// shows live and whether it carries the one page's message
    /// (<see cref="UndoOnePage.CloudflareMessage"/>, matched whole), out of ONE
    /// read, so the two never disagree and a host that did not answer is known
    /// as that. Cloudflare Pages only: how a lost upload's answer, or a cut-off
    /// Undo whose lines name no page, knows Plantoir's own page. The default
    /// knows no message.
    /// </summary>
    UndoWebsiteReadBack ReadBack(string destination, string site) => new(Live(destination, site), false);

    /// <summary><see cref="ReadBack"/>, awaited without holding a thread (recovery's asking, before the list's lock).</summary>
    async Task<UndoWebsiteReadBack> ReadBackAsync(string destination, string site) =>
        new(await LiveAheadAsync(destination, site).ConfigureAwait(false), false);

    /// <summary>
    /// #949 S7c1 (the mac's <c>whyTheSiteWasNotDeleted</c>): asks the host to
    /// delete the site; null when it is deleted (one already gone counts),
    /// else why not for the support log, never a token or an address. A host
    /// that cannot delete calls nothing and says "the host did not delete it".
    /// </summary>
    Task<string?> WhyTheSiteWasNotDeletedAsync(string destination, string site) =>
        Task.FromResult<string?>("the host did not delete it");

    /// <summary>
    /// The same for a GitHub repository (<c>owner/name</c>), deleted only while
    /// it still has the number GitHub gave the one Plantoir made (#669, the
    /// mac's <c>whyTheRepositoryWasNotDeleted</c>).
    /// </summary>
    Task<string?> WhyTheRepositoryWasNotDeletedAsync(string repository, long number) =>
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

    public bool PutBack(UndoPutBackRequest request)
    {
        bool made = host.PutBack(request);
        readings.Note(UndoDeployStep.GitHubPages, request.Repository, made ? new UndoWebsiteLive.Version(request.Version) : null);
        return made;
    }

    public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) => host.LiveAheadAsync(destination, site);

    public string? StandIn(string destination, string site, UndoOnePage page) => host.StandIn(destination, site, page);

    public Task<string?> StandInAheadAsync(string destination, string site, UndoOnePage page) => host.StandInAheadAsync(destination, site, page);

    public UndoWebsiteReadBack ReadBack(string destination, string site) => host.ReadBack(destination, site);

    public Task<UndoWebsiteReadBack> ReadBackAsync(string destination, string site) => host.ReadBackAsync(destination, site);
}

/// <summary>A <c>website:</c> target read and set through the host (the mac's <c>UndoWebsitePlace</c>).</summary>
internal static class UndoWebsitePlace
{
    // MARK: - Functions

    internal static string SiteKey(string destination) => UndoDeployStep.SiteKey(destination);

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
/// Where each GitHub Pages leg of a move keeps what it replaces, by its target
/// (#669, the mac's <c>UndoKeptWebsites</c>). The read-ahead and the move's
/// thread both reach it, so every read and write goes through one lock.
/// </summary>
internal sealed class UndoKeptWebsites
{
    // MARK: - Stored properties

    internal sealed record Place(string WorkingFolder, string KeptIn);

    private readonly object _guard = new();
    private readonly Dictionary<string, Place> _places = new(StringComparer.Ordinal);

    // MARK: - Functions

    internal void Note(string target, string workingFolder, string keptIn)
    {
        lock (_guard) _places[target] = new Place(workingFolder, keptIn);
    }

    internal Place? PlaceOf(string target)
    {
        lock (_guard) return _places.TryGetValue(target, out Place? found) ? found : null;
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
    private readonly UndoStandIns _standIns = new();
    private readonly UndoKeptWebsites _keptWebsites = new();
    private readonly Func<string, string>? _buildsRootFor;

    // MARK: - Initializer

    /// <param name="buildsRootFor">Where a first deploy's one page is made (#1071 D4c1): the working folder's builds folder; a test passes its own.</param>
    internal UndoMovePlaces(IUndoExternalPlaces? basePlaces, IUndoWebsiteHost website, Func<string, string>? buildsRootFor = null)
    {
        _base = basePlaces ?? new UndoAppExternalPlaces();
        _website = website;
        _buildsRootFor = buildsRootFor;
    }

    // MARK: - Computed properties

    /// <summary>The places of every other family (a settling started from inside a move uses them, not the move's readings).</summary>
    internal IUndoExternalPlaces Base => _base;

    private IUndoWebsiteHost HostInsideTheLock => new UndoWebsiteReadAheadHost(_website, _readings);

    // MARK: - Functions

    /// <summary>
    /// Each web host's site the step names, read once, before the lock (#1071
    /// D3a1; D4b's MEDIUM 2). Undoing (<paramref name="standingIn"/>), a first
    /// deploy whose website still shows it has its one page uploaded to Netlify
    /// now as a draft (#1071 D4c1, the mac's <c>readAhead(_:standingIn:)</c>),
    /// so inside the lock it is only made live.
    /// </summary>
    internal async Task ReadAheadAsync(UndoStep step, bool standingIn = false)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.External || op.Target is not { } target || !UndoDeployStep.IsWebsiteTarget(target)) continue;
            if (UndoDeployStep.DestinationOf(target) is not { } destination || !UndoDeployStep.WebHosts.Contains(destination)) continue;
            if (op.KeptIn is { } keptIn && step.WorkingFolder is { } ownFolder && UndoReach.Root(ownFolder, TimeProvider.System) is { } root)
                _keptWebsites.Note(target, root, Path.Combine(root, keptIn.Replace('/', Path.DirectorySeparatorChar)));
            (string Site, string Version)? named = UndoWebsitePlace.PartsOf(op.ValueAfter, destination) ?? UndoWebsitePlace.PartsOf(op.ValueBefore, destination);
            if (named is not { } site || _readings.Reading(destination, site.Site) is not null) continue;
            UndoWebsiteLive live = await _website.LiveAheadAsync(destination, site.Site).ConfigureAwait(false);
            _readings.Note(destination, site.Site, live);
        }
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.External || op.ValueBefore is not UndoJson.Null || op.Target is not { } target || !UndoDeployStep.IsWebsiteTarget(target)) continue;
            if (UndoDeployStep.DestinationOf(target) is not { } destination || UndoWebsitePlace.PartsOf(op.ValueAfter, destination) is not { } named) continue;
            if (step.WorkingFolder is not { } stepFolder || UndoReach.Root(stepFolder, TimeProvider.System) is not { } workingFolder) continue;
            _standIns.NoteFirstDeploy(target, new UndoStandIns.FirstDeploy(workingFolder, named.Site, named.Version, _keptWebsites.PlaceOf(target)?.KeptIn));
            bool showsThisDeploy = _readings.Reading(destination, named.Site) is UndoWebsiteLive.Version shown && shown.Id == named.Version;
            if (!standingIn || destination != "netlify" || !showsThisDeploy || _standIns.Draft(target) is not null) continue;
            if (await UploadTheOnePageAheadAsync(target, destination, named.Site).ConfigureAwait(false) is not { } version) continue;
            _standIns.NoteDraft(target, UndoWebsitePlace.VersionOf(version, named.Site, destination));
        }
    }

    /// <summary>What a site was read to show by recovery's read-back: kept, so the read-ahead does not read it a second time.</summary>
    internal void NoteTheReadBack(string destination, string site, UndoWebsiteLive live) => _readings.Note(destination, site, live);

    /// <summary>The one page made, uploaded through the host, and removed once the upload has ended.</summary>
    private string? UploadTheOnePage(string target, string destination, string site)
    {
        if (_standIns.FirstDeployOf(target) is not { } firstDeploy || UndoOnePage.For(target, firstDeploy.WorkingFolder, _buildsRootFor) is not { } page) return null;
        page.KeptIn = firstDeploy.KeptIn;
        try
        {
            return page.Make() ? HostInsideTheLock.StandIn(destination, site, page) : null;
        }
        finally
        {
            page.Remove();
        }
    }

    /// <summary><see cref="UploadTheOnePage"/>, awaited without holding a thread (Netlify's draft, before the lock).</summary>
    private async Task<string?> UploadTheOnePageAheadAsync(string target, string destination, string site)
    {
        if (_standIns.FirstDeployOf(target) is not { } firstDeploy || UndoOnePage.For(target, firstDeploy.WorkingFolder, _buildsRootFor) is not { } page) return null;
        try
        {
            return page.Make() ? await HostInsideTheLock.StandInAheadAsync(destination, site, page).ConfigureAwait(false) : null;
        }
        finally
        {
            page.Remove();
        }
    }

    /// <summary>
    /// A first deploy's website set to its one page (#1071 D4c1): Netlify's
    /// draft made live; Cloudflare Pages' and GitHub Pages' uploaded now,
    /// inside the swap, live at once.
    /// </summary>
    private bool StandIn(string target)
    {
        if (UndoDeployStep.DestinationOf(target) is not { } destination) return false;
        if (destination == "netlify")
        {
            if (_standIns.Draft(target) is not { } draft || !UndoWebsitePlace.Write(target, draft, HostInsideTheLock)) return false;
            _standIns.NoteMade(target, draft);
            return true;
        }
        if (_standIns.FirstDeployOf(target) is not { } firstDeploy) return false;
        string site = firstDeploy.Site;
        if ((UploadTheOnePage(target, destination, site) ?? TheOnePageLiveAfterAnUnansweredUpload(destination, firstDeploy)) is not { } version) return false;
        UndoJson made = UndoWebsitePlace.VersionOf(version, site, destination);
        _readings.Note(destination, site, new UndoWebsiteLive.Version(version));
        _standIns.NoteMade(target, made);
        _standIns.NamedAtTheUpload(target, made);
        return true;
    }

    /// <summary>
    /// #1071 D4c3 (the mac's <c>theOnePageLiveAfterAnUnansweredUpload</c>, D4e
    /// MEDIUM 1 (b)): Cloudflare Pages' upload is the swap, so when its answer
    /// was lost the website is asked again, once, still under the section's lease.
    /// The live deployment carrying the one page's message is the one page
    /// (null otherwise). Still the first deploy, or no answer: nothing is known
    /// to have taken effect, and the reading stands (the host's alert). Anything else is noted as read, so
    /// the swap answers changed since.
    /// </summary>
    private string? TheOnePageLiveAfterAnUnansweredUpload(string destination, UndoStandIns.FirstDeploy firstDeploy)
    {
        UndoWebsiteReadBack read = _website.ReadBack(destination, firstDeploy.Site);
        if (read.OnePage is { } onePage && onePage != firstDeploy.Version) return onePage;
        UndoWebsiteLive live = read.Live;
        if (live is UndoWebsiteLive.NotAnswered || (live is UndoWebsiteLive.Version shown && shown.Id == firstDeploy.Version)) return null;
        _readings.Note(destination, firstDeploy.Site, live);
        return null;
    }

    /// <summary>
    /// A GitHub Pages website set to a version kept on this PC, in place of the
    /// one it shows now (#669, the mac's <c>sendTheKeptVersion</c>).
    /// </summary>
    private bool SendTheKeptVersion(string target, UndoJson value)
    {
        const string destination = UndoDeployStep.GitHubPages;
        if (UndoWebsitePlace.PartsOf(value, destination) is not { } named || _keptWebsites.PlaceOf(target) is not { } place) return false;
        if (UndoDeployStep.SectionNumberOf(target) is not { } section || UndoDeployStep.CourseCodeOf(target) is not { } courseCode) return false;
        IUndoWebsiteHost host = HostInsideTheLock;
        if (host.Live(destination, named.Site) is not UndoWebsiteLive.Version shown) return false;
        return host.PutBack(new UndoPutBackRequest(place.WorkingFolder, courseCode, section, named.Site, named.Version, shown.Id, place.KeptIn));
    }

    /// <summary>The one page standing in for <paramref name="target"/>'s first deploy: made by this move, else named by the step's lines (#1071 D4c2), or null.</summary>
    public UndoJson? StoodIn(string target) => _standIns.StoodIn(target);

    /// <summary>The one pages the step's lines name (<see cref="UndoFoldedStep.StoodIn"/>), noted before the check.</summary>
    internal void NoteRecorded(IReadOnlyDictionary<string, UndoJson> recorded) => _standIns.NoteRecorded(recorded);

    /// <summary>Netlify's drafts, for the <c>undoing</c> line.</summary>
    internal Dictionary<string, UndoJson> Drafts() => _standIns.Drafts();

    /// <summary>Every one page made live by this move, for the <c>undone</c> line.</summary>
    internal Dictionary<string, UndoJson> EveryStoodIn() => _standIns.EveryMade();

    /// <summary>What writes the second <c>undoing</c> line at a Cloudflare upload.</summary>
    internal void WriteAtTheUpload(Action<IReadOnlyDictionary<string, UndoJson>>? write) => _standIns.WriteAtTheUpload(write);

    /// <summary>A website is read only with the site its op names (<see cref="ReadWebsite"/>).</summary>
    public UndoExternalReading Read(string target) =>
        UndoDeployStep.IsWebsiteTarget(target) ? UndoExternalReading.Unknown : _base.Read(target);

    public UndoExternalReading ReadWebsite(string target, UndoJson? expecting) => UndoWebsitePlace.Read(target, expecting, HostInsideTheLock);

    public bool Write(string target, UndoJson? value)
    {
        if (!UndoDeployStep.IsWebsiteTarget(target)) return _base.Write(target, value);
        // A first deploy's "before" is no version: its one page stands in (#1071 D4c1).
        if (value is null or UndoJson.Null) return StandIn(target);
        if (UndoDeployStep.DestinationOf(target) == UndoDeployStep.GitHubPages) return SendTheKeptVersion(target, value);
        return UndoWebsitePlace.Write(target, value, HostInsideTheLock);
    }
}
