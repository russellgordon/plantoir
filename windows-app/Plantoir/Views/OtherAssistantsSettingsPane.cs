using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Models.SetUp;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// File ▸ Settings ▸ Other Assistants (#903; the mac's
/// <c>OtherAssistantsSettingsView</c>): each assistant Plantoir can set up,
/// what is true of it now, and the next step. It draws
/// <see cref="AssistantSetUpPane"/>'s rows and decides nothing itself. Nothing
/// starts unasked: Set Up… opens a confirmation, and only its Download and Set
/// Up runs anything.
/// </summary>
/// <remarks>
/// A bar and not a ring while a set-up runs (Microsoft, Progress controls: the
/// indeterminate bar "shows that an operation is underway, does not block user
/// interaction with the app, and its completion time is unknown"), as beside a
/// download in Settings ▸ Assistant.
/// </remarks>
public sealed class OtherAssistantsSettingsPane
{
    /// <summary>What the Settings window shows for this section.</summary>
    public FrameworkElement Root { get; }

    private readonly IAssistantSetUps _setUps;
    private readonly AssistantSetUpPresses _presses;
    private readonly List<DrawnRow> _rows = [];

    public OtherAssistantsSettingsPane(IAssistantSetUps setUps)
    {
        _setUps = setUps;
        _presses = new AssistantSetUpPresses(setUps, OutsideAssistantPresence.Refresh, App.LogDiagnostic);

        var panel = new StackPanel { Spacing = 18, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 18, 0, 0) };
        var intro = new TextBlock { Text = AssistantSetUpWording.PaneIntro, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(intro, "otherAssistantsIntro");
        panel.Children.Add(intro);
        foreach (AssistantSetUpAgent agent in AssistantSetUpPane.Agents)
        {
            var row = new DrawnRow(agent, Press);
            _rows.Add(row);
            panel.Children.Add(row.Root);
        }
        Root = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = SettingsWindow.PanePadding,
        };
        AutomationProperties.SetAutomationId(Root, "otherAssistantsSettings");

