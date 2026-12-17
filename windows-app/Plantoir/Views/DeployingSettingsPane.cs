using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// File ▸ Settings ▸ Deploying: the Cloudflare Account ID, the one deploying
/// answer that belongs to the teacher rather than to a course (#491; the mac's
/// <c>DeployingSettingsView.swift</c>). The ONLY place in the app that changes
/// the ID — <c>CloudflareAccountInSettingsTests</c> reads the source to keep it
/// that way. A course's Deploying section and the new-course wizard show it
/// read-only with Open Settings…, and follow it live through
/// <see cref="AppSettings.CloudflareAccountIdChanged"/>.
/// </summary>
/// <remarks>
/// <para><b>Held in memory as it is typed, committed when the teacher leaves the field</b>
/// (#899 Win-33). Every keystroke changes the ID in memory only (a wizard
/// waiting on it enables Create the moment it is valid); the commit stores it
/// as ONE Undo step and writes the trail line from what that commit changed —
/// on Enter, when the field loses focus, when another section is chosen, when
/// the teacher switches to another window (Settings is modeless, so going back
/// to the main window moves no focus INSIDE this one and raises no LostFocus —
/// the window's Deactivated stands in for it), when the window closes, and at
/// quit (<see cref="SettingsWindow.NoteBeforeQuit"/>). A line per key would
/// bury everything else on the trail; no line at all would leave "every
/// Cloudflare deploy started failing on Tuesday" with no answer. The box
/// follows the store only when an Undo or a Redo changed the stored ID.</para>
///
/// <para><b>The instructions are inline</b>, in an expander under the field,
/// rather than in a dialog with a field of its own as the mac's sheet has
/// ("Use This ID"): the pane's own field already does that job, and inline
/// they sit beside what they explain.</para>
/// </remarks>
public sealed class DeployingSettingsPane
{
    /// <summary>What the Settings window shows for this section.</summary>
    public FrameworkElement Root { get; }

    private readonly AppSettings _settings;
    private readonly TextBox _field;
    private readonly TextBlock _problem;

