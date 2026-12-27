using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>What an address answered a visitor with no password.</summary>
/// <param name="Status">Null when nothing answered.</param>
/// <param name="CarriesTheShareHeader">Whether the answer came from the plans' own worker.</param>
/// <param name="NameNotFound">Whether the name does not exist, as opposed to a lookup that failed.</param>
/// <param name="HandshakeRefused">Whether the server itself refused the secure handshake, as it does for a name it holds no certificate for.</param>
public sealed record PlanAddressAnswer(int? Status, bool CarriesTheShareHeader = false, bool NameNotFound = false, bool HandshakeRefused = false);

/// <summary>What an answer says about an address (<c>watchedAddresses</c>).</summary>
public enum PlanAddressMeaning { Open, Closed, Unknown }

/// <summary>
/// What Cloudflare's own service answers about a project right now: its
/// record; that there is no such project (a 404); or nothing definite, which is
/// no answer, no saved token, or another error.
/// </summary>
public enum PlanProjectAnswer { There, Gone, Unknown }

/// <summary>What a look asks, so the tests can answer in the web's place.</summary>
public interface IPlanAddressAsking
{
    /// <summary>What a visitor with no password meets at an address.</summary>
    Task<PlanAddressAnswer> Visit(string address, CancellationToken closed);

    /// <summary>What Cloudflare's own service answers about a project right now; unknown with no saved token.</summary>
    Task<PlanProjectAnswer> WhatCloudflareSays(string projectName, CancellationToken closed);

    /// <summary>The date and time now.</summary>
    DateTimeOffset Now();

    /// <summary>Seconds on a clock that only goes forward.</summary>
    double Seconds();

    /// <summary>The time between two turns of one look.</summary>
    Task Pause(double seconds, CancellationToken closed);
}

/// <summary>
/// Looking again at unit plans whose address may still be open (#1087,
/// ruling 187; <c>unitPlanning.share.lookAgain</c>, the mac's
/// <c>PlanAddressLook</c>). A look asks and does nothing else: no upload, no
/// delete, and nothing in the marker but the notice, once every address is seen
/// closed. "Could not check" is never "closed".
/// </summary>
public static class PlanAddressLook
{
    // MARK: - Stored properties

    /// <summary><c>lookAgain.turnSeconds</c>.</summary>
    public const double TurnSeconds = 2;

    /// <summary><c>watchedAddresses.inARow</c>.</summary>
    public const int AgreeingAnswers = 3;

    /// <summary><c>watchedAddresses.mainAddress.watchedAtLeast</c>.</summary>
    public const double MainWatchedSeconds = 60;

    /// <summary>
    /// <c>watchedAddresses.aNewProject.settledAt</c>: a new project's copies
    /// refuse the secure handshake BEFORE they open, until it is about this old.
    /// </summary>
    public const double NewProjectSettledSeconds = 150;

    /// <summary>One school year's plans with a notice, read from its marker.</summary>
    /// <param name="Contents">The marker byte for byte, so nothing is written over a newer one.</param>
    /// <param name="Copies">The copies' own addresses not yet seen closed.</param>
    /// <param name="IsStopping">A Stop Sharing, as opposed to a password.</param>
    /// <param name="ProjectMade">When the project was made, as the Stop Sharing wrote it (<c>createdOn</c>); null when it is not there or cannot be read.</param>
    public sealed record Plans(string MarkerPath, int Year, byte[] Contents, string Name, string MainAddress,
                               IReadOnlyList<string> Copies, bool IsStopping, DateTimeOffset? ProjectMade);

    // MARK: - Functions

