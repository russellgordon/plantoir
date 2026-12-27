using System;
using Microsoft.Web.WebView2.Core;

namespace Plantoir.Views;

/// <summary>
/// The one WebView2 environment the local-page views share (the Planning tab;
/// #811's Coverage tab), apart from the section preview's: its own user-data
/// folder and a proxy that goes nowhere (790 plan review H1). Kept in a file
/// with no WinUI type so <c>Plantoir.GuardProbe</c> measures exactly these
/// arguments, and this way of making it.
/// </summary>
public static partial class LocalPagesEnvironment
{
    /// <summary>
    /// Every connection Chromium makes goes to a proxy at 127.0.0.1:9, where
    /// nothing answers, loopback included (<c>&lt;-loopback&gt;</c>). Measured by
    /// the plan review's probe: a <c>&lt;link rel=preconnect&gt;</c> opened two
    /// TCP connections and a <c>&lt;meta refresh&gt;</c> to the web four (two of
    /// them before <c>NavigationStarting</c>), none of which raised
    /// <c>WebResourceRequested</c>; with these arguments, none. The app's own
    /// responses are made before any proxy is asked, so the plans still load.
    /// </summary>
    public const string BrowserArguments = "--proxy-server=127.0.0.1:9 --proxy-bypass-list=<-loopback>";

    /// <summary>The environment's own user-data folder, under the app's data folder.</summary>
    public const string UserDataFolderName = "WebView2-local-pages";

    /// <summary>The InPrivate profile each kind of page is shown in: nothing is kept between views.</summary>
    public const string PlansProfile = "plans";

    /// <summary>The Coverage tab's profile (#811).</summary>
    public const string CoverageProfile = "coverage";

    /// <summary>The Help window's profile (#886).</summary>
    public const string HelpProfile = "help";

    /// <summary>The variable that overrides the folder any environment is created with; <c>Program.Main</c> sets it for the section preview.</summary>
    public const string PreviewFolderVariable = "WEBVIEW2_USER_DATA_FOLDER";

    /// <summary>
    /// What the environment is created with: the dead proxy, and crash reports
    /// kept on the computer, as the section preview's are (#913, the owner's
    /// ruling; <c>PreviewBrowserEnvironment</c> cites Microsoft's pages). The
    /// other half of #913, SmartScreen, is a view's setting:
    /// <c>GuardedSite.Attach</c>.
    /// </summary>
    public static CoreWebView2EnvironmentOptions Options() => new()
    {
        AdditionalBrowserArguments = BrowserArguments,
        IsCustomCrashReportingEnabled = true,
    };

    /// <summary>
    /// Runs <paramref name="create"/>, the one call that makes an environment,
    /// with <see cref="PreviewFolderVariable"/> taken away, and puts it back
    /// whatever happens. The variable is read during the call itself, before
    /// it returns. On the interface thread, where the preview's environment is
    /// made too, so neither call can see the other's folder.
    /// </summary>
    public static T WithoutThePreviewsFolder<T>(Func<T> create)
    {
        string? previewFolder = Environment.GetEnvironmentVariable(PreviewFolderVariable);
        Environment.SetEnvironmentVariable(PreviewFolderVariable, null);
        try { return create(); }
        finally { Environment.SetEnvironmentVariable(PreviewFolderVariable, previewFolder); }
    }
}
