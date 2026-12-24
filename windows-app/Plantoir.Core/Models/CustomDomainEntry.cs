namespace Plantoir.Core.Models;

/// <summary>
/// What the box for a section's custom domain holds while that is not the
/// setting (#1154; <c>shared-rules.json</c> →
/// <c>savingSettings.customDomainAtTheEndOfAnEdit</c>; the mac's
/// <c>CustomDomainField</c>). What cannot be an address stays in the box,
/// marked, when its edit ends, while the setting goes back to the last good
/// one. A setting that was already wrong is marked before anything is typed,
/// and nothing is written for it (ruling 209.4). Used on the window's thread only.
/// </summary>
public sealed class CustomDomainEntry
{
    // ---- Stored properties -------------------------------------------------------------

    /// <summary>What was typed since the box last showed the setting, or null while it shows it.</summary>
    private string? _typed;

    /// <summary>The setting before the box was changed.</summary>
    private string _settingBefore = "";

    /// <summary>Whether what was typed is refused.</summary>
    private bool _isRefused;

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>Whether the box is marked: for what was typed, or, while nothing is, for the <paramref name="setting"/> itself.</summary>
    public bool IsMarked(string setting) => _typed is null ? MarksTheBox(setting, editHasEnded: true) : _isRefused;

    /// <summary>The sentence under the box, or null.</summary>
    public string? Problem(string setting) => IsMarked(setting) ? CourseSettingsWording.CustomDomainNotPossible : null;

    /// <summary>What the box shows, given the <paramref name="setting"/>.</summary>
    public string Shown(string setting) => _typed ?? setting;

    /// <summary>The teacher typed. Told before the setting takes it.</summary>
    public void Take(string text, string setting)
    {
        if (text == Shown(setting)) return;
        bool wasMarked = IsMarked(setting);
        if (_typed is null) _settingBefore = setting;
        _typed = text;
        _isRefused = MarksTheBox(text, editHasEnded: wasMarked);
    }

    /// <summary>
    /// The setting was put right with something typed in the box. Emptied, as
    /// when the teacher goes to another app, what it held before is no longer
    /// what is left as it was found.
    /// </summary>
    public void SettingIsNow(string setting)
    {
        if (_typed is not null && setting.Length == 0) _settingBefore = "";
    }

    /// <summary>Enter, or the box left. A value left as it was found has not been changed: the box shows the setting again.</summary>
    public void EditEnded()
    {
        if (_typed is null) return;
        _isRefused = MarksTheBox(_typed, editHasEnded: true);
        if (!_isRefused || CourseConfiguration.NormalizedCustomDomain(_typed) == _settingBefore) Drop();
        // One that was already wrong is not what the setting goes back to: it is emptied.
        else if (MarksTheBox(_settingBefore, editHasEnded: true)) _settingBefore = "";
    }

    /// <summary>What was typed goes, with nothing said: Advanced was closed (ruling 209.24D). The box shows the setting again.</summary>
    public void Drop()
    {
        _typed = null;
        _isRefused = false;
    }

    /// <summary><c>markedCases</c>: while typing only a space marks the box; once the edit has ended, whatever cannot be an address.</summary>
    public static bool MarksTheBox(string typed, bool editHasEnded)
    {
        string domain = CourseConfiguration.NormalizedCustomDomain(typed);
        return !CourseConfiguration.CanBeAnAddress(domain) && (editHasEnded || domain.Contains(' '));
    }
}
