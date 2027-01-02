using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// Opens pages of a deployed class website out of the teacher's sight and
/// waits for their own answers (#1233; the mac's <c>WebsiteCheckBrowser.swift</c>).
/// </summary>
/// <remarks>
/// <para><b>In no window at all.</b> Each browser's parent is
/// <c>HWND_MESSAGE</c>, which Microsoft gives for a WebView2 that is never
/// seen (https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/win32/icorewebview2environment#createcorewebview2controller).
/// Nothing is drawn, no window is listed in the taskbar or by Alt+Tab, and
/// Narrator has nothing to reach. It is no control, so it is not an invisible
/// one: there is nothing here to press (<c>websiteCheck.outOfSight</c>).</para>
///
/// <para>The page's drawing clock is turned from here
/// (<c>website-check\drawing-clock.js</c>), as on the mac. The limit is real:
/// when it passes, whatever has not answered is unknown, never broken.</para>
///
/// <para>Compiled twice, like <c>GuardedSite</c>: here, and by
/// <c>Plantoir.GuardProbe</c>, which runs the saved pages of
/// <c>browser-checks/fixtures/website-check-pages.json</c> through it. The two
/// flavours of the WebView2 library differ only in <see cref="AskForAControllerAsync"/>
/// (<c>PLANTOIR_GUARD_PROBE</c>).</para>
///
/// <para>On the interface thread throughout, which every one of these calls needs.</para>
/// </remarks>
public sealed class WebsiteCheckBrowser : IWebsiteCheckBrowsing
{
    // ---- Types ------------------------------------------------------------------------------

    /// <summary>How the pages are opened. The app's is <see cref="OutOfSight"/>; the measurement tries others, and a test a shorter limit.</summary>
    public sealed record Arrangement(nint Parent, bool IsVisible, TimeSpan ForAPage, double SecondsBeforeAskingForFiles)
    {
        /// <summary><c>HWND_MESSAGE</c>: the parent of a window that is never shown and never listed.</summary>
        public const nint MessageOnly = -3;

        /// <summary>
        /// The browser is told that it is visible, though nothing shows it: told that it
        /// is not, it slows a page's timers and never brings a graph into view.
        /// </summary>
        public static Arrangement OutOfSight { get; } = new(MessageOnly, IsVisible: true,
            TimeSpan.FromSeconds(WebsiteCheckRules.SecondsForAPage), WebsiteCheckRules.SecondsBeforeAskingForFiles);
    }

    // ---- Stored properties ---------------------------------------------------------------------

    /// <summary>How long the browser itself may take to start, to make one page's view, or to clear a profile: as long as a page may.</summary>
    private static readonly TimeSpan ForTheBrowser = TimeSpan.FromSeconds(WebsiteCheckRules.SecondsForAPage);

    private const int Width = 1280, Height = 900;

    private readonly Func<Task<CoreWebView2Environment>> _environment;
    private readonly Action<CoreWebView2> _settings;
    private readonly WebsiteCheckScripts? _scripts;
    private readonly IWebsiteCheckReaching _reaching;
    private readonly Arrangement _arrangement;

    // ---- Initializer -------------------------------------------------------------------------------

    /// <param name="settings">What every view of this environment is given before its first page.</param>
    /// <param name="scripts">Null in a copy of the app without them: no page can be checked.</param>
    public WebsiteCheckBrowser(Func<Task<CoreWebView2Environment>> environment, Action<CoreWebView2> settings,
                               WebsiteCheckScripts? scripts, IWebsiteCheckReaching reaching, Arrangement? arrangement = null)
    {
        _environment = environment;
        _settings = settings;
        _scripts = scripts;
        _reaching = reaching;
        _arrangement = arrangement ?? Arrangement.OutOfSight;
    }

    // ---- Functions ------------------------------------------------------------------------------------

