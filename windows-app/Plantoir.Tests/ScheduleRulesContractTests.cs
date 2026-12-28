using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

public class ScheduleRulesContractTests
{
    [Fact]
    public void AcceptedDateForms_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("schedule-rules.json");
        var section = doc["acceptedDateForms"]!.AsObject();
        string expectDate = section["expectDate"]!.ToString();
        var inputs = section["inputs"]!.AsArray();

        foreach (var item in inputs)
        {
            if (item is null) continue;
            string input = item.ToString();

            var outcome = SectionScheduleSource.Read(new[] { input }, "test", "test");
            Assert.IsType<ScheduleOutcome.Dates>(outcome);
            var datesOutcome = (ScheduleOutcome.Dates)outcome;
            Assert.Single(datesOutcome.Reading.Dates);
            Assert.Equal(expectDate, datesOutcome.Reading.Dates[0].ToString("yyyy-MM-dd"));
        }
    }

    /// <summary>A file is really read, by the name the cases give it, so the name is the reader's own.</summary>
    [Fact]
    public void WhereTheDatesCameFrom_MatchesContract()
    {
        var section = ContractLoader.LoadJson("schedule-rules.json")["whereTheyCameFrom"]!.AsObject();
        Assert.Equal(section["suggested"]!["typed"]!.ToString(), SectionScheduleSource.TypedSource);
        Assert.Equal(section["suggested"]!["googleSheet"]!.ToString(), SectionScheduleSource.GoogleSheetSource);
        Assert.Equal(section["orderingNotes"]!["dayThenMonth"]!.ToString(), ColumnOrdering.DayThenMonth.Note());
        Assert.Equal(section["orderingNotes"]!["monthThenDay"]!.ToString(), ColumnOrdering.MonthThenDay.Note());

        string folder = Path.Combine(Path.GetTempPath(), "came-from-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "timetable.csv");
        const string dates = "08/09/2026\n10/09/2026";
        File.WriteAllText(file, dates);
        try
        {
            var cases = section["cases"]!.AsArray();
            Assert.NotEmpty(cases);
            foreach (var one in cases)
            {
                ColumnOrdering? answered = one!["answered"]?.ToString() switch
                {
                    null => null,
                    "dayThenMonth" => ColumnOrdering.DayThenMonth,
                    "monthThenDay" => ColumnOrdering.MonthThenDay,
                    var other => throw new InvalidOperationException("the contract answers " + other),
                };
                // Nobody asked: dates that can only be read one way.
                string column = answered is null ? "2026-09-08\n2026-09-10" : dates;
                File.WriteAllText(file, column);
                string readFrom = one["readFrom"]!.ToString();
                ScheduleOutcome outcome = readFrom switch
                {
                    "typed" => SectionScheduleSource.ReadTypedText(column, answered),
                    "googleSheet" => SectionScheduleSource.ReadGoogleSheet(column, answered),
                    "file" => SectionScheduleSource.ReadFromFile(file, answered),
                    _ => throw new InvalidOperationException("the contract reads from " + readFrom),
                };
                var read = Assert.IsType<ScheduleOutcome.Dates>(outcome);
                Assert.Equal(one["expect"]!.ToString(), read.Reading.CameFrom(one["teachersWords"]!.ToString()));
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>#1177: a sheet and a .csv file are read alike, the first filled cell of each row.</summary>
    [Fact]
    public void RowsWithSeveralColumns_MatchTheContract()
    {
        var cases = ContractLoader.LoadJson("schedule-rules.json")["rowsWithSeveralColumns"]!["cases"]!.AsArray();
        Assert.Equal(4, cases.Count);
        foreach (var one in cases)
        {
            string table = string.Join("\r\n", one!["rows"]!.AsArray().Select(row => row!.ToString()));
            var expected = one["expectDates"]!.AsArray().Select(day => day!.ToString());
            var sheet = Assert.IsType<ScheduleOutcome.Dates>(SectionScheduleSource.ReadGoogleSheet(table));
            Assert.Equal(expected, sheet.Reading.DatesText);
            WithAFile("timetable.csv", table, path =>
                Assert.Equal(expected, Assert.IsType<ScheduleOutcome.Dates>(SectionScheduleSource.ReadFromFile(path)).Reading.DatesText));
        }
    }

    /// <summary>#1177: Google's sign-in page is said to be one, and never read as dates.</summary>
    [Fact]
    public void ASheetThatIsNotShared_MatchesTheContract()
    {
        var rules = ContractLoader.LoadJson("schedule-rules.json");
        var cases = rules["sheetsNotShared"]!["cases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        foreach (var one in cases)
        {
            string sent = one!["sent"]!.ToString();
            if (one["expectNotShared"]!.GetValue<bool>())
                Assert.Equal(rules["problems"]!["sheetIsNotShared"]!.ToString(),
                             Assert.Throws<AssistRefusal>(() => SectionScheduleSource.ReadGoogleSheet(sent)).Message);
            else
                Assert.IsType<ScheduleOutcome.Dates>(SectionScheduleSource.ReadGoogleSheet(sent));
        }
    }

    /// <summary>#1177: what is offered, what is refused, and every sentence said about it.</summary>
    [Fact]
    public void TheFilesReadAndTheProblemsSaid_MatchTheContract()
    {
        var rules = ContractLoader.LoadJson("schedule-rules.json");
        JsonNode files = rules["files"]!, problems = rules["problems"]!;
        Assert.Equal(files["caption"]!.ToString(), SectionScheduleSource.FileCaption);
        Assert.Equal(files["read"]!.AsArray().Select(kind => "." + kind), SectionScheduleSource.FileEndings);
        foreach (var refused in files["refused"]!.AsArray())
        {
            string name = refused!.ToString();
            WithAFile(name, "2026-09-08", path =>
                Assert.Equal(problems["unsupportedFile"]!.ToString().Replace("{name}", name),
                             Assert.Throws<AssistRefusal>(() => SectionScheduleSource.ReadFromFile(path)).Message));
        }
        WithAFile("empty.ics", "BEGIN:VCALENDAR\r\nEND:VCALENDAR", path =>
            Assert.Equal(problems["noStartDatesInCalendar"]!.ToString().Replace("{name}", "empty.ics"),
                         Assert.Throws<AssistRefusal>(() => SectionScheduleSource.ReadFromFile(path)).Message));
        Assert.Equal(problems["couldNotReadFile"]!.ToString().Replace("{name}", "a.csv").Replace("{reason}", "no"),
                     SectionScheduleSource.CouldNotReadFile("a.csv", "no"));
        Assert.Equal(problems["couldNotFetch"]!.ToString().Replace("{reason}", "no"), SectionScheduleSource.CouldNotFetch("no"));
        foreach (var form in rules["refusedForms"]!["inputs"]!.AsArray())
            Assert.Throws<AssistRefusal>(() => SectionScheduleSource.ReadTypedText(form!.ToString()));
    }

    /// <summary>
    /// A sheet that does not answer in time is told in the Mac's words, never
    /// .NET's own ("... HttpClient.Timeout of 20 seconds elapsing").
    /// </summary>
    [Fact]
    public void ASheetThatDoesNotAnswerInTimeSaysTheRequestTimedOut()
    {
        JsonNode problems = ContractLoader.LoadJson("schedule-rules.json")["problems"]!;
        // As HttpClient throws it.
        var late = new TaskCanceledException(
            "The request was canceled due to the configured HttpClient.Timeout of 20 seconds elapsing.", new TimeoutException());
        Assert.Equal(problems["couldNotFetch"]!.ToString().Replace("{reason}", problems["timedOut"]!.ToString()),
                     SectionScheduleSource.CouldNotFetch(late));
        Assert.Equal(problems["couldNotFetch"]!.ToString().Replace("{reason}", "No such host is known"),
                     SectionScheduleSource.CouldNotFetch(new HttpRequestException("No such host is known.")));
    }

    /// <summary>The dialog's half, by its source, since no picker or fetch can be run here.</summary>
    [Fact]
    public void TheClassDatesDialogOffersAndFetchesByTheSameRules()
    {
        string dialog = File.ReadAllText(Path.Combine(
            ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionScheduleDialog.cs"));
        Assert.Contains("foreach (string ending in SectionScheduleSource.FileEndings) picker.FileTypeFilter.Add(ending);", dialog);
        Assert.Equal(2, dialog.Split("FileTypeFilter").Length);   // named once: nothing else is offered
        Assert.Contains("Text = SectionScheduleSource.FileCaption,", dialog);
        Assert.DoesNotContain("GetStringAsync", dialog);   // it throws away a refusal's page
        Assert.Contains("throw new AssistRefusal(SectionScheduleSource.CouldNotFetch(error));", dialog);
    }

    /// <summary>What a teacher checks before the dates are remembered (rulings 222.12 and 223.19), every case.</summary>
    [Fact]
    public void TheRowsBeforeRememberingAreTheContracts()
    {
        static List<DateOnly> Days(JsonNode? written) =>
            written!.AsArray().Select(day => DateOnly.ParseExact(day!.ToString(), DateText.IsoDay, System.Globalization.CultureInfo.InvariantCulture)).ToList();

        var cases = ContractLoader.LoadJson("schedule-rules.json")["rowsBeforeRemembering"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 10);
        foreach (var one in cases)
        {
            TimetableMemory? replacing = one!["replacing"] is not { } old ? null : new TimetableMemory
            {
                Dates = Days(old["dates"]),
                Source = old["source"]!.ToString(),
                Recorded = old["recorded"] is { } day
                    ? DateOnly.ParseExact(day.ToString(), DateText.IsoDay, System.Globalization.CultureInfo.InvariantCulture)
                    : default,
            };
            var expected = new List<FactsQuestionRow>();
            if (one["expectRows"] is { } rows)
                foreach (var row in rows.AsArray()) expected.Add(new(row!["label"]!.ToString(), row["value"]!.ToString()));
            Assert.Equal(expected, ClassDatesDialogWords.Rows(Days(one["dates"]), one["source"]!.ToString(), replacing));
        }
    }

    /// <summary>The contract's own <c>labels</c>, <c>values</c> and <c>days</c> make the rows its cases expect, so none of them can say something else.</summary>
    [Fact]
    public void TheRowsFormsMakeTheRowsOfTheCases()
    {
        var section = ContractLoader.LoadJson("schedule-rules.json")["rowsBeforeRemembering"]!;
        string Label(string key) => section["labels"]![key]!.ToString();
        // Each form of a day is an example in September 2026.
        string Written(string iso, string form)
        {
            var day = DateOnly.ParseExact(iso, DateText.IsoDay, System.Globalization.CultureInfo.InvariantCulture);
            string dayAndMonth = DateText.Invariant(day, "d MMMM");
            return section["days"]![form]!.ToString().Replace("Tuesday", DateText.Invariant(day, "dddd"))
                .Replace("8 September", dayAndMonth).Replace("1 September", dayAndMonth).Replace("2026", DateText.Invariant(day, "yyyy"));
        }

        var used = new HashSet<string>();
        string Value(string key) { used.Add(key); return section["values"]![key]!.ToString(); }
        foreach (var one in section["cases"]!.AsArray())
        {
            if (one!["expectRows"] is not { } expected) continue;
            var dates = one["dates"]!.AsArray().Select(day => day!.ToString()).ToList();
            string form = dates.Count == 1 ? "oneDate" : dates[0][..4] == dates[^1][..4] ? "datesInOneYear" : "datesInTwoYears";
            var made = new List<FactsQuestionRow>
            {
                new(Label("dates"), Value(form).Replace("{count}", dates.Count.ToString())
                    .Replace("{firstWithoutItsYear}", Written(dates[0], "withoutItsYear"))
                    .Replace("{first}", Written(dates[0], "withItsYear")).Replace("{last}", Written(dates[^1], "withItsYear"))),
                new(Label("from"), one["source"]!.ToString()),
            };
            if (one["replacing"] is { } old)
            {
                int count = old["dates"]!.AsArray().Count;
                string? recorded = old["recorded"]?.ToString();
                string words = Value(count == 1 ? (recorded is null ? "replacesOneWithNoDay" : "replacesNamingOne")
                                                : (recorded is null ? "replacesWithNoDay" : "replaces"));
                words = words.Replace("{count}", count.ToString()).Replace("{source}", old["source"]!.ToString());
                if (recorded is not null) words = words.Replace("{recorded}", Written(recorded, "recorded"));
                made.Add(new(Label("replaces"), words));
            }
            Assert.Equal(expected.AsArray().Select(row => new FactsQuestionRow(row!["label"]!.ToString(), row["value"]!.ToString())), made);
        }
        Assert.Equal(section["values"]!.AsObject().Select(form => form.Key).Order(), used.Order());   // no form that no case uses
    }

    /// <summary>
    /// The dialog's half, by its source: the rows, or one sentence, never the
    /// two together, and the rows follow the source box. The part that scrolls
    /// holds both, so a long list of refused lines leaves the buttons on screen.
    /// </summary>
    [Fact]
    public void TheClassDatesDialogShowsItsPlanInRows()
    {
        string dialog = File.ReadAllText(Path.Combine(
            ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionScheduleDialog.cs")).Replace("\r\n", "\n");
        Assert.Contains("_planRows.Children.Add(FactsQuestionDialog.TheFacts(rows, \"sectionSchedulePlan\"));", dialog);
        Assert.Contains("_sourceBox.TextChanged += (_, _) => ShowThePlan();", dialog);
        // The buttons follow the source box too: Remember These Dates is greyed when nothing would change.
        Assert.Contains("        if (_parsedDates is not { Count: > 0 } dates) return;\n        RefreshButtons();\n", dialog);
        Assert.Contains("ClassDatesDialogWords.Rows(dates, WhereTheyCameFrom, _replacing).Count == 0;", dialog);
        Assert.DoesNotContain("AssistWording.ClassDatesToRemember", dialog);
        Assert.DoesNotContain("AssistWording.ClassDatesCameFrom", dialog);
        Assert.DoesNotContain("AssistWording.ClassDatesReplace", dialog);
        // Every sentence goes through Say, which takes the rows away.
        Assert.Equal(2, dialog.Split("StatusColour.Say(_statusBlock, ").Length);
        Assert.Contains("        _planRows.Children.Clear();\n        _planRows.Visibility = Visibility.Collapsed;\n        StatusColour.Say(_statusBlock, words, kind);", dialog);
        Assert.Contains("answer.Children.Add(StatusColour.WithItsMarkWhenItFailed(_statusBlock));\n        answer.Children.Add(_planRows);\n", dialog);
        Assert.Contains("new ScrollViewer { Content = answer, MaxHeight = MostOfAnAnswer };", dialog);
    }

    private static void WithAFile(string name, string holding, Action<string> check)
    {
        string folder = Directory.CreateTempSubdirectory("schedule-rules").FullName;
        try
        {
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, holding);
            check(path);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void RelativeDays_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("schedule-rules.json");
        var section = doc["relativeDays"]!.AsObject();
        var today = DateOnly.Parse(section["today"]!.ToString());
        var cases = section["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string input = c["input"]!.ToString();
            string? expectDate = c["expectDate"]?.ToString();

            var actual = SectionScheduleSource.ReadRelativeDay(input, today);
            if (expectDate is null)
            {
                Assert.Null(actual);
            }
            else
            {
                Assert.NotNull(actual);
                Assert.Equal(expectDate, actual.Value.ToString("yyyy-MM-dd"));
            }
        }
    }

    [Fact]
    public void SlashOrdering_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("schedule-rules.json");
        var section = doc["slashOrdering"]!.AsObject();
        var cases = section["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            var input = c["input"]!.AsArray().Select(x => x!.ToString()).ToList();
            if (c["expectDates"] is JsonArray expectDates)
            {
                var expected = expectDates.Select(x => x!.ToString()).ToList();
                var outcome = SectionScheduleSource.Read(input, "test", "test");
                Assert.IsType<ScheduleOutcome.Dates>(outcome);
                var datesOutcome = (ScheduleOutcome.Dates)outcome;
                Assert.Equal(expected, datesOutcome.Reading.DatesText);
            }
            else if (c["expectQuestionAbout"] is JsonNode questionAbout)
            {
                string expectAbout = questionAbout.ToString();
                var outcome = SectionScheduleSource.Read(input, "test", "test");
                Assert.IsType<ScheduleOutcome.Question>(outcome);
                var questionOutcome = (ScheduleOutcome.Question)outcome;
                Assert.Equal(expectAbout, questionOutcome.OrderingQuestion.Written);
            }
        }
    }

    [Fact]
    public void GoogleSheetLinks_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("schedule-rules.json");
        var cases = doc["googleSheetLinks"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string input = c["input"]!.ToString();
            if (c["expectCSVURL"] is JsonNode expectCSVURL)
            {
                var url = SectionScheduleSource.CsvUrlForGoogleSheetLink(input);
                Assert.Equal(expectCSVURL.ToString(), url.ToString());
            }
            else if (c["expectProblem"] is JsonNode expectProblem)
            {
                string problemName = expectProblem.ToString();
                var ex = Assert.Throws<AssistRefusal>(() => SectionScheduleSource.CsvUrlForGoogleSheetLink(input));
                if (problemName == "aPublishedSheetLink")
                {
                    Assert.Contains("published to the web", ex.Message);
                }
                else if (problemName == "notAGoogleSheetLink")
                {
                    Assert.Contains("is not a Google Sheet link", ex.Message);
                }
            }
        }
    }

    [Fact]
    public void TabIdentifier_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("schedule-rules.json");
        var cases = doc["tabIdentifier"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string input = c["input"]!.ToString();
            string? expectTab = c["expectTab"]?.ToString();

            string? actualTab = SectionScheduleSource.TabIdentifier(input);
            Assert.Equal(expectTab, actualTab);
        }
    }
}
