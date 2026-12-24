using System.Net.Sockets;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1087: <c>unitPlanning.share.lookAgain</c> and <c>watchedAddresses</c>,
/// every answer a stand-in's and the clock the test's own. Nothing here asks a
/// website, waits, or reads a token.
/// </summary>
public sealed class PlanAddressLookTests : IDisposable
{
    // MARK: - Types

    /// <summary>Answers in the web's place, the last answer of each repeated.</summary>
    private sealed class StandIn : IPlanAddressAsking
    {
        // MARK: - Stored properties

        private readonly Dictionary<string, string[]> _answers;
        private readonly Action<int> _afterTurn;
        private double _clock;
        private int _turn;
        private bool _cloudflareAnswers;

        public int Visits { get; private set; }

        // MARK: - Initializer

        /// <param name="answers">By address; "" is any copy's.</param>
        public StandIn(Dictionary<string, string[]> answers, Action<int>? afterTurn = null)
        {
            _answers = answers;
            _afterTurn = afterTurn ?? (_ => { });
        }

        // MARK: - Functions

        public static PlanAddressAnswer Answer(string word) => int.TryParse(word, out int status)
            ? new PlanAddressAnswer(status) : new PlanAddressAnswer(null, NameNotFound: word.StartsWith("nameNotFound", StringComparison.Ordinal));

        public Task<PlanAddressAnswer> Visit(string address, CancellationToken closed)
        {
            Visits++;
            string[] answers = _answers.TryGetValue(address, out string[]? its) ? its : _answers[""];
            string word = answers[Math.Min(_turn, answers.Length - 1)];
            _cloudflareAnswers = word != "nameNotFoundOffline";
            return Task.FromResult(Answer(word));
        }

        public Task<bool> CloudflareAnswers(string projectName, CancellationToken closed) => Task.FromResult(_cloudflareAnswers);

        public double Seconds() => _clock;

        public Task Pause(double seconds, CancellationToken closed)
        {
            _clock += seconds;
            _turn++;
            _afterTurn(_turn);
            return Task.CompletedTask;
        }
    }

    // MARK: - Stored properties

    private const string Main = "https://x.pages.dev/";
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-824-look").FullName;
    private readonly string _marker;

    // MARK: - Computed properties

    private static JsonNode Share => ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!;
    private string Trail => Path.Combine(_folder, "activity.txt");

    // MARK: - Initializer

    public PlanAddressLookTests()
    {
        _marker = PlanSharing.MarkerPath(_folder, 2026);
        Directory.CreateDirectory(Path.GetDirectoryName(_marker)!);
        ActivityTrail.SetCustomLogPathForTesting(Trail);
    }

