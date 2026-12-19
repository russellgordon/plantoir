namespace Plantoir.Core.Models;

/// <summary>
/// Putting a value inside a PowerShell single-quoted string, the one place it
/// is done (#1112). PowerShell reads four characters besides the plain
/// apostrophe as a single quote: ‘ ’ ‚ ‛ (U+2018, U+2019, U+201A, U+201B).
/// Inside a single-quoted string any one of them followed by any other ends
/// up as the second, so each is doubled as itself. Nothing else inside such a
/// string is special: <c>$</c>, <c>`</c>, <c>"</c>, <c>;</c>, <c>&amp;</c>,
/// <c>|</c> and a trailing backslash all stay as they are and are never run.
/// A script holding such a value is written in UTF-8 WITH a byte order mark
/// (<see cref="ScriptEncoding"/>): Windows PowerShell reads a file without one
/// in the machine's ANSI code page, which turns ’ and every accent into other
/// characters.
/// </summary>
public static class PowerShellText
{
    /// <summary>The encoding a PowerShell script holding a teacher's names is written in.</summary>
    public static readonly System.Text.Encoding ScriptEncoding = new System.Text.UTF8Encoding(true);

    /// <summary>Whether PowerShell reads <paramref name="character"/> as a single quote.</summary>
    public static bool IsSingleQuote(char character) =>
        character is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B';

    /// <summary>The value with every single-quote mark doubled, ready to go between two plain apostrophes.</summary>
    public static string EscapedForSingleQuotes(string value)
    {
        var escaped = new System.Text.StringBuilder(value.Length + 4);
        foreach (char character in value)
        {
            escaped.Append(character);
            if (IsSingleQuote(character)) escaped.Append(character);
        }
        return escaped.ToString();
    }

    /// <summary>The value as a PowerShell single-quoted string.</summary>
    public static string SingleQuoted(string value) => "'" + EscapedForSingleQuotes(value) + "'";
}
