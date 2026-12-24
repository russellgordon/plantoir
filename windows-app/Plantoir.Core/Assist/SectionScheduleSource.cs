using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

public enum ColumnOrdering
{
    DayThenMonth,
    MonthThenDay
}

public static class ColumnOrderingExtensions
{
    public static string Note(this ColumnOrdering ordering) =>
        ordering switch
        {
            ColumnOrdering.DayThenMonth => "day first",
            ColumnOrdering.MonthThenDay => "month first",
            _ => ""
        };
}

public abstract record ScheduleOutcome
{
    public sealed record Dates(ScheduleReading Reading) : ScheduleOutcome;
    public sealed record Question(OrderingQuestion OrderingQuestion) : ScheduleOutcome;
}

public sealed record ScheduleReading(
    IReadOnlyList<DateOnly> Dates,
    string SuggestedSource,
    ColumnOrdering? ChosenOrdering = null)
{
    public IReadOnlyList<string> DatesText => Dates.Select(d => DateText.Iso(d)).ToList();

    /// <summary>
    /// Where these came from, in the teacher's words where they gave any
    /// (<c>schedule-rules.json</c>, <c>whereTheyCameFrom</c>; the mac's
    /// <c>Reading.cameFrom</c>). An answer about which way round the dates are
    /// is said too: months later it explains a date somebody is squinting at.
    /// </summary>
    public string CameFrom(string teachersWords)
    {
        string described = teachersWords.Trim();
        if (described.Length == 0) described = SuggestedSource;
        if (ChosenOrdering is { } ordering && !described.Contains(ordering.Note(), StringComparison.OrdinalIgnoreCase))
            described += ", " + ordering.Note();
        return described;
    }
}

public sealed class OrderingQuestion
{
    public required string Written { get; init; }
    public required string DayFirstSpoken { get; init; }
    public required string MonthFirstSpoken { get; init; }
    public required string DayFirstShort { get; init; }
    public required string MonthFirstShort { get; init; }
    public required IReadOnlyList<string> Column { get; init; }
    public required string Place { get; init; }
    public required string SuggestedSource { get; init; }

    public string Prompt =>
        $"These dates can be read two ways, and nothing in {Place} settles which. Is “{Written}” {DayFirstSpoken}, or {MonthFirstSpoken}?";

    public ScheduleReading Answer(ColumnOrdering ordering)
    {
        var outcome = SectionScheduleSource.Read(Column, Place, SuggestedSource, ordering);
        if (outcome is ScheduleOutcome.Dates datesOutcome)
        {
            return new ScheduleReading(
                datesOutcome.Reading.Dates,
                $"{SuggestedSource}, {ordering.Note()}",
                ordering);
        }
        throw new AssistRefusal($"Nothing could be read from {Place}.");
    }
}

public static class SectionScheduleSource
{
    private static readonly string[] SingleDateFormats = new[]
    {
        "yyyy-MM-dd",
        "yyyy/MM/dd",
        "yyyy.MM.dd",
        "MMM d, yyyy",
        "MMM d yyyy",
        "MMMM d, yyyy",
        "MMMM d yyyy",
        "d MMM yyyy",
        "d MMMM yyyy",
        "d MMM. yyyy",
        "d MMMM, yyyy",
        "MMM-d-yyyy",
        "d-MMM-yyyy",
        "MMM. d, yyyy",
        "MMM. d yyyy",
        "d Sept. yyyy",
        "d Sept yyyy"
    };