    /// <summary><c>watchedAddresses.cases</c>.</summary>
    /// <param name="project">What Cloudflare's own service answered in this turn. It matters to a name that does not exist and to a refused handshake.</param>
    /// <param name="projectHasSettled">Whether the project is KNOWN to be old enough. It matters to a refused handshake only.</param>
    public static PlanAddressMeaning MeaningOf(PlanAddressAnswer answer, bool isMain, bool isStopping, PlanProjectAnswer project, bool projectHasSettled)
    {
        PlanAddressMeaning ifItIsOurs = isStopping ? PlanAddressMeaning.Open : PlanAddressMeaning.Unknown;
        if (answer.Status == 200) return PlanAddressMeaning.Open;
        if (answer.Status == 401) return isStopping ? PlanAddressMeaning.Open : PlanAddressMeaning.Closed;
        if (answer.CarriesTheShareHeader) return ifItIsOurs;
        // Cloudflare answers 404 for a copy it has deleted; a main address has not been seen to.
        if (answer.Status == 404) return isMain ? PlanAddressMeaning.Unknown : PlanAddressMeaning.Closed;
        if (answer.Status is 522 or 530) return PlanAddressMeaning.Closed;
        if (answer.NameNotFound && project != PlanProjectAnswer.Unknown) return PlanAddressMeaning.Closed;
        // A deleted project's copies have no certificate any more. A project
        // still there, or too young to have had one, does not say so
        // (aNewProject), and a main address is never closed by a refusal.
        if (answer.HandshakeRefused && project == PlanProjectAnswer.Gone && projectHasSettled && isStopping && !isMain)
            return PlanAddressMeaning.Closed;
        return PlanAddressMeaning.Unknown;
    }

