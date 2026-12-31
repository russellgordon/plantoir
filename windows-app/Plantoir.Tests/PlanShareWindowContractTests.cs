using System.Reflection;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #824: what a teacher sees of a share of unit plans, against
/// <c>shared-rules.json</c> → <c>unitPlanning.share</c>: its words, its two
/// tables, its questions and its notices.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PlanShareWindowContractTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _course = Directory.CreateTempSubdirectory("plantoir-824-window").FullName;

    private static JsonNode Share => ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!;

    // MARK: - Functions

    public void Dispose() => Directory.Delete(_course, recursive: true);

    private static T Named<T>(string name) where T : struct, Enum => Enum.Parse<T>(char.ToUpperInvariant(name[0]) + name[1..]);

    private static string? TextOrNull(JsonNode? node) => node?.GetValue<string>();

    /// <summary>The contract writes the Mac's word for the machine; here it is "this computer".</summary>
    private static string OnWindows(string words) => words.Replace("this Mac", "this computer");

    private void WriteMarker(int year, string json)
    {
        string path = PlanSharing.MarkerPath(_course, year);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    private static PlanShareDocument Document(string place, string? answerKey = null, string start = "shared") =>
        PlanShareDocument.From(new JsonObject
        {
            ["place"] = place, ["name"] = place.Split('/')[^1], ["unit"] = "unit-1", ["unitOrder"] = 1, ["folder"] = "pdfs", ["kind"] = "PDF",
            ["answerKey"] = answerKey, ["movable"] = true, ["start"] = start,
        }.ToJsonString())!;

    private static PlanShareTables Tables(IEnumerable<PlanShareDocument> documents, bool isProtected = false)
    {
        PlanShareLists? lists = PlanShareLists.Read($"{PlanShareLists.BeginMarker} 2026 protected:{(isProtected ? "yes" : "no")} tick:no ownFiles:7", null);
        foreach (PlanShareDocument document in documents)
        {
            lists = PlanShareLists.Read(PlanShareLists.DocumentMarker + " " + new JsonObject
            {
                ["place"] = document.Place, ["name"] = document.Name, ["unit"] = document.Unit, ["unitOrder"] = document.UnitOrder,
                ["folder"] = document.Folder, ["kind"] = document.Kind, ["answerKey"] = document.AnswerKey, ["movable"] = document.Movable,
                ["start"] = PlanShareDocument.NameOf(document.Start),
            }.ToJsonString(), lists);
        }
        lists = PlanShareLists.Read(PlanShareLists.EndMarker, lists);
        Assert.True(lists!.IsComplete);
        return new PlanShareTables(lists);
    }

    // MARK: - The words

    [Fact]
    public void EveryWordIsTheContracts()
    {
        JsonObject words = Share["words"]!.AsObject();
        foreach (var (key, value) in words)
        {
            if (value is not JsonValue || value.GetValueKind() != System.Text.Json.JsonValueKind.String || key == "rule") continue;
            FieldInfo? field = typeof(PlanSharingWording).GetField(char.ToUpperInvariant(key[0]) + key[1..]);
            Assert.True(field is not null, "no word here for " + key);
            string expected = OnWindows(value.GetValue<string>()).Replace("{machine}", "this computer");
            Assert.True(expected == (string)field!.GetRawConstantValue()!, key);
        }
        Assert.Equal(Share["refusals"]!["oldCopyStillThere"]!.ToString(), PlanSharingWording.OldCopyStillThere);
        Assert.Equal(Share["openShareLists"]!["sheetTitle"]!.ToString(), PlanSharingWording.ListsSheetTitle);
        Assert.Equal(Share["openShareLists"]!["byName"]!.ToString(), PlanSharingWording.ListsByName);
        Assert.Equal(Share["openShareLists"]!["shareButton"]!.ToString(), PlanSharingWording.ListsShareButton);
        Assert.Equal(Share["openShareLists"]!["continueButton"]!.ToString(), PlanSharingWording.ListsContinueButton);
        Assert.Equal(Share["refusals"]!["notProtectedYet"]!.ToString(), PlanSharingWording.NotProtectedYet);
        // The run prints a paragraph a line, so the text is known by its first (ruling 274.4).
        Assert.Equal(Share["words"]!["addressNotChecked"]!.ToString().Split("\n\n")[0], PlanSharingWording.AddressNotCheckedReason);
    }

    /// <summary><c>oneSheet.failed</c>: a refusal Plantoir has words for is the why. The other keys have no why here.</summary>
    [Fact]
    public void ARefusalIsExplainedInTheContractsWords()
    {
        JsonObject refusals = Share["refusals"]!.AsObject();
        string Said(string key) => refusals[key]!.ToString();
        string prefix = PlanShareReport.RefusedPrefix + " SNC2D ";
        foreach (string key in new[] { "tooLarge", "noPassword", "listNotShareable", "stillSharing" })
            Assert.Equal(Said(key), PlanShareReport.WhyItWasRefused(prefix + key));
        Assert.Equal(Said("checkFound").Replace("{n}", "3"), PlanShareReport.WhyItWasRefused(prefix + "checkFound 3"));
        Assert.Equal(Share["refusalsOfOne"]!["checkFound"]!.ToString(), PlanShareReport.WhyItWasRefused(prefix + "checkFound 1"));
        // deploy.ps1 says this one itself, with no machine line.
        Assert.Equal(Said("stillSharing"), PlanShareReport.WhyItWasRefused("   " + Said("stillSharing")));
        foreach (string key in new[] { "cloudflareSaidNo", "notConfirmed", "notProtectedYet", "notAnsweringYet", "stillOpenWithoutPassword" })
            Assert.Null(PlanShareReport.WhyItWasRefused(prefix + key));
    }

    // MARK: - One dialog from the press to the end (oneSheet)

    private static string Word(string key) => Share["words"]![key]!.ToString();

    [Fact]
    public void TheTitleIsTheContractsForWhatWasPressed()
    {
        var titled = new HashSet<PlanShareChoice>();
        foreach (JsonNode? row in Share["oneSheet"]!["titles"]!.AsArray())
        {
            foreach (JsonNode? name in row!["choices"]!.AsArray())
            {
                PlanShareChoice choice = Named<PlanShareChoice>(name!.ToString());
                Assert.Equal(Word(row["title"]!.ToString()).Replace("{year}", "2026-27"), PlanSharing.SheetTitle(choice, 2026));
                titled.Add(choice);
            }
        }
        Assert.Equal(Enum.GetValues<PlanShareChoice>().Length, titled.Count);
    }

    [Fact]
    public void AShareThatFailsSaysWhatDidNotHappenInTheContractsWords()
    {
        JsonArray rows = Share["oneSheet"]!["failed"]!["says"]!.AsArray();
        Assert.True(rows.Count >= 4, $"only {rows.Count} rows");
        foreach (JsonNode? row in rows)
        {
            foreach (JsonNode? name in row!["choices"]!.AsArray())
                Assert.True(Word(row["words"]!.ToString()) == PlanSharing.WhatDidNotHappen(
                    Named<PlanShareChoice>(name!.ToString()), row["alreadyShared"]!.GetValue<bool>()), row.ToJsonString());
        }
    }

    /// <summary><c>oneSheet.failed.noKnownCause</c> (ruling 269.5): which words, and in which order.</summary>
    [Fact]
    public void AFailureWithNoKnownCauseSaysWhatToDoInTheContractsWords() =>
        Assert.Equal(Share["oneSheet"]!["failed"]!["noKnownCause"]!["words"]!.AsArray().Select(key => Word(key!.ToString())), PlanSharingWording.NoKnownCause);

    /// <summary><c>oneSheet.filesButton</c>, for every choice of <c>warningCases</c>: Share only when pressing it starts the share.</summary>
    [Fact]
    public void TheFilesButtonSaysContinueWhenThePasswordQuestionFollows()
    {
        foreach (JsonNode? row in Share["warningCases"]!["cases"]!.AsArray())
        {
            bool follows = PlanSharing.Warns(row!["marker"]?.GetValue<bool>(), Named<PlanShareChoice>(row["choice"]!.ToString()));
            string expected = Share["openShareLists"]![row["warn"]!.GetValue<bool>() ? "continueButton" : "shareButton"]!.ToString();
            Assert.True(expected == PlanSharing.FilesButton(follows), row.ToJsonString());
        }
    }

    /// <summary><c>oneSheet.working</c>: a share checks the plans until it says what it is doing; a Stop Sharing says nothing of plans.</summary>
    [Fact]
    public void AShareSaysThatItChecksThePlansUntilItSends()
    {
        Assert.Equal(new[] { Word("checkingThePlans") }, PlanSharing.StatusLines(Array.Empty<PlanShareStep>(), isPuttingBack: false, checksFirst: true));
        Assert.Equal(new[] { Word("sendingThePlans") }, PlanSharing.StatusLines(new[] { PlanShareStep.Sending }, isPuttingBack: false, checksFirst: true));
        Assert.Equal(new[] { Word("puttingBack") }, PlanSharing.StatusLines(Array.Empty<PlanShareStep>(), isPuttingBack: true, checksFirst: true));
        Assert.Empty(PlanSharing.StatusLines(Array.Empty<PlanShareStep>(), isPuttingBack: false));
    }

    /// <summary><c>oneSheet.failed</c>: Try Again keeps where each file was moved, for a file still listed.</summary>
    [Fact]
    public void TryAgainKeepsWhereEachFileWasMoved()
    {
        PlanShareTables earlier = Tables(new[] { Document("u/pdfs/A.pdf"), Document("u/pdfs/B.pdf"), Document("u/pdfs/Gone.pdf") });
        Assert.NotNull(earlier.Move(new[] { "u/pdfs/A.pdf", "u/pdfs/Gone.pdf" }, PlanShareTable.NotShared));
        PlanShareLists listedAgain = Tables(new[] { Document("u/pdfs/A.pdf"), Document("u/pdfs/B.pdf"), Document("u/pdfs/New.pdf") }).Lists;
        var again = new PlanShareTables(listedAgain, earlier);
        Assert.Equal(new[] { "A.pdf" }, again.Showing(PlanShareTable.NotShared).Select(document => document.Name));
        Assert.Equal(new[] { "B.pdf", "New.pdf" }, again.Showing(PlanShareTable.Shared).Select(document => document.Name));
        Assert.Equal(3, new PlanShareTables(listedAgain, null).SharedCount);
    }

    [Theory]
    [InlineData("Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there.", true)]
    [InlineData("urllib.error.URLError: <urlopen error [Errno 11001] getaddrinfo failed>", true)]
    [InlineData("curl: (6) Could not resolve host: api.cloudflare.com", true)]
    [InlineData("Plantoir could not reach Netlify to check the saved token, so this section was not deployed there.", false)]
    [InlineData(" Cloudflare said: Cloudflare API error 400: no", false)]
    public void OnlyAComputerThatCouldNotReachCloudflareIsSaidNotTo(string output, bool couldNot) =>
        Assert.Equal(couldNot, PlanShareReport.SaysCloudflareWasOutOfReach(output));

    // MARK: - The words of the tables

    [Fact]
    public void EveryWordOfTheTablesIsTheContracts()
    {
        foreach (var (key, value) in Share["wordsForTheTables"]!.AsObject())
        {
            if (key == "rule" || value is not JsonValue || value.GetValueKind() != System.Text.Json.JsonValueKind.String) continue;
            FieldInfo? field = typeof(PlanShareTableWording).GetField(char.ToUpperInvariant(key[0]) + key[1..]);
            Assert.True(field is not null, "no word here for " + key);
            Assert.True(value.ToString() == (string)field!.GetRawConstantValue()!, key);
        }
    }

    [Fact]
    public void AYearIsWrittenAsTheAddressWritesIt()
    {
        foreach (JsonNode? row in Share["schoolYear"]!["cases"]!.AsArray())
            Assert.Equal(row!["label"]!.ToString(), PlanSharing.YearLabel(row["year"]!.GetValue<int>()));
    }

    // MARK: - The tables

    [Fact]
    public void TheLauncherAsksWhatOnlyTheTablesAnswer()
    {
        JsonNode lists = Share["openShareLists"]!;
        Assert.Equal(lists["markers"]!["begin"]!.ToString(), PlanShareLists.BeginMarker);
        Assert.Equal(lists["markers"]!["document"]!.ToString(), PlanShareLists.DocumentMarker);
        Assert.Equal(lists["markers"]!["end"]!.ToString(), PlanShareLists.EndMarker);
        // The contract's hold the answers typed at a terminal as well.
        Assert.Equal(lists["question"]!.ToString(), PlanShareLists.Question + " [y/N]: ");
        Assert.Equal(lists["questionProtected"]!.ToString(), PlanShareLists.QuestionProtected + " [y/N]: ");
        // Known by its name: a share has the tables for it, a deploy has nothing.
        var asked = new ScriptQuestion(ScriptQuestion.UnitPlanLists, new Dictionary<string, string>());
        Assert.True(asked.HasADialogInAShare);
        Assert.False(asked.HasADialogInATask);
        PlanShareTables tables = Tables(new[] { Document("u/pdfs/A.pdf") }, isProtected: true);
        Assert.Equal((2026, true, 7), (tables.Lists.Year, tables.Lists.IsProtected, tables.Lists.OwnFiles));
    }

    [Fact]
    public void AFilterShowsWhatTheContractSays()
    {
        JsonNode rules = Share["filterCases"]!;
        List<PlanShareDocument> documents = rules["documents"]!.AsArray().Select(row => new PlanShareDocument(
            row!["place"]!.ToString(), row["name"]!.ToString(), row["unit"]!.ToString(), 1, "", row["kind"]!.ToString(),
            TextOrNull(row["answerKey"]), true, PlanShareTable.Shared)).ToList();
        foreach (JsonNode? row in rules["cases"]!.AsArray())
        {
            IEnumerable<string> shown = documents
                .Where(document => PlanShareTables.Matches(document, row!["query"]!.ToString(), TextOrNull(row["unit"]), row["keysOnly"]!.GetValue<bool>()))
                .Select(document => document.Name);
            Assert.Equal(row!["matches"]!.AsArray().Select(name => name!.ToString()), shown);
        }
    }

    [Fact]
    public void TheHeadersAndTheSentenceCountAsTheContractSays()
    {
        JsonNode counts = Share["countCases"]!;
        foreach (JsonNode? row in counts["cases"]!.AsArray())
            Assert.Equal(row!["header"]!.ToString(), PlanShareTables.Header(
                Named<PlanShareTable>(row["table"]!.ToString()), row["shown"]!.GetValue<int>(), row["total"]!.GetValue<int>()));
        foreach (JsonNode? row in counts["shareCountsCases"]!.AsArray())
            Assert.Equal(row!["sentence"]!.ToString(), PlanShareTables.ShareCounts(row["shared"]!.GetValue<int>(), row["heldBack"]!.GetValue<int>()));
    }

    [Fact]
    public void AMoveActsOnlyOnTheRowsThatShow()
    {
        PlanShareTables tables = Tables(new[] { Document("u/pdfs/Quiz 10.pdf"), Document("u/pdfs/Quiz 2.pdf"), Document("u/pdfs/Key.pdf", "hint", "notShared") });
        Assert.Equal(new[] { "Quiz 2.pdf", "Quiz 10.pdf" }, tables.Showing(PlanShareTable.Shared).Select(document => document.Name));
        tables.Query = "10";
        Assert.Equal("1 moved to Not shared.", tables.Move(new[] { "u/pdfs/Quiz 10.pdf", "u/pdfs/Quiz 2.pdf" }, PlanShareTable.NotShared));
        Assert.Null(tables.Move(new[] { "u/pdfs/Quiz 2.pdf" }, PlanShareTable.NotShared));
        tables.Query = "";
        Assert.Equal((1, 2, 0), (tables.SharedCount, tables.HeldBackCount, tables.AnswerKeysInShared));
        Assert.Equal("1 moved to Shared.", tables.Move(new[] { "u/pdfs/Key.pdf" }, PlanShareTable.Shared));
        Assert.Equal(1, tables.AnswerKeysInShared);
        PlanShareDocument key = tables.Lists.Documents[2];
        Assert.True(tables.Warns(key));
        Assert.Equal(PlanShareTableWording.NoteOpenKey, tables.Note(key));
    }

    [Fact]
    public void AChoiceIsRememberedInTheYearsMarker()
    {
        foreach (JsonNode? row in Share["rememberedChoices"]!["cases"]!.AsArray())
        {
            JsonObject? before = row!["before"] as JsonObject;
            WriteMarker(2026, before is null ? "{\"kept\": 5}" : "{\"kept\": 5, \"documents\": " + before.ToJsonString() + "}");
            PlanShareTables tables = Tables(row["listed"]!.AsArray().Select(place => Document(
                place!.ToString(), start: before?[place.ToString()]?.ToString() ?? "shared")));
            foreach (var (place, where) in row["moved"]!.AsObject())
                Assert.NotNull(tables.Move(new[] { place }, Named<PlanShareTable>(where!.ToString())));

            Assert.True(PlanSharing.WriteChoices(_course, tables), row["name"]!.ToString());
            JsonObject after = JsonNode.Parse(File.ReadAllText(PlanSharing.MarkerPath(_course, 2026)))!.AsObject();
            Assert.Equal(5, after["kept"]!.GetValue<int>());
            Assert.True(JsonNode.DeepEquals(row["after"], after["documents"]), row["name"] + ": " + after["documents"]!.ToJsonString());
        }
    }

    /// <summary>
    /// <c>changePasswordCases</c>: whether the bar says that a new password waits
    /// (<c>lineAfter</c>), from the marker each event leaves. Whether the question
    /// comes (<c>dialog</c>) is PlanShareRunnerTests', through the real runner.
    /// </summary>
    [Fact]
    public void ANewPasswordWaitsInTheMarkerWhenTheContractSays()
    {
        JsonArray cases = Share["changePasswordCases"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"only {cases.Count} cases");
        foreach (JsonNode? row in cases)
        {
            string name = row!["name"]!.ToString();
            bool hasAddress = row["markerHasAddress"]!.GetValue<bool>();
            // What share_plan.py leaves; a marker of remembered choices alone has no address.
            JsonObject marker = hasAddress
                ? new JsonObject { ["address"] = "https://x.pages.dev/", ["state"] = "shared" }
                : new JsonObject { ["documents"] = new JsonObject() };
            foreach (var (key, value) in row["before"] as JsonObject ?? new JsonObject()) marker[key] = value?.DeepClone();
            switch (row["event"]!.ToString())
            {
                case "passwordSaved": if (hasAddress) marker["newPasswordWaiting"] = true; break;
                case "shareProved": marker.Remove("newPasswordWaiting"); break;
                case "shareFailed": marker["state"] = "sending"; break;
                case "relaunch" or "shareDeclined": break;
                case var other: Assert.Fail("an event this test does not know: " + other); break;
            }
            WriteMarker(2026, marker.ToJsonString());

            IReadOnlyList<PlanShareMarker> read = PlanSharing.Markers(_course);
            Assert.True(read.Count == (hasAddress ? 1 : 0), $"{name}: {read.Count} years shared");
            Assert.True(row["lineAfter"]!.GetValue<bool>() == read.Any(year => year.NewPasswordWaiting), name);
        }
    }

    [Fact]
    public void AMarkerThatCannotBeReadIsNotWrittenOver()
    {
        WriteMarker(2026, "{ half of a mark");
        Assert.False(PlanSharing.WriteChoices(_course, Tables(new[] { Document("u/pdfs/A.pdf") })));
        Assert.Equal("{ half of a mark", File.ReadAllText(PlanSharing.MarkerPath(_course, 2026)));
    }

    // MARK: - The questions

    [Fact]
    public void ThePublicAddressIsWarnedOfWhenTheContractSays()
    {
        foreach (JsonNode? row in Share["warningCases"]!["cases"]!.AsArray())
            Assert.True(row!["warn"]!.GetValue<bool>() == PlanSharing.Warns(row["marker"]?.GetValue<bool>(), Named<PlanShareChoice>(row["choice"]!.ToString())),
                        row.ToJsonString());
        JsonObject words = Share["words"]!.AsObject();
        foreach (JsonNode? row in Share["warningSheet"]!["cases"]!.AsArray())
        {
            FactsQuestion question = PlanSharing.WarningQuestion(
                row!["shared"]!.GetValue<int>(), row["heldBack"]!.GetValue<int>(), row["keysInShared"]!.GetValue<int>());
            Assert.Equal(row["rows"]!.AsArray().Select(key => words[key!.ToString()]!.ToString()), question.Rows.Select(fact => fact.Label));
            Assert.Equal(row["documentsRow"]!.ToString(), question.Rows[1].Value);
            if (row["answerKeysRow"] is { } keys) Assert.Equal(keys.ToString(), question.Rows[2].Value);
        }
    }

    [Fact]
    public void AnEarlierYearIsNamedOnlyWhileOneIsShared()
    {
        Assert.Equal(2, PlanSharing.NewPasswordQuestion(earlierYearShared: false).Rows.Count);
        Assert.Equal(PlanSharingWording.EarlierYearsLabel, PlanSharing.NewPasswordQuestion(earlierYearShared: true).Rows[2].Label);
    }

    [Fact]
    public void APasswordIsCheckedAsItIsTyped()
    {
        JsonNode rules = Share["credential"]!["passwordCheck"]!;
        foreach (JsonNode? row in rules["cases"]!.AsArray())
        {
            string typed = row!["typed"]!.GetValue<string>();
            PlanPasswordCheck.Problem? expected = TextOrNull(row["problem"]) is { } name ? Named<PlanPasswordCheck.Problem>(name) : null;
            Assert.True(expected == PlanPasswordCheck.ProblemIn(typed), row.ToJsonString());
            Assert.True(row["canContinue"]!.GetValue<bool>() == PlanPasswordCheck.CanBeUsed(typed), row.ToJsonString());
        }
        foreach (var (name, paragraphs) in rules["words"]!.AsObject())
            Assert.Equal(paragraphs!.AsArray().Select(words => words!.ToString()), PlanPasswordCheck.Words(Named<PlanPasswordCheck.Problem>(name)));
    }

    /// <summary>#1019: every word of the two steps that ask before the plans are sent is the contract's, and none is left out.</summary>
    [Theory]
    [InlineData("usernameAndPassword", typeof(PlanUsernameAndPassword))]
    [InlineData("lastNameStep", typeof(PlanLastNameStep))]
    public void AStepThatAsksSaysTheContractsWords(string step, Type said)
    {
        var words = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, sentence) in Share[step]!["words"]!.AsObject()) words[name] = sentence!.ToString();
        var ours = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (FieldInfo field in said.GetFields(BindingFlags.Public | BindingFlags.Static))
            ours[char.ToLowerInvariant(field.Name[0]) + field.Name[1..]] = (string)field.GetRawConstantValue()!;
        Assert.Equal(words, ours);
    }

    [Theory]
    [InlineData("planner", true)]
    [InlineData("A.b_c-9", true)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", true)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    [InlineData("", false)]
    [InlineData("two words", false)]
    [InlineData("planner\n", true)]     // the ends are dropped before it is judged and sent
    [InlineData(" planner ", true)]
    [InlineData("élan", false)]
    public void AUsernameFitsTheContractsPattern(string typed, bool canBeUsed)
    {
        Assert.Equal("^[A-Za-z0-9._-]{1,32}$", Share["credential"]!["usernamePattern"]!.ToString());
        Assert.Equal(canBeUsed, PlanUsernameAndPassword.UsernameCanBeUsed(typed));
        Assert.Equal(canBeUsed, PlanUsernameAndPassword.CanContinue(typed, "exactly8"));
        Assert.False(PlanUsernameAndPassword.CanContinue(typed, "short12"));
    }

    // MARK: - The notices

    private static string MarkerShown(string bar) => bar switch
    {
        "stopping" => "{\"address\": \"https://x.pages.dev/\", \"state\": \"stopping\", \"stillOpen\": [\"https://x.pages.dev/\"]}",
        "stopNotChecked" => "{\"address\": \"https://x.pages.dev/\", \"state\": \"stopping\"}",
        "stillOpen" => "{\"address\": \"https://x.pages.dev/\", \"state\": \"sending\", \"asked\": \"protected\", \"stillOpen\": [\"https://a.x.pages.dev/\"]}",
        "unfinished" => "{\"address\": \"https://x.pages.dev/\", \"state\": \"sending\"}",
        "protected" => "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\", \"protected\": true}",
        _ => "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}",
    };

    [Fact]
    public void ACoursesRowIsMarkedForItsNewestYearStillOpen()
    {
        foreach (JsonNode? row in Share["courseRowMark"]!["cases"]!.AsArray())
        {
            foreach (int year in new[] { 2025, 2026 })
            {
                File.Delete(PlanSharing.MarkerPath(EnsureTheFolder(), year));
                if (row!["markers"]![year.ToString()] is { } bar) WriteMarker(year, MarkerShown(bar.ToString()));
            }
            var watcher = new PlanShareWatcher();
            watcher.Read(_course);
            string? expected = TextOrNull(row!["year"]) is { } label ? $"The {label} unit plans may still be open. See the Planning tab." : null;
            Assert.True(expected == watcher.CourseRowMark(_course), row.ToJsonString());
        }
    }

    private string EnsureTheFolder()
    {
        Directory.CreateDirectory(Path.Combine(_course, PlanSharing.MarkerFolderName));
        return _course;
    }

    [Fact]
    public void ARunThatEndsWithAnAddressOpenSaysTheNoticesWords()
    {
        // stillOpenSheet names the words; the test holds them to their keys.
        string rule = Share["stillOpenSheet"]!["rule"]!.ToString();
        Assert.Contains("words.keepsChecking after a Stop Sharing and words.stillOpenAdvice after a password", rule);

        WriteMarker(2026, MarkerShown("stopping"));
        PlanShareNotice stopped = PlanSharing.SheetNotice(_course, 2026)!;
        Assert.Equal(PlanSharingWording.StopUnconfirmedTitle, stopped.Title);
        Assert.Equal(new[] { PlanSharingWording.StopUnconfirmedMessage, PlanSharingWording.KeepsChecking }, stopped.Lines);
        Assert.Equal((PlanShareChoice.Stop, true), (stopped.TryAgain!.Value, stopped.IsCaution));

        WriteMarker(2026, MarkerShown("stillOpen"));
        PlanShareNotice open = PlanSharing.SheetNotice(_course, 2026)!;
        Assert.Equal(new[] { PlanSharingWording.StillOpenMessage, PlanSharingWording.StillOpenAdvice }, open.Lines);
        Assert.Equal(PlanShareChoice.ShareAgain, open.TryAgain);
        // An earlier year is never shared again.
        Assert.Null(PlanSharing.Notice(PlanSharing.Markers(_course)[0], isStoppingNow: false, isEarlierYear: true)!.TryAgain);

        WriteMarker(2026, MarkerShown("open"));
        Assert.Null(PlanSharing.SheetNotice(_course, 2026));
    }

    [Fact]
    public void WhatAnInterruptionLeavesIsWhatTheBarShows()
    {
        foreach (JsonNode? row in Share["interruptionCases"]!["cases"]!.AsArray())
        {
            JsonNode left = row!["marker"]!;
            var marker = new JsonObject
            {
                ["state"] = TextOrNull(left["state"]), ["protected"] = left["protected"]!.GetValue<bool>(),
                ["address"] = left["address"]!.GetValue<bool>() ? "https://x.pages.dev/" : null,
            };
            PlanSharePhase? before = row["then"]!.ToString() switch
            {
                "asBefore" => PlanSharePhase.Sending,
                "finished" => PlanSharePhase.Closing,
                _ => null,
            };
            Assert.True(Named<PlanShareBar>(row["bar"]!.ToString()) == PlanSharing.Bar(marker, before), row["name"]!.ToString());
        }
    }

    /// <summary>The parts of stopPutsBack the runner keeps: the record, its phases, the rounds and the three outcomes.</summary>
    [Fact]
    public void TheRecordTheRoundsAndTheOutcomesAreTheContracts()
    {
        JsonNode putsBack = Share["stopPutsBack"]!;
        Assert.Equal(PlanShareLaterTries.EveryMinutes, putsBack["laterTries"]!["everyMinutes"]!.GetValue<int>());
        Assert.Equal(putsBack["beforeFile"]!["path"]!.ToString().Replace("<CODE>", "SNC2D").Replace("<year>", "2026"),
                     PlanShareBefore.PathFor(Path.Combine("courses", "SNC2D"), 2026).Replace('\\', '/'));
        Assert.Equal(Enum.GetNames<PlanSharePhase>().OrderBy(name => name, StringComparer.Ordinal),
                     putsBack["beforeFile"]!["phases"]!.AsObject().Select(phase => char.ToUpperInvariant(phase.Key[0]) + phase.Key[1..])
                         .OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(new[] { "causeStillInUse", "marker", "notPutBack", "nothingToPutBack", "putBack" },
                     putsBack["outcomes"]!.AsObject().Select(outcome => outcome.Key).OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(new[] { PlanSharingWording.NotPutBackPassword, PlanSharingWording.NotPutBackAdvice, PlanSharingWording.NotPutBackKeepsTrying },
                     PlanSharing.NotPutBackNotice(askedForProtection: true, inTheSheet: true).Lines);
        Assert.Equal(new[] { PlanSharingWording.NotPutBackOpen, PlanSharingWording.NotPutBackKeepsTryingInTheTab },
                     PlanSharing.NotPutBackNotice(askedForProtection: false, inTheSheet: false).Lines);
        Assert.Equal(new[] { PlanSharingWording.NotPutBackOpen, PlanSharingWording.NotPutBackKeepsTrying },
                     PlanSharing.NotPutBackNotice(false, inTheSheet: true, PlanShareNotPutBackCause.TheLauncherCouldNotStart).Lines);
        Assert.Equal(PlanShareProgress.PutBackPrefix + " <CODE> <year> <outcome> [mayOpen:anyone|password] [cause:stillInUse]",
                     putsBack["outcomes"]!["marker"]!.ToString());
        // Ruling 209.24I: nothing of Cloudflare, and "tries again" said once.
        Assert.Equal(putsBack["windowsWording"]!["stillInUse"]!.ToString(), PlanSharing.NotPutBackStillInUse);
        Assert.Equal(new[] { PlanSharingWording.NotPutBackPassword, PlanSharing.NotPutBackStillInUse },
                     PlanSharing.NotPutBackNotice(true, inTheSheet: true, PlanShareNotPutBackCause.StillInUse).Lines);
    }

    // MARK: - The trail

    [Theory]
    [InlineData("PLANTOIR_PLAN_SHARED: AP+CALC 2026 https://x-abcd1234.pages.dev/ protected:yes failClosed:yes answerKeys:in units:3 oldCopies:0 documents:5 heldBack:2",
        "unit plans shared", "AP CALC · unit plans for 2026-27 shared to Cloudflare Pages, 3 units, with a password, the plans close if flooded, 5 document(s) shared and 2 held back")]
    [InlineData("PLANTOIR_PLAN_REFUSED: SNC2D notConfirmed", "unit plan share refused",
        "SNC2D · unit plans not shared: the teacher chose not to share them after reading the lists of files")]
    [InlineData("PLANTOIR_PLAN_STOPPED: SNC2D 2026 https://x-abcd1234.pages.dev/ unconfirmed", "unit plan sharing stopped",
        "SNC2D · stopped sharing the 2026-27 unit plans (not confirmed, so the address may still work)")]
    [InlineData("PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting", "unit plan password changed",
        "SNC2D · new password saved for the 2026-27 unit plans, not in use until they are shared again")]
    public void AMachineLineIsReadIntoTheTrail(string line, string trailEvent, string words)
    {
        var (found, said) = PlanShareReport.From(line)!.Value;
        Assert.Equal(words, said);
        Assert.DoesNotContain("abcd1234", said);
        string trail = Path.Combine(_course, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try { ActivityTrail.Note(found, said); }
        finally { ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath); }
        // A trail line is the time and the words: the event names the kind of line and is never written in it.
        Assert.Contains(File.ReadAllLines(trail), written => written.EndsWith(" · " + words, StringComparison.Ordinal));
        Assert.Equal(trailEvent, ActivityTrail.KeyFor(found));
        Assert.Contains(ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray(),
                        row => row!["event"]!.ToString() == trailEvent);
    }

    [Theory]
    [InlineData("PLANTOIR_PLAN_STOPPED: ../x 2026 none deleted")]
    [InlineData("PLANTOIR_PLAN_STOPPED: SNC2D 2026 none vanished")]
    [InlineData("PLANTOIR_PLAN_REFUSED: SNC2D somethingNew")]
    [InlineData("Sharing SNC2D's unit plans")]
    public void AnotherLineLeavesNothingOnTheTrail(string line) => Assert.Null(PlanShareReport.From(line));

    /// <summary>
    /// Ruling 257.5: Windows' keys for the two moves, the arrow pointing the way
    /// the file goes, shown in the right-click menu and when the pointer rests
    /// on each arrow button, greyed or not. The buttons answer to them, and
    /// nothing else catches a key.
    /// </summary>
    [Fact]
    public void EachMoveShowsItsKeyAndItsButtonAnswersToIt()
    {
        Assert.Equal("Move the selected documents to Not shared (Ctrl+Shift+Right)", PlanShareTableWording.MoveToNotSharedTip);
        Assert.Equal("Move the selected documents to Shared (Ctrl+Shift+Left)", PlanShareTableWording.MoveToSharedTip);

        string tables = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PlanShareTablesView.cs")).Replace("\r\n", "\n");
        Assert.Contains("KeyToNotShared = VirtualKey.Right;", tables);
        Assert.Contains("KeyToShared = VirtualKey.Left;", tables);
        Assert.Contains("GiveItsKey(_shared.MoveAway, KeyToNotShared, ModifiersToNotShared, sideBySide);", tables);
        Assert.Contains("GiveItsKey(_notShared.MoveAway, KeyToShared, ModifiersToShared, sideBySide);", tables);
        Assert.Contains("new[] { _shared.Rows, _notShared.Rows, area }", tables);
        Assert.Contains("WithItsTip(_shared.MoveAway, PlanShareTableWording.MoveToNotSharedTip)", tables);
        Assert.Contains("WithItsTip(_notShared.MoveAway, PlanShareTableWording.MoveToSharedTip)", tables);
        Assert.Contains("KeyboardAcceleratorTextOverride = key", tables);
        Assert.DoesNotContain("KeyDown +=", tables);
    }

    /// <summary>The lists' right-click menu leaves out a move that cannot be made, and never dims it (<c>subjectMenus.rule</c>, #1014).</summary>
    [Fact]
    public void ARowThatCannotBeMovedHasNoRightClickMenu()
    {
        string tables = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PlanShareTablesView.cs")).Replace("\r\n", "\n");
        int asked = tables.IndexOf("        if (document.Movable)\n        {\n", StringComparison.Ordinal);
        Assert.True(asked > 0);
        int menu = tables.IndexOf("row.ContextFlyout = ", StringComparison.Ordinal);
        Assert.InRange(menu, asked, tables.IndexOf("\n        }\n", asked, StringComparison.Ordinal));
        Assert.DoesNotContain("IsEnabled = document.Movable", tables);
    }
}
