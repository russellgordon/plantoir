using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Windows.Graphics;

namespace Plantoir.Views;

/// <summary>
/// The Licence Agreement step (#1018; page four, drawings 39 to 41): Plantoir's
/// first and only window until the teacher answers. The rule, the words and
/// the record are <see cref="LicenceAgreement"/>'s.
/// </summary>
/// <remarks>
/// <para><b>A window, not a ContentDialog:</b> a dialog needs a window to sit
/// in, and none may be open yet.</para>
///
/// <para><b>Neither choice is made when it opens</b>, as on the installer's
/// page. Two RadioButtons of one group: Tab reaches them without choosing,
/// unlike the installer's Win32 pair, so no Tab stop needs moving.</para>
///
/// <para><b>One scroll for the whole page, the buttons outside it:</b> with
/// Windows' text size at its largest the terms are taller than a small
/// screen, and Quit Plantoir and Continue must stay in sight.</para>
///
/// <para><b>Closing it is Quit Plantoir.</b> Nothing has been opened, so
/// there is nothing to ask about first.</para>
/// </remarks>
public sealed class LicenceAgreementWindow : Window
{
    private readonly RadioButton _accept;
    private readonly RadioButton _doNotAccept;
    private readonly Button _continue;
    private readonly Action _agreed;
    private readonly Action _closedWithoutAgreeing;
    private bool _hasAgreed;

    /// <summary>The step while it is up: what keeps it (UI thread only).</summary>
    private static LicenceAgreementWindow? _open;

    /// <summary>Asks. Exactly one of the two runs, once, on this thread.</summary>
    /// <param name="agreed">The teacher pressed Continue: open Plantoir. Runs before this window closes, since the app ends with its last window.</param>
    /// <param name="closedWithoutAgreeing">Quit Plantoir, or the window closed: quit.</param>
    public static void Ask(Action agreed, Action closedWithoutAgreeing)
    {
        _open = new LicenceAgreementWindow(agreed, closedWithoutAgreeing);
        _open.Activate();
    }