    public DeployingSettingsPane(AppSettings settings)
    {
        _settings = settings;

        var panel = new StackPanel { Spacing = 8, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        AddStoppingSection(panel, settings);
        panel.Children.Add(FormBuilders.SectionHeaderWithCaption("Cloudflare Pages", null));

        _field = new TextBox
        {
            Header = "Cloudflare Account ID",
            PlaceholderText = "32 letters and digits",
            Text = settings.CloudflareAccountId,
            MaxWidth = 420,
            HorizontalAlignment = HorizontalAlignment.Left,
            MinWidth = 360,
        };
        AutomationProperties.SetAutomationId(_field, "cloudflareAccountField");
        AutomationProperties.SetName(_field, "Cloudflare Account ID");
        panel.Children.Add(_field);

        // What is wrong with what was typed. Nothing is said about an EMPTY ID
        // here: a teacher who never deploys to Cloudflare has no reason to
        // fill it in, and the course that needs one says so itself.
        _problem = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"],
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(_problem, "cloudflareAccountProblem");
        panel.Children.Add(_problem);

        // Where to find it, inline (see the remarks). Opening it is recorded,
        // as it was in a course's settings: a teacher who had to go looking is
        // the teacher whose first deploy is about to need it.
        var help = new Expander
        {
            Header = "Where do I find this?",
            Content = CredentialRequestPanel.Build(CredentialRequests.CloudflareAccountIDHelp),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(help, "cloudflareAccountHelpButton");
        AutomationProperties.SetName(help, "Where do I find this?");
        help.Expanding += (_, _) => ActivityTrail.Note(ActivityTrail.Event.AskedForACredential,
            "opened the instructions for finding a Cloudflare Account ID");
        panel.Children.Add(help);

        panel.Children.Add(FormBuilders.ExampleCaption(
            "Every course that deploys to Cloudflare Pages uses this one account. Each course chooses where it deploys in its own settings."));
        panel.Children.Add(FormBuilders.ExampleCaption(
            "Sign in at dash.cloudflare.com and open Workers and Pages — the Account ID is shown on the right, and it’s also the long code in the address bar."));

        // Held in memory as typed, NOT echoed back: the pane does not listen to
        // CloudflareAccountIdChanged, so the trimmed value never replaces the
        // text under the teacher's cursor.
        _field.TextChanged += (_, _) =>
        {
            _settings.TypeCloudflareAccountId(_field.Text.Trim());
            RefreshProblem();
        };
        // Only an Undo or a Redo of the stored ID puts it in the box: listened
        // to while the box is shown, and shown as stored when it comes back.
        _field.Loaded += (_, _) =>
        {
            _settings.AccountIdFollowedTheStore -= ShowTheStoredId;
            _settings.AccountIdFollowedTheStore += ShowTheStoredId;
            ShowTheStoredId();
        };
        _field.Unloaded += (_, _) => _settings.AccountIdFollowedTheStore -= ShowTheStoredId;
        _field.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Enter) _ = NoteTheChange();
        };
        _field.LostFocus += (_, _) => _ = NoteTheChange();

        RefreshProblem();
        Root = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 20, 0),   // the scrollbar's gutter, as the Assistant section has
        };
    }

    /// <summary>
    /// The Stopping section, first in the pane (#1009, the mac's
    /// <c>StopQuestionSettingsSection</c>, #988 ruling 4): one checkbox per
    /// stop question, each its own setting, both on by default, and the way
    /// back from either question's Don't ask again. Shown as stored BEFORE
    /// listening, so opening the pane writes nothing; each change writes one
    /// "stop question setting changed" line. Checkboxes, as the Obsidian
    /// section's own setting is. Every word is <c>stopQuestions</c>' (the
    /// footer is <c>windowsWording.footer</c>: no Command-Period here).
    /// </summary>
    private static void AddStoppingSection(StackPanel panel, AppSettings settings)
    {
        panel.Children.Add(FormBuilders.SectionHeaderWithCaption(StopQuestionWording.SectionHeader, null));
        foreach (var (question, automationId) in new[]
                 {
                     (StopQuestion.Deploy, "asksBeforeStoppingADeploySetting"),
                     (StopQuestion.Share, "asksBeforeStoppingAShareSetting"),
                 })
        {
            string label = StopQuestionWording.SettingLabel(question);
            var box = new CheckBox
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                IsChecked = settings.AsksBeforeStopping(question),
            };
            AutomationProperties.SetAutomationId(box, automationId);
            AutomationProperties.SetName(box, label);
            // Each change is one Undo step (#899 Win-32); a step refused
            // changes nothing, and the box goes back to what is stored (setting
            // it to the stored value changes nothing again).
            void ShowWhatIsStored()
            {
                bool stored = settings.AsksBeforeStopping(question);
                if (box.IsChecked != stored) box.IsChecked = stored;
            }
            // The box shows the choice at once; the step is made off this
            // thread, in the order begun (#949 E1d).
            box.Checked += async (_, _) =>
            {
                await StopQuestionWording.SetAskedAsync(question, true, settings, StopQuestionChangedFrom.Settings);
                ShowWhatIsStored();
            };
            box.Unchecked += async (_, _) =>
            {
                await StopQuestionWording.SetAskedAsync(question, false, settings, StopQuestionChangedFrom.Settings);
                ShowWhatIsStored();
            };
            // A question's Don't ask again, ticked while this pane is open,
            // shows here at once (#1009's review). Setting the box to what is
            // stored already changes nothing, so it writes no second trail
            // line. Listened to only while the box is on screen.
            void ShowStored(StopQuestion changed)
            {
                if (changed != question) return;
                box.DispatcherQueue.TryEnqueue(() => box.IsChecked = settings.AsksBeforeStopping(question));
            }
            box.Loaded += (_, _) =>
            {
                settings.StopQuestionSettingChanged -= ShowStored;
                settings.StopQuestionSettingChanged += ShowStored;
                box.IsChecked = settings.AsksBeforeStopping(question);
            };
            box.Unloaded += (_, _) => settings.StopQuestionSettingChanged -= ShowStored;
            panel.Children.Add(box);
        }
        var footer = FormBuilders.ExampleCaption(StopQuestionWording.Footer);
        AutomationProperties.SetAutomationId(footer, "stoppingSettingFooter");
        panel.Children.Add(footer);
    }

    private void RefreshProblem()
    {
        string? problem = DeployingSettings.Problem(_field.Text);
        _problem.Text = problem ?? "";
        _problem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Commits the ID typed since the last commit as one Undo step and writes
    /// the trail line from what the commit changed. Safe to call any number of
    /// times: nothing changed, nothing written.
    /// </summary>
    public async Task NoteTheChange()
    {
        // Made off this thread, in the order begun (#949 E1d); leaving
        // Settings and quitting wait for it as for any change in hand.
        if (await _settings.CommitCloudflareAccountIdAsync() is not { } change) return;
        if (DeployingSettings.TrailLine(change.Before, change.After) is { } line)
            ActivityTrail.Note(ActivityTrail.Event.CloudflareAccountIdChangedInSettings, line);
    }

    /// <summary>An Undo or a Redo changed the stored ID: the box shows it.</summary>
    private void ShowTheStoredId()
    {
        if (_field.Text.Trim() == _settings.CloudflareAccountId) return;
        _field.Text = _settings.CloudflareAccountId;
    }
}