    /// <summary>The moment in a marker's <c>createdOn</c>, null when it cannot be read: only the one shape <c>share_plan.py</c> writes.</summary>
    public static DateTimeOffset? Moment(string? text) =>
        DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                                     DateTimeStyles.AssumeUniversal, out DateTimeOffset moment) ? moment : null;

    /// <summary>
    /// Whether a project is known to be old enough for a refused handshake to
    /// mean it is gone. An age that is not known is never old enough.
    /// </summary>
    public static bool HasSettled(DateTimeOffset? projectMade, DateTimeOffset now) =>
        projectMade is { } made && (now - made).TotalSeconds >= NewProjectSettledSeconds;

    /// <summary>Every school year of a course whose plans have a notice.</summary>
    public static IReadOnlyList<Plans> PlansWithANotice(string courseFolder)
    {
        var found = new List<Plans>();
        foreach (PlanShareMarker listed in PlanSharing.Markers(courseFolder))
        {
            string path = PlanSharing.MarkerPath(courseFolder, listed.Year);
            if (PlanSharing.BytesOrNull(path) is not { } contents) continue;
            if (PlanShareMarker.From(contents, listed.Year) is not { MayStillBeOpen: true } marker) continue;
            string name = marker.Text("name");
            if (name.Length == 0) continue;
            var copies = new List<string>();
            foreach (string address in Addresses(marker, "notSeenClosed").Concat(Addresses(marker, "stillOpen")))
            {
                if (address != marker.Address && !copies.Contains(address)) copies.Add(address);
            }
            found.Add(new Plans(path, marker.Year, contents, name, marker.Address, copies,
                                marker.Text("state") == "stopping", Moment(marker.Text("createdOn"))));
        }
        return found;
    }

    private static IEnumerable<string> Addresses(PlanShareMarker marker, string key)
    {
        if (marker.Data[key] is not JsonArray listed) yield break;
        foreach (JsonNode? one in listed)
        {
            if (one is JsonValue value && value.TryGetValue(out string? address)) yield return address;
        }
    }

    /// <summary>
    /// Whether every address is seen closed together: at every turn, three in a
    /// row, over the main address's minute. The first answer that is not closed
    /// ends the look, and so does a share of the course.
    /// </summary>
    public static async Task<bool> EveryAddressIsClosed(Plans plans, IPlanAddressAsking asking, Func<bool> mayGoOn, CancellationToken closed)
    {
        double start = asking.Seconds();
        int closedTurns = 0;
        while (true)
        {
            if (closed.IsCancellationRequested || !mayGoOn()) return false;
            double turnStarted = asking.Seconds();
            if (!await EveryAddressIsClosedNow(plans, asking, closed)) return false;
            closedTurns++;
            if (closedTurns >= AgreeingAnswers && turnStarted - start >= MainWatchedSeconds) return true;
            await asking.Pause(TurnSeconds, closed);
        }
    }

    /// <summary>One turn: each address asked once, stopping at the first not closed; Cloudflare's service at most once.</summary>
    private static async Task<bool> EveryAddressIsClosedNow(Plans plans, IPlanAddressAsking asking, CancellationToken closed)
    {
        PlanProjectAnswer? project = null;
        foreach (string address in plans.Copies.Prepend(plans.MainAddress))
        {
            PlanAddressAnswer answer = await asking.Visit(address, closed);
            if (answer.NameNotFound || answer.HandshakeRefused) project ??= await asking.WhatCloudflareSays(plans.Name, closed);
            PlanAddressMeaning meaning = MeaningOf(answer, address == plans.MainAddress, plans.IsStopping,
                                                   project ?? PlanProjectAnswer.Unknown, HasSettled(plans.ProjectMade, asking.Now()));
            if (meaning != PlanAddressMeaning.Closed) return false;
        }
        return true;
    }

    /// <summary>
    /// Takes the notice out of the marker: a stopped year's marker is removed,
    /// as a Stop Sharing that succeeded removes it. False, with nothing
    /// written, when the marker is no longer the one the look began with.
    /// </summary>
    public static bool ClearTheNotice(Plans plans)
    {
        if (PlanSharing.BytesOrNull(plans.MarkerPath) is not { } now || !now.AsSpan().SequenceEqual(plans.Contents)) return false;
        if (plans.IsStopping)
        {
            try
            {
                File.Delete(plans.MarkerPath);
                return true;
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
        if (PlanShareMarker.From(now, plans.Year) is not { } marker) return false;
        if (marker.Truth("provedProtected"))
        {
            marker.Data["state"] = "shared";
            marker.Data["protected"] = true;
        }
        marker.Data.Remove("stillOpen");
        marker.Data.Remove("notSeenClosed");
        marker.Data.Remove("provedProtected");
        return PlanSharing.WriteMarker(plans.MarkerPath, marker.Data);
    }

    /// <summary>What a cleared notice leaves on the trail (<c>lookAgain.trail</c>), or null.</summary>
    public static (ActivityTrail.Event Event, string Line)? TrailLine(Plans plans, string courseCode)
    {
        string course = courseCode.Replace(' ', '+');
        string year = PlanSharing.Written(plans.Year);
        if (plans.IsStopping)
            return PlanShareReport.Stopped(new[] { course, year, "none", "alreadyGone" }) is { } stopped
                ? (ActivityTrail.Event.UnitPlanSharingStopped, stopped) : null;
        if (PlanShareMarker.From(plans.Contents, plans.Year) is not { } marker || !marker.Truth("provedProtected")) return null;
        string keys = marker.Text("answerKeys");
        string? shared = PlanShareReport.Shared(new[]
        {
            course, year, "none", "protected:yes",
            "failClosed:" + (marker.FailClosed ? "yes" : "no"),
            "answerKeys:" + (keys.Length == 0 ? "in" : keys),
            "units:" + PlanSharing.Written(marker.Number("units")),
            "oldCopies:" + PlanSharing.Written(marker.Number("oldCopies")),
            "documents:" + PlanSharing.Written(marker.Number("documentsShared")),
            "heldBack:" + PlanSharing.Written(marker.Number("documentsHeldBack")),
        });
        return shared is null ? null : (ActivityTrail.Event.UnitPlansShared, shared);
    }
}

/// <summary>
/// A look over the web. Every request is a GET with no body, follows nothing to
/// another address and carries nothing saved but, to Cloudflare's own service,
/// the token.
/// </summary>
public sealed class PlanAddressAskingOverHttps : IPlanAddressAsking
{
    // MARK: - Stored properties

    /// <summary>Where Cloudflare's service lists the accounts a token reaches.</summary>
    private const string Service = "https://api.cloudflare.com/client/v4/accounts";

    /// <summary>A visitor with no password: no cookie kept, nothing followed, no saved sign-in offered.</summary>
    private static readonly HttpClient s_client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PreAuthenticate = false,
        Credentials = null,
    })
    {
        Timeout = TimeSpan.FromSeconds(15),
    };

    private readonly string _accountID;
    private readonly UndoWebsiteSecrets _secrets = new();

    // MARK: - Initializer

    /// <param name="cloudflareAccountID">The Account ID typed in Settings, empty for none.</param>
    public PlanAddressAskingOverHttps(string cloudflareAccountID)
    {
        _accountID = cloudflareAccountID.Trim();
    }

    // MARK: - Functions

    private static HttpRequestMessage? Request(string address, string? token)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? url) || url.Scheme != Uri.UriSchemeHttps) return null;
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "Plantoir");
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>
    /// Whether a failure says the name does not exist (the resolver's
    /// WSAHOST_NOT_FOUND), not that it could not be looked up (WSATRY_AGAIN).
    /// </summary>
    public static bool SaysNoSuchName(Exception problem)
    {
        for (Exception? cause = problem; cause is not null; cause = cause.InnerException)
        {
            if (cause is SocketException { SocketErrorCode: SocketError.HostNotFound }) return true;
        }
        return false;
    }

    /// <summary>SEC_E_ILLEGAL_MESSAGE, what Windows' own TLS answers when the other side sends a fatal alert.</summary>
    private const int IllegalMessage = unchecked((int)0x80090326);

    /// <summary>
    /// Whether a failure is the server's own refusal of the secure handshake:
    /// its TLS alert handshake_failure, and nothing else. Windows gives one code
    /// for several alerts, so .NET's sentence, which names the alert, is read as
    /// well. A certificate that is not accepted, another alert, a reset, a
    /// timeout and anything not recognised are all no, which leaves an address
    /// unknown and never closed.
    /// <c>OnlyTheServersOwnRefusalIsARefusedHandshake</c> measures it against a
    /// server of its own.
    /// </summary>
    public static bool SaysHandshakeRefused(Exception problem) =>
        problem is HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError, InnerException: AuthenticationException refusal }
        && refusal.InnerException is Win32Exception { NativeErrorCode: IllegalMessage }
        && refusal.Message.Contains("TLS alert: 'HandshakeFailure'", StringComparison.Ordinal);

    public async Task<PlanAddressAnswer> Visit(string address, CancellationToken closed)
    {
        using HttpRequestMessage? request = Request(address, token: null);
        if (request is null) return new PlanAddressAnswer(null);
        try
        {
            // The answer's first lines are all a look needs.
            using HttpResponseMessage answer = await s_client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, closed);
            return new PlanAddressAnswer((int)answer.StatusCode, answer.Headers.Contains("X-Plantoir-Share"));
        }
        catch (Exception problem) when (problem is HttpRequestException or OperationCanceledException or IOException)
        {
            return new PlanAddressAnswer(null, NameNotFound: SaysNoSuchName(problem), HandshakeRefused: SaysHandshakeRefused(problem));
        }
    }

    public async Task<PlanProjectAnswer> WhatCloudflareSays(string projectName, CancellationToken closed)
    {
        if (_secrets.Secret(UndoWebsiteSecrets.CloudflareTokenTarget) is not { } token) return PlanProjectAnswer.Unknown;
        if (await Account(token, closed) is not { } account) return PlanProjectAnswer.Unknown;
        string address = $"{Service}/{Uri.EscapeDataString(account)}/pages/projects/{Uri.EscapeDataString(projectName)}";
        return await Ask(address, token, closed) is { } answer ? ProjectAnswer(answer.Status) : PlanProjectAnswer.Unknown;
    }

    /// <summary>What the service's answer about one project says.</summary>
    public static PlanProjectAnswer ProjectAnswer(int status) => status switch
    {
        >= 200 and <= 299 => PlanProjectAnswer.There,
        404 => PlanProjectAnswer.Gone,
        _ => PlanProjectAnswer.Unknown,
    };

    /// <summary>
    /// The account the plans were shared to: the one in Settings, the first the
    /// token reaches, or the one <c>deploy.ps1</c> remembered, in the order a
    /// share uses (<c>deploy.py</c>, <c>discover_cloudflare_account</c>).
    /// </summary>
    private async Task<string?> Account(string token, CancellationToken closed)
    {
        if (_accountID.Length > 0) return _accountID;
        if (await Ask(Service, token, closed) is { Status: 200 } answer
            && PlanSharing.ObjectIn(answer.Contents)?["result"] is JsonArray { Count: > 0 } accounts
            && accounts[0] is JsonObject first && first["id"] is JsonValue value && value.TryGetValue(out string? id) && id.Length > 0)
            return id;
        return _secrets.Secret(UndoWebsiteSecrets.CloudflareAccountTarget);
    }

    private static async Task<(int Status, byte[] Contents)?> Ask(string address, string token, CancellationToken closed)
    {
        using HttpRequestMessage? request = Request(address, token);
        if (request is null) return null;
        try
        {
            using HttpResponseMessage answer = await s_client.SendAsync(request, closed);
            return ((int)answer.StatusCode, await answer.Content.ReadAsByteArrayAsync(closed));
        }
        catch (Exception problem) when (problem is HttpRequestException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    public DateTimeOffset Now() => DateTimeOffset.UtcNow;

    public double Seconds() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public async Task Pause(double seconds, CancellationToken closed)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(seconds), closed); }   // timed: the pace between looks at a website
        catch (OperationCanceledException) { }
    }
}

