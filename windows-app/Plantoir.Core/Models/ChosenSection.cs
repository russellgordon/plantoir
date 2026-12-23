namespace Plantoir.Core.Models;

/// <summary>
/// The section whose settings Course Settings shows (#986; <c>courseSettingsWording.where</c>):
/// always one the course has. The first until one is chosen, and again when
/// the chosen one is removed; adding a section never moves it. Used on the
/// window's thread only.
/// </summary>
public sealed class ChosenSection
{
    /// <summary>The section to show for a course with these sections, or null when it has none.</summary>
    public int? Among(IReadOnlyList<int> sections) => null;

    /// <summary>True when the choice moved.</summary>
    public bool Choose(int section) => false;
}
