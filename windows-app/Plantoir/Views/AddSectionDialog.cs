using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// "Add a Section to CODE": a native NumberBox with an inline +/− spinner,
/// live validation in a reserved slot (the sheet never jumps; a number that
/// cannot be added wears the one mark, #1154), and
/// an Add button enabled only when the entry names an addable section.
/// A failed add keeps the dialog open — the whole point is a chance to
/// correct and try again.
/// </summary>
public sealed class AddSectionDialog : ContentDialog
{
    public int? AddedNumber { get; private set; }

    private readonly Course _course;
    private readonly NumberBox _numberBox = new()
    {
        // The − and +, the ✕ and the mark take about 135 of it between them;
        // what is left holds the number typed.
        Width = 200,
        Minimum = 1,
        SmallChange = 1,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
        ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten,
    };
    private readonly RefusedEntry _numberEntry;
    /// <summary>What no other number would put right: a change of the course under way, in grey (ruling 281.3), or an Add that failed, in red after the red circle (ruling 282.2).</summary>
    private readonly TextBlock _warningSlot = new()
    {
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 26,
    };
    private readonly TextBlock _refusal = RefusedEntry.NewSentence("addSectionRefused");

    public AddSectionDialog(Course course)
    {
        _course = course;
        Title = $"Add a Section to {course.Code}";
        PrimaryButtonText = "Add Section";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        PrimaryButtonClick += OnAdd;
        DialogHelp.Give(this, DialogHelpPages.AddSection);

        var existing = course.SectionNumbers;
        string existingSentence = existing.Count switch
        {
            0 => $"{course.Code} has no sections yet.",
            1 => $"{course.Code} already has section {existing[0]}.",
            _ => $"{course.Code} already has sections {JoinWithAnd(existing)}.",
        };

        AutomationProperties.SetAutomationId(_numberBox, "addSectionNumber");
        _numberBox.Value = SectionAdder.SuggestedNumber(existing);
        _numberBox.ValueChanged += (_, _) => RefreshValidation();

        var numberRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        numberRow.Children.Add(new TextBlock { Text = "Section number:", VerticalAlignment = VerticalAlignment.Center });
        // The sentence goes under the row, the width of the dialog.
        _numberEntry = new RefusedEntry(_numberBox, sentenceId: null);
        numberRow.Children.Add(_numberEntry);

        var panel = new StackPanel { Spacing = 12, MinWidth = 300 };
        panel.Children.Add(FormBuilders.DialogExplanation(existingSentence));
        panel.Children.Add(numberRow);
        panel.Children.Add(_refusal);
        panel.Children.Add(StatusColour.WithItsMarkWhenItFailed(_warningSlot));
        Content = panel;
        _refusal.MinHeight = _warningSlot.MinHeight;
        RefreshValidation();

        // #949 E7 review, MEDIUM 2 (the mac's u7-19d item 1): Add Section
        // follows a long change of the course (a Rename folder, a whole-course
        // restore, a Rename Unit Word) as it begins and ends, in any window.
        // The event is raised on the thread that changed the claim, so the
        // dialog is redrawn on its own; let go on close (the event is static),
        // and by the caller once ShowAsync ends or the window that shows it
        // closes (a window closed with the dialog up raises no dialog Closed).
        CourseActivity.FolderRenameChanged += LongChangeChanged;
        Closed += (_, _) => LetGo();
    }

    /// <summary>Lets go of the change notice; called more than once, it does nothing more.</summary>
    public void LetGo() => CourseActivity.FolderRenameChanged -= LongChangeChanged;

    private void LongChangeChanged() => DispatcherQueue.TryEnqueue(RefreshValidation);

    /// <summary>NaN (empty box) reads as 0, which is never added.</summary>
    private int CurrentValue => double.IsNaN(_numberBox.Value) ? 0 : (int)_numberBox.Value;

    private void RefreshValidation()
    {
        var existing = _course.SectionNumbers;
        // An emptied box is no entry: it wears no mark and says nothing
        // (course-management.json, entryProblems); Add Section is greyed.
        string entry = double.IsNaN(_numberBox.Value) ? "" : CurrentValue.ToString();
        // Greyed, with the long change's reason line in the slot, before the
        // entry is judged (grey out before refusing).
        string? waits = SectionAdder.AddWaits(_course);
        string? refused = waits is null ? SectionAdder.EntryProblem(entry, existing, _course.Code) : null;
        _numberEntry.Show(refused);
        RefusedEntry.Say(_refusal, refused);
        StatusColour.SayWhyItWaits(_warningSlot, waits ?? " ");
        // One slot in height, whichever of the two speaks: the sheet never jumps.
        _warningSlot.Visibility = refused is null ? Visibility.Visible : Visibility.Collapsed;
        DialogButtons.EnablePrimary(this, waits is null && SectionAdder.EntryIsAddable(entry, existing));
    }

    private void OnAdd(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        int number = CurrentValue;
        if (number < 1) { args.Cancel = true; return; }
        try
        {
            SectionAdder.AddSection(number, _course);
            AddedNumber = number;
        }
        catch (SectionAdder.SectionAddException error)
        {
            StatusColour.SayItFailed(_warningSlot, error.Message);
            _warningSlot.Visibility = Visibility.Visible;
            args.Cancel = true;   // stay open: a chance to correct
        }
    }

    private static string JoinWithAnd(System.Collections.Generic.IReadOnlyList<int> numbers)
    {
        if (numbers.Count == 1) return numbers[0].ToString();
        return string.Join(", ", numbers.Take(numbers.Count - 1)) + " and " + numbers[^1];
    }
}
