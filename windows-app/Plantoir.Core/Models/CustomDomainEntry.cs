namespace Plantoir.Core.Models;

/// <summary>
/// What the box for a section's custom domain holds while that is not the
/// setting (#1154; <c>shared-rules.json</c> →
/// <c>savingSettings.customDomainAtTheEndOfAnEdit</c>; the mac's
/// <c>CustomDomainField</c>). What cannot be an address stays in the box,
/// marked, when its edit ends, while the setting goes back to the last good
/// one. Used on the window's thread only.
/// </summary>
public sealed class CustomDomainEntry
{
    // ---- Stored properties -------------------------------------------------------------

    /// <summary>What was typed since the box last showed the setting, or null while it shows it.</summary>
    private string? _typed;

    /// <summary>The setting before the box was changed.</summary>
    private string _settingBefore = "";

    // ---- Computed properties -----------------------------------------------------------

    /// <summary>Whether what the box holds is refused.</summary>
    public bool IsMarked { get; private set; }

    /// <summary>The sentence under the box, or null.</summary>
    public string? Problem => IsMarked ? CourseSettingsWording.CustomDomainNotPossible : null;

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>What the box shows, given the <paramref name="setting"/>.</summary>
    public string Shown(string setting) => _typed ?? setting;

    /// <summary>The teacher typed. Told before the setting takes it.</summary>
    public void Take(string text, string setting)
    {
        if (text == Shown(setting)) return;
        if (_typed is null) _settingBefore = setting;
        _typed = text;
        IsMarked = MarksTheBox(text, editHasEnded: IsMarked);
    }

    /// <summary>Enter, or the box left. A value left as it was found has not been changed.</summary>
    public void EditEnded()
    {
        if (_typed is null) return;
        IsMarked = CourseConfiguration.NormalizedCustomDomain(_typed) != _settingBefore && MarksTheBox(_typed, editHasEnded: true);
        if (!IsMarked) _typed = null;
    }

    /// <summary><c>markedCases</c>: while typing only a space marks the box; once the edit has ended, whatever cannot be an address.</summary>
    public static bool MarksTheBox(string typed, bool editHasEnded)
    {
        string domain = CourseConfiguration.NormalizedCustomDomain(typed);
        return !CourseConfiguration.CanBeAnAddress(domain) && (editHasEnded || domain.Contains(' '));
    }
}
