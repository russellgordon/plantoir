using Microsoft.UI.Xaml;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The section's website check (#1233): Section ▸ Check Website's band above
/// the tabs, and the check that follows a deploy, under the website's address
/// in the deploy's own panel (<c>websiteCheck.words.where</c>). The check
/// itself is <see cref="WebsiteChecks"/>'s and outlives this view.
/// </summary>
public sealed partial class SectionDetailView
{
    private WebsiteCheckBand? _websiteCheckBand;

    /// <summary>This section's check, or null with no working folder open.</summary>
    private WebsiteCheckRun? WebsiteCheckHere =>
        _folderThisSectionRegisteredIn is { } folder ? WebsiteChecks.Shared.RunOf(folder, _course.Code, _sectionNumber) : null;

    /// <summary>Section ▸ Check Website, greyed until it can do this.</summary>
    internal void CheckTheWebsite()
    {
        if (_folderThisSectionRegisteredIn is { } folder)
            WebsiteChecks.Shared.Start(folder, _course, _sectionNumber, WebsiteCheckReason.Command);
    }

    /// <summary>Last of the lines above the tabs.</summary>
    private void PutTheWebsiteCheckAboveTheTabs()
    {
        _websiteCheckBand = new WebsiteCheckBand(() => PreviewButton.Focus(FocusState.Programmatic));
        Notices.Children.Add(_websiteCheckBand);
    }

    /// <summary>On the interface thread, where every check runs.</summary>
    private void OnWebsiteCheckMoved(SectionKey section)
    {
        if (_isTornDown || section != SectionKey.For(_folderThisSectionRegisteredIn, _course.Code, _sectionNumber)) return;
        ShowTheWebsiteCheck();
        Progress.ShowTheWebsiteCheck();
        PreviewChromeChanged?.Invoke(this, EventArgs.Empty);   // Check Website is greyed while it runs
    }

    private void ShowTheWebsiteCheck() => _websiteCheckBand?.Show(WebsiteCheckHere, WebsiteCheckWording.TitleFor(ReferenceCourse.ShownCode(_course), _sectionNumber));
}
