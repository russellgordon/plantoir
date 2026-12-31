using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// Section ▸ Draw a Circuit (#487, ruling 305.2) and saving what is drawn:
/// <c>shared-rules.json</c> → <c>circuitFences.drawingPage</c>. The rules are
/// <see cref="CircuitDrawing"/>'s; this is the pane's half.
/// </summary>
public sealed partial class SectionDetailView
{
    /// <summary>
    /// The drawing page, in the Website tab, from this section's own preview:
    /// Back returns to the page the teacher was on. Chosen again while it is
    /// there, only the tab is shown, so a circuit half drawn is left alone.
    /// </summary>
    internal void PressDrawACircuit()
    {
        if (_isTornDown || _previewUrl is not { } root) return;
        ShowTab(SectionProblems.Tab.Website, focusTheTable: false);
        if (CircuitDrawing.IsTheDrawingPage(Preview.CoreWebView2?.Source, root)) return;
        ActivityTrail.Note(ActivityTrail.Event.OpenedThePageForDrawingACircuit, CircuitDrawing.TrailWords, _course.Code, _sectionNumber);
        _ = NavigateAsAppAsync(CircuitDrawing.PageOn(root));
    }

    /// <summary>
    /// The simulator saves by downloading a file it made in the page. Such a
    /// download asks where to save, in the course's Media, in place of going
    /// to the Downloads folder. Once for each browser the pane makes.
    /// </summary>
    private void AskWhereToSaveACircuit()
    {
        if (Preview.CoreWebView2 is not { } core) return;
        core.DownloadStarting += (sender, args) =>
        {
            if (_isTornDown || _previewUrl is not { } root) return;
            if (!CircuitDrawing.WasMadeInThePage(args.DownloadOperation.Uri, root)) return;
            _ = SaveWhereTheTeacherChoosesAsync(args);
        };
    }

    /// <summary>
    /// The download waits, by its deferral, for the dialog's answer. The
    /// dialog has asked before replacing a file, and WebView2 writes over a
    /// file whose path it is given.
    /// </summary>
    private async Task SaveWhereTheTeacherChoosesAsync(CoreWebView2DownloadStartingEventArgs args)
    {
        // Before the first wait, or the download would not be held.
        var held = args.GetDeferral();
        try
        {
            args.Handled = true;   // the browser's own box of downloads
            string? chosen = await SaveDialog.AskAsync(
                WinRT.Interop.WindowNative.GetWindowHandle(_window),
                CircuitDrawing.StartsIn(_course.DirectoryPath),
                Path.GetFileName(args.ResultFilePath));
            if (chosen is null)
            {
                args.Cancel = true;
                return;
            }
            args.ResultFilePath = chosen;
            args.DownloadOperation.StateChanged += (operation, change) =>
            {
                if (operation.State == CoreWebView2DownloadState.Interrupted) _ = SayTheCircuitWasNotSavedAsync();
            };
        }
        catch (Exception error)
        {
            App.LogDiagnostic($"saving a circuit: {error.Message}");
            args.Cancel = true;
            _ = SayTheCircuitWasNotSavedAsync();
        }
        finally { held.Complete(); }
    }

    /// <summary>The file could not be written (<c>drawingPage.notSaved</c>).</summary>
    private async Task SayTheCircuitWasNotSavedAsync()
    {
        var dialog = new ContentDialog
        {
            Title = CircuitDrawing.NotSavedTitle,
            Content = FormBuilders.DialogExplanation(CircuitDrawing.NotSavedMessage),
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
        };
        AutomationProperties.SetAutomationId(dialog, "circuitNotSaved");
        await ShowDialogSafelyAsync(dialog);
    }
}