    private LicenceAgreementWindow(Action agreed, Action closedWithoutAgreeing)
    {
        _agreed = agreed;
        _closedWithoutAgreeing = closedWithoutAgreeing;
        Title = "Plantoir";

        var title = new TextBlock
        {
            Text = LicenceAgreement.Title,
            Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        AutomationProperties.SetAutomationId(title, "licenceAgreementTitle");

        var introduction = new TextBlock { Text = LicenceAgreement.Introduction, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(introduction, "licenceAgreementIntroduction");

        var termsHeading = new TextBlock
        {
            Text = LicenceAgreement.TermsHeading,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(termsHeading, AutomationHeadingLevel.Level2);
        var terms = new TextBlock { Text = LicenceAgreement.Terms, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(terms, "licenceAgreementTerms");
        var termsText = new StackPanel { Spacing = 8 };
        termsText.Children.Add(termsHeading);
        termsText.Children.Add(terms);
        Border termsBox = FormBuilders.SampleBox(termsText);
        termsBox.Margin = new Thickness(0);

        _accept = Choice(LicenceAgreement.Accept, "licenceAgreementAccept");
        _doNotAccept = Choice(LicenceAgreement.DoNotAccept, "licenceAgreementDoNotAccept");
        var choices = new StackPanel();
        AutomationProperties.SetName(choices, LicenceAgreement.Title);
        choices.Children.Add(_accept);
        choices.Children.Add(_doNotAccept);

        var page = new StackPanel { Spacing = 12, Padding = new Thickness(24, 20, 24, 16) };
        page.Children.Add(title);
        page.Children.Add(introduction);
        page.Children.Add(termsBox);
        page.Children.Add(choices);
        var scroll = new ScrollViewer
        {
            Content = page,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        var quit = new Button { Content = LicenceAgreement.QuitButton, MinWidth = 120 };
        AutomationProperties.SetAutomationId(quit, "licenceAgreementQuit");
        quit.Click += (_, _) => Close();
        _continue = new Button { Content = LicenceAgreement.ContinueButton, MinWidth = 120 };
        AutomationProperties.SetAutomationId(_continue, "licenceAgreementContinue");
        _continue.Click += (_, _) => Agree();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Padding = new Thickness(24, 12, 24, 24),
        };
        buttons.Children.Add(quit);
        buttons.Children.Add(_continue);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(buttons, 1);
        root.Children.Add(scroll);
        root.Children.Add(buttons);
        // Enter presses Continue, the default button, once it can be pressed.
        // Heard before the choice that has the focus hears it, so the press is
        // judged by what was chosen BEFORE it.
        root.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter) return;
            if (!LicenceAgreement.EnterPressesContinue(Accepts, aButtonHasTheFocus: args.OriginalSource is Button)) return;
            args.Handled = true;
            Agree();
        };

        try { SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop(); } catch { }
        // Content BEFORE WindowTheme.Apply, which follows the content's theme.
        Content = root;
        WindowTheme.Apply(this);
        ShowWhetherContinueCanBePressed();

        SizeAndPlace();
        try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Plantoir.ico")); }
        catch { /* a missing icon must never stop the window */ }
        // The end of a session writes the trail's closing line (#565), as for a
        // main window: without it the next launch would take this run for a crash.
        SessionEnding.Watch(WinRT.Interop.WindowNative.GetWindowHandle(this));

        Closed += (_, _) =>
        {
            _open = null;
            if (_hasAgreed) return;
            ActivityTrail.Note(ActivityTrail.Event.LicenceAgreementAnswered, LicenceAgreement.ClosedWithoutAgreeingLine);
            _closedWithoutAgreeing();
        };
    }

    private RadioButton Choice(string words, string automationId)
    {
        var radio = new RadioButton
        {
            Content = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap },
            GroupName = "licenceAgreement",
            IsChecked = false,
        };
        AutomationProperties.SetName(radio, words);
        AutomationProperties.SetAutomationId(radio, automationId);
        radio.Checked += (_, _) => ShowWhetherContinueCanBePressed();
        return radio;
    }

    /// <summary>The teacher's choice; null while neither is made.</summary>
    private bool? Accepts
    {
        get
        {
            if (_accept.IsChecked == true) return true;
            if (_doNotAccept.IsChecked == true) return false;
            return null;
        }
    }

    /// <summary>Continue is greyed, and plain, until "I accept the agreement" is the choice; then it can be pressed and wears the accent.</summary>
    private void ShowWhetherContinueCanBePressed()
    {
        bool can = LicenceAgreement.CanContinue(Accepts);
        _continue.IsEnabled = can;
        _continue.Style = (Style)Application.Current.Resources[can ? "AccentButtonStyle" : "DefaultButtonStyle"];
    }

    private void Agree()
    {
        if (_hasAgreed) return;
        _hasAgreed = true;
        if (!LicenceAgreement.RecordAgreement(AppDataRoot.Current))
            App.LogDiagnostic("Licence Agreement: the record could not be written, so it is asked again next time");
        ActivityTrail.Note(ActivityTrail.Event.LicenceAgreementAnswered, LicenceAgreement.AgreedLine);
        AppWindow.Hide();
        _agreed();
        Close();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    /// <summary>About 580 × 580 effective pixels, centred on the display's work area; AppWindow speaks raw pixels.</summary>
    private void SizeAndPlace()
    {
        double scale = 1.0;
        try { scale = Math.Max(1.0, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0); }
        catch { }
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(580 * scale), workArea.Width);
        int height = Math.Min((int)(580 * scale), workArea.Height);
        AppWindow.Resize(new SizeInt32(width, height));
        AppWindow.Move(new PointInt32(workArea.X + (workArea.Width - width) / 2,
                                      workArea.Y + (workArea.Height - height) / 2));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // Effective pixels, unlike the sizes above: the presenter scales them itself (#542).
            (presenter.PreferredMinimumWidth, presenter.PreferredMinimumHeight) =
                LicenceAgreement.MinimumSize(workArea.Width, workArea.Height, scale);
        }
    }
}
