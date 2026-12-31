using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>
/// The two ways a course's pages write their Curriculum connection (#1070):
/// listed in full under a heading, or folded into a box. Both are read for
/// good. A course has one form for all of its pages, kept in
/// <c>course_config.json</c> as <c>curriculum_connections</c>
/// (<see cref="CourseConfiguration.CurriculumConnections"/>). The mac's
/// <c>CurriculumConnectionForm</c>.
/// </summary>
public enum CurriculumConnectionForm
{
    /// <summary>Listed in full. Also what a course that has recorded nothing uses.</summary>
    Listed,

    /// <summary>Folded into a box, which a new course starts with (ruling 138).</summary>
    Folded,
}

/// <summary>
/// Shipped text, and a teacher's own page, in a course's form. The texts, the rule and the cases are
/// <c>contracts/shared-rules.json</c> → <c>curriculumRules.connectionForms</c>;
/// setup's <c>fold_curriculum_connections</c> is the same rule for the pages a
/// new course starts with.
/// </summary>
public static class CurriculumConnectionForms
{
    /// <summary>The heading that opens a connection listed in full.</summary>
    public const string Heading = "## Curriculum connection";

    /// <summary>The line that opens a connection folded into a box.</summary>
    public const string BoxTitle = "> [!INFO]- Curriculum connection";

    /// <summary>What stands before the words of a connection's heading.</summary>
    private const string HeadingOpening = "## ";

    /// <summary>What stands before the words of a box Plantoir writes.</summary>
    private const string BoxOpening = "> [!INFO]- ";

    /// <summary>How the heading of a page's list of things to do begins.</summary>
    private const string ThingsToDo = "## Things to do";

    /// <summary>The words that name a connection, singular or with an s (<c>printablePages.curriculumConnection.headingWords</c>).</summary>
    private const string Words = "curriculum connection";