/// <summary>
/// Looks again, after each round of the later tries, at the plans whose address
/// may still be open, and keeps which courses have such plans for the sidebar's
/// warning (#1087, the mac's <c>PlanShareWatcher</c>). Looks from the
/// window's thread; asked from any.
/// </summary>
public sealed class PlanShareWatcher
{
    // MARK: - Stored properties

    public static PlanShareWatcher Shared { get; } = new();

    /// <summary>Raised when a look cleared a notice, or a course's warning came, changed or went.</summary>
    public event Action? Changed;

    private readonly object _gate = new();

    /// <summary>The newest school year that may still be open, by the course's folder; a course with none is absent.</summary>
    private readonly Dictionary<string, int> _yearsStillOpen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The latest round, which the next one waits for, whichever windows are open.</summary>
    private Task _latestRound = Task.CompletedTask;

    // MARK: - Functions

    /// <summary>One round over a folder's courses, after any other has ended.</summary>
    public Task Round(string workingFolder, IReadOnlyList<Course> courses, IPlanAddressAsking asking, CancellationToken closed)
    {
        // Every row's warning first: a look at one course can take a minute.
        foreach (Course course in courses) Read(course.DirectoryPath);
        lock (_gate)
        {
            _latestRound = LookAtEach(_latestRound, workingFolder, courses, asking, closed);
            return _latestRound;
        }
    }