    public async Task<IWebsiteCheckPages?> OpenAsync(int tries, CancellationToken stop)
    {
        if (_scripts is null) return null;
        string profile = WebsiteCheckProfiles.Take();
        CoreWebView2Controller? keeper = null;
        try
        {
            var environment = await InTime(_environment(), stop);
            // Held open for as long as the pages are, so that they share what
            // they fetch; InPrivate, so nothing of them is kept on the disk.
            while (keeper is null)
            {
                try { keeper = await NewControllerAsync(environment, profile, DeleteTheProfile, stop); }
                catch (Exception refusal) when (WebsiteCheckProfiles.IsStillBeingDeleted(refusal))
                {
                    // Left by a check before Plantoir was last closed: the next name, which ends at one never used.
                    profile = WebsiteCheckProfiles.Take();
                }
            }
            await InTime(Cleared(keeper.CoreWebView2.Profile), stop);
            return new Pages(this, _scripts, environment, profile, keeper);
        }
        catch (Exception)
        {
            DeleteTheProfile(keeper);
            return null;   // no page can be opened: each is one that could not be checked
        }
    }

    /// <summary>
    /// What the browser was asked for, once it has answered. Cancel ends the
    /// wait at once, and a browser that never answers ends it at the limit, so
    /// neither can leave a check that never ends.
    /// </summary>
    private static Task<T> InTime<T>(Task<T> asked, CancellationToken stop) => asked.WaitAsync(ForTheBrowser, stop);

    private static async Task<bool> Cleared(CoreWebView2Profile profile)
    {
        await profile.ClearBrowsingDataAsync();
        return true;
    }

    /// <summary>A view that comes after nobody waits for it any longer is let go as it comes.</summary>
    private static async Task LetGoWhenItComes(Task<CoreWebView2Controller> coming, Action<CoreWebView2Controller?> letGo)
    {
        try { letGo(await coming); }
        catch (Exception) { }   // it never came
    }

    /// <param name="letGo">What is done with a view that comes too late: a page's is closed, and the keeper's takes its profile with it.</param>
    private async Task<CoreWebView2Controller> NewControllerAsync(CoreWebView2Environment environment, string profile,
                                                                  Action<CoreWebView2Controller?> letGo, CancellationToken stop)
    {
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        options.ProfileName = profile;
        var coming = AskForAControllerAsync(environment, options);
        CoreWebView2Controller controller;
        try { controller = await InTime(coming, stop); }
        catch (Exception)
        {
            _ = LetGoWhenItComes(coming, letGo);
            throw;
        }
        controller.IsVisible = _arrangement.IsVisible;
        // Before the first page: nothing may sound, ask or open anything out of the teacher's sight.
        var core = controller.CoreWebView2;
        _settings(core);
        core.IsMuted = true;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.NewWindowRequested += (_, asked) => asked.Handled = true;
        core.DownloadStarting += (_, asked) => { asked.Cancel = true; asked.Handled = true; };
        core.LaunchingExternalUriScheme += (_, asked) => asked.Cancel = true;
        core.PermissionRequested += (_, asked) => asked.State = CoreWebView2PermissionState.Deny;
        core.BasicAuthenticationRequested += (_, asked) => asked.Cancel = true;
        core.ClientCertificateRequested += (_, asked) => { asked.Cancel = true; asked.Handled = true; };
        return controller;
    }

    private async Task<CoreWebView2Controller> AskForAControllerAsync(CoreWebView2Environment environment, CoreWebView2ControllerOptions options)
    {
#if PLANTOIR_GUARD_PROBE
        var controller = await environment.CreateCoreWebView2ControllerAsync(_arrangement.Parent, options);
        controller.Bounds = new System.Drawing.Rectangle(0, 0, Width, Height);
#else
        var parent = CoreWebView2ControllerWindowReference.CreateFromWindowHandle(unchecked((ulong)_arrangement.Parent));
        var controller = await environment.CreateCoreWebView2ControllerAsync(parent, options);
        controller.Bounds = new Windows.Foundation.Rect(0, 0, Width, Height);
#endif
        return controller;
    }

