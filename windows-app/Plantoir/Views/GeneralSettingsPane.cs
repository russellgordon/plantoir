using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// File ▸ Settings ▸ General (#851, ruling 233.1; the mac's
/// <c>GeneralSettingsView</c>): Show tips, and nothing else. A choice is one
/// Settings step, and its trail line is <see cref="TipsModel"/>'s. The switch
/// follows Help ▸ Show Tips Again, an Undo and a Redo while Settings is open.
/// </summary>
/// <remarks>Shown as stored BEFORE listening, so opening the pane writes nothing.</remarks>
public sealed class GeneralSettingsPane
{
    /// <summary>What the Settings window shows for this section.</summary>
    public FrameworkElement Root { get; }

    private readonly AppSettings _settings;
    private readonly TipsModel _tips;
    private readonly ToggleSwitch _showTips;

    /// <summary>Puts the switch back to what is stored; that is never a choice (#949 E1d2).</summary>
    private readonly SettingsControlPutBack<bool> _putBack;

    public GeneralSettingsPane(AppSettings settings, TipsModel tips)
    {
        _settings = settings;
        _tips = tips;

        // One row, as drawn: the words, and the switch at its end.
        var row = new Grid { Margin = new Thickness(0, 18, 0, 0), ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = TipsWording.SwitchLabel, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _showTips = new ToggleSwitch { IsOn = settings.TipsAreOn, OnContent = "", OffContent = "", MinWidth = 0 };
        Grid.SetColumn(_showTips, 1);
        row.Children.Add(label);
        row.Children.Add(_showTips);
        AutomationProperties.SetAutomationId(_showTips, "showTipsSwitch");
        AutomationProperties.SetName(_showTips, TipsWording.SwitchLabel);
        _putBack = new SettingsControlPutBack<bool>(
            settings, () => _showTips.IsOn, () => _settings.TipsAreOn, stored => _showTips.IsOn = stored);
        _showTips.Toggled += (_, _) => Change(_showTips.IsOn);

        Root = new ScrollViewer
        {
            Content = row,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = SettingsWindow.PanePadding,
        };
        settings.TipsAreOnChanged += FollowTheStore;
    }

    /// <summary>The window closed: hear no more.</summary>
    public void Detach() => _settings.TipsAreOnChanged -= FollowTheStore;

    /// <summary>The switch shows the choice at once; unchanged or refused, it goes back to what is stored.</summary>
    private async void Change(bool on) => await _putBack.ChooseAsync(on, _tips.TurnAsync);

    /// <summary>Changed from elsewhere. Told while that change is still in hand, so shown when it has ended.</summary>
    private async void FollowTheStore()
    {
        while (_settings.AChangeIsInHand) await Task.WhenAny(_settings.WhenTheChangesInHandEnd());
        _putBack.ShowWhatIsStored();
    }
}
