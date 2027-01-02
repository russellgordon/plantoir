using System.Text.RegularExpressions;

namespace Plantoir.UiTests;

/// <summary>Whether a box is ticked, as the app has it.</summary>
public enum SpokenTick { On, Off, Mixed }

/// <summary>
/// Reads what Narrator said (#1217). Narrator gives one string for a control:
/// its name, its place and its states, with commas between, as in
/// <c>Page settings, Lesson 1, Unit 1/Lesson 1, 1 of 2, selected, on, </c>.
/// A box is said another way, with its state in the same part as its name:
/// <c>Unit 2 check box unchecked, </c>.
/// Nothing here needs a desktop: <see cref="SpokenWordsRuleTests"/>.
/// </summary>
public static class SpokenWords
{
    /// <summary>
    /// The words for each state, as Narrator says them (Windows 11 26H2). Heard
    /// from 2026-12-27 to 2027-01-01: "on" and "off" for a row with a box
    /// (accepted by the owner, ruling 270), "indeterminate" for a part-ticked
    /// unit's row, and "checked", "unchecked" and "indeterminate" for a box the
    /// keyboard is on.
    /// </summary>
    private static readonly (string Word, SpokenTick Tick)[] TickWords =
    {
        ("on", SpokenTick.On), ("checked", SpokenTick.On),
        ("off", SpokenTick.Off), ("unchecked", SpokenTick.Off),
        ("indeterminate", SpokenTick.Mixed),
    };

    /// <summary>What Narrator says between a box's name and its state.</summary>
    private const string Box = " check box";

    /// <summary>A control's place among its neighbours: "1 of 4".</summary>
    private static readonly Regex APlace = new(@"^\d+ of \d+( |$)", RegexOptions.CultureInvariant);

    private static readonly (string Word, bool Open)[] OpenWords = { ("expanded", true), ("collapsed", false) };

    /// <summary>
    /// What the box called <paramref name="name"/> is called aloud: "Unit 2 check
    /// box". Its row is "Unit 2" alone, so neither is taken for the other.
    /// </summary>
    public static string BoxCalled(string name) => name + Box;

    /// <summary>The words of a recorded line, which begins with the time and a tab.</summary>
    public static string WordsOf(string recordedLine)
    {
        string line = recordedLine.TrimEnd('\r', '\n');
        int tab = line.IndexOf('\t');
        return tab >= 0 ? line[(tab + 1)..] : line;
    }

    /// <summary>
    /// What was said of the control called <paramref name="name"/>: the strings
    /// that name it, and the strings that hold only a state ("expanded"), which
    /// are about the control the keyboard is on.
    /// </summary>
    public static List<List<string>> StatesSaidOf(string name, IEnumerable<string> said)
    {
        List<string> nameParts = PartsOf(name);
        var found = new List<List<string>>();
        foreach (string words in said)
        {
            List<string> parts = PartsOf(words);
            int after = EndOf(nameParts, parts);
            if (after >= 0) found.Add(parts.GetRange(after, parts.Count - after));
            else if (parts.Count > 0 && parts.TrueForAll(IsAState)) found.Add(parts);
        }
        return found;
    }

    /// <summary>Whether the control was named at all.</summary>
    public static bool Names(string name, IEnumerable<string> said)
    {
        List<string> nameParts = PartsOf(name);
        foreach (string words in said)
            if (EndOf(nameParts, PartsOf(words)) >= 0) return true;
        return false;
    }

