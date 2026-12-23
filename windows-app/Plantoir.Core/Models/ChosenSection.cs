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
}