    private async Task LookAtEach(Task before, string workingFolder, IReadOnlyList<Course> courses, IPlanAddressAsking asking, CancellationToken closed)
    {
        await Task.Yield();   // begun under the gate, which it must not hold as it looks
        try { await before; }
        catch (Exception) { /* told to whoever asked for that round */ }
        foreach (Course course in courses)
        {
            if (closed.IsCancellationRequested) return;
            await LookAgain(workingFolder, course.Code, course.DirectoryPath, asking, closed);
        }
    }

    /// <summary>One course's plans with a notice, each year on its own; never a year still to be put back.</summary>
    public async Task LookAgain(string workingFolder, string courseCode, string courseFolder, IPlanAddressAsking asking,
                                CancellationToken closed, Func<bool>? isHeld = null)
    {
        Func<bool> held = isHeld ?? (() => CourseActivity.IsBeingDeployed(workingFolder, courseCode));
        bool cleared = false;
        foreach (PlanAddressLook.Plans plans in PlanAddressLook.PlansWithANotice(courseFolder))
        {
            if (PlanShareBefore.Read(courseFolder, plans.Year)?.Phase is PlanSharePhase.Sending or PlanSharePhase.Closing) continue;
            bool isClosed = await PlanAddressLook.EveryAddressIsClosed(plans, asking, () => !held(), closed);
            // Nothing is awaited from here to the write, so no share this
            // Plantoir starts can come between.
            if (!isClosed || closed.IsCancellationRequested || held()) continue;
            if (!PlanAddressLook.ClearTheNotice(plans)) continue;
            cleared = true;
            if (PlanAddressLook.TrailLine(plans, courseCode) is { } found) ActivityTrail.Note(found.Event, found.Line);
        }
        Read(courseFolder, tellAnyway: cleared);
    }

    /// <summary>Reads which of a course's years may still be open: as a round looks at it, and when a share of it ends.</summary>
    public void Read(string courseFolder, bool tellAnyway = false)
    {
        int? now = PlanSharing.NewestYearStillOpen(PlanSharing.Markers(courseFolder));
        int? before;
        lock (_gate)
        {
            before = _yearsStillOpen.TryGetValue(courseFolder, out int known) ? known : null;
            if (now is { } year) _yearsStillOpen[courseFolder] = year;
            else _yearsStillOpen.Remove(courseFolder);
        }
        if (tellAnyway || now != before) Changed?.Invoke();
    }

    /// <summary>The words of a course row's warning, or null for none (<c>courseRowMark</c>).</summary>
    public string? CourseRowMark(string courseFolder)
    {
        lock (_gate)
        {
            return _yearsStillOpen.TryGetValue(courseFolder, out int year)
                ? PlanSharingWording.CourseRowMark.Replace("{year}", PlanSharing.YearLabel(year)) : null;
        }
    }
}
