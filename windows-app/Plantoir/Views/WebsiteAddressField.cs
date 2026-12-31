using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Scripting;

namespace Plantoir.Views;

/// <summary>
/// The box a Netlify address is typed in (#1019): its label, the box with the
/// fixed <c>.netlify.app</c> after it, and one line under both, which is the
/// whole address or, with the box marked, why it cannot be one. What the box
/// may hold is <see cref="WebsiteAddress"/>'s rule.
/// </summary>
public sealed class WebsiteAddressField : StackPanel
{
    // MARK: - Stored properties

    /// <summary>Raised after what the box holds has changed, whoever changed it.</summary>
    public event Action? AddressChanged;

    private readonly TextBox _box;
    private readonly RefusedEntry _entry;
    private readonly TextBlock _note;
    private readonly TextBlock _problem;

    // MARK: - Computed properties

    /// <summary>What is sent: exactly what the box shows.</summary>
    public string Address
    {
        get => WebsiteAddress.Held(_box.Text);
        set => _box.Text = value;
    }

    public bool CanBeUsed => WebsiteAddress.StateOf(Address) == WebsiteAddress.State.CanBeUsed;

    // MARK: - Initializer

    public WebsiteAddressField(string holds)
    {
        Spacing = 4;
        Children.Add(new TextBlock { Text = WebsiteAddress.AddressLabel });

        _box = new TextBox { Text = holds, IsSpellCheckEnabled = false };
        AutomationProperties.SetName(_box, WebsiteAddress.AddressLabel);
        AutomationProperties.SetAutomationId(_box, "websiteAddressField");
        // Raised before the text is drawn, so a capital is never seen.
        _box.TextChanging += (_, _) => SettleTheText();
        _box.TextChanged += (_, _) =>
        {
            SayWhatItIs();
            AddressChanged?.Invoke();
        };

        // The sentence has the whole width under the box and the ending, not the box's alone.
        _entry = new RefusedEntry(_box, sentenceId: null);
        var ending = new TextBlock { Text = WebsiteAddress.AddressSuffix, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(ending, "websiteAddressEnding");
        var row = new Grid { ColumnSpacing = 6 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(ending, 1);
        row.Children.Add(_entry);
        row.Children.Add(ending);
        Children.Add(row);

        _note = FormBuilders.ExampleCaption("");
        AutomationProperties.SetAutomationId(_note, "websiteAddressNote");
        Children.Add(_note);
        _problem = RefusedEntry.NewSentence("websiteAddressProblem");
        Children.Add(_problem);
        SayWhatItIs();
    }

    // MARK: - Functions

    /// <summary>Puts the keyboard in the box once it is on the screen.</summary>
    public void TakeTheKeyboard() => _box.Loaded += (_, _) => _box.Focus(FocusState.Programmatic);

    /// <summary>Capitals and doubled hyphens are put right as they are typed, and the caret stays after what was typed.</summary>
    private void SettleTheText()
    {
        string typed = _box.Text;
        string held = WebsiteAddress.Held(typed);
        if (held == typed) return;
        string beforeTheCaret = typed[..Math.Min(typed.Length, _box.SelectionStart)];
        int caret = WebsiteAddress.Held(beforeTheCaret).Length;
        _box.Text = held;
        _box.SelectionStart = Math.Min(held.Length, caret);
    }

    private void SayWhatItIs()
    {
        string? note = WebsiteAddress.NoteUnder(Address);
        string? problem = WebsiteAddress.ProblemUnder(Address);
        _note.Text = note ?? "";
        _note.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
        _entry.Show(problem);
        RefusedEntry.Say(_problem, problem);
    }
}
