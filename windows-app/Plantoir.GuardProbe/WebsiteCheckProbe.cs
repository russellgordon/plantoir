using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Models;
using Plantoir.Views;

namespace Plantoir.GuardProbe;

/// <summary>
/// The website check's own browser (#1233, <see cref="WebsiteCheckBrowser"/>)
/// on the real WebView2 runtime, for <c>WebsiteCheckPageTests</c>, and for
/// measuring it by hand on a page of a real website.
/// </summary>
/// <remarks>
/// <para>The list is a JSON file: <c>{udf, scripts, atOnce, parent, visible,
/// pages}</c>. <c>parent</c> is <c>message</c> (the app's own way) or
/// <c>form</c> (a window that is never shown), and <c>visible</c> what the
/// browser is told, both to be measured against each other. Each page is
/// <c>{name, address, seconds, secondsBeforeAskingForFiles, videoHostAnswers}</c>;
/// <c>videoHostAnswers</c> is a number, or null for no answer, or <c>"real"</c>
/// to ask YouTube or Vimeo themselves. One with <c>stopped</c> true is asked
/// for by a check that was cancelled already, and prints <c>STOPPED name</c>
/// when no browser is opened for it. <c>beingDeleted</c> names a profile that is
/// made and deleted before the first page, and <c>askedForAgain</c> one that is
/// asked for after the last; the browser is kept open throughout, and each
/// prints <c>REFUSED name</c> when WebView2 is still deleting it, or
/// <c>FREE name</c>. With <c>askedForAgain</c>, <c>FOLDER name</c> is printed for
/// each profile's folder there is while a page is open; and a file is held open in
/// that profile's own folder (<c>HELD name</c>) until the browser and every process
/// of it have ended (<c>ENDED</c>), so WebView2 cannot delete the folder then.</para>
/// <para>Printed for each page: <c>PAGE {name, reached, couldNotBeChecked,
/// leftOut, seconds, items}</c>, as JSON on one line.</para>
/// </remarks>
internal static class WebsiteCheckProbe
{
    /// <summary>YouTube and Vimeo, answering one number.</summary>
    private sealed class VideoHostStandIn(int? answer) : IWebsiteCheckReaching
    {
        public Task<bool> AnswersAsync(Uri address, CancellationToken stop) => Task.FromResult(true);
        public Task<string?> HtmlAsync(Uri address, CancellationToken stop) => Task.FromResult<string?>(null);
        public Task<int?> VideoStatusAsync(Uri address, CancellationToken stop) => Task.FromResult(answer);
    }

