using Plantoir.Core.Models;

namespace Plantoir.Core.Catalogs;

/// <summary>
/// "Did you mean ICS2O, with the letter O?": a course code typed with a zero
/// for the letter O, or a one for the letter I or L, or the reverse (#1019,
/// ruling 127). The rule, its words and its cases are
/// <c>contracts/course-management.json</c> → <c>courseCode.didYouMean</c>; the
/// mac's is <c>CourseCodeSlip.swift</c>.
///
/// <para>It only offers. Nothing changes a code but the teacher.</para>
/// </summary>
/// <param name="Code">The code offered, as it would be typed right.</param>
/// <param name="Character">The character that was meant, wherever another was typed for it.</param>
public sealed record CourseCodeSlip(string Code, char Character)
{
    // ---- Stored properties ------------------------------------------------------------

    /// <summary>The characters taken for one another, each pair read both ways.</summary>
    public static readonly IReadOnlyList<(char One, char Other)> Swaps = new[] { ('0', 'O'), ('1', 'I'), ('1', 'L') };

    /// <summary>Real Ontario codes the course list no longer holds.</summary>
    public static readonly IReadOnlyList<string> FormerCodes = new[] { "ICS2O", "MPM1D" };

    public const string LetterSentence = "Did you mean {code}, with the letter {character}?";
    public const string NumberSentence = "Did you mean {code}, with the number {character}?";
    public const string Button = "Use {code}";

    // ---- Computed properties ----------------------------------------------------------

    /// <summary>What New Course says under the code box.</summary>
    public string Sentence => BeforeTheCode + Code + AfterTheCode;

    /// <summary>The sentence up to the code, which is drawn in bold.</summary>
    public string BeforeTheCode => Filled[..Filled.IndexOf("{code}", StringComparison.Ordinal)];

    /// <summary>The sentence after the code.</summary>
    public string AfterTheCode => Filled[(Filled.IndexOf("{code}", StringComparison.Ordinal) + "{code}".Length)..];

    public string ButtonTitle => Button.Replace("{code}", Code);

    private string Filled =>
        (char.IsAsciiDigit(Character) ? NumberSentence : LetterSentence).Replace("{character}", Character.ToString());

    // ---- Functions --------------------------------------------------------------------

    /// <summary>
    /// The code to offer for what was typed, or null: when no course of the
    /// province fits, when more than one does, since nothing is guessed, and
    /// when it is typed right (it fits itself, with no character to change).
    /// </summary>
    /// <param name="courses">The courses of the province chosen, and of no other.</param>
    public static CourseCodeSlip? Found(string typed, string province, IEnumerable<CourseCatalogEntry> courses)
    {
        string typedCode = CourseCodeValidator.Normalize(typed);
        var realCodes = new List<string>();
        foreach (CourseCatalogEntry entry in courses) realCodes.Add(entry.Code);
        if (province == "ON") realCodes.AddRange(FormerCodes);

        var codesThatFit = new List<string>();
        foreach (string realCode in realCodes)
        {
            if (DiffersOnlyBySwaps(typedCode, realCode)) codesThatFit.Add(realCode);
        }
        if (codesThatFit.Count != 1) return null;
        return TheOneCharacterMeant(typedCode, codesThatFit[0]) is { } character
            ? new CourseCodeSlip(codesThatFit[0], character)
            : null;
    }

    /// <summary>Whether every character is the same, or one easily typed for the other.</summary>
    private static bool DiffersOnlyBySwaps(string typedCode, string realCode)
    {
        if (typedCode.Length != realCode.Length) return false;
        for (int at = 0; at < typedCode.Length; at++)
        {
            if (typedCode[at] != realCode[at] && !IsASwap(typedCode[at], realCode[at])) return false;
        }
        return true;
    }

    private static bool IsASwap(char first, char second)
    {
        foreach (var (one, other) in Swaps)
        {
            if ((first == one && second == other) || (first == other && second == one)) return true;
        }
        return false;
    }

    /// <summary>
    /// The character meant wherever the two codes differ, or null when that is
    /// not one and the same character: the sentence names only one.
    /// </summary>
    private static char? TheOneCharacterMeant(string typedCode, string realCode)
    {
        char? meant = null;
        for (int at = 0; at < typedCode.Length; at++)
        {
            if (typedCode[at] == realCode[at]) continue;
            if (meant is not null && meant != realCode[at]) return null;
            meant = realCode[at];
        }
        return meant;
    }
}
