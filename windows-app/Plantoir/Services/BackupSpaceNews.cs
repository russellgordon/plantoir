using System;
using System.Collections.Generic;
using System.Linq;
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
    private static bool s_isAsking;

    /// <summary>Once, at launch, on the window thread.</summary>
    internal static void Listen(DispatcherQueue windowThread) =>
        BackupSpaceKeeper.Ended += news => windowThread.TryEnqueue(() => Tell(news));

    private static async void Tell(BackupSpaceKeeper.News news)
    {
        try
        {
            var windows = new List<MainWindow>();
            foreach (MainWindow window in App.OpenWindows)
            {
                if (window.IsClosed || window.Workspace.WorkspacePath is not { } folder) continue;
                if (WorkingFolder.IsTheSame(Workspace.CoursesDirectory(folder), news.CoursesDirectory)) windows.Add(window);
            }
            if (news.BackupsWent)
            {
                foreach (MainWindow window in windows)
                {
                    window.Workspace.ReloadBackupsOnly();
                    window.SidebarPane.Refresh();
                }
            }
            // With no window on the folder it cannot be shown: it stays owed (ruling 181).
            if (!news.AlertIsDue || s_isAsking || App.Settings.BackupSpaceLimitTold || windows.Count == 0) return;
            s_isAsking = true;
            try
            {
                MainWindow front = windows.OrderByDescending(window => window.InFrontAt).First();
                if (!await front.SidebarPane.ShowTheBackupSpaceAlert(news.InUse, news.Limit)) return;
                App.Settings.BackupSpaceLimitTold = true;
                App.Settings.Save();
            }
            finally { s_isAsking = false; }
        }
        catch (Exception error) { App.LogDiagnostic($"backup space news: {error.Message}"); }
    }
}