    public static async Task<int> RunAsync(string listPath, nint form, Action<string> say)
    {
        var list = JsonNode.Parse(File.ReadAllText(listPath))!.AsObject();
        if (WebsiteCheckScripts.ReadFrom(list["scripts"]!.GetValue<string>()) is not { } scripts)
        {
            say("ERROR the scripts are not at " + list["scripts"]);
            return 2;
        }
        var environment = await CoreWebView2Environment.CreateAsync(null, list["udf"]!.GetValue<string>(),
            new CoreWebView2EnvironmentOptions { IsCustomCrashReportingEnabled = true });
        string? beingDeleted = list["beingDeleted"]?.GetValue<string>(), askedForAgain = list["askedForAgain"]?.GetValue<string>();
        // Raised once the browser and all its processes have ended and the folder is let go of
        // (https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2environment.browserprocessexited).
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        environment.BrowserProcessExited += (_, _) => ended.TrySetResult();
        FileStream? held = null;
        // A deleted profile goes as the browser ends: one more view keeps it from ending.
        var keepsItOpen = beingDeleted is null && askedForAgain is null ? null : await environment.CreateCoreWebView2ControllerAsync(form);
        if (beingDeleted is not null)
        {
            var deleted = await environment.CreateCoreWebView2ControllerAsync(form, Named(environment, beingDeleted));
            deleted.CoreWebView2.Profile.Delete();
            await SayWhetherItIsRefusedAsync(environment, form, beingDeleted, say);
        }
        nint parent = list["parent"]?.GetValue<string>() == "form" ? form : WebsiteCheckBrowser.Arrangement.MessageOnly;
        bool visible = list["visible"]?.GetValue<bool>() ?? true;
        var waiting = new Queue<JsonObject>(list["pages"]!.AsArray().Select(page => page!.AsObject()));

        async Task CheckTheNextPages()
        {
            while (waiting.TryDequeue(out var page))
            {
                string name = page["name"]!.GetValue<string>();
                var answer = page["videoHostAnswers"];
                IWebsiteCheckReaching reaching = answer?.GetValueKind() == JsonValueKind.String
                    ? new WebsiteCheckReachingOverHttps() : new VideoHostStandIn(answer?.GetValue<int>());
                var arrangement = new WebsiteCheckBrowser.Arrangement(parent, visible, TimeSpan.FromSeconds(page["seconds"]!.GetValue<double>()),
                                                                      page["secondsBeforeAskingForFiles"]!.GetValue<double>());
                var browser = new WebsiteCheckBrowser(() => Task.FromResult(environment),
                                                      core => core.Settings.IsReputationCheckingRequired = false, scripts, reaching, arrangement);
                var took = Stopwatch.StartNew();
                bool isStopped = page["stopped"]?.GetValue<bool>() == true;
                using var pages = await browser.OpenAsync(tries: 0, new CancellationToken(canceled: isStopped));
                if (pages is null)
                {
                    say((isStopped ? "STOPPED " : "ERROR no browser for ") + name);
                    continue;
                }
                var result = await pages.CheckAsync(new WebsiteCheckPlan.Page(name, new Uri(page["address"]!.GetValue<string>())), CancellationToken.None);
                if (askedForAgain is not null)
                {
                    foreach (string folder in Directory.GetDirectories(Path.Combine(list["udf"]!.GetValue<string>(), WebsiteCheckProfiles.BrowsersFolder)))
                    {
                        say("FOLDER " + Path.GetFileName(folder));
                        if (held is not null || !folder.EndsWith(askedForAgain, StringComparison.Ordinal)) continue;
                        held = new FileStream(Path.Combine(folder, "held-by-the-probe"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        say("HELD " + askedForAgain);
                    }
                }
                say("PAGE " + JsonSerializer.Serialize(new
                {
                    name,
                    reached = result.WasReached,
                    couldNotBeChecked = result.CouldNotBeChecked,
                    leftOut = result.LeftOut,
                    seconds = Math.Round(took.Elapsed.TotalSeconds, 1),
                    items = result.Items,
                }));
            }
        }

        int atOnce = list["atOnce"]?.GetValue<int>() ?? WebsiteCheckRules.PagesAtOnce;
        await Task.WhenAll(Enumerable.Range(0, atOnce).Select(_ => CheckTheNextPages()));
        if (askedForAgain is not null) await SayWhetherItIsRefusedAsync(environment, form, askedForAgain, say);
        keepsItOpen?.Close();
        if (held is not null)
        {
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));
            GC.KeepAlive(environment);   // its event is what was waited for
            held.Dispose();
            say("ENDED");
        }
        return 0;
    }

    private static CoreWebView2ControllerOptions Named(CoreWebView2Environment environment, string profile)
    {
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        options.ProfileName = profile;
        return options;
    }

    /// <summary>
    /// Asks for a profile by name until WebView2 refuses it as one still being
    /// deleted, for five seconds at the most: a deletion is asked of another
    /// process, which may not have heard of it yet.
    /// </summary>
    private static async Task SayWhetherItIsRefusedAsync(CoreWebView2Environment environment, nint form, string profile, Action<string> say)
    {
        var asking = Stopwatch.StartNew();
        while (asking.Elapsed < TimeSpan.FromSeconds(5))
        {
            try { (await environment.CreateCoreWebView2ControllerAsync(form, Named(environment, profile))).Close(); }
            catch (Exception refusal) when (WebsiteCheckProfiles.IsStillBeingDeleted(refusal))
            {
                say("REFUSED " + profile);
                return;
            }
            catch (Exception) { }   // closed under it by the deletion: asked for again
            await Task.Delay(100);   // timed: how often it is asked for
        }
        say("FREE " + profile);
    }
}
