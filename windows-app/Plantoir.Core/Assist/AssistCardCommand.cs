using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

public sealed partial record AssistCardCommand(string ToolName, IReadOnlyDictionary<string, string> Arguments)
{
    private static readonly char[] TrimChars = new[] { ' ', '\t', '\r', '\n', '.', '!' };

    private static readonly Dictionary<string, (string Tool, Dictionary<string, string> Args)> FixedShapes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // The publish/deploy distinction, on demand. The local model is
            // told it every turn in its system prompt and a teacher never was
            // — the shelf explains what the assistant can DO, not what its
            // words mean.
            //
            // `explain_publishing` is MCP-only, and this is the point issue
            // #70 makes generally: MCP-only means the local MODEL is not SHOWN
            // a tool, which is what keeps routing accuracy at the measured
            // thirteen. It says nothing about whether a teacher may ask for
            // it. A fixed phrasing is compared in code and never reaches a
            // model, so adding one costs the router nothing.
            ["what does publishing mean?"] = ("explain_publishing", new()),
            ["what is the difference between publishing and deploying?"] = ("explain_publishing", new()),

            // A copy before a big edit. No arguments: the assistant window is
            // scoped to one course, so the only course it could mean is that
            // one.
            ["back up this course"] = ("back_up_course", new()),

            // #690 (the mac's #610): Open in Obsidian, the page on screen. The
            // tool was MEASURED against the mac's local model and FAILED on
            // both tiers (research/ai-assist/open-in-obsidian-610-results.txt),
            // so no local model is shown it: these shapes are matched in code.
            // No arguments - the page is the window's.
            ["open this in obsidian"] = ("open_in_obsidian", new()),
            ["open this page in obsidian"] = ("open_in_obsidian", new()),
            ["open in obsidian"] = ("open_in_obsidian", new()),
            ["edit this in obsidian"] = ("open_in_obsidian", new()),
            ["edit this page in obsidian"] = ("open_in_obsidian", new()),
            ["i want to edit this in obsidian"] = ("open_in_obsidian", new()),
            ["take me to this page in obsidian"] = ("open_in_obsidian", new()),
            ["show me this in obsidian"] = ("open_in_obsidian", new()),

            // Answered for a teacher who is looking at one section and wants
            // to know what else is in the folder.
            ["what courses do i have?"] = ("list_courses", new()),
            ["list my courses"] = ("list_courses", new()),