    /// <summary>
    /// The control Narrator named last, or null when it named none: the words
    /// before a place ("Unit 1, 1 of 4"), or a box ("Unit 2 check box"). For a
    /// failure's message, which so tells a control called by another name from
    /// one that was never said.
    /// </summary>
    public static string? LastControl(IEnumerable<string> said)
    {
        string? last = null;
        foreach (string words in said)
        {
            List<string> parts = PartsOf(words);
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index].EndsWith(Box, StringComparison.Ordinal)) last = parts[index];
                else if (index > 0 && APlace.IsMatch(parts[index])) last = parts[index - 1];
            }
        }
        return last;
    }

    /// <summary>The last tick state said of the control, or null when none was.</summary>
    public static SpokenTick? LastTick(string name, IEnumerable<string> said)
    {
        SpokenTick? last = null;
        foreach (List<string> states in StatesSaidOf(name, said))
            foreach (string part in states)
                foreach (var (word, tick) in TickWords)
                    if (part == word) last = tick;
        return last;
    }

    /// <summary>Whether the control was last said to be open, or null when neither was said.</summary>
    public static bool? LastOpen(string name, IEnumerable<string> said)
    {
        bool? last = null;
        foreach (List<string> states in StatesSaidOf(name, said))
            foreach (string part in states)
                foreach (var (word, open) in OpenWords)
                    if (part == word) last = open;
        return last;
    }

    /// <summary>What Narrator still owes of a step, or nothing when it has said all of it, truly.</summary>
    public static string WhatIsMissing(SpokenChange change, string name, SpokenTick? tick, bool? open, IReadOnlyCollection<string> said)
    {
        SpokenTick? tickSaid = LastTick(name, said);
        bool? openSaid = LastOpen(name, said);
        bool owesTheName = change is SpokenChange.Reached or SpokenChange.ViewOpened;
        bool owesTheTick = change != SpokenChange.Opened, owesOpen = change != SpokenChange.Ticked;
        if (owesTheName && !Names(name, said))
        {
            string instead = LastControl(said) is { } other ? $"but \"{other}\"" : "nor any other control";
            return $"Narrator did not say \"{name}\", {instead}";
        }
        if (tick is { } ticked && tickSaid != ticked && (owesTheTick || tickSaid is not null))
            return $"Narrator should say {Expected(ticked)} of \"{name}\", and said {tickSaid?.ToString() ?? "neither that nor another state"}";
        if (open is { } isOpen && openSaid != isOpen && (owesOpen || openSaid is not null))
            return $"Narrator should say {Expected(isOpen)} of \"{name}\"";
        return "";
    }

    /// <summary>
    /// Whether Narrator may be asked: it has said nothing of the control, and, in
    /// <paramref name="beforeTheAsking"/>, named no other in its place. Right or
    /// wrong, a word is no silence: asking would cover up a wrong one. What it
    /// answers may name another control for a moment (the desktop's, 2027-01-01):
    /// that is where it was, not what it says of this step.
    /// </summary>
    public static bool IsSilent(string name, IReadOnlyCollection<string> said, IReadOnlyCollection<string> beforeTheAsking) =>
        StatesSaidOf(name, said).Count == 0 && LastControl(beforeTheAsking) is null;

    /// <summary>
    /// The kinds of step that Narrator said only when it was asked; nothing when
    /// there are none. The step after an asked one proves nothing either way: the
    /// second answer to the asking may have been heard in it.
    /// </summary>
    public static string NeverSaidByItself(IReadOnlyCollection<(SpokenChange Change, bool IsAsked)> steps)
    {
        foreach (SpokenChange kind in Enum.GetValues<SpokenChange>())
        {
            int asked = 0, byItself = 0;
            bool isAfterAnAskedOne = false;
            foreach (var (change, isAsked) in steps)
            {
                if (change == kind && isAsked) asked++;
                if (change == kind && !isAsked && !isAfterAnAskedOne) byItself++;
                isAfterAnAskedOne = isAsked;
            }
            if (asked > 0 && byItself == 0) return $"Narrator said no step of the kind {kind} by itself: it was asked {asked} times";
        }
        return "";
    }

    /// <summary>
    /// How often these words were said of one change. When Narrator was asked, its
    /// answers say them again, so then only one string that holds them twice counts.
    /// </summary>
    public static int TimesSaid(string words, IEnumerable<string> said, bool isAsked)
    {
        var whole = new Regex(@"(?<!\w)" + Regex.Escape(WithPlainMarks(words)) + @"(?!\w)", RegexOptions.CultureInvariant);
        int times = 0;
        foreach (string one in said)
        {
            int here = whole.Matches(WithPlainMarks(one)).Count;
            times = isAsked ? Math.Max(times, here) : times + here;
        }
        return times;
    }

    /// <summary>The words that would be right, for a failure's message.</summary>
    public static string Expected(SpokenTick tick)
    {
        var words = new List<string>();
        foreach (var (word, meaning) in TickWords)
            if (meaning == tick) words.Add($"\"{word}\"");
        return string.Join(" or ", words);
    }

    public static string Expected(bool open) => open ? "\"expanded\"" : "\"collapsed\"";

    private static bool IsAState(string part)
    {
        foreach (var (word, _) in TickWords) if (part == word) return true;
        foreach (var (word, _) in OpenWords) if (part == word) return true;
        return false;
    }

    /// <summary>
    /// The words with plain apostrophes and quotation marks. The app's name has
    /// curly ones ("Can’t be read") and Speech recap, which the recorder copies as
    /// it is, had a plain one in all of 19 runs (2027-01-01). Both sides of every
    /// compare come through here: the mark's shape is not heard. Nothing else is
    /// changed, so a mark left out, or one kind for the other, is still wrong.
    /// </summary>
    private static string WithPlainMarks(string words) =>
        words.Replace('\u2018', '\'').Replace('\u2019', '\'').Replace('\u201C', '"').Replace('\u201D', '"');

    /// <summary>What stands between the commas; a box's state, said in one part with its name, is a part of its own.</summary>
    private static List<string> PartsOf(string words)
    {
        var parts = new List<string>();
        foreach (string part in WithPlainMarks(words).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string? state = StateOfTheBoxIn(part);
            if (state is null) { parts.Add(part); continue; }
            parts.Add(part[..^(state.Length + 1)]);
            parts.Add(state);
        }
        return parts;
    }

    /// <summary>The state at the end of a part that is a box's ("Unit 2 check box unchecked"), or null.</summary>
    private static string? StateOfTheBoxIn(string part)
    {
        foreach (var (word, _) in TickWords)
            if (part.EndsWith(Box + " " + word, StringComparison.Ordinal)) return word;
        return null;
    }

    /// <summary>Where the name's parts end among these, or -1 when they are not there, whole and in order.</summary>
    private static int EndOf(List<string> nameParts, List<string> parts)
    {
        if (nameParts.Count == 0) return -1;
        for (int start = 0; start + nameParts.Count <= parts.Count; start++)
        {
            bool same = true;
            for (int index = 0; index < nameParts.Count && same; index++) same = parts[start + index] == nameParts[index];
            if (same) return start + nameParts.Count;
        }
        return -1;
    }
}