        _setUps.Changed += SomethingChanged;
        Draw();
    }

    /// <summary>The pane has come on show, from Settings itself or from Revise With ▸ Set Up an Assistant…</summary>
    public void CameOnShow(bool fromReviseWith)
    {
        AssistantSetUpTrail.Note(AssistantSetUpPane.OpenedLine(fromReviseWith));
        _ = _presses.LookAgainAsync();
    }

    /// <summary>The window is closing: the engine outlives it, and a set-up under way goes on.</summary>
    public void Detach() => _setUps.Changed -= SomethingChanged;

    /// <summary>Raised on whichever thread made the change.</summary>
    private void SomethingChanged() => Root.DispatcherQueue.TryEnqueue(Draw);

    private void Draw()
    {
        foreach (DrawnRow row in _rows) row.Show(AssistantSetUpPane.RowFor(_setUps, row.Agent));
    }

    // ---- The buttons ------------------------------------------------------------

    private async void Press(AssistantSetUpButton button, AssistantSetUpAgent agent)
    {
        switch (button)
        {
            case AssistantSetUpButton.SetUp or AssistantSetUpButton.TryAgain:
                if (await SaysToAsync(Confirmation(agent))) await _presses.SetUpAsync(agent);
                break;
            case AssistantSetUpButton.Remove:
                if (await SaysToAsync(RemoveQuestion(agent)))
                    await _presses.RemoveAsync(agent);
                break;
            case AssistantSetUpButton.ShowMeHow:
                HelpWindow.ShowPage(AssistantSetUp.HelpAnchor);
                break;
            default:
                await _presses.PressAsync(button, agent);
                break;
        }
    }

    private static ContentDialog RemoveQuestion(AssistantSetUpAgent agent)
    {
        ContentDialog dialog = FactsQuestionDialog.Make(AssistantSetUpPane.RemoveQuestion(agent), "otherAssistantRemoveQuestion");
        DialogHelp.Give(dialog, DialogHelpPages.SetUpAssistant);
        return dialog;
    }

    private async Task<bool> SaysToAsync(ContentDialog dialog)
    {
        XamlRoot? root = Root.XamlRoot;
        if (root is null || DialogGate.IsOpen(root)) return false;
        dialog.XamlRoot = root;
        try
        {
            return await DialogButtons.ShowAsync(dialog) == ContentDialogResult.Primary;
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"a question of Other Assistants could not be shown: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// What will be downloaded, from whom, and where the courses' words go.
    /// Going ahead loses no work, so Download and Set Up is the default and
    /// takes Enter (#987, ruling Q3 on #975); Escape is Cancel.
    /// </summary>
    private static ContentDialog Confirmation(AssistantSetUpAgent agent)
    {
        AssistantSetUpConfirmation words = AssistantSetUpPane.ConfirmationFor(agent);
        var content = new StackPanel { Spacing = 12 };
        TextBlock body = FormBuilders.DialogExplanation(words.Body);
        AutomationProperties.SetAutomationId(body, "assistantSetUpMessage");
        content.Children.Add(body);
        content.Children.Add(Link(words.PlansLink, "assistantSetUpPlansLink", () => ExternalLinks.Open(words.PlansPage)));
        if (words.EducationPage is { } educationPage)
        {
            content.Children.Add(new TextBlock { Text = AssistantSetUpWording.ConfirmEducation, TextWrapping = TextWrapping.Wrap });
            content.Children.Add(Link(AssistantSetUpWording.ConfirmEducationLink, "assistantSetUpEducationLink",
                                      () => HelpWindow.ShowPage(educationPage)));
        }
        var dialog = new ContentDialog
        {
            Title = words.Title,
            Content = content,
            PrimaryButtonText = AssistantSetUpWording.ConfirmButton,
            CloseButtonText = AssistantSetUpWording.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "assistantSetUpConfirmation");
        DialogHelp.Give(dialog, DialogHelpPages.SetUpAssistant);
        return dialog;
    }

    private static HyperlinkButton Link(string words, string automationId, Action open)
    {
        var link = new HyperlinkButton { Content = words, Padding = new Thickness(0) };
        AutomationProperties.SetAutomationId(link, automationId);
        link.Click += (_, _) => open();
        return link;
    }

    // ---- One assistant ----------------------------------------------------------

    /// <summary>One assistant's name, sentence, bar and buttons, kept while its words change.</summary>
    private sealed class DrawnRow
    {
        public AssistantSetUpAgent Agent { get; }
        public StackPanel Root { get; } = new() { Spacing = 8 };

        private readonly Action<AssistantSetUpButton, AssistantSetUpAgent> _press;
        private readonly TextBlock _line = Sentence();
        private readonly TextBlock _waiting = Sentence();
        private readonly ProgressBar _bar = new() { IsIndeterminate = false, Visibility = Visibility.Collapsed };
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        private IReadOnlyList<AssistantSetUpButtonShown> _drawn = [];

        public DrawnRow(AssistantSetUpAgent agent, Action<AssistantSetUpButton, AssistantSetUpAgent> press)
        {
            Agent = agent;
            _press = press;
            AutomationProperties.SetAutomationId(_line, $"otherAssistantLine-{agent.Key}");
            AutomationProperties.SetLiveSetting(_line, AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(_waiting, $"otherAssistantWaiting-{agent.Key}");
            AutomationProperties.SetAutomationId(_bar, $"otherAssistantProgress-{agent.Key}");
            Root.Children.Add(FormBuilders.SectionHeader(agent.DisplayName));
            Root.Children.Add(_line);
            Root.Children.Add(_bar);
            Root.Children.Add(_waiting);
            Root.Children.Add(_buttons);
        }

        private static TextBlock Sentence() => new()
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
        };

        public void Show(AssistantSetUpRow row)
        {
            bool isNews = _line.Text.Length > 0 && _line.Text != row.Line;
            _line.Text = row.Line;
            _bar.IsIndeterminate = row.IsUnderWay;
            _bar.Visibility = row.IsUnderWay ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(_bar, row.Line);
            _waiting.Text = row.WaitingLine ?? "";
            _waiting.Visibility = row.WaitingLine is null ? Visibility.Collapsed : Visibility.Visible;
            ShowButtons(row.Buttons);
            if (isNews) FrameworkElementAutomationPeer.CreatePeerForElement(_line)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        private void ShowButtons(IReadOnlyList<AssistantSetUpButtonShown> wanted)
        {
            if (_drawn.Select(one => one.Button).SequenceEqual(wanted.Select(one => one.Button)))
            {
                for (int i = 0; i < wanted.Count; i++) ((Button)_buttons.Children[i]).IsEnabled = wanted[i].IsEnabled;
                _drawn = wanted;
                return;
            }
            bool hadTheKeyboard = Root.XamlRoot is { } root && FocusManager.GetFocusedElement(root) is Button focused && _buttons.Children.Contains(focused);
            _buttons.Children.Clear();
            foreach (AssistantSetUpButtonShown one in wanted)
            {
                var button = new Button { Content = one.Title, IsEnabled = one.IsEnabled };
                AutomationProperties.SetAutomationId(button, $"otherAssistant{one.Button}-{Agent.Key}");
                button.Click += (_, _) => _press(one.Button, Agent);
                _buttons.Children.Add(button);
            }
            _drawn = wanted;
            // The button pressed has gone: the keyboard goes to the row's next step.
            if (hadTheKeyboard && _buttons.Children.OfType<Button>().FirstOrDefault(button => button.IsEnabled) is { } next)
                next.Focus(FocusState.Programmatic);
        }
    }
}