    /// <summary>
    /// The day a word names, or null when it names none.
    ///
    /// <para>These words reach the app literally: the phrasings that carry
    /// them are matched in code and never sent to the model, so "tomorrow"
    /// arrives as the word "tomorrow" and has to be understood where it
    /// lands. A date worked out here cannot be a date a model invented.</para>
    ///
    /// <para>Pinned by <c>contracts/schedule-rules.json</c> -&gt;
    /// <c>relativeDays</c>, which both platforms run.</para>
    /// </summary>
    public static DateOnly? ReadRelativeDay(string input, DateOnly today)
    {
        string trimmed = input.Trim().ToLowerInvariant();
        if (trimmed == "today") return today;
        if (trimmed == "tomorrow") return today.AddDays(1);
        if (trimmed == "yesterday") return today.AddDays(-1);

        if (NextWeekday(trimmed, today) is { } named) return named;

        if (DateOnly.TryParseExact(input.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var directDate))
            return directDate;

        return null;
    }

    /// <summary>The seven names, mapped to the enum rather than to text.</summary>
    /// <remarks>
    /// Compared as <see cref="DayOfWeek"/> values, never as a formatted name.
    /// Formatting a date to "dddd" asks the machine's CULTURE what Monday is
    /// called, so on a French-locale machine "monday" would match nothing and
    /// "publish Monday's class" would quietly stop working for one teacher and
    /// nobody else. The mac pins <c>en_US_POSIX</c> on its formatter for the
    /// same reason (<c>CalendarDay.weekdayName</c>).
    /// </remarks>
    private static readonly Dictionary<string, DayOfWeek> WeekdayNames = new(StringComparer.Ordinal)
    {
        ["monday"] = DayOfWeek.Monday,
        ["tuesday"] = DayOfWeek.Tuesday,
        ["wednesday"] = DayOfWeek.Wednesday,
        ["thursday"] = DayOfWeek.Thursday,
        ["friday"] = DayOfWeek.Friday,
        ["saturday"] = DayOfWeek.Saturday,
        ["sunday"] = DayOfWeek.Sunday,
    };

