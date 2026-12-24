using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Plantoir.Core.Models;

namespace Plantoir.Services;

/// <summary>
/// Carries what a pass of <see cref="BackupSpaceKeeper"/> did to the windows
/// (#1063, #1145): every window on the folder reads its backups again when
/// some went, and one of them shows the one alert when it is due.
/// </summary>
internal static class BackupSpaceNews
{
    /// <summary>What the alert will say: the newest figures. On the window thread alone, as is the next one.</summary>
    private static BackupSpaceKeeper.News? s_newest;

    /// <summary>The window the alert is up in, or waits in for another dialog to close; null when there is none.</summary>
    private static MainWindow? s_askingIn;

    /// <summary>Once, at launch, on the window thread.</summary>
    internal static void Listen(DispatcherQueue windowThread) =>
        BackupSpaceKeeper.Ended += news => windowThread.TryEnqueue(() => Tell(news));

    private static async void Tell(BackupSpaceKeeper.News news)
    {
        try
        {
            if (news.BackupsWent)
            {
                foreach (MainWindow window in WindowsOn(news.CoursesDirectory))
                {
                    window.Workspace.ReloadBackupsOnly();
                    window.SidebarPane.Refresh();
                }
            }
            if (news.AlertIsDue) await ShowTheAlert(news);
        }
        catch (Exception error) { App.LogDiagnostic($"backup space news: {error.Message}"); }
    }

    /// <summary>
    /// The one alert, over the front window on the folder. It waits there while
    /// another dialog is up, as the mac's <c>backupSpaceNotice</c> waits on its
    /// window. With no window on the folder it cannot be shown: it stays owed
    /// (ruling 181).
    /// </summary>
    private static async Task ShowTheAlert(BackupSpaceKeeper.News news)
    {
        if (s_askingIn is { IsClosed: false })
        {
            // One waits already, and will say these figures.
            if (s_newest is { } waiting && WorkingFolder.IsTheSame(waiting.CoursesDirectory, news.CoursesDirectory)) s_newest = news;
            return;
        }
        s_newest = news;
        while (!App.Settings.BackupSpaceLimitTold
               && WindowsOn(news.CoursesDirectory).OrderByDescending(window => window.InFrontAt).FirstOrDefault() is { } front)
        {
            s_askingIn = front;
            bool isAnswered;
            try { isAnswered = await front.SidebarPane.ShowTheBackupSpaceAlert(() => s_newest ?? news); }
            finally { if (ReferenceEquals(s_askingIn, front)) s_askingIn = null; }
            if (isAnswered)
            {
                App.Settings.BackupSpaceLimitTold = true;
                App.Settings.Save();
                return;
            }
            // Another alert began meanwhile, or this window still shows the
            // folder and could not show it. A window that closed or moved to
            // another folder while the alert waited passes it to the next.
            if (s_askingIn is not null || WindowsOn(news.CoursesDirectory).Contains(front)) return;
        }
    }

    private static List<MainWindow> WindowsOn(string coursesDirectory)
    {
        var windows = new List<MainWindow>();
        foreach (MainWindow window in App.OpenWindows)
        {
            if (window.IsClosed || window.Workspace.WorkspacePath is not { } folder) continue;
            if (WorkingFolder.IsTheSame(Workspace.CoursesDirectory(folder), coursesDirectory)) windows.Add(window);
        }
        return windows;
    }
}
