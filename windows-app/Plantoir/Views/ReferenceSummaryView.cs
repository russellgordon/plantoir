using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// What a reference course's row opens INSTEAD of the Course Settings form
/// (#241, <c>referenceCourses.interface.theReadOnlySummary</c>): the code a
/// teacher reads and the name; the school year, with the one action a frozen
/// course still offers; the sections; the FOLDER name, the one place a folder
/// name is the fact; the folder for its materials, in the same row as any
/// course's (#1257, ruling 383); and the calm sentences. No other field, no
/// Save, and no control that can never become available. The form asked a never-deployed
/// course to choose a deploy folder and let every other setting be saved —
/// including the deploying settings whose emptiness is what makes an older
/// Plantoir refuse it.
/// </summary>
public sealed class ReferenceSummaryView : UserControl
{
    public string CourseCode { get; }

    private readonly MainWindow _window;
    private readonly Button _setYear;

    /// <summary>Set School Year… is greyed while the folder's drive is not connected (#1068, ruling 225.5). The window says when that changes.</summary>
    internal void ShowWhetherTheFolderIsThere() => _setYear.IsEnabled = !WorkingFolderDrive.IsAway(_window.Workspace.WorkspacePath);

    public ReferenceSummaryView(MainWindow window, Course course)
    {
        CourseCode = course.Code;
        string shown = ReferenceCourse.ShownCode(course);
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        int? year = SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today);
        ReferenceShelf.Arrangement shelf = window.SidebarPane.ShelfNow().Arrangement;
        var setYear = new Button { Content = ReferenceCourse.SetSchoolYearMenuItem };
        setYear.SetValue(Microsoft.UI.Xaml.Automation.AutomationProperties.AutomationIdProperty, "referenceSetSchoolYear");
        setYear.Click += (_, _) => window.WhenTheFolderIsThere(() => _ = window.SidebarPane.SetSchoolYear(course));
        _window = window;
        _setYear = setYear;
        ShowWhetherTheFolderIsThere();

        TextBlock Line(string text, double opacity = 1) =>
            new() { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity };

        var panel = new StackPanel { Spacing = 12, Padding = new Thickness(24), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(new TextBlock { Text = shown, Style = (Style)Application.Current.Resources["TitleTextBlockStyle"] });
        panel.Children.Add(Line(course.Configuration.ShownCourseName));
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { Line("School year: " + SchoolYear.PickerLabel(year, shelf.NoYearTitle)), setYear },
        });
        // Only for a course in a group the teacher made (#827): its school year says where any other is.
        if (ReferenceGroupActions.MadeGroupNameOf(course, shelf, today) is { } group)
            panel.Children.Add(Line(ReferenceGroupWording.Wording["summaryGroupLabel"] + ": " + group));
        panel.Children.Add(Line(course.SectionNumbers.Count == 1
            ? "Section " + course.SectionNumbers[0]
            : "Sections " + string.Join(", ", course.SectionNumbers)));
        panel.Children.Add(Line("Folder: " + course.Code, 0.75));
        // What the row could not write is said under it, as on the settings form.
        var notTaken = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);
        var materials = new MaterialsFolderView(window, course, sentence =>
        {
            notTaken.Text = sentence ?? "";
            notTaken.Visibility = sentence is null ? Visibility.Collapsed : Visibility.Visible;
        });
        panel.Children.Add(materials.Root);
        panel.Children.Add(StatusColour.WithItsMark(notTaken));
        panel.Children.Add(Line(ReferenceCourse.NeverDeployed(shown)));
        panel.Children.Add(Line(ReferenceCourse.PagesAreLocked));
        // On the ScrollViewer, not on this UserControl: a UserControl has no
        // automation peer, so an id set on it never reaches UI Automation and
        // "referenceSummary" could not be found (measured, bundle 11).
        var scroller = new ScrollViewer { Content = panel };
        scroller.SetValue(Microsoft.UI.Xaml.Automation.AutomationProperties.AutomationIdProperty, "referenceSummary");
        Content = scroller;
    }
}