    private static void CloseQuietly(CoreWebView2Controller? controller)
    {
        try { controller?.Close(); }
        catch (Exception) { }   // its browser has stopped already
    }

    /// <summary>
    /// The end of a try: its profile is deleted, which closes every view of it.
    /// Microsoft says that WebView2 then deletes the folder as the browser's
    /// process ends, or tries again as the browser next starts. On a real PC part
    /// of some was left, so Plantoir removes what is left itself
    /// (<see cref="WebsiteCheckProfiles.RemoveLeftovers"/>).
    /// </summary>
    private static void DeleteTheProfile(CoreWebView2Controller? keeper)
    {
        try { keeper?.CoreWebView2.Profile.Delete(); }
        catch (Exception) { }   // its browser has stopped already
        CloseQuietly(keeper);
    }

    // ---- One try's pages ------------------------------------------------------------------------------------

    private sealed class Pages(WebsiteCheckBrowser browser, WebsiteCheckScripts scripts, CoreWebView2Environment environment,
                               string profile, CoreWebView2Controller keeper) : IWebsiteCheckPages
    {
        public async Task<WebsiteCheckPageResult> CheckAsync(WebsiteCheckPlan.Page page, CancellationToken stop)
        {
            CoreWebView2Controller? controller = null;
            using var over = CancellationTokenSource.CreateLinkedTokenSource(stop);
            try
            {
                controller = await browser.NewControllerAsync(environment, profile, CloseQuietly, stop);
                over.CancelAfter(browser._arrangement.ForAPage);
                return await new OnePage(controller.CoreWebView2, scripts, browser._reaching, browser._arrangement, over.Token).CheckAsync(page);
            }
            catch (Exception)
            {
                // The browser stopped, or would not start: nothing is known of the page.
                return new WebsiteCheckPageResult(page.Place, WasReached: true, Array.Empty<WebsiteCheckItem>());
            }
            finally
            {
                over.Cancel();   // the drawing clock stops with the page
                CloseQuietly(controller);
            }
        }

        public void Dispose() => DeleteTheProfile(keeper);
    }

    // ---- One page ----------------------------------------------------------------------------------------------

    private sealed class OnePage
    {
        /// <summary>A video player's frame, by the address the page gives it.</summary>
        private sealed class Player(CoreWebView2Frame frame)
        {
            public CoreWebView2Frame Frame { get; } = frame;

            /// <summary>The number the player answered with; 0 until it has.</summary>
            public int Status { get; set; }
        }

        /// <summary>What is known of one video.</summary>
        /// <param name="HostAnswered">Whether its host or its player has answered at all.</param>
        /// <param name="PublicAnswered">What the host's public address answered, or null for no answer.</param>
        private sealed record KnownVideo(string State, bool HostAnswered, int? PublicAnswered = null)
        {
            /// <summary>Vimeo's public address says it does not have it, which settles nothing: only the player's own word does.</summary>
            public bool IsDoubted => State == "ask" && PublicAnswered == 404;
        }

        private readonly CoreWebView2 _core;
        private readonly WebsiteCheckScripts _scripts;
        private readonly IWebsiteCheckReaching _reaching;
        private readonly Arrangement _arrangement;
        private readonly CancellationToken _over;

        private int _status;
        private bool _wasReached, _hasArrived, _didNotArrive;
        private readonly Dictionary<string, Player> _players = new(StringComparer.Ordinal);
        private readonly Dictionary<string, KnownVideo> _videos = new(StringComparer.Ordinal);