            ["what would students see in this section right now?"] = ("check_section", new()),
            ["what do students see right now?"] = ("check_section", new()),
            ["preview"] = ("rebuild_preview", new()),
            ["rebuild the preview"] = ("rebuild_preview", new()),
            ["undo that"] = ("undo_last_change", new()),
            ["deploy now"] = ("deploy_section", new()),
            ["deploy this section now"] = ("deploy_section", new()),
            ["deploy"] = ("deploy_section", new()),
            ["publish tomorrow's class"] = ("publish_class_on", new() { ["when"] = "tomorrow" }),
            ["publish monday's class"] = ("publish_class_on", new() { ["when"] = "monday" }),
            ["publish tuesday's class"] = ("publish_class_on", new() { ["when"] = "tuesday" }),
            ["publish wednesday's class"] = ("publish_class_on", new() { ["when"] = "wednesday" }),
            ["publish thursday's class"] = ("publish_class_on", new() { ["when"] = "thursday" }),
            ["publish friday's class"] = ("publish_class_on", new() { ["when"] = "friday" }),
            ["publish saturday's class"] = ("publish_class_on", new() { ["when"] = "saturday" }),
            ["publish sunday's class"] = ("publish_class_on", new() { ["when"] = "sunday" }),
            ["what pages are in this section?"] = ("list_pages", new()),
            ["add the next class page"] = ("add_next_class", new()),
            // A club's own words (#274, mac #267): the same tools, the
            // course's noun. Fixed shapes, so they match in any course — the
            // sentence names nothing a Unit/Day course would read differently.
            ["publish tomorrow's meeting"] = ("publish_class_on", new() { ["when"] = "tomorrow" }),
            ["publish monday's meeting"] = ("publish_class_on", new() { ["when"] = "monday" }),
            ["publish tuesday's meeting"] = ("publish_class_on", new() { ["when"] = "tuesday" }),
            ["publish wednesday's meeting"] = ("publish_class_on", new() { ["when"] = "wednesday" }),
            ["publish thursday's meeting"] = ("publish_class_on", new() { ["when"] = "thursday" }),
            ["publish friday's meeting"] = ("publish_class_on", new() { ["when"] = "friday" }),
            ["publish saturday's meeting"] = ("publish_class_on", new() { ["when"] = "saturday" }),
            ["publish sunday's meeting"] = ("publish_class_on", new() { ["when"] = "sunday" }),
            ["add the next meeting page"] = ("add_next_class", new()),
            ["when are my next meetings?"] = ("read_remembered_timetable", new()),
            ["when are my next meetings"] = ("read_remembered_timetable", new()),
            ["when is my next meeting?"] = ("read_remembered_timetable", new()),
            ["when is my next meeting"] = ("read_remembered_timetable", new()),
            ["i have a revised list of meeting dates"] = ("read_remembered_timetable", new() { ["revise"] = "yes" }),
            ["i have a new list of meeting dates"] = ("read_remembered_timetable", new() { ["revise"] = "yes" }),
            ["change my meeting dates"] = ("read_remembered_timetable", new() { ["revise"] = "yes" }),
            ["re-date my meetings"] = ("re_date_classes", new()),
            ["redate my meetings"] = ("re_date_classes", new()),
            ["start a new unit for the next class"] = ("add_next_class", new() { ["unit"] = "next" }),
            ["start a new unit"] = ("add_next_class", new() { ["unit"] = "next" }),
            // The two ways the smaller assistant was measured hearing as "the
            // next day of this unit" (#440, mac 2026-10-07: 5 of 5 each, one
            // page in the CURRENT unit, success reported). Exact, like every
            // line here.
            ["add the next class in a new unit"] = ("add_next_class", new() { ["unit"] = "next" }),
            ["start a new unit with the next class"] = ("add_next_class", new() { ["unit"] = "next" }),
            ["when are my next classes?"] = ("read_remembered_timetable", new()),
            ["when are my next classes"] = ("read_remembered_timetable", new()),
            ["when is my next class?"] = ("read_remembered_timetable", new()),
            ["when is my next class"] = ("read_remembered_timetable", new()),
            ["when do i teach next?"] = ("read_remembered_timetable", new()),
            ["when do i teach next"] = ("read_remembered_timetable", new()),
            ["what dates am i teaching?"] = ("read_remembered_timetable", new()),
            ["what dates am i teaching"] = ("read_remembered_timetable", new()),
            ["show me the rest of the dates"] = ("read_remembered_timetable", new() { ["scope"] = "all" }),
            ["show me all the dates"] = ("read_remembered_timetable", new() { ["scope"] = "all" }),
            ["i have a revised list of class dates"] = ("read_remembered_timetable", new() { ["revise"] = "yes" }),
            ["i have a new list of class dates"] = ("read_remembered_timetable", new() { ["revise"] = "yes" }),
            ["change my class dates"] = ("read_remembered_timetable", new() { ["revise"] = "yes" }),
            ["re-date my classes"] = ("re_date_classes", new()),
            ["redate my classes"] = ("re_date_classes", new()),
            ["re-date this section"] = ("re_date_classes", new()),
            // A ROLLOVER, and only a rollover, carries `rollover`. The three
            // phrasings above it are ordinary re-dating — a snow day, a
            // timetable that shifted — and asking THOSE about websites would
            // let a teacher answer "a new website" mid-semester and abandon
            // the address their students are reading right now.
            ["roll this section over to a new year"] = ("re_date_classes", new() { ["rollover"] = "yes" }),