    /// <summary>"monday" -&gt; the next Monday, counting TODAY when today is one.</summary>
    /// <remarks>
    /// <para><b>Today counts as a match.</b> Asked on a Monday for "Monday's
    /// class", a teacher means the class they are about to teach, not the one
    /// a week away - the same reading a person gives it. Rejected: always
    /// looking forward at least a day, which is defensible in the abstract and
    /// wrong every Monday morning, on the one day the request is most likely.
    /// </para>
    ///
    /// <para><b>Only forwards, within the next seven days.</b> "Publish
    /// Monday's class" is said while preparing. A teacher who means a class
    /// already taught has its Unit and Day in front of them and will say so.
    /// </para>
    ///
    /// <para><b>"monday's" and "monday" are the same request</b> - the
    /// apostrophe belongs to the phrasing, not to the day. Both spellings of
    /// the apostrophe, because the one a teacher types depends on their
    /// keyboard and on what autocorrect did to it.</para>
    ///
    /// <para><b>"next monday" is refused rather than guessed</b>, and falls
    /// through to null here: it can mean the coming Monday or the one after,
    /// people disagree about which, and a date guessed wrong dates a class
    /// wrong silently. The model answers that one, with today's date in front
    /// of it.</para>
    ///
    /// <para>This mirrors the mac's <c>AssistToolRunner.dayNamedByWeekday</c>
    /// decision for decision, because the two apps must date a class the same
    /// way or the same sentence means different days on different machines.
    /// </para>
    /// </remarks>
    private static DateOnly? NextWeekday(string lowercased, DateOnly today)
    {
        string wanted = lowercased;
        foreach (string suffix in new[] { "'s", "’s" })
        {
            if (wanted.EndsWith(suffix, StringComparison.Ordinal))
            {
                wanted = wanted[..^suffix.Length];
                break;
            }
        }

        if (!WeekdayNames.TryGetValue(wanted, out var wantedDay)) return null;

        int forward = ((int)wantedDay - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(forward);
    }

    /// <summary>Where typed or pasted dates came from, when the teacher does not say.</summary>
    public const string TypedSource = "pasted by hand";

    /// <summary>Where a Google Sheet's dates came from, when the teacher does not say.</summary>
    public const string GoogleSheetSource = "a Google Sheet";

    // What a teacher is told when a file or a sheet cannot be read:
    // schedule-rules.json → problems and files, held to them by
    // ScheduleRulesContractTests (#1177).
    public const string FileCaption = "A .csv file with one column of dates, or a .ics calendar export.";
    public const string SheetIsNotShared =
        "Google sent back a sign-in page instead of the sheet: that sheet is not shared, so Plantoir cannot read it. "
        + "In the sheet, choose Share, and under General access pick “Anyone with the link”. Then try again.";

    public static string CouldNotFetch(string reason) =>
        $"The Google Sheet could not be fetched: {reason}. Nothing was read.";

    /// <summary>The reason given when the sheet does not answer in time, as macOS words it.</summary>
    public const string FetchTimedOut = "The request timed out";

    /// <summary>
    /// The sentence for a fetch that stopped. Nothing cancels one but its own
    /// time limit, and .NET's words for that name HttpClient's setting; any
    /// other reason is what the system said.
    /// </summary>
    public static string CouldNotFetch(Exception stopped) =>
        CouldNotFetch(stopped is OperationCanceledException ? FetchTimedOut : stopped.Message.TrimEnd('.'));

    public static string CouldNotReadFile(string name, string reason) => $"“{name}” could not be opened: {reason}";
    public static string UnsupportedFile(string name) =>
        $"Plantoir cannot read “{name}”. It reads a .csv file with one column of dates, or a .ics calendar export.";
    public static string NoStartDatesInCalendar(string name) =>
        $"There are no events in “{name}” — Plantoir looked for the DTSTART lines a calendar export writes and found none. Nothing was read.";

    /// <summary>The endings of the files that are read, which are all the picker offers.</summary>
    public static IReadOnlyList<string> FileEndings { get; } = Array.AsReadOnly(new[] { ".csv", ".ics" });

    /// <summary>
    /// What a Google Sheet holds, as Google gives it: a table, whose dates are
    /// the first filled cell of each row, as in a .csv file. A sheet that is
    /// not shared does not fail to arrive: Google sends its sign-in page, which
    /// is said and never read as dates (#1177).
    /// </summary>
    public static ScheduleOutcome ReadGoogleSheet(string sent, ColumnOrdering? ordering = null, ClassNoun noun = ClassNoun.Class)
    {
        if (LooksLikeAWebPage(sent)) throw new AssistRefusal(SheetIsNotShared);
        return Read(ColumnFromCsv(sent), "that Google Sheet", GoogleSheetSource, ordering, noun);
    }

    /// <summary>Whether what was sent is a web page, not the table asked for (<c>sheetsNotShared</c>; the mac's <c>looksLikeHTML</c>).</summary>
    public static bool LooksLikeAWebPage(string sent)
    {
        string start = sent.Trim();
        if (start.Length > 400) start = start[..400];
        return start.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase)
            || start.Contains("<html", StringComparison.OrdinalIgnoreCase)
            || start.Contains("<head", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The text of a file or of a sheet: UTF-8, or what its first bytes say it is, or else Latin-1, as on the mac.</summary>
    public static string DecodedText(byte[] bytes)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>One column of a comma-separated table: the first filled cell of each row.</summary>
    private static List<string> ColumnFromCsv(string text) =>
        text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None).Select(FirstFieldInCSVRow).ToList();

    /// <param name="noun">The course's noun, for the one refusal that names classes (#1027): the Class Dates
    /// dialog passes the course's; everything the model reads keeps the default.</param>
    public static ScheduleOutcome ReadTypedText(string text, ColumnOrdering? ordering = null, ClassNoun noun = ClassNoun.Class)
    {
        var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        return Read(lines, "what you pasted", TypedSource, ordering, noun);
    }

    public static ScheduleOutcome Read(
        IReadOnlyList<string> column,
        string place,
        string suggestedSource,
        ColumnOrdering? answered = null,
        ClassNoun noun = ClassNoun.Class)
    {
        var values = column
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrEmpty(line))
            .ToList();

        if (values.Count == 0)
            throw new AssistRefusal($"There are no dates in {place}, so there is nothing to remember.");

        var entries = values.Select(EntryFrom).ToList();

        // Forgive unreadable first line if it's a header and there are subsequent lines
        if (entries[0] is ParsedEntry.Unreadable && entries.Count > 1)
        {
            entries.RemoveAt(0);
        }

        var offenders = new List<string>();
        string? dayFirstProof = null;
        string? monthFirstProof = null;
        string? undecided = null;

        foreach (var entry in entries)
        {
            switch (entry)
            {
                case ParsedEntry.Day:
                    continue;
                case ParsedEntry.Unreadable un:
                    offenders.Add($"“{un.Written}”");
                    break;
                case ParsedEntry.NumbersInEitherOrder num:
                    if (num.First > 12 && num.Second > 12)
                    {
                        offenders.Add($"“{num.Written}”");
                        continue;
                    }
                    if (num.First > 12)
                    {
                        dayFirstProof ??= num.Written;
                        continue;
                    }
                    if (num.Second > 12)
                    {
                        monthFirstProof ??= num.Written;
                        continue;
                    }
                    if (num.First != num.Second)
                    {
                        undecided ??= num.Written;
                    }
                    break;
            }
        }

        if (offenders.Count > 0)
        {
            throw new AssistRefusal(AssistWording.ClassDatesHalfRead(offenders, place, noun));
        }

        if (dayFirstProof != null && monthFirstProof != null)
        {
            throw new AssistRefusal(
                $"{place} is written both ways round: “{dayFirstProof}” can only be day/month/year, and “{monthFirstProof}” can only be month/day/year. " +
                "Nothing was read, because either reading would be wrong for half the column. Write them all the same way, or as 2026-09-08.");
        }

        ColumnOrdering ordering = ColumnOrdering.DayThenMonth;
        if (monthFirstProof != null)
        {
            ordering = ColumnOrdering.MonthThenDay;
        }
        else if (dayFirstProof == null)
        {
            if (answered.HasValue)
            {
                ordering = answered.Value;
            }
            else if (undecided != null)
            {
                return new ScheduleOutcome.Question(BuildQuestion(undecided, column, place, suggestedSource));
            }
        }

        var dates = new List<DateOnly>();
        foreach (var entry in entries)
        {
            switch (entry)
            {
                case ParsedEntry.Day d:
                    if (!dates.Contains(d.Value)) dates.Add(d.Value);
                    break;
                case ParsedEntry.NumbersInEitherOrder num:
                    int month = ordering == ColumnOrdering.MonthThenDay ? num.First : num.Second;
                    int dayOfMonth = ordering == ColumnOrdering.MonthThenDay ? num.Second : num.First;
                    try
                    {
                        var d = new DateOnly(num.Year, month, dayOfMonth);
                        if (!dates.Contains(d)) dates.Add(d);
                    }
                    catch
                    {
                        offenders.Add($"“{num.Written}”");
                    }
                    break;
            }
        }

        if (offenders.Count > 0)
        {
            throw new AssistRefusal(AssistWording.ClassDatesHalfRead(offenders, place, noun));
        }

        if (dates.Count == 0)
            throw new AssistRefusal($"There are no dates in {place}, so there is nothing to remember.");

        dates.Sort();
        return new ScheduleOutcome.Dates(new ScheduleReading(dates, suggestedSource, answered));
    }