        /// <param name="over">Cancelled at the page's limit, and when the check is stopped.</param>
        public OnePage(CoreWebView2 core, WebsiteCheckScripts scripts, IWebsiteCheckReaching reaching, Arrangement arrangement, CancellationToken over)
        {
            (_core, _scripts, _reaching, _arrangement, _over) = (core, scripts, reaching, arrangement, over);
            core.ContentLoading += (_, loading) => { if (!loading.IsErrorPage) _wasReached = true; };
            core.NavigationCompleted += (_, completed) => HasEnded(completed);
            core.FrameCreated += (_, created) => Follow(created.Frame);
            core.ProcessFailed += (_, failed) =>
            {
                // A video player's own process failing is not the page's.
                if (failed.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)
                    _didNotArrive = true;
            };
        }

        /// <summary>Opens the page and answers what it says, at the limit at the latest.</summary>
        public async Task<WebsiteCheckPageResult> CheckAsync(WebsiteCheckPlan.Page page)
        {
            await _core.AddScriptToExecuteOnDocumentCreatedAsync(_scripts.DrawingClock);
            // WebView2 puts a script in every frame; the judgements are the page's own.
            await _core.AddScriptToExecuteOnDocumentCreatedAsync(
                "if (window.top === window) {\n" + _scripts.Judgements + "\nwindow.plantoirWebsiteCheck.configure({"
                + FormattableString.Invariant($"secondsBeforeAskingForFiles: {_arrangement.SecondsBeforeAskingForFiles}, ")
                + FormattableString.Invariant($"secondsAPageGivesUpAfter: {WebsiteCheckRules.SecondsAPageGivesUpAfter}")
                + "})\n}");
            IReadOnlyList<WebsiteCheckItem> items = Array.Empty<WebsiteCheckItem>();
            int leftOut = 0;
            _core.Navigate(page.Address.AbsoluteUri);
            _ = TurnTheDrawingClock();
            while (!_over.IsCancellationRequested && !_didNotArrive && _status < 400)
            {
                if (_hasArrived && WebsiteCheckAnswer.Read(await AnswerOf(() => _core.ExecuteScriptAsync(JudgeScript))) is { Ready: true } answer)
                {
                    leftOut = answer.LeftOut;
                    items = await AskingAboutVideos(answer.Items ?? Array.Empty<WebsiteCheckItem>());
                    if (!items.Any(item => item.State is "wait" or "ask")) break;
                }
                if (!await Pause(WebsiteCheckRules.MillisecondsBetweenLooks)) break;
            }
            return new WebsiteCheckPageResult(page.Place, _wasReached, items.Select(SettledAtTheEnd).ToList(), leftOut);
        }

        private const string JudgeScript = "window.plantoirWebsiteCheck ? window.plantoirWebsiteCheck.judge() : null";

        /// <summary>A video whose host answered without settling it: nothing is said.</summary>
        private WebsiteCheckItem SettledAtTheEnd(WebsiteCheckItem item) =>
            item.State == "ask" && item.Address is { } address && _videos.TryGetValue(address, out var known) && known is { HostAnswered: true, IsDoubted: false }
                ? item with { State = "notSaid" } : item;