    private static readonly Regex HyphensAndUnderscores = new("[-_]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The form <c>curriculum_connections</c> names: absent (""), or a value this app does not know, is listed in full.</summary>
    internal static CurriculumConnectionForm Named(string stored) =>
        stored == "folded" ? CurriculumConnectionForm.Folded : CurriculumConnectionForm.Listed;

    /// <summary>What <c>curriculum_connections</c> holds for a form.</summary>
    internal static string Stored(this CurriculumConnectionForm form) => form switch
    {
        CurriculumConnectionForm.Listed => "listed",
        CurriculumConnectionForm.Folded => "folded",
        _ => throw new ArgumentOutOfRangeException(nameof(form)),
    };

    /// <summary>
    /// A page Plantoir ships, with each marked Curriculum connection in
    /// <paramref name="form"/>. Shipped pages are kept listed in full, so
    /// listed is the page as it is. Only for text that still has its markers,
    /// which say where a connection ends; a teacher's own page has none.
    /// </summary>
    public static string AppliedToAShippedPage(this CurriculumConnectionForm form, string text) =>
        form == CurriculumConnectionForm.Folded ? FoldingMarkedConnections(text) : text;

    /// <summary>
    /// Setup's <c>fold_curriculum_connections</c>, line for line: each marked
    /// block that opens with the connection's heading becomes the box, inside
    /// the same markers. A marked block that opens with anything else has one
    /// form only and stays as it is, and so does one with no end marker.
    /// </summary>
    private static string FoldingMarkedConnections(string text)
    {
        string[] lines = text.Split('\n');
        var result = new List<string>();
        int index = 0;
        while (index < lines.Length)
        {
            string line = lines[index];
            result.Add(line);
            index++;
            if (line.Trim() != FolderScaffold.CurriculumBlockStart) continue;

            int end = index;
            while (end < lines.Length && lines[end].Trim() != FolderScaffold.CurriculumBlockEnd) end++;
            if (end == lines.Length || lines[index].Trim() != Heading) continue;

            // What is under the heading, without the empty lines around it.
            int first = index + 1, last = end - 1;
            while (first <= last && lines[first].Trim().Length == 0) first++;
            while (last >= first && lines[last].Trim().Length == 0) last--;
            result.Add(BoxTitle);
            result.Add(">");
            for (int held = first; held <= last; held++) result.Add(("> " + lines[held]).TrimEnd());
            index = end;
        }
        return string.Join("\n", result);
    }

    // ---- A teacher's own page ----------------------------------------------------------

    /// <summary>
    /// A page of the course with every Curriculum connection in
    /// <paramref name="form"/> (<c>connectionForms.rewrite</c>; written out in
    /// <c>scripts/test_folded_curriculum_connection.py</c>, <c>in_a_box</c> and
    /// <c>in_full</c>, which these follow line by line). Not
    /// <see cref="FoldingMarkedConnections"/>: a teacher's page usually has no
    /// markers, and nothing in it may be lost, so folding a page and listing
    /// it in full again gives back the same bytes. A page already in the form
    /// comes back as it is. The teacher's own words in a heading or on a box
    /// are kept, and his own words under a box are kept out of the connection
    /// by an end mark (rulings 234.3 and 234.4).
    /// </summary>
    public static string AppliedToATeachersPage(this CurriculumConnectionForm form, string text)
    {
        var page = new PageLines(text);
        return form == CurriculumConnectionForm.Folded ? InABox(page) : InFull(page);
    }

    /// <summary>
    /// A page listed in full, folded with a <c>%%</c> note at the end of a
    /// connection left below the box, where a page that came folded may have
    /// had it. Only for knowing such a page again
    /// (<c>pagesAsTheyCame.eitherForm</c>), never for writing one.
    /// </summary>
    internal static string FoldedWithHiddenNotesLeftOut(string text) => InABox(new PageLines(text), hiddenNotesStayOut: true);

    /// <summary>
    /// The handout's own test of a heading's words, or a box's (the site's
    /// <c>isCurriculumHeading</c>): any capitals, an s, hyphens or underscores
    /// for spaces, a closing colon or full stop.
    /// </summary>
    internal static bool NamesAConnection(string words)
    {
        string spaced = HyphensAndUnderscores.Replace(words.ToLowerInvariant(), " ");
        string plain = string.Join(' ', spaced.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string title = plain.TrimEnd(':', '.').Trim();
        return title == Words || title == Words + "s";
    }

    // ---- What the assistant adds -------------------------------------------------------

    /// <summary>Whether the page has a connection already, in either form, with markers or without, in Plantoir's words or the teacher's.</summary>
    public static bool HasAConnection(string text) => new PageLines(text).FirstConnection() is not null;

    /// <summary>
    /// A teacher's page with <paramref name="codes"/> added to its Curriculum
    /// connection (<c>connectionForms.assistant</c>; written out in
    /// <c>scripts/test_folded_curriculum_connection.py</c>,
    /// <c>with_expectations</c>). A page that has a connection keeps that one
    /// and its form, whatever the course's; a page with none gets one in
    /// <paramref name="form"/>, the course's, between markers. The caller
    /// leaves out what the page points at already, and class pages.
    /// </summary>
    public static string WithExpectations(this CurriculumConnectionForm form, string text, IReadOnlyList<string> codes)
    {
        if (codes.Count == 0) return text;
        var page = new PageLines(text);
        string carriageReturn = text.Contains("\r\n", StringComparison.Ordinal) ? "\r" : "";
        if (page.FirstConnection() is not { } connection) return WithANewConnection(form, page, text, codes, carriageReturn + "\n");

        var lines = new List<string>(page.Lines);
        var added = new List<string>();
        foreach (string code in codes)
        {
            added.Add((connection.IsABox ? ">" : "") + carriageReturn);
            added.Add((connection.IsABox ? "> " : "") + Embedded(code) + carriageReturn);
        }
        if (connection.End == lines.Count)
        {
            // The page's last line has no line end, and the new last line gets none.
            lines[^1] += carriageReturn;
            added[^1] = WithoutLineEnd(added[^1]);
        }
        lines.InsertRange(connection.End, added);
        return string.Join("\n", lines);
    }

    /// <summary>In front of the list of things to do, or at the end of the page when it has none.</summary>
    private static string WithANewConnection(CurriculumConnectionForm form, PageLines page, string text, IReadOnlyList<string> codes, string lineEnd)
    {
        string listed = FolderScaffold.CurriculumBlockStart + "\n" + Heading + "\n\n"
                        + string.Join("\n\n", codes.Select(Embedded)) + "\n" + FolderScaffold.CurriculumBlockEnd + "\n";
        string made = form.AppliedToATeachersPage(listed).Replace("\n", lineEnd, StringComparison.Ordinal);
        int start = 0;
        foreach (string line in page.Lines)
        {
            if (line.StartsWith(ThingsToDo, StringComparison.OrdinalIgnoreCase))
                return text[..start] + made + lineEnd + text[start..];
            start += line.Length + 1;
        }
        return text.TrimEnd() + lineEnd + lineEnd + made;
    }

    private static string Embedded(string code) => $"![[{code}]]";

    private static string InABox(PageLines page, bool hiddenNotesStayOut = false)
    {
        var result = new List<string>();
        int index = 0;
        while (index < page.Lines.Length)
        {
            string line = page.Lines[index];
            if (!page.IsHeading(index))
            {
                result.Add(line);
                index++;
                continue;
            }
            string carriageReturn = line.EndsWith('\r') ? "\r" : "";
            // Without a line between them, the box would join the quote above it.
            if (StandsUnderAQuote(result, result.Count)) result.Add(" " + carriageReturn);
            result.Add(BoxOpening + line[HeadingOpening.Length..]);
            int end = hiddenNotesStayOut ? page.EndOfWhatIsShown(index) : page.EndOfSection(index);
            int after = page.HoldsTheMark(index, end) ? end + 1 : end;
            index++;
            // Without a line under it, the site reads the first expectation as part of the title.
            if (index < end && !IsEmpty(page.Lines[index])) result.Add("> " + carriageReturn);
            for (; index < end; index++)
            {
                string held = page.Lines[index];
                result.Add((WithoutLineEnd(held).Length == 0 ? ">" : "> ") + held);
            }
            // Without a line between them, the box would take in the teacher's own line under the mark.
            if (after > end && page.WouldJoinTheBox(after)) result.Add(" " + carriageReturn);
            index = after;
        }
        return string.Join("\n", result);
    }

    private static string InFull(PageLines page)
    {
        var result = new List<string>();
        int index = 0;
        while (index < page.Lines.Length)
        {
            string line = page.Lines[index];
            if (page.OpeningOfBox(index) is not { } opening)
            {
                result.Add(line);
                index++;
                continue;
            }
            // The lines folding puts in, each known by its one space: this one above the box, one under its title, one below it.
            if (index > 0 && WithoutLineEnd(page.Lines[index - 1]) == " " && StandsUnderAQuote(page.Lines, index))
                result.RemoveAt(result.Count - 1);
            result.Add(HeadingOpening + line[opening.Length..]);
            int end = page.EndOfBox(index);
            index++;
            if (index < end && WithoutLineEnd(page.Lines[index]) == "> ") index++;
            for (; index < end; index++)
            {
                string held = page.Lines[index];
                result.Add(held.StartsWith("> ", StringComparison.Ordinal) ? held[2..] : held[1..]);
            }
            if (!page.NeedsTheMark(end)) continue;
            result.Add(FolderScaffold.CurriculumBlockEnd + (line.EndsWith('\r') ? "\r" : ""));
            if (WithoutLineEnd(page.Lines[end]) == " " && page.WouldJoinTheBox(end)) index++;
        }
        return string.Join("\n", result);
    }

    /// <summary>Whether the last of the first <paramref name="count"/> lines, passing over every line of one space, is in a quote or a box.</summary>
    private static bool StandsUnderAQuote(IReadOnlyList<string> lines, int count)
    {
        int index = count - 1;
        while (index >= 0 && WithoutLineEnd(lines[index]) == " ") index--;
        return index >= 0 && lines[index].StartsWith('>');
    }

    private static string WithoutLineEnd(string line) => line.EndsWith('\r') ? line[..^1] : line;

    private static bool IsEmpty(string line) => line.Trim().Length == 0;

    /// <summary>A page's lines, and which of them are in code or in a <c>%%</c> comment.</summary>
    private sealed class PageLines
    {
        /// <summary>A heading of the connection's own level or a higher one: a smaller one ends nothing.</summary>
        private static readonly Regex HeadingThatEndsIt = new(@"^ {0,3}#{1,2}(?:[ \t\r]|\z)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>What opens a box: a teacher's may be in any capitals, and may start open.</summary>
        private static readonly Regex AnyBoxOpening =
            new(@"^> \[!info\][-+]? ", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// What begins something of its own under a box, with no empty line
        /// between: a heading, a list, a rule, code, a quote. Anything else the
        /// box takes in, a table and a tag among it (<c>rewrite.theLinePutIn</c>).
        /// </summary>
        private static readonly Regex StartsItsOwn = new(
            @"^ {0,3}(?:#{1,6}(?:[ \t]|\z)|(?:[-*+]|[0-9]{1,9}[.)])(?:[ \t]|\z)|(?<rule>[-*_])(?:[ \t]*\k<rule>){2,}[ \t]*\z|`{3,}[^`]*\z|~~~|>)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly int[] _start;
        private readonly List<(int Start, int End)> _comments;
        private readonly bool[] _isInCode;
        private readonly bool[] _isInCodeOrAComment;

        internal string[] Lines { get; }

        internal PageLines(string text)
        {
            Lines = text.Split('\n');
            _start = new int[Lines.Length];
            _comments = MarkdownCode.CommentRanges(text);
            _isInCode = new bool[Lines.Length];
            _isInCodeOrAComment = new bool[Lines.Length];
            List<(int Start, int End)> code = MarkdownCode.CodeRanges(text);
            List<(int Start, int End)> codeAndComments = MarkdownCode.NotALinkRanges(text);
            int start = 0;
            for (int index = 0; index < Lines.Length; index++)
            {
                _start[index] = start;
                _isInCode[index] = MarkdownCode.IsIn(code, start);
                _isInCodeOrAComment[index] = MarkdownCode.IsIn(codeAndComments, start);
                start += Lines[index].Length + 1;
            }
        }

        internal bool IsHeading(int index) =>
            Lines[index].StartsWith(HeadingOpening, StringComparison.Ordinal) && !_isInCodeOrAComment[index]
            && NamesAConnection(Lines[index][HeadingOpening.Length..]);

        /// <summary>What stands before the words of the box whose title is this line; null when it is not a connection's box.</summary>
        internal string? OpeningOfBox(int index)
        {
            Match opening = AnyBoxOpening.Match(Lines[index]);
            return opening.Success && !_isInCodeOrAComment[index] && NamesAConnection(Lines[index][opening.Length..]) ? opening.Value : null;
        }

        /// <summary>The first connection on the page: just past its last line that is not empty, and whether it is a box; null when there is none.</summary>
        internal (int End, bool IsABox)? FirstConnection()
        {
            for (int index = 0; index < Lines.Length; index++)
            {
                if (IsHeading(index)) return (EndOfSection(index), false);
                if (OpeningOfBox(index) is not null) return (EndOfBox(index), true);
            }
            return null;
        }

        /// <summary>The line is <paramref name="marker"/>. A marker is itself a comment, so only code hides it.</summary>
        private bool IsMarker(int index, string marker) => Lines[index].Trim() == marker && !_isInCode[index];

        /// <summary>Whether the website shows anything of the line, code included: all but spaces and comments.</summary>
        private bool IsShown(int index)
        {
            string line = Lines[index];
            for (int place = 0; place < line.Length; place++)
                if (!char.IsWhiteSpace(line[place]) && !MarkdownCode.IsIn(_comments, _start[index] + place)) return true;
            return false;
        }

        /// <summary>
        /// Whether a connection that ends just before <paramref name="index"/>
        /// needs its end marked (<c>rewrite.theMark</c>): something the website
        /// shows, straight under it or lower down, and no end marker that ends that.
        /// </summary>
        internal bool NeedsTheMark(int index)
        {
            bool isShown = false;
            for (; index < Lines.Length && !EndsAConnection(index); index++) isShown = isShown || IsShown(index);
            return isShown && !(index < Lines.Length && IsMarker(index, FolderScaffold.CurriculumBlockEnd));
        }

        /// <summary>
        /// Whether the line at <paramref name="index"/>, passing over every line
        /// of one space, is one that a box straight above it would take in
        /// (<c>rewrite.theLinePutIn</c>).
        /// </summary>
        internal bool WouldJoinTheBox(int index)
        {
            while (index < Lines.Length && WithoutLineEnd(Lines[index]) == " ") index++;
            return index < Lines.Length && IsShown(index) && !StartsItsOwn.IsMatch(WithoutLineEnd(Lines[index]));
        }

        /// <summary>
        /// Whether the line at <paramref name="end"/>, just past the connection
        /// under <paramref name="heading"/>, is the mark listing in full puts
        /// there: ended as the heading is, closing no start marker, and one it
        /// would put there again. With a quote straight under it, it stays:
        /// without it the quote would join the box.
        /// </summary>
        internal bool HoldsTheMark(int heading, int end) =>
            end < Lines.Length
            && Lines[end] == FolderScaffold.CurriculumBlockEnd + (Lines[heading].EndsWith('\r') ? "\r" : "")
            && IsMarker(end, FolderScaffold.CurriculumBlockEnd)
            && !IsUnderAnOpenStartMarker(heading)
            && !(end + 1 < Lines.Length && Lines[end + 1].StartsWith('>'))
            && NeedsTheMark(end + 1);

        private bool IsUnderAnOpenStartMarker(int index)
        {
            for (int above = index - 1; above >= 0; above--)
            {
                if (IsMarker(above, FolderScaffold.CurriculumBlockEnd)) return false;
                if (IsMarker(above, FolderScaffold.CurriculumBlockStart)) return true;
            }
            return false;
        }

        /// <summary>Just past the last line under the heading at <paramref name="index"/> that is not empty. A smaller heading does not end it (ruling 234.5).</summary>
        internal int EndOfSection(int index)
        {
            int end = index + 1;
            while (end < Lines.Length && !EndsAConnection(end)) end++;
            while (end > index + 1 && IsEmpty(Lines[end - 1])) end--;
            return end;
        }

        /// <summary>Just past the last line under the heading at <paramref name="index"/> that the website shows anything of.</summary>
        internal int EndOfWhatIsShown(int index)
        {
            int end = EndOfSection(index);
            while (end > index + 1 && !IsShown(end - 1)) end--;
            return end;
        }

        private bool EndsAConnection(int index)
        {
            if (Lines[index].Trim() is FolderScaffold.CurriculumBlockStart or FolderScaffold.CurriculumBlockEnd) return !_isInCode[index];
            return (HeadingThatEndsIt.IsMatch(Lines[index]) && !_isInCodeOrAComment[index]) || OpeningOfBox(index) is not null;
        }

        /// <summary>Just past the last line of the box at <paramref name="index"/>.</summary>
        internal int EndOfBox(int index)
        {
            int end = index + 1;
            while (end < Lines.Length && Lines[end].StartsWith('>')) end++;
            return end;
        }
    }
}
