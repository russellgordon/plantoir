using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Services;

/// <summary>
/// The update engine's windows (#337): our own ContentDialogs, every word
/// from <see cref="UpdateWording"/> — NetSparkle's own UI is never used, so
/// nothing a teacher reads names the machinery (rule 1). Shown on the newest
/// open main window, on its UI thread.
/// </summary>
public sealed class UpdatePrompts : IUpdatePrompts
{
    private static MainWindow? Host() => App.OpenWindows.LastOrDefault(w => !w.IsClosed);

    /// <summary>
    /// The dialog's result, or NULL when it was never shown (#465): no window
    /// yet, another dialog in front, or a failure putting it up. A dialog that
    /// WAS shown and closed with Esc answers <see cref="ContentDialogResult.None"/>,
    /// which is a real answer; null is not one.
    /// </summary>
    private static Task<ContentDialogResult?> ShowAsync(Func<ContentDialog> make)
    {
        var done = new TaskCompletionSource<ContentDialogResult?>();
        if (Host() is not { } window)
        {
            App.LogDiagnostic("update dialog: no window to show it in yet");
            done.SetResult(null);
            return done.Task;
        }
        window.DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                if (DialogGate.IsOpen(window.Content?.XamlRoot))
                {
                    App.LogDiagnostic("update dialog: another dialog is in front, so not shown");
                    done.TrySetResult(null);
                    return;
                }
                var dialog = make();
                dialog.XamlRoot = window.Content!.XamlRoot;
                done.TrySetResult(await dialog.ShowAsync());
            }
            catch (Exception error) { App.LogDiagnostic("update dialog: " + error.Message); done.TrySetResult(null); }
        });
        return done.Task;
    }

    public async Task<UpdateAnswer> OfferAsync(string version, string? notes, bool important)
    {
        var result = await ShowAsync(() =>
        {
            var dialog = new ContentDialog
            {
                Title = UpdateWording.OfferTitle.Replace("{version}", version),
                Content = new TextBlock { Text = notes ?? "", TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = UpdateWording.OfferInstall,
                DefaultButton = ContentDialogButton.Primary,
            };
            if (!important)
            {
                dialog.SecondaryButtonText = UpdateWording.OfferSkip;
                dialog.CloseButtonText = UpdateWording.OfferLater;
            }
            // #453: an important offer has no Skip and no Not Now, but is never
            // a window the teacher cannot leave. WinUI's Escape closes a
            // ContentDialog with no answer whether or not it has a Close
            // button (measured on the Windows VM, #979:
            // UpdateOfferUiTests), so no key is caught for it; the close
            // answers "not now", and the next daily check offers it again.
            return dialog;
        });
        return result switch
        {
            null => UpdateAnswer.NotShown,
            ContentDialogResult.Primary => UpdateAnswer.Install,
            ContentDialogResult.Secondary when !important => UpdateAnswer.Skip,
            _ => UpdateAnswer.NotNow,
        };
    }

    public Task ShowUpToDateAsync() => ShowAsync(() => Plain(UpdateWording.UpToDate, ""));

    public Task ShowCouldNotCheckAsync() => ShowAsync(() => Plain(UpdateWording.CouldNotCheck, ""));

    public Task ShowHeldAsync(string work, bool onceInstalling) => ShowAsync(() => Plantoir.Views.DialogHelp.With(Plain(
        UpdateWording.HeldTitle.Replace("{work}", work),
        onceInstalling ? UpdateWording.HeldExplanationOnceInstalling : UpdateWording.HeldExplanation), DialogHelpPages.Updates));

    public Task ShowNeedsAdministratorAsync() => ShowAsync(() => Plantoir.Views.DialogHelp.With(Plain(
        UpdateWording.NeedsAdministratorTitle, UpdateWording.NeedsAdministratorExplanationOnWindows), DialogHelpPages.Updates));

    private static ContentDialog Plain(string title, string text) => new()
    {
        Title = title,
        Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        CloseButtonText = UpdateWording.OkButton,
    };

    /// <summary>
    /// Start the installer and quit. FIRST waits for any copy of the tools into
    /// a working folder that has started writing (#484): this quit ends in
    /// <c>Application.Exit</c>, which raises no window's Closing, so the
    /// window's own wait never runs — and the installer overwrites
    /// <c>{app}\Toolchain</c>, the very files the copy is reading. The windows
    /// stay up, with their banner, meanwhile.
    /// </summary>
    public void QuitForInstall(string installerPath, string arguments) => _ = QuitForInstallAfterTheCopy(installerPath, arguments);

    private static async Task QuitForInstallAfterTheCopy(string installerPath, string arguments)
    {
        bool held = false;
        try
        {
            if (ToolchainReadiness.AnyCopyIsWriting)
            {
                App.LogDiagnostic("update install waits for the tools copy to finish");
                held = true;
                await ToolchainReadiness.WhenWritingCopiesFinish();
            }
            // The same for Course Settings (#986 c), and before the installer
            // starts: it meets a Plantoir with nothing left to write.
            await App.FinishWhatIsTypedInEveryWindow();
            Process.Start(new ProcessStartInfo(installerPath, arguments) { UseShellExecute = false });
            App.QuitForUpdate();
        }
        catch (Exception error)
        {
            App.LogDiagnostic("update install: " + error.Message);
            // The installer did not start, so the app carries on: the copies
            // the wait held back go ahead (the batch 4 review's M1).
            if (held) ToolchainReadiness.ReleaseWaitingCopies();
        }
    }

    // ---- What the gate reads -------------------------------------------------

    /// <summary>
    /// This app's own work (CourseActivity), another copy of this executable
    /// with no window (a scheduled publish — unnamed, since its job file is
    /// gone once it starts), and every other process's build or publish lease
    /// in the folders the real settings name.
    /// </summary>
    public static AppUpdates.Snapshot Snapshot()
    {
        var underWay = CourseActivity.UnderWay();
        var copies = new List<AppUpdates.OtherCopy>();
        try
        {
            foreach (var other in Process.GetProcessesByName("Plantoir").Where(p => p.Id != Environment.ProcessId))
                if (other.MainWindowHandle == IntPtr.Zero) copies.Add(new AppUpdates.OtherCopy(other.Id, "scheduledPublish"));
        }
        catch (Exception) { }
        var folders = MachineWork.KnownFolders(MachineWork.RealSettingsPath());
        var leases = MachineWork.Read(folders, () => Array.Empty<int>()).Leases
            .Select(l => new AppUpdates.LeaseFact(l.Lease.Pid, l.Lease.Kind, l.Lease.Course)).ToList();
        return new AppUpdates.Snapshot(
            // An install waits for a share being put back by itself too; only a quit does not.
            Enumerable.Repeat(("", 0), underWay.Publishes + underWay.LaterTries.Count).ToList(),
            Enumerable.Repeat(("", 0), underWay.PreviewsBeingBuilt).ToList(),
            underWay.PreviewsOpen, copies, leases);
    }
}