        private void HasEnded(CoreWebView2NavigationCompletedEventArgs completed)
        {
            // The page went on to another address by itself: that one is waited for.
            if (completed.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            _status = completed.HttpStatusCode;
            if (_status != 0) _wasReached = true;
            if (completed.IsSuccess) _hasArrived = true;
            else _didNotArrive = true;
        }

        /// <summary>
        /// Calls the page's drawing clock about 60 times a second
        /// (<c>drawing-clock.js</c>), which nothing else does for a page in no window.
        /// </summary>
        private async Task TurnTheDrawingClock()
        {
            do await AnswerOf(() => _core.ExecuteScriptAsync("window.plantoirFrame?.(); 0"));
            while (await Pause(WebsiteCheckRules.DrawingClockMilliseconds));
        }

        /// <summary>False once the page's time is over.</summary>
        private async Task<bool> Pause(int milliseconds)
        {
            try { await Task.Delay(milliseconds, _over); }   // timed: how often the page is looked at, and its clock turned
            catch (OperationCanceledException) { return false; }
            return !_over.IsCancellationRequested;
        }

#if PLANTOIR_GUARD_PROBE
        private Task<string?> AnswerOf(Func<Task<string>> ask) => AnswerOf(ask, asked => asked);
#else
        private Task<string?> AnswerOf(Func<Windows.Foundation.IAsyncOperation<string>> ask) => AnswerOf(ask, asked => asked.AsTask());
#endif

        /// <summary>What a script answered; null when it could not, or when the page's time was over first.</summary>
        private async Task<string?> AnswerOf<T>(Func<T> ask, Func<T, Task<string>> asTask)
        {
            try
            {
                Task<string> asked = asTask(ask());
                // One left behind by a page being closed is no fault of anyone's.
                _ = asked.ContinueWith(ended => { _ = ended.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                return await asked.WaitAsync(_over);
            }
            catch (Exception) { return null; }
        }

        // ---- Videos -------------------------------------------------------------------------------------------------

        /// <summary>Keeps each frame of the page by the address it was given, and the number that address answered with.</summary>
        private void Follow(CoreWebView2Frame frame)
        {
            var openings = new Dictionary<ulong, Player>();
            frame.NavigationStarting += (_, starting) =>
            {
                // A redirection is the same opening: the page still knows it by its first address.
                if (openings.ContainsKey(starting.NavigationId)) return;
                _players[starting.Uri] = openings[starting.NavigationId] = new Player(frame);
            };
            frame.NavigationCompleted += (_, completed) =>
            {
                if (openings.TryGetValue(completed.NavigationId, out var player)) player.Status = completed.HttpStatusCode;
            };
        }

        private async Task<IReadOnlyList<WebsiteCheckItem>> AskingAboutVideos(IReadOnlyList<WebsiteCheckItem> items)
        {
            var answered = new List<WebsiteCheckItem>();
            foreach (var item in items)
            {
                if (item is not { State: "ask", Address: { } player, Host: { } host })
                {
                    answered.Add(item);
                    continue;
                }
                if (!_videos.TryGetValue(player, out var known)) known = await AskTheHost(player, host);
                if (known.State == "ask") known = await AskThePlayer(player, host, known);
                _videos[player] = known;
                answered.Add(item with { State = known.State });
            }
            return answered;
        }

        /// <summary>The host's public address first (<c>websiteCheck.videos</c>).</summary>
        private async Task<KnownVideo> AskTheHost(string player, string host)
        {
            if (WebsiteCheckRules.VideoAddress(player, host) is not { } video) return new KnownVideo("notSaid", HostAnswered: true);
            int? status = await _reaching.VideoStatusAsync(WebsiteCheckRules.PublicAddress(video, host), _over);
            return WebsiteCheckRules.VideoOutcome(status, host) switch
            {
                WebsiteCheckOutcome.Ok => new KnownVideo("ok", HostAnswered: true),
                WebsiteCheckOutcome.Broken => new KnownVideo("broken", HostAnswered: true),
                _ => new KnownVideo("ask", HostAnswered: status is not null, PublicAnswered: status),
            };
        }

        /// <summary>The second opinion: the player on the page, looked into by the app.</summary>
        private async Task<KnownVideo> AskThePlayer(string player, string host, KnownVideo known)
        {
            _players.TryGetValue(player, out var frame);
            int status = frame?.Status ?? 0;
            var facts = frame is not null && status < 400
                ? WebsiteCheckAnswer.ReadThePagesText<WebsiteCheckPlayerFacts>(await AnswerOf(() => frame.Frame.ExecuteScriptAsync(_scripts.VideoPlayer)))
                : null;
            string state = WebsiteCheckRules.VideoState(host, known.PublicAnswered, status, facts?.Status, facts?.Video ?? false);
            return known with { State = state == "wait" ? "ask" : state, HostAnswered = known.HostAnswered || status != 0 };
        }
    }
}