    private static OrderingQuestion BuildQuestion(string written, IReadOnlyList<string> column, string place, string suggestedSource)
    {
        var numbers = ExtractNumbers(written);
        int first = numbers[0];
        int second = numbers[1];

        return new OrderingQuestion
        {
            Written = written,
            DayFirstSpoken = SpokenDate(first, second),
            MonthFirstSpoken = SpokenDate(second, first),
            DayFirstShort = ShortDate(first, second),
            MonthFirstShort = ShortDate(second, first),
            Column = column,
            Place = place,
            SuggestedSource = suggestedSource
        };
    }

    private static string SpokenDate(int day, int month)
    {
        string monthName = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(Math.Clamp(month, 1, 12));
        string daySuffix = day switch
        {
            1 or 21 or 31 => "st",
            2 or 22 => "nd",
            3 or 23 => "rd",
            _ => "th"
        };
        return $"the {day}{daySuffix} of {monthName}";
    }

    private static string ShortDate(int day, int month)
    {
        string monthName = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(Math.Clamp(month, 1, 12));
        return $"{day} {monthName}";
    }

    private static List<int> ExtractNumbers(string text)
    {
        var matches = Regex.Matches(text, @"\d+");
        return matches.Select(m => int.Parse(m.Value)).ToList();
    }

