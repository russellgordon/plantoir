using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D1b (the Windows half of the mac's D2): the Undo list's format holds a
/// deploy. Every row is read from the contract (<c>shared-rules.json</c> →
/// <c>undo.deployStep</c>, <c>undo.websiteCheckCases</c>,
/// <c>undo.deployStepCases</c>; <c>file-formats.json</c> →
/// <c>undoJournal.opKinds</c>, <c>events.scheduleRan</c>), never from the
/// code's own output. Nothing here reads a host: no real website is touched.
/// </summary>
public sealed class UndoDeployStepTests
{
    private const string At = "2026-12-14T10:00:00Z";

    private static JsonElement DeployStep => UndoContract.Undo.GetProperty("deployStep");

    private static UndoOp ReadOp(JsonElement element) => UndoFormat.ReadOp(element);

    private static UndoOp ReadOp(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return UndoFormat.ReadOp(document.RootElement.Clone());
    }

    /// <summary>A JSON value from the contract, JSON's null read as no value (as the host's "no live version" is).</summary>
    private static UndoJson? ValueOrNone(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null) return null;
        return UndoJson.From(value);
    }

    private static string Encoded(JsonObject op) => System.Text.Encoding.UTF8.GetString(UndoJournalWriter.Encode(op));

    private static string EncodedFromTheContract(JsonElement op) => Encoded((JsonObject)JsonNode.Parse(op.GetRawText())!);

    // MARK: - The words

    [Fact]
    public void TheWordsAreTheContractsLetterForLetter()
    {
        int compared = 0;
        foreach (JsonProperty word in DeployStep.GetProperty("words").EnumerateObject())
        {
            if (word.Name == "note") continue;
            Assert.True(UndoDeployStep.Words.TryGetValue(word.Name, out string? here), $"no word {word.Name}");
            Assert.Equal(word.Value.GetString(), here);
            compared++;
        }
        Assert.Equal(compared, UndoDeployStep.Words.Count);
        Assert.True(compared >= 16, $"only {compared} words");
    }

    [Fact]
    public void EachAlertClearsTheListAsTheContractSays()
    {
        JsonElement alerts = DeployStep.GetProperty("alerts");
        Assert.Equal(alerts.GetProperty("changedSince").GetProperty("clearsTheList").GetBoolean(), UndoDeployStep.AlertClearsTheList(UndoDeployAlert.ChangedSince));
        Assert.Equal(alerts.GetProperty("hostDidNotAnswer").GetProperty("clearsTheList").GetBoolean(), UndoDeployStep.AlertClearsTheList(UndoDeployAlert.HostDidNotAnswer));
        Assert.Equal(alerts.GetProperty("beforeUnknown").GetProperty("clearsTheList").GetBoolean(), UndoDeployStep.AlertClearsTheList(UndoDeployAlert.BeforeUnknown));
    }

    [Fact]
    public void TheAlertsWordsAreTheContractsFilledIn()
    {
        JsonElement words = DeployStep.GetProperty("words");
        string Filled(string key) => words.GetProperty(key).GetString()!.Replace("{number}", "2").Replace("{host}", "Netlify");
        const string target = "website:ICS3U/section2/netlify";

        (string Title, string Message)? changed = UndoDeployStep.AlertWords(UndoDeployAlert.ChangedSince, redo: false, target);
        Assert.Equal(Filled("undoChangedSinceTitle"), changed!.Value.Title);
        Assert.Equal(Filled("undoChangedSinceMessage") + "\n\n" + Filled("undoChangedSinceNext"), changed.Value.Message);
        Assert.Null(UndoDeployStep.AlertWords(UndoDeployAlert.ChangedSince, redo: true, target));

        (string Title, string Message)? redoHost = UndoDeployStep.AlertWords(UndoDeployAlert.HostDidNotAnswer, redo: true, target);
        Assert.Equal(Filled("redoNotAnsweredTitle"), redoHost!.Value.Title);
        Assert.Equal(Filled("redoNotAnsweredMessage") + "\n\n" + Filled("redoNotAnsweredNext"), redoHost.Value.Message);

        (string Title, string Message)? unknown = UndoDeployStep.AlertWords(UndoDeployAlert.BeforeUnknown, redo: false, target);
        Assert.Equal(Filled("undoNotAnsweredTitle"), unknown!.Value.Title);
        Assert.Equal(Filled("undoBeforeUnknownMessage"), unknown.Value.Message);
    }

    [Fact]
    public void TheGreyedReasonIsTheContractsFirstWordThatApplies()
    {
        JsonElement words = DeployStep.GetProperty("words");
        string Filled(string key, string host) => words.GetProperty(key).GetString()!.Replace("{number}", "1").Replace("{host}", host);
        DateTimeOffset now = DateTimeOffset.Parse("2026-12-14T10:00:00Z");
        var fine = new UndoDeploySituation(Connected: true, TokenInSettings: true, BeforeCreated: now.AddDays(-2), ChangedAfterTheUndo: false, Now: now);

        Assert.Null(UndoDeployStep.GreyedReason("netlify", redo: false, section: 1, fine));
        Assert.Equal(Filled("undoGreyedNoInternet", "Netlify"), UndoDeployStep.GreyedReason("netlify", false, 1, fine with { Connected = false, TokenInSettings = false }));
        Assert.Equal(Filled("undoGreyedNoToken", "Cloudflare"), UndoDeployStep.GreyedReason("cloudflare_pages", false, 1, fine with { TokenInSettings = false }));
        Assert.Equal(Filled("undoGreyedTooOld", "Netlify"), UndoDeployStep.GreyedReason("netlify", false, 1, fine with { BeforeCreated = now.AddDays(-31) }));
        Assert.Null(UndoDeployStep.GreyedReason("cloudflare_pages", false, 1, fine with { BeforeCreated = now.AddDays(-31) }));
        Assert.Equal(Filled("redoGreyedNoToken", "Netlify"), UndoDeployStep.GreyedReason("netlify", true, 1, fine with { TokenInSettings = false }));
        Assert.Equal(Filled("redoGreyedChangedSince", "Netlify"), UndoDeployStep.GreyedReason("netlify", true, 1, fine with { ChangedAfterTheUndo = true }));
        Assert.Null(UndoDeployStep.GreyedReason("netlify", true, 1, fine with { BeforeCreated = now.AddDays(-31) }));
        // A folder leg is greyed by none of these.
        Assert.Null(UndoDeployStep.GreyedReason("local_folder", false, 1, fine with { Connected = false }));
    }

    // MARK: - The verdicts

    [Fact]
    public void EveryWebsiteCheckCaseGivesTheContractsVerdicts()
    {
        int replayed = 0;
        foreach (JsonElement row in UndoContract.Undo.GetProperty("websiteCheckCases").EnumerateArray())
        {
            string name = row.GetProperty("name").GetString()!;
            UndoOp op = ReadOp(row.GetProperty("op"));
            Assert.True(op.Readable, name);
            JsonElement current = row.GetProperty("current");
            UndoJson? live = ValueOrNone(current, "live");
            UndoJson? stoodIn = ValueOrNone(current, "stoodIn");
            Assert.True(Enum.Parse<UndoDeployVerdict>(row.GetProperty("undo").GetString()!, ignoreCase: true) == UndoDeployStep.UndoVerdictOf(op, live, stoodIn), "undo: " + name);
            Assert.True(Enum.Parse<UndoDeployVerdict>(row.GetProperty("redo").GetString()!, ignoreCase: true) == UndoDeployStep.RedoVerdictOf(op, live, stoodIn), "redo: " + name);
            replayed++;
        }
        Assert.True(replayed >= 7, $"only {replayed} rows");
    }

    // MARK: - The format

    [Fact]
    public void FolderDeployAndTheWebsiteFamilyAreKnownToTheReader()
    {
        JsonElement opKinds = UndoContract.Journal.GetProperty("opKinds");
        Assert.True(opKinds.TryGetProperty("folderDeploy", out _));
        Assert.Contains("folderDeploy", UndoOp.KindsThisVersionKnows);
        Assert.Contains("website", UndoOp.ExternalFamiliesThisVersionKnows);
        Assert.Equal(UndoEvent.ScheduleRan, UndoFormat.Events["scheduleRan"]);
    }

    [Fact]
    public void EveryDeployStepCaseIsReadAndEachOpWritesBackByteForByte()
    {
        int replayed = 0;
        foreach (JsonElement row in UndoContract.Undo.GetProperty("deployStepCases").EnumerateArray())
        {
            string name = row.GetProperty("name").GetString()!;
            JsonElement step = row.GetProperty("step");
            string line = $"{{\"v\":1,\"seq\":7,\"event\":\"begin\",\"at\":\"{At}\",\"process\":{{\"host\":\"h\",\"pid\":1,\"name\":\"n\",\"started\":\"s\"}},\"step\":{step.GetRawText()}}}";
            UndoLine read = UndoFormat.Parse(line);
            Assert.True(read.Readable && read.Step!.Readable, name);
            int websiteOps = 0, folderOps = 0;
            int index = 0;
            foreach (JsonElement contractOp in step.GetProperty("ops").EnumerateArray())
            {
                UndoOp op = read.Step.Ops[index];
                Assert.True(op.Readable, $"{name}: op {index}");
                if (op.Kind == UndoOp.External && UndoDeployStep.IsWebsiteTarget(op.Target!))
                {
                    websiteOps++;
                    JsonObject written = UndoDeployStep.WebsiteOp(op.Target!, op.ValueBefore, op.ValueAfter!, op.BeforeCreated, op.KeptIn);
                    Assert.Equal(EncodedFromTheContract(contractOp), Encoded(written));
                }
                else if (op.Kind == UndoOp.FolderDeploy)
                {
                    folderOps++;
                    JsonObject written = UndoDeployStep.FolderDeployOp(op.Destination!, op.Section, op.KeptIn!, op.KeptFiles!, op.Written!, op.Added!);
                    Assert.Equal(EncodedFromTheContract(contractOp), Encoded(written));
                }
                index++;
            }
            Assert.Equal(row.GetProperty("websiteOps").GetInt32(), websiteOps);
            Assert.Equal(row.GetProperty("folderOps").GetInt32(), folderOps);
            replayed++;
        }
        Assert.True(replayed >= 4, $"only {replayed} rows");
    }

    [Fact]
    public void BeforeCreatedIsReadOnANetlifyWebsiteOpAlone()
    {
        UndoOp netlify = ReadOp("{\"kind\":\"external\",\"target\":\"website:ICS3U/section1/netlify\",\"before\":{\"site\":\"s-1\",\"version\":\"d-old\"},\"after\":{\"site\":\"s-1\",\"version\":\"d-new\"},\"beforeCreated\":\"2026-12-01T09:00:00Z\"}");
        Assert.True(netlify.Readable);
        Assert.Equal("2026-12-01T09:00:00Z", netlify.BeforeCreated);
        Assert.False(ReadOp("{\"kind\":\"external\",\"target\":\"website:ICS3U/section1/cloudflare_pages\",\"before\":null,\"after\":{\"project\":\"p\",\"version\":\"c\"},\"beforeCreated\":\"2026-12-01T09:00:00Z\"}").Readable);
        Assert.False(ReadOp("{\"kind\":\"external\",\"target\":\"preference:x\",\"after\":1,\"beforeCreated\":\"2026-12-01T09:00:00Z\"}").Readable);
        // A host the format does not name, a version with a third member, and a before missing are unreadable.
        Assert.False(ReadOp("{\"kind\":\"external\",\"target\":\"website:ICS3U/section1/other_host\",\"before\":null,\"after\":{\"site\":\"s\",\"version\":\"d\"}}").Readable);
        Assert.False(ReadOp("{\"kind\":\"external\",\"target\":\"website:ICS3U/section1/netlify\",\"before\":null,\"after\":{\"site\":\"s\",\"version\":\"d\",\"x\":\"y\"}}").Readable);
        Assert.False(ReadOp("{\"kind\":\"external\",\"target\":\"website:ICS3U/section1/netlify\",\"after\":{\"site\":\"s\",\"version\":\"d\"}}").Readable);
    }

    [Fact]
    public void AFolderDeploysKeysAreReadOnThatKindAlone()
    {
        const string keys = "\"keptIn\":\"courses/_backups/.plantoir-undo-held/deploy-7-section1-local_folder\",\"keptFiles\":{},\"written\":{\"index.html\":\"5555555555555555555555555555555555555555555555555555555555555555\"},\"added\":[]";
        // On Windows the destination has its drive; the mac's own form is read the same.
        Assert.True(ReadOp("{\"kind\":\"folderDeploy\",\"destination\":\"C:\\\\Sites\\\\ICS3U\"," + keys + "}").Readable);
        Assert.True(ReadOp("{\"kind\":\"folderDeploy\",\"destination\":\"/Users/teacher/Sites/ICS3U\"," + keys + "}").Readable);
        Assert.False(ReadOp("{\"kind\":\"folderDeploy\",\"destination\":\"Sites\\\\ICS3U\"," + keys + "}").Readable);
        Assert.False(ReadOp("{\"kind\":\"folderDeploy\",\"destination\":\"C:\\\\Sites\",\"keptIn\":\"courses/elsewhere\",\"keptFiles\":{},\"written\":{},\"added\":[]}").Readable);
        Assert.False(ReadOp("{\"kind\":\"folderDeploy\",\"destination\":\"C:\\\\Sites\",\"keptIn\":\"courses/_backups/.plantoir-undo-held/k\",\"keptFiles\":{},\"written\":{}}").Readable);
        Assert.False(ReadOp("{\"kind\":\"writeFile\",\"path\":\"a.md\",\"afterSha\":\"5555555555555555555555555555555555555555555555555555555555555555\",\"added\":[]}").Readable);
    }

    [Fact]
    public void AScheduledRunsMadeByIsRead()
    {
        string line = $"{{\"v\":1,\"seq\":7,\"event\":\"begin\",\"at\":\"{At}\",\"step\":{{\"seq\":7,\"madeAt\":\"{At}\",\"madeBy\":\"scheduledRun\",\"ops\":[]}}}}";
        UndoLine read = UndoFormat.Parse(line);
        Assert.True(read.Readable && read.Step!.Readable);
        Assert.Equal("scheduledRun", UndoMadeBy.Split(read.Step.MadeBy!).Who);
    }

    // MARK: - The fold

    private static string ScheduleStep(long seq, string job) =>
        $"{{\"v\":1,\"seq\":{seq},\"event\":\"begin\",\"at\":\"{At}\",\"step\":{{\"seq\":{seq},\"madeAt\":\"{At}\",\"ops\":[" +
        $"{{\"kind\":\"external\",\"target\":\"scheduledDeploy:{job}\",\"before\":null,\"after\":{{\"task\":\"t\"}}}}]}}}}";

    private static string Event(long seq, string name) => $"{{\"v\":1,\"seq\":{seq},\"event\":\"{name}\",\"at\":\"{At}\"}}";

    private static UndoFoldedStep Folded(params string[] lines)
    {
        UndoFolded folded = UndoFold.Fold(lines.Select((line, place) => UndoFormat.Parse(line, 1, place)));
        return folded.Steps[3];
    }

    [Fact]
    public void AScheduleRanLineTakesOnlyThatDoneStepOffTheList()
    {
        string ran = Encoded(UndoDeployStep.ScheduleRanLine(3, "job-1", DateTimeOffset.Parse(At)));
        UndoLine ranLine = UndoFormat.Parse(ran);
        Assert.True(ranLine.Readable);
        Assert.Equal(UndoEvent.ScheduleRan, ranLine.Event);
        Assert.Equal("job-1", ranLine.Job);

        UndoFoldedStep gone = Folded(ScheduleStep(3, "job-1"), Event(3, "applied"), ran);
        Assert.Equal(UndoStepState.RanOut, gone.State);
        Assert.False(gone.IsOnTheList);

        // Another job, no job, or a step not done: ignored.
        Assert.Equal(UndoStepState.Done, Folded(ScheduleStep(3, "job-2"), Event(3, "applied"), ran).State);
        Assert.Equal(UndoStepState.Done, Folded(ScheduleStep(3, "job-1"), Event(3, "applied"), Event(3, "scheduleRan")).State);
        Assert.Equal(UndoStepState.Undone, Folded(ScheduleStep(3, "job-1"), Event(3, "applied"), Event(3, "undoing"), Event(3, "undone"), ran).State);
        Assert.Contains(UndoFold.Moves, move => move.On == "scheduleRan (with that job)" && move.To == "ranOut (off the list, nothing shown)");
    }

    // MARK: - The places

    private sealed class EverythingAnswersAfter : IUndoExternalPlaces
    {
        public UndoExternalReading Read(string target) =>
            UndoExternalReading.Holding(UndoJson.From(JsonDocument.Parse("{\"site\":\"s-1\",\"version\":\"d-new\"}").RootElement.Clone())!);

        public bool Write(string target, UndoJson? value) => false;
    }

    [Fact]
    public void AWebsiteOpAndAFolderDeployOpAreCannotTellSoAnUndoIsRefusedNeverGuessed()
    {
        UndoOp website = ReadOp("{\"kind\":\"external\",\"target\":\"website:ICS3U/section1/netlify\",\"before\":{\"site\":\"s-1\",\"version\":\"d-old\"},\"after\":{\"site\":\"s-1\",\"version\":\"d-new\"}}");
        Assert.True(website.Readable && website.IsWhole);
        Assert.Equal(UndoOpState.CannotTell, UndoCheck.WholeStateOf(website, Path.GetTempPath(), new EverythingAnswersAfter()));
        Assert.Equal(UndoOpState.CannotTell, UndoCheck.WholeStateOf(website, Path.GetTempPath(), new UndoAppExternalPlaces(new EverythingAnswersAfter(), new EverythingAnswersAfter())));
        Assert.Equal(UndoVerdict.CannotTell, UndoCheck.UndoVerdictOf(UndoCheck.WholeStateOf(website, Path.GetTempPath(), new EverythingAnswersAfter())));

        UndoOp folder = ReadOp("{\"kind\":\"folderDeploy\",\"destination\":\"C:\\\\Sites\\\\ICS3U\",\"keptIn\":\"courses/_backups/.plantoir-undo-held/k\",\"keptFiles\":{},\"written\":{},\"added\":[]}");
        Assert.True(folder.Readable && folder.IsWhole);
        Assert.Equal(UndoOpState.CannotTell, UndoCheck.WholeStateOf(folder, Path.GetTempPath(), new EverythingAnswersAfter()));
    }
}
