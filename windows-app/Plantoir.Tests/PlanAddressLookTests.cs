using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1087: <c>unitPlanning.share.lookAgain</c> and <c>watchedAddresses</c>,
/// every answer a stand-in's and the clock the test's own, but for one that asks
/// a server of its own on 127.0.0.1. Nothing here asks a website or reads a token.
/// </summary>
[Collection(SharedActivityState.Name)]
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
        private PlanProjectAnswer _project = PlanProjectAnswer.Unknown;

        /// <summary>The date as the look begins; the clock moves it on.</summary>
        private readonly DateTimeOffset _beganAt;

        public int Visits { get; private set; }

        // MARK: - Initializer

        /// <param name="answers">By address; "" is any copy's.</param>
        public StandIn(Dictionary<string, string[]> answers, Action<int>? afterTurn = null, DateTimeOffset? beganAt = null)
        {
            _beganAt = beganAt ?? DateTimeOffset.UtcNow;
            _answers = answers;
            _afterTurn = afterTurn ?? (_ => { });
        }

        // MARK: - Functions

        public static PlanAddressAnswer Answer(string word) => int.TryParse(word, out int status)
            ? new PlanAddressAnswer(status)
            : new PlanAddressAnswer(null, NameNotFound: word.StartsWith("nameNotFound", StringComparison.Ordinal),
                                    HandshakeRefused: word.StartsWith("handshakeRefused", StringComparison.Ordinal));

        /// <summary>What Cloudflare's service answers beside one of the contract's words.</summary>
        public static PlanProjectAnswer ProjectBeside(string word) =>
            word.EndsWith("Offline", StringComparison.Ordinal) ? PlanProjectAnswer.Unknown
            : word.EndsWith("StillListed", StringComparison.Ordinal) ? PlanProjectAnswer.There
            : PlanProjectAnswer.Gone;

        public Task<PlanAddressAnswer> Visit(string address, CancellationToken closed)
        {
            Visits++;
            string[] answers = _answers.TryGetValue(address, out string[]? its) ? its : _answers[""];
            string word = answers[Math.Min(_turn, answers.Length - 1)];
            _project = ProjectBeside(word);
            return Task.FromResult(Answer(word));
        }

        public Task<PlanProjectAnswer> WhatCloudflareSays(string projectName, CancellationToken closed) =>
            Task.FromResult(projectName == "x" ? _project : PlanProjectAnswer.Unknown);

        public DateTimeOffset Now() => _beganAt.AddSeconds(_clock);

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
        Assert.Equal(Share["watchedAddresses"]!["aNewProject"]!["settledAt"]!.GetValue<double>(), PlanAddressLook.NewProjectSettledSeconds);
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
                PlanAddressMeaning meaning = PlanAddressLook.MeaningOf(StandIn.Answer(word), isMain, isStopping, StandIn.ProjectBeside(word),
                                                                         projectHasSettled: !word.EndsWith("TooYoung", StringComparison.Ordinal));
                Assert.True(string.Equals(row[column]!.ToString(), meaning.ToString(), StringComparison.OrdinalIgnoreCase), $"{word}, {column}: {meaning}");
            }
        }
        // "Any other answer carrying X-Plantoir-Share is open when stopping."
        Assert.Equal(PlanAddressMeaning.Open, PlanAddressLook.MeaningOf(new PlanAddressAnswer(503, CarriesTheShareHeader: true), true, true, PlanProjectAnswer.Unknown, false));
    }

    [Fact]
    public async Task EveryLookEndsAsTheContractSays()
    {
        JsonArray cases = Share["lookAgain"]!["cases"]!.AsArray();
        Assert.Equal(26, cases.Count);
        DateTimeOffset looksAt = PlanAddressLook.Moment(Share["lookAgain"]!["looksAt"]!.ToString())!.Value;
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
            }, looksAt);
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

    // MARK: - A refused secure handshake

    /// <summary>A project still listed, or an answer that says nothing definite, is not a project that is gone.</summary>
    [Fact]
    public void OnlyA404SaysTheProjectIsGone()
    {
        Assert.Equal(PlanProjectAnswer.Gone, PlanAddressAskingOverHttps.ProjectAnswer(404));
        Assert.Equal(PlanProjectAnswer.There, PlanAddressAskingOverHttps.ProjectAnswer(200));
        foreach (int status in new[] { 301, 400, 401, 403, 429, 500, 502 })
            Assert.True(PlanProjectAnswer.Unknown == PlanAddressAskingOverHttps.ProjectAnswer(status), status.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void AnAgeThatIsNotKnownIsNeverOldEnough()
    {
        DateTimeOffset made = PlanAddressLook.Moment("2026-12-01T12:00:00Z")!.Value;
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), made);
        foreach (string? unread in new[] { null, "", "last week", "2026-12-01", "2026-12-01T12:00:00", "2026-12-01T12:00:00-05:00" })
            Assert.True(PlanAddressLook.Moment(unread) is null, unread ?? "none");
        Assert.False(PlanAddressLook.HasSettled(null, made));
        Assert.False(PlanAddressLook.HasSettled(made, made.AddSeconds(149)));
        Assert.True(PlanAddressLook.HasSettled(made, made.AddSeconds(150)));
        Assert.False(PlanAddressLook.HasSettled(made, made.AddHours(-1)));
    }

    /// <summary>
    /// What this computer's own TLS and .NET report, from a server of the
    /// test's on 127.0.0.1: only the alert handshake_failure (40) is a refusal.
    /// A failure prints every exception as it came, which is the measurement.
    /// </summary>
    [Fact]
    public async Task OnlyTheServersOwnRefusalIsARefusedHandshake()
    {
        var wrong = new List<string>();
        foreach (var (name, answers, isARefusal) in new (string, Func<TcpClient, Task>, bool)[]
                 {
                     ("alert 40, handshake_failure", Alert(40), true),
                     ("alert 42, bad_certificate", Alert(42), false),
                     ("alert 47, illegal_parameter", Alert(47), false),
                     ("alert 70, protocol_version", Alert(70), false),
                     ("alert 80, internal_error", Alert(80), false),
                     ("alert 112, unrecognized_name", Alert(112), false),
                     ("a connection cut off", CutOff, false),
                     ("a certificate nobody vouches for", UntrustedCertificate, false),
                 })
        {
            var (said, answer) = await AskOnce(answers);
            string found = $"{name}: refused {PlanAddressAskingOverHttps.SaysHandshakeRefused(said)}, the visit {answer}\n{Chain(said)}";
            Console.WriteLine(found);
            if (PlanAddressAskingOverHttps.SaysHandshakeRefused(said) != isARefusal || answer.HandshakeRefused != isARefusal
                || answer.Status is not null || answer.NameNotFound) wrong.Add(found);
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The words alone are not enough, nor the code alone: what is not recognised whole is not a refusal.</summary>
    [Fact]
    public void AFailureThatIsNotRecognisedIsNotARefusal()
    {
        const string alert = "Authentication failed because the remote party sent a TLS alert: 'HandshakeFailure'.";
        var illegalMessage = new System.ComponentModel.Win32Exception(unchecked((int)0x80090326));
        Assert.True(PlanAddressAskingOverHttps.SaysHandshakeRefused(Failed(new AuthenticationException(alert, illegalMessage))));
        Assert.False(PlanAddressAskingOverHttps.SaysHandshakeRefused(Failed(new AuthenticationException("Authentication failed, see inner exception.", illegalMessage))));
        Assert.False(PlanAddressAskingOverHttps.SaysHandshakeRefused(Failed(new AuthenticationException(alert))));
        Assert.False(PlanAddressAskingOverHttps.SaysHandshakeRefused(Failed(new IOException(alert, illegalMessage))));
        Assert.False(PlanAddressAskingOverHttps.SaysHandshakeRefused(new AuthenticationException(alert, illegalMessage)));
        Assert.False(PlanAddressAskingOverHttps.SaysHandshakeRefused(new OperationCanceledException(alert)));

        static HttpRequestException Failed(Exception inner) => new(HttpRequestError.SecureConnectionError, "x", inner);
    }

    /// <summary>One request of the test's own, for the exception, then the product's visit, for the answer.</summary>
    private static async Task<(Exception Said, PlanAddressAnswer Answer)> AskOnce(Func<TcpClient, Task> answers)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        string address = $"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        using var over = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        Task serving = Serve(listener, answers, over.Token);
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        Exception said = await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync(address, over.Token));
        PlanAddressAnswer answer = await new PlanAddressAskingOverHttps("").Visit(address, over.Token);
        over.Cancel();
        await serving.WaitAsync(TimeSpan.FromMinutes(1));
        return (said, answer);
    }

    private static async Task Serve(TcpListener listener, Func<TcpClient, Task> answers, CancellationToken over)
    {
        while (true)
        {
            TcpClient visitor;
            try { visitor = await listener.AcceptTcpClientAsync(over); }
            catch (OperationCanceledException) { return; }
            using (visitor)
            {
                try { await answers(visitor); }
                catch (Exception problem) when (problem is IOException or AuthenticationException or SocketException or System.ComponentModel.Win32Exception) { /* the visitor went */ }
            }
        }
    }

    /// <summary>A server that reads what the visitor says first and answers with one fatal alert.</summary>
    private static Func<TcpClient, Task> Alert(byte description) => async visitor =>
    {
        NetworkStream stream = visitor.GetStream();
        await ReadTheHello(stream);
        await stream.WriteAsync(new byte[] { 21, 3, 3, 0, 2, 2, description });
        visitor.Client.Shutdown(SocketShutdown.Send);
        await stream.ReadAsync(new byte[1]);   // until the visitor has gone
    };

    private static async Task CutOff(TcpClient visitor)
    {
        await ReadTheHello(visitor.GetStream());
        visitor.Client.LingerState = new LingerOption(true, 0);   // a reset as it closes
    }

    /// <summary>The visitor's first record whole, so that nothing unread turns the answer into a reset.</summary>
    private static async Task ReadTheHello(NetworkStream stream)
    {
        var header = new byte[5];
        await stream.ReadExactlyAsync(header);
        await stream.ReadExactlyAsync(new byte[header[3] * 256 + header[4]]);
    }

    private static async Task UntrustedCertificate(TcpClient visitor)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Windows serves only a certificate whose key is in a store, so it is read back from its own export.
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), password: null);
        using var secure = new SslStream(visitor.GetStream());
        await secure.AuthenticateAsServerAsync(certificate);
        await secure.ReadAsync(new byte[1]);
    }

    private static string Chain(Exception problem)
    {
        var says = new System.Text.StringBuilder();
        for (Exception? each = problem; each is not null; each = each.InnerException)
        {
            says.Append("    ").Append(each.GetType().FullName).Append(" 0x").Append(each.HResult.ToString("X8", CultureInfo.InvariantCulture));
            if (each is HttpRequestException request) says.Append(" HttpRequestError.").Append(request.HttpRequestError);
            if (each is System.ComponentModel.Win32Exception native) says.Append(" native 0x").Append(native.NativeErrorCode.ToString("X8", CultureInfo.InvariantCulture));
            says.Append(": ").Append(each.Message).Append('\n');
        }
        return says.ToString();
    }
}