    private abstract record ParsedEntry
    {
        public sealed record Day(DateOnly Value) : ParsedEntry;
        public sealed record NumbersInEitherOrder(int First, int Second, int Year, string Written) : ParsedEntry;
        public sealed record Unreadable(string Written) : ParsedEntry;
    }

    private static ParsedEntry EntryFrom(string written)
    {
        string trimmed = written.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return new ParsedEntry.Unreadable(written);

        // Try standard single date formats
        string normalized = trimmed.Replace("Sept.", "Sep").Replace("Sept", "Sep");
        foreach (var format in SingleDateFormats)
        {
            if (DateTime.TryParseExact(normalized, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return new ParsedEntry.Day(DateOnly.FromDateTime(dt));
            if (DateTime.TryParseExact(trimmed, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                return new ParsedEntry.Day(DateOnly.FromDateTime(dt));
        }

        // Try slash/dash/dot separated numbers
        var parts = trimmed.Split(new[] { '/', '-', '.' }, StringSplitOptions.None);
        if (parts.Length == 3 &&
            int.TryParse(parts[0], out int p1) &&
            int.TryParse(parts[1], out int p2) &&
            int.TryParse(parts[2], out int p3))
        {
            // Year at front (YYYY-MM-DD or YYYY/MM/DD)
            if (p1 >= 1000)
            {
                try
                {
                    var d = new DateOnly(p1, p2, p3);
                    return new ParsedEntry.Day(d);
                }
                catch
                {
                    return new ParsedEntry.Unreadable(written);
                }
            }

            // Year at back (DD/MM/YYYY or MM/DD/YYYY). A two-digit year is a
            // guess about the century on top of a guess about the ordering, so
            // it is not read (schedule-rules.json → refusedForms).
            if (p3 < 1000) return new ParsedEntry.Unreadable(trimmed);
            return new ParsedEntry.NumbersInEitherOrder(p1, p2, p3, trimmed);
        }

        return new ParsedEntry.Unreadable(written);
    }

    public static Uri CsvUrlForGoogleSheetLink(string link)
    {
        string trimmed = link.Trim();
        string marker = "/spreadsheets/d/";
        int markerIndex = trimmed.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            throw new AssistRefusal(
                $"“{trimmed}” is not a Google Sheet link. Open the sheet in your browser and copy the address from the address bar — it looks like https://docs.google.com/spreadsheets/d/…/edit.");
        }

        string afterMarker = trimmed[(markerIndex + marker.Length)..];
        string identifier = "";
        foreach (char c in afterMarker)
        {
            if (c is '/' or '?' or '#') break;
            identifier += c;
        }

        if (identifier == "e")
        {
            throw new AssistRefusal(
                "That is a “published to the web” link, which Plantoir cannot read a column from. Open the sheet itself and copy the address from the address bar instead — it looks like https://docs.google.com/spreadsheets/d/…/edit.");
        }

        if (string.IsNullOrEmpty(identifier) || !Regex.IsMatch(identifier, @"^[a-zA-Z0-9_-]+$"))
        {
            throw new AssistRefusal(
                $"“{trimmed}” is not a Google Sheet link. Open the sheet in your browser and copy the address from the address bar — it looks like https://docs.google.com/spreadsheets/d/…/edit.");
        }

        string address = $"https://docs.google.com/spreadsheets/d/{identifier}/export?format=csv";
        string? tab = TabIdentifier(trimmed);
        if (!string.IsNullOrEmpty(tab))
        {
            address += $"&gid={tab}";
        }

        return new Uri(address);
    }

    public static string? TabIdentifier(string link)
    {
        var match = Regex.Match(link, @"[?#&]gid=(\d+)");
        if (match.Success)
        {
            return match.Groups[1].Value;
        }
        return null;
    }

    /// <summary>
    /// A .csv or .ics file, read by what it is rather than by asking.
    /// </summary>
    public static ScheduleOutcome ReadFromFile(string filePath, ColumnOrdering? ordering = null, ClassNoun noun = ClassNoun.Class)
    {
        string name = Path.GetFileName(filePath);
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (!FileEndings.Contains(ext)) throw new AssistRefusal(UnsupportedFile(name));

        string text;
        try
        {
            text = DecodedText(File.ReadAllBytes(filePath));
        }
        catch (Exception ex)
        {
            throw new AssistRefusal(CouldNotReadFile(name, ex.Message));
        }

        var column = ext == ".ics" ? ColumnFromCalendarExport(text, name) : ColumnFromCsv(text);
        return Read(column, name, name, ordering, noun);
    }

    /// <summary>
    /// A calendar export: every DTSTART, and nothing else in the file.
    /// </summary>
    public static List<string> ColumnFromCalendarExport(string text, string place)
    {
        var result = new List<string>();
        foreach (var line in Unfolded(text))
        {
            string upper = line.ToUpperInvariant();
            if (!upper.StartsWith("DTSTART")) continue;
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string val = line[(colon + 1)..].Trim();
            result.Add(CalendarDayText(val));
        }
        if (result.Count == 0)
        {
            throw new AssistRefusal(NoStartDatesInCalendar(place));
        }
        return result;
    }

    /// <summary>
    /// 20260908T090000Z and 20260908 both begin with the day.
    /// </summary>
    public static string CalendarDayText(string value)
    {
        if (value.Length < 8) return value;
        for (int i = 0; i < 8; i++)
        {
            if (!char.IsAsciiDigit(value[i])) return value;
        }
        string year = value.Substring(0, 4);
        string month = value.Substring(4, 2);
        string day = value.Substring(6, 2);
        return $"{year}-{month}-{day}";
    }

    /// <summary>
    /// A calendar file wraps long lines, continuing them with a leading space or tab.
    /// </summary>
    public static List<string> Unfolded(string text)
    {
        var result = new List<string>();
        var rawLines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        foreach (var raw in rawLines)
        {
            string line = raw.Replace("\r", "");
            if (line.StartsWith(' ') || line.StartsWith('\t'))
            {
                if (result.Count == 0) continue;
                string continuation = line[1..];
                result[^1] += continuation;
                continue;
            }
            if (line.Length > 0)
                result.Add(line);
        }
        return result;
    }

    /// <summary>
    /// The first field on a comma-separated row that has anything in it, with
    /// any quotation marks taken off. A comma inside them ends nothing.
    /// </summary>
    public static string FirstFieldInCSVRow(string row)
    {
        var field = new StringBuilder();
        bool insideQuotes = false;
        foreach (char c in row)
        {
            if (c == '"')
            {
                insideQuotes = !insideQuotes;
                continue;
            }
            if (c == ',' && !insideQuotes)
            {
                if (field.ToString().Trim() is { Length: > 0 } filled) return filled;
                field.Clear();
                continue;
            }
            field.Append(c);
        }
        return field.ToString().Trim();
    }
}