    // MARK: - Functions

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        Directory.Delete(_folder, recursive: true);
    }

    private static string[] Words(JsonNode? node) => node?.AsArray().Select(word => word!.ToString()).ToArray() ?? new[] { "200" };

    [Fact]
    public void ALookIsAsLongAsTheContractSays()
    {
        Assert.Equal(Share["lookAgain"]!["turnSeconds"]!.GetValue<double>(), PlanAddressLook.TurnSeconds);
        Assert.Equal(Share["lookAgain"]!["everyMinutes"]!.GetValue<int>(), PlanShareLaterTries.EveryMinutes);
        Assert.Equal(Share["watchedAddresses"]!["inARow"]!.GetValue<int>(), PlanAddressLook.AgreeingAnswers);
        Assert.Equal(Share["watchedAddresses"]!["mainAddress"]!["watchedAtLeast"]!.GetValue<double>(), PlanAddressLook.MainWatchedSeconds);
    }

    [Fact]
    public void EveryAnswerMeansWhatTheContractSays()
    {
        foreach (JsonNode? row in Share["watchedAddresses"]!["cases"]!.AsArray())
        {
            string word = row!["answer"]!.ToString();
            foreach (var (column, isMain, isStopping) in new[]
                     {
                         ("mainWithAPassword", true, false), ("copyWithAPassword", false, false),
                         ("mainWhenStopping", true, true), ("copyWhenStopping", false, true),
                     })
            {
                PlanAddressMeaning meaning = PlanAddressLook.MeaningOf(StandIn.Answer(word), isMain, isStopping, cloudflareAnswers: word != "nameNotFoundOffline");
                Assert.True(string.Equals(row[column]!.ToString(), meaning.ToString(), StringComparison.OrdinalIgnoreCase), $"{word}, {column}: {meaning}");
            }
        }
        // "Any other answer carrying X-Plantoir-Share is open when stopping."
        Assert.Equal(PlanAddressMeaning.Open, PlanAddressLook.MeaningOf(new PlanAddressAnswer(503, CarriesTheShareHeader: true), true, true, false));
    }

    [Fact]
    public async Task EveryLookEndsAsTheContractSays()
    {
        JsonArray cases = Share["lookAgain"]!["cases"]!.AsArray();
        Assert.Equal(20, cases.Count);
        foreach (JsonNode? row in cases)
        {
            string name = row!["name"]!.ToString();
            string before = row["marker"]!.ToJsonString();
            File.WriteAllText(_marker, before);
            string? held = row["held"]?.ToString();
            string expected = before;
            bool isHeld = held == "before";
            var asking = new StandIn(new() { [Main] = Words(row["main"]), [""] = Words(row["copy"]) }, turn =>
            {
                if (turn != 1) return;
                if (held == "during") isHeld = true;
                if (row["recordChanges"] is null) return;
                expected = before + "\n";
                File.WriteAllText(_marker, expected);
            });
            await new PlanShareWatcher().LookAgain(_folder, "SNC2D", _folder, asking, CancellationToken.None, () => isHeld);

            if (row["looks"] is { } looks) Assert.True(looks.GetValue<int>() == asking.Visits, name);
            switch (row["after"]!.ToString())
            {
                case "removed":
                    Assert.False(File.Exists(_marker), name);
                    break;
                case "unchanged":
                    Assert.True(expected == File.ReadAllText(_marker), name);
                    break;
                default:
                    JsonObject wanted = JsonNode.Parse(before)!.AsObject();
                    foreach (string key in new[] { "stillOpen", "notSeenClosed", "provedProtected" }) wanted.Remove(key);
                    if (row["after"]!.ToString() == "protected")
                    {
                        wanted["state"] = "shared";
                        wanted["protected"] = true;
                    }
                    Assert.True(JsonNode.DeepEquals(wanted, JsonNode.Parse(File.ReadAllText(_marker))), name);
                    break;
            }
        }
    }

    [Fact]
    public async Task AStoppedYearSeenClosedIsOnTheTrailAndTakesTheRowsWarningAway()
    {
        File.WriteAllText(_marker, "{\"name\": \"x\", \"address\": \"" + Main + "\", \"state\": \"stopping\"}");
        var watcher = new PlanShareWatcher();
        int told = 0;
        watcher.Changed += () => told++;
        watcher.Read(_folder);
        Assert.Contains("2026-27", watcher.CourseRowMark(_folder));

        await watcher.LookAgain(_folder, "AP CALC", _folder, new StandIn(new() { [Main] = new[] { "530" } }), CancellationToken.None, () => false);
        Assert.Null(watcher.CourseRowMark(_folder));
        Assert.Equal(2, told);
        string trail = File.ReadAllText(Trail);
        Assert.Contains("AP CALC · stopped sharing the 2026-27 unit plans (already gone)", trail);
        Assert.DoesNotContain("pages.dev", trail);
    }

    [Fact]
    public async Task AYearStillToBePutBackIsNotLookedAt()
    {
        File.WriteAllText(_marker, "{\"name\": \"x\", \"address\": \"" + Main + "\", \"state\": \"stopping\"}");
        File.WriteAllText(PlanShareBefore.PathFor(_folder, 2026), "{\"phase\": \"sending\"}");
        var asking = new StandIn(new() { [Main] = new[] { "530" } });
        await new PlanShareWatcher().LookAgain(_folder, "SNC2D", _folder, asking, CancellationToken.None, () => false);
        Assert.Equal(0, asking.Visits);
        Assert.True(File.Exists(_marker));
    }

    [Fact]
    public void ANameThatCouldNotBeLookedUpIsNotANameThatIsGone()
    {
        var gone = new HttpRequestException("x", new SocketException((int)SocketError.HostNotFound));
        var offline = new HttpRequestException("x", new SocketException((int)SocketError.TryAgain));
        Assert.True(PlanAddressAskingOverHttps.SaysNoSuchName(gone));
        Assert.False(PlanAddressAskingOverHttps.SaysNoSuchName(offline));
    }
}
