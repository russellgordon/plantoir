namespace Plantoir.Core.Models;

/// <summary>
/// What the form put in one typed setting's field, so that leaving the field
/// writes only what the teacher typed in THIS window (#986). With two windows
/// on one course the setting moves under a field that still shows the old
/// text: that text was never typed, and must not be written back.
/// </summary>
/// <param name="put">The text the form drew the field with.</param>
public sealed class TypedText(string put)
{
    // ---- Stored properties -----------------------------------------------------------

    private string _put = put;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The form put <paramref name="text"/> in the field itself.</summary>
    public void Put(string text) => _put = text;

    /// <summary>Whether <paramref name="text"/> is what the form last put there, or was last taken: nothing new was typed.</summary>
    public bool IsAsItWasPut(string text) => IsTheSame(text, _put);

    /// <summary>
    /// Whether the teacher typed <paramref name="text"/> since the form last
    /// put text there or this last said so, and <paramref name="setting"/>
    /// does not hold it yet.
    /// </summary>
    public bool IsNewlyTyped(string text, string setting)
    {
        if (IsTheSame(text, _put)) return false;
        _put = text;
        return !IsTheSame(text, setting);
    }

    /// <summary>The same text whatever a line's end is written as: a TextBox gives every one back as a carriage return.</summary>
    public static bool IsTheSame(string first, string second)
    {
        static string OneKindOfLineEnd(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
        return OneKindOfLineEnd(first) == OneKindOfLineEnd(second);
    }
}
