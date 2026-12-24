using System;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Models;

namespace Plantoir.Views;

public static partial class LocalPagesEnvironment
{
    private static Task<CoreWebView2Environment>? _creating;

    /// <summary>
    /// The one environment, made the first time a local-page view asks for it
    /// and shared by every one after, on the interface thread. A failure is not
    /// kept: the next view asks again.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured</b> (<c>Plantoir.GuardProbe --env-check</c>, this PC,
    /// WebView2 1.0.3179.45): <c>WEBVIEW2_USER_DATA_FOLDER</c>, which
    /// <c>Program.Main</c> sets for the section preview, OVERRIDES the folder an
    /// environment is created with, and a second environment with other
    /// arguments on the preview's folder failed to start
    /// (<c>0x8007139F</c>, "the group or resource is not in the correct
    /// state"). With the variable taken away for the one call and put back,
    /// both environments live in one process, each with its own browser
    /// process (<see cref="WithoutThePreviewsFolder"/>).</para>
    /// </remarks>
    public static Task<CoreWebView2Environment> GetAsync()
    {
        if (_creating is { IsFaulted: false, IsCanceled: false } existing) return existing;
        try
        {
            _creating = WithoutThePreviewsFolder(() =>
                CoreWebView2Environment.CreateWithOptionsAsync("", AppDataRoot.Combine(UserDataFolderName), Options()).AsTask());
        }
        catch (Exception error)
        {
            _creating = Task.FromException<CoreWebView2Environment>(error);
        }
        return _creating;
    }

    /// <summary>
    /// A view's browser has stopped by itself: the next view asks for the
    /// environment anew, as Microsoft's own sample does after
    /// <c>BrowserProcessExited</c>. On the interface thread. The folder and
    /// the options are the same, so a view that still lives is not disturbed.
    /// </summary>
    public static void ItsBrowserHasStopped() => _creating = null;

    /// <summary>The InPrivate controller a view of <paramref name="profile"/> is made with: nothing kept between views.</summary>
    public static CoreWebView2ControllerOptions ControllerOptions(CoreWebView2Environment environment, string profile)
    {
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        options.ProfileName = profile;
        return options;
    }
}