            // The two answers to the website question, as whole sentences
            // rather than "a new website" — which is an exact match a teacher
            // could type meaning something else entirely. Each also works as a
            // FIRST thing to say, for a teacher who already knows which they
            // want, because re-dating a section already on its dates changes
            // nothing. Named from AssistWording rather than typed here: the
            // assistant's own reply offers these back word for word, and a
            // phrasing a teacher is TOLD to say must be one the matcher takes.
            [AssistWording.RolloverSayToStartANewWebsite] =
                ("re_date_classes", new() { ["rollover"] = "yes", ["website"] = "new" }),
            [AssistWording.RolloverSayToKeepTheSameWebsite] =
                ("re_date_classes", new() { ["rollover"] = "yes", ["website"] = "same" }),
        };

    private static readonly Dictionary<string, int> SpelledNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6,
        ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
    };

    public static AssistCardCommand? Matching(string message) => Matching(message, null);

    /// <summary>
    /// #949 E5 (<c>contracts/assist-cases.json</c> → <c>redoThat</c>): Edit ▸
    /// Redo's phrasings in Plantoir's own assistant window, on the whole
    /// message as the card phrasings are (case, surrounding spaces and a
    /// trailing full stop or exclamation mark ignored). "put it back" only
    /// when the window's previous turn was an Undo. A sentence merely
    /// containing one is the model's.
    /// </summary>
    public static bool IsARedo(string message, bool afterAnUndo)
    {
        string tidied = message.Trim(TrimChars).ToLowerInvariant();
        if (RedoPhrasings.Contains(tidied)) return true;
        return afterAnUndo && RedoStraightAfterAnUndo.Contains(tidied);
    }

    private static readonly HashSet<string> RedoPhrasings = new(StringComparer.Ordinal) { "redo that" };

    private static readonly HashSet<string> RedoStraightAfterAnUndo = new(StringComparer.Ordinal) { "put it back" };

    /// <param name="numberedPageWord">
    /// The window's course's page word when that course is NUMBERED ("Week"),
    /// else null. Only the numbered make-room family reads it (#274): it
    /// matches ONLY in such a course, on that word or a bare number, so
    /// "at period 3" reaches the model everywhere.
    /// </param>
    public static AssistCardCommand? Matching(string message, string? numberedPageWord)
    {
        string tidied = message.Trim(TrimChars).ToLowerInvariant();
        if (string.IsNullOrEmpty(tidied)) return null;

        if (FixedShapes.TryGetValue(tidied, out var found))
        {
            return new AssistCardCommand(found.Tool, found.Args);
        }

        if (RolloverWithAWord(tidied) is { } rollover) return rollover;

        // Hide and unpublish first, by a frame of their own; a publish
        // sentence falls through to the shipped publish reading untouched —
        // see HideOrUnpublish for why the VERB is the gate.
        if (HideOrUnpublish(tidied) is { } hidden) return hidden;
        if (WholeUnit(tidied) is { } unit) return unit;
        if (MoreDays(tidied) is { } more) return more;
        if (DaysToAUnit(tidied) is { } days) return days;
        if (MakeRoom(tidied) is { } room) return room;
        if (numberedPageWord is not null && MakeRoomNumbered(tidied, numberedPageWord) is { } numbered) return numbered;
        if (DeployAtATime(tidied) is { } scheduled) return scheduled;
        // #424: "schedule a deploy at …" read as the family above; "cancel the
        // scheduled deploy" by a frame of its own.
        if (ScheduleAsDeploy(tidied) is { } asDeploy && DeployAtATime(asDeploy) is { } scheduledToo) return scheduledToo;
        if (CancelTheScheduledDeploy(tidied) is { } cancelled) return cancelled;
        if (LinksCard(message) is { } links) return links;
        return DuplicateClass(tidied, message);
    }

    /// <summary>
    /// "roll this section over onto a new website, fall": the answer to the
    /// question for a short word (#915). Everything after the comma is the
    /// word, one that cannot be used included, which is then asked for again
    /// rather than handed to the model. A closing "please" is courtesy, never
    /// the word; with nothing else there, no word is sent and one is asked for.
    /// </summary>
    private static AssistCardCommand? RolloverWithAWord(string tidied)
    {
        const string opening = AssistWording.RolloverSayToStartANewWebsite + ",";
        if (!tidied.StartsWith(opening, StringComparison.Ordinal)) return null;
        const string please = "please";
        string word = tidied[opening.Length..].Trim(' ', ',');
        if (word == please || word.EndsWith(" " + please, StringComparison.Ordinal) || word.EndsWith("," + please, StringComparison.Ordinal))
            word = word[..^please.Length].Trim(' ', ',');
        var arguments = new Dictionary<string, string>
        {
            ["rollover"] = "yes",
            ["website"] = RollOverFromTheMenu.StartANewWebsite,
        };
        if (word.Length > 0) arguments[RollOverAddressWord.Argument] = word;
        return new AssistCardCommand("re_date_classes", arguments);
    }

    /// <summary>
    /// "Make room for a class at Unit 3, Day 4", and the same with a count.
    /// </summary>
    /// <remarks>
    /// <para>PARSED rather than listed, because the sentence is a fixed frame
    /// with two numbers and a count in it and no judgement anywhere. Reading an
    /// integer off a fixed shape is not something anybody needs a language
    /// model for — and this tool is MCP-only, so no local model is shown it at
    /// all. Without a phrasing here the sentence would reach a model that has
    /// never heard of the tool.</para>
    ///
    /// <para><b>The count and the noun must agree, and that half is the point.</b>
    /// "Make room for two class at Unit 3, Day 4" is a sentence somebody typed
    /// carelessly rather than one of these shapes, and this tool RENAMES pages
    /// the teacher's links point at. Guessing which half they meant — two
    /// classes, or one — is exactly what a fixed shape exists to avoid, so a
    /// disagreement refuses and the sentence goes to the model instead.</para>
    /// </remarks>
    private static AssistCardCommand? MakeRoom(string tidied)
    {
        const string opening = "make room for ";
        if (!tidied.StartsWith(opening, StringComparison.Ordinal)) return null;

        // The comma in "Unit 3, Day 4" is punctuation in the FRAME rather than
        // part of any value, so it goes before the words are counted.
        string[] words = tidied[opening.Length..]
            .Replace(',', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // <count> class|classes at unit <unit> day <day>
        if (words.Length != 7) return null;
        if (words[2] != "at" || words[3] != "unit" || words[5] != "day") return null;
        if (words[1] != "class" && words[1] != "classes") return null;

        // "a class" is how a teacher writes one of them, and it is the form
        // the tool's own description and the issue both use as the example.
        // Taken HERE and not in SpelledNumbers, because "add a more days to
        // unit 4" is not a sentence — the article belongs to this frame only.
        int howMany;
        if (words[0] == "a") howMany = 1;
        else if (SpelledNumbers.TryGetValue(words[0], out int spelled)) howMany = spelled;
        else if (!int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out howMany)) return null;

        if (howMany <= 0) return null;
        if (!int.TryParse(words[4], NumberStyles.None, CultureInfo.InvariantCulture, out int unit) || unit <= 0)
            return null;
        if (!int.TryParse(words[6], NumberStyles.None, CultureInfo.InvariantCulture, out int day) || day <= 0)
            return null;

        // A plural count with a singular noun, or the reverse.
        if ((howMany == 1) != (words[1] == "class")) return null;

        return new AssistCardCommand("make_room_for_classes", new Dictionary<string, string>
        {
            ["unit"] = unit.ToString(CultureInfo.InvariantCulture),
            ["atDay"] = day.ToString(CultureInfo.InvariantCulture),
            ["howMany"] = howMany.ToString(CultureInfo.InvariantCulture),
        });
    }

    /// <summary>
    /// "make room for one meeting at Week 5" in a NUMBERED course (#274, mac
    /// #267): <c>make room for &lt;count&gt; class|classes|meeting|meetings at
    /// [&lt;word&gt;] &lt;number&gt;</c>, where the word must be the course's own
    /// page word, case-folded. The first mac version took any single word, and
    /// "at period 3", "at block 2" and "at section 2" were all planned in a
    /// club as a page — renaming pages the teacher's links point at. The count
    /// and noun must agree, as in the Unit/Day frame.
    /// </summary>
    private static AssistCardCommand? MakeRoomNumbered(string tidied, string pageWord)
    {
        const string opening = "make room for ";
        if (!tidied.StartsWith(opening, StringComparison.Ordinal)) return null;
        string[] words = tidied[opening.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is not (4 or 5) || words[2] != "at") return null;
        if (words.Length == 5 && words[3] != pageWord.Trim().ToLowerInvariant()) return null;

        bool singular = words[1] is "class" or "meeting";
        if (!singular && words[1] is not ("classes" or "meetings")) return null;

        int howMany;
        if (words[0] == "a") howMany = 1;
        else if (SpelledNumbers.TryGetValue(words[0], out int spelled)) howMany = spelled;
        else if (!int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out howMany)) return null;
        if (howMany <= 0 || (howMany == 1) != singular) return null;

        if (!int.TryParse(words[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number <= 0)
            return null;

        return new AssistCardCommand("make_room_for_classes", new Dictionary<string, string>
        {
            ["unit"] = number.ToString(CultureInfo.InvariantCulture),
            ["howMany"] = howMany.ToString(CultureInfo.InvariantCulture),
        });
    }

    /// <summary>
    /// <c>[please] hide|unpublish unit &lt;n&gt;[[,] day &lt;m&gt;] [please]</c> →
    /// <c>unpublish_pages</c> (#217, the mac's #215).
    /// </summary>
    /// <remarks>
    /// <para><b>Why.</b> Measured on the mac (Qwen2.5-1.5B, Metal, M4 Pro):
    /// "unpublish unit 4, day 21" reached <c>unpublish_pages</c> every time;
    /// "hide unit 4, day 21" reached NO tool in five phrasings of five, and
    /// the model echoed the teacher's sentence back — after which even
    /// "Unpublish Unit 4, Day 20" echoed too. Read in code, it never reaches
    /// the model at all.</para>
    ///
    /// <para><b>The whole VERB is gated.</b> Hide and unpublish take both
    /// references AND the tolerance (please at either end, a trailing ?, odd
    /// spacing around the comma). Publish takes NONE of it: it keeps its own
    /// literal "publish unit &lt;n&gt;" below. Unpublishing errs safe — a
    /// page nobody can see — while publishing puts a page in front of
    /// students, and "publish unit 4?" is plausibly a teacher ASKING. The
    /// mac's first cut let the tolerance reach publish and a fuzz found 141
    /// new publish matches nobody asked for; each is a refused row in
    /// <c>hideIsUnpublish</c>.</para>
    ///
    /// <para><b>Refusals first.</b> A card binds THIS window's course and
    /// section unconditionally, so a frame that swallowed "hide unit 4, day 21
    /// in ICS3U" would act on this course and report success. The frame reads
    /// a fixed number of words and refuses everything else — a leading word
    /// other than please, a second page, a section named, a spelled-out
    /// number. Term-blind on purpose: only the literal word "unit".</para>
    ///
    /// <para>The number is accepted as the shipped unit family accepts it (an
    /// integer, sign allowed, no positivity guard), and the teacher's own
    /// digits travel: "hide unit 04" is "Unit 04".</para>
    /// </remarks>
    private static AssistCardCommand? HideOrUnpublish(string tidied)
    {
        // A question mark comes off HERE, not in the shared tidier: fixed
        // shapes are matched by equality and some of them carry one.
        string frame = tidied.TrimEnd('?');
        var words = frame.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count > 0 && words[0] == "please") words.RemoveAt(0);
        if (words.Count > 0 && words[^1] == "please") words.RemoveAt(words.Count - 1);

        if (words.Count < 3 || words[1] != "unit") return null;
        if (words[0] != "hide" && words[0] != "unpublish") return null;

        string unit = words[2];
        if (!IsAnInteger(unit)) return null;
        if (words.Count == 3)
            return new AssistCardCommand("unpublish_pages", new Dictionary<string, string> { ["pages"] = $"Unit {unit}" });

        if (words.Count != 5 || words[3] != "day" || !IsAnInteger(words[4])) return null;
        return new AssistCardCommand("unpublish_pages",
            new Dictionary<string, string> { ["pages"] = $"Unit {unit}, Day {words[4]}" });
    }

    /// <summary>What Swift's <c>Int(...)</c> accepts: ASCII digits with an optional sign.</summary>
    private static bool IsAnInteger(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

    private static AssistCardCommand? WholeUnit(string tidied)
    {
        // Publish only: "unpublish unit <n>" is read by HideOrUnpublish (#217).
        // The two openings after "publish unit " are #197's: measured, "Publish
        // all the classes in Unit 2." went to publish_class_on with TODAY's
        // date 3 times in 3 on the smaller assistant. Same frame, nothing else
        // widened: a literal opening and a bare number, nothing before or
        // after, so a course or section named, a courtesy word or a question
        // mark falls through to the model (pagesNamingNoPage.everythingInAUnit).
        var prefixes = new[]
        {
            ("publish unit ", "publish_pages"),
            ("publish all the classes in unit ", "publish_pages"), ("publish everything in unit ", "publish_pages"),
        };
        if (UnitAndDay(tidied) is { } oneClass) return oneClass;
        foreach (var (prefix, tool) in prefixes)
        {
            if (tidied.StartsWith(prefix, StringComparison.Ordinal))
            {
                string rest = tidied[prefix.Length..].Trim();
                if (!string.IsNullOrEmpty(rest) && !rest.Contains(',') && int.TryParse(rest, out _) &&
                    (prefix.EndsWith(" in unit ", StringComparison.Ordinal) ? rest.All(char.IsDigit) : true))
                {
                    return new AssistCardCommand(tool, new Dictionary<string, string>
                    {
                        ["pages"] = $"Unit {rest}",
                    });
                }
            }
        }
        return null;
    }

    /// <summary>
    /// <c>publish unit &lt;n&gt;, day &lt;m&gt;</c> → <c>publish_pages</c>, in the
    /// EXACT form only (#432, the mac's #411; decided by Russell 2026-10-03:
    /// a sentence that needs no model should not be sent to one).
    /// </summary>
    /// <remarks>
    /// <para>The literal opening "publish unit ", then the UNTRIMMED remainder
    /// must be digits, ", day ", digits — nothing before, nothing after, single
    /// spaces, the comma where a class page's own title has it. The shared
    /// tidier has already taken a trailing "." or "!" and folded the case; it
    /// takes no "?" and no "please", and neither does this. Every looser
    /// spelling is a refused row in <c>hideIsUnpublish</c> and reaches the
    /// model, because publishing is the direction students see and #215's
    /// widening stays rejected for it.</para>
    ///
    /// <para>This replaces nothing that still exists: the older
    /// <c>AssistAgent.CardCommand</c> regex (deleted in bundle 5a) was LOOSER —
    /// it took "publish unit 4,day 3", "publish  unit 4, day 3", "publish
    /// unit 4, day  3" and "publish unit  4, day 3", four rows the contract
    /// refuses — and is deliberately not restored.</para>
    ///
    /// <para>The safety half is the hide frame's: a card binds THIS window's
    /// course and section, and the exact form leaves no room to name another,
    /// so "publish unit 4, day 3 in ICS3U" falls through to the model.</para>
    /// </remarks>
    private static AssistCardCommand? UnitAndDay(string tidied)
    {
        const string opening = "publish unit ";
        if (!tidied.StartsWith(opening, StringComparison.Ordinal)) return null;
        string rest = tidied[opening.Length..];

        const string between = ", day ";
        int comma = rest.IndexOf(between, StringComparison.Ordinal);
        if (comma <= 0) return null;
        string unit = rest[..comma];
        string day = rest[(comma + between.Length)..];
        if (!AllAsciiDigits(unit) || !AllAsciiDigits(day)) return null;

        return new AssistCardCommand("publish_pages",
            new Dictionary<string, string> { ["pages"] = $"Unit {unit}, Day {day}" });
    }

    private static bool AllAsciiDigits(string text) =>
        text.Length > 0 && text.All(c => c is >= '0' and <= '9');

    private static AssistCardCommand? MoreDays(string tidied)
    {
        string[] words = tidied.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // add <count> more days to unit <number> -> 7 words
        if (words.Length != 7) return null;
        if (words[0] != "add" || words[2] != "more" || words[3] != "days" || words[4] != "to" || words[5] != "unit")
            return null;

        int howMany = 0;
        if (SpelledNumbers.TryGetValue(words[1], out int spelled))
        {
            howMany = spelled;
        }
        else if (int.TryParse(words[1], out int parsed))
        {
            howMany = parsed;
        }

        if (howMany <= 0 || !int.TryParse(words[6], out int unit)) return null;

        return new AssistCardCommand("add_next_class", new Dictionary<string, string>
        {
            ["unit"] = unit.ToString(),
            ["days"] = howMany.ToString(),
        });
    }

    /// <summary>
    /// "Add three days to Unit 2", "Add another class to Unit 4" (#440) — the
    /// mac's <c>daysToAUnit</c>, ported literally. The local add_next_class
    /// no longer shows the model <c>unit</c> and <c>days</c> (#411 measured
    /// what declaring them costs), so the sentence is read here.
    /// </summary>
    /// <remarks>
    /// Six or seven words exactly: <c>add</c>, a count, an optional
    /// <c>more</c>, the noun, <c>to unit</c>, a number. The count is a digit,
    /// a word up to twelve, or — for one — <c>a</c>, <c>one</c> or
    /// <c>another</c>; it must AGREE with the noun (<c>another day</c>,
    /// <c>three days</c>). Term-blind, like every frame here: only the word
    /// "unit". Anything else — a question mark, a "please", a course or
    /// section named, a negation — falls through to the model, where settler
    /// S3 (<see cref="AssistNextClassUnits"/>) stops it and points at the
    /// phrasing. Numbers are read as <see cref="int"/>, unlike S3's 64-bit
    /// reading: the server binds <c>unit</c> and <c>days</c> as ints, so a
    /// count past that range is not a card this app could run, and it falls
    /// through to the model and S3 (which points it, kind c) instead.
    /// </remarks>
    private static AssistCardCommand? DaysToAUnit(string tidied)
    {
        var spelled = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["a"] = 1, ["another"] = 1, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
            ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
        };
        string[] words = tidied.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if ((words.Length != 6 && words.Length != 7) || words[0] != "add") return null;
        int last = words.Length - 1;
        if (words[last - 2] != "to" || words[last - 1] != "unit") return null;
        if (!int.TryParse(words[last], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int unit) || unit <= 0)
            return null;
        // "a more day" and "another more day" are not sentences.
        if (words.Length == 7 && (words[2] != "more" || words[1] == "a" || words[1] == "another")) return null;
        bool isSingular;
        switch (words[last - 3])
        {
            case "day": case "class": isSingular = true; break;
            case "days": case "classes": isSingular = false; break;
            default: return null;
        }
        int howMany;
        if (spelled.TryGetValue(words[1], out int word)) howMany = word;
        else if (!int.TryParse(words[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out howMany)) return null;
        if (howMany <= 0) return null;
        if ((howMany == 1) != isSingular) return null;
        return new AssistCardCommand("add_next_class", new Dictionary<string, string>
        {
            ["unit"] = unit.ToString(CultureInfo.InvariantCulture),
            ["days"] = howMany.ToString(CultureInfo.InvariantCulture),
        });
    }

    private static AssistCardCommand? DuplicateClass(string tidied, string original)
    {
        const string opening = "duplicate ";
        if (!tidied.StartsWith(opening, StringComparison.Ordinal)) return null;

        string typed = original.Trim(TrimChars);
        string body = tidied[opening.Length..];
        string[] endings = { " as my next class", " as the next class", " as my next lesson", " as my next meeting" };

        foreach (string ending in endings)
        {
            if (body.EndsWith(ending, StringComparison.Ordinal))
            {
                int start = opening.Length;
                int end = typed.Length - ending.Length;
                if (start >= end) return null;

                string title = typed[start..end].Trim();
                if (string.IsNullOrEmpty(title)) return null;

                return new AssistCardCommand("add_next_class", new Dictionary<string, string>
                {
                    ["duplicate"] = title,
                });
            }
        }
        return null;
    }

    /// <summary>
    /// The two tools that publish ONE day's class, whose card argument is a
    /// relative day and whose parameter is an absolute date.
    /// </summary>
    private static readonly HashSet<string> PublishesADaysClass = new(StringComparer.OrdinalIgnoreCase)
    {
        "publish_class_on",
        "plan_publish_class_on",
    };

    /// <summary>
    /// The card as the JSON this app really sends, with <c>when</c> turned
    /// into the <c>date</c> the tool takes.
    /// </summary>
    /// <remarks>
    /// <para><b>Why the rename happens here.</b> The eight fixed phrasings
    /// ("publish tomorrow's class", and the seven weekdays) set <c>when</c>,
    /// which is the mac's shape and is pinned by
    /// <c>contracts/assist-cases.json</c> -&gt; <c>cardPhrasings</c>, so the
    /// card cannot simply be changed to say <c>date</c>. On the mac the card
    /// and the runner share a process and the runner reads either name; here
    /// the call crosses <c>plantoir-mcp</c> over JSON-RPC, and the SDK's
    /// binder drops a key the method does not declare - and then refuses for
    /// the required <c>date</c> it never got. That is issue #116: the
    /// commonest request in the product, and one of the prompt shelf's
    /// suggested prompts, answered with "That tool couldn't be run".
    /// So this method - the one place the card becomes the wire - is where
    /// the two names meet, and where they are reconciled.</para>
    ///
    /// <para><b>Why the day is settled HERE rather than in the tool.</b>
    /// <c>AssistAgent.RunCommand</c> synthesises ONE arguments object and
    /// reuses it: first for the plan twin, then, if the teacher presses Go,
    /// for the act itself. Settling "tomorrow" at the moment the phrasing is
    /// matched means the plan a teacher read and the class that gets published
    /// are the same day even when the two are minutes apart across midnight.
    /// Resolving inside the tool instead would let the second call land on a
    /// different day than the first proposed - rare, silent, and exactly the
    /// kind of wrong day nobody would think to look for. The tool understands
    /// these words as well, for MCP callers that have no card
    /// (<c>PlantoirTools.PlanForDay</c>); it is the same shared reader either
    /// way, so there is one answer to what "monday" means.</para>
    ///
    /// <para>No card sets both <c>when</c> and <c>date</c>, and none should:
    /// the two would race on the order the dictionary happens to yield them.
    /// The fixed shapes are written out one by one a few hundred lines above,
    /// which is where that stays true.</para>
    ///
    /// <para>A word that cannot be read is passed through as the <c>date</c>
    /// unchanged, so the tool answers with its own sentence about the date
    /// rather than the binder throwing about a parameter a teacher has never
    /// heard of. No card can reach that branch - all eight words resolve - and
    /// it is a guard rather than a behaviour.</para>
    /// </remarks>
    /// <param name="today">
    /// The day to count from, for tests. Left null, it is the real today, read
    /// at the moment the phrasing is matched.
    /// </param>
    public JsonObject ToJsonObject(string course, int section, DateOnly? today = null)
    {
        var obj = new JsonObject
        {
            ["course"] = course,
            ["section"] = section,
        };
        // No `includeLinked` (#420): publishing always takes what a page links
        // to, and the tools no longer declare the flag.
        foreach (var (k, v) in Arguments)
        {
            if (k == "when" && PublishesADaysClass.Contains(ToolName))
            {
                var day = SectionScheduleSource.ReadRelativeDay(
                    v, today ?? DateOnly.FromDateTime(DateTime.Now));
                // InvariantCulture, because a machine set to a non-Gregorian
                // default calendar renders "yyyy" in ITS year - 2569 for Thai
                // Buddhist - and the tool would then look for a class on a day
                // no course has.
                obj["date"] = day is { } read
                    ? DateText.Iso(read)
                    : v;
            }
            else if (k == "pages")
            {
                obj[k] = new JsonArray(JsonValue.Create(v));
            }
            else
            {
                obj[k] = v;
            }
        }
        return obj;
    }
}
