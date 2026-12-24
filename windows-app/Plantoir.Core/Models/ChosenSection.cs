namespace Plantoir.Core.Models;

/// <summary>
/// The section whose settings Course Settings shows (#986; <c>courseSettingsWording.where</c>):
/// always one the course has. The first until one is chosen, and again when
/// the chosen one is removed; adding a section never moves it. Used on the
/// window's thread only.
/// </summary>
public sealed class ChosenSection
{
    private int? _chosen;

    /// <summary>The section to show for a course with these sections, or null when it has none. The choice settles on it.</summary>
    public int? Among(IReadOnlyList<int> sections)
    {
        if (sections.Count == 0) return null;
        if (_chosen is not { } chosen || !sections.Contains(chosen)) _chosen = sections[0];
        return _chosen;
    }

    public void Choose(int section) => _chosen = section;

    /// <summary>The section already asked about in <see cref="OpensAdvanced"/>.</summary>
    private int? _askedAboutAdvanced;

    /// <summary>
    /// <paramref name="section"/> is shown: whether Advanced opens by itself,
    /// so that the mark on a custom domain that cannot be an address is seen
    /// (ruling 209.4; <c>customDomainAtTheEndOfAnEdit.advancedOpens</c>). Asked
    /// once for each time a section is chosen, so one the teacher closed stays closed.
    /// </summary>
    public bool OpensAdvanced(int section, CourseConfiguration settings)
    {
        if (_askedAboutAdvanced == section) return false;
        _askedAboutAdvanced = section;
        return settings.HasACustomDomainThatCannotBeAnAddress(section);
    }

    /// <summary>The page was made anew over <paramref name="earlier"/>: Advanced is not opened again over the teacher.</summary>
    public void HasAskedAsMuchAs(ChosenSection earlier) => _askedAboutAdvanced = earlier._askedAboutAdvanced;
}
