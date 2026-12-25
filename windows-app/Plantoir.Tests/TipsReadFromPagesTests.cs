using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1194: a tip about something written on a page does not come, and does not
/// stay when the teacher returns to its window, if a page that counts holds it
/// (<c>contracts/shared-rules.json</c> → <c>tips.subjectTips.usedInPages.whenRead</c>
/// and <c>countingBegan</c>). The pages are read on a thread of their own, one
/// reading at a time, and never under the model's lock.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class TipsReadFromPagesTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Handout = "printAPageAsAHandout";
    private const string Timeline = "drawATimeline";
    private const string Units = "planYourUnits";
    private const string HandoutPage = "---\nprintable: true\n---\nFactor these.\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1194-asking-").FullName;
    private readonly string? _settingsPathBefore = AppSettings.PathOverride;
    private readonly object _window = new();

    /// <summary>Counting began, and the clock; read by the model on the test's own steps only.</summary>
    private DateTime _now = new(2027, 2, 1, 14, 30, 0, DateTimeKind.Utc);

    // ---- Initializer -----------------------------------------------------------------

    public TipsReadFromPagesTests()
    {
        AppSettings.PathOverride = Path.Combine(_folder, "settings.json");
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "activity.txt"));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        AppSettings.PathOverride = _settingsPathBefore;
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private AppSettings Kept(params string[] seen) => new()
    {
        TipsAreOn = true, LastLaunchedVersion = "2.0.0",
        TipsKept = new TipsKept { FirstRelease = "1.9.3", Seen = [.. seen], CountingBeganAtUtc = _now },
    };

    private TipsModel ModelOver(AppSettings settings, Func<PagesToRead, bool>? isUsedInPages = null)
    {
        TipsModel? model = null;
        ListeningFromNoThread.Add(() => model = new TipsModel(() => settings, "2.0.0", false, () => _now, isUsedInPages));
        return model!;
    }

    private Task<bool> Ask(TipsModel model, params string[] placesReady) =>
        model.ShowWhatIsDueAsync(_window, () => new TipsWindowNow(placesReady, _folder));

    private string? Showing(TipsModel model) => model.ShowingIn(_window)?.Id;

    /// <summary>A page of a course in the working folder, changed <paramref name="minutesAfter"/> the clock.</summary>
    private void WriteAPage(string text, int minutesAfter = 1)
    {
        string course = Path.Combine(_folder, "courses", "MTH1W");
        Directory.CreateDirectory(Path.Combine(course, "Concepts"));
        File.WriteAllText(Path.Combine(course, "course_config.json"), """{"course_code":"MTH1W","section_numbers":[1]}""");
        string page = Path.Combine(course, "Concepts", "Factoring.md");
        File.WriteAllBytes(page, new UTF8Encoding(false).GetBytes(text));
        File.SetLastWriteTimeUtc(page, _now.AddMinutes(minutesAfter));
    }

    // ---- Before it comes ---------------------------------------------------------------

    /// <summary>The page holds it, so it is used and the next in turn comes. MUST FAIL with the pages not read.</summary>
    [Fact]
    public async Task ATipAPageHoldsDoesNotComeAndTheNextDoes()
    {
        WriteAPage(HandoutPage);
        AppSettings settings = Kept();
        TipsModel model = ModelOver(settings);

        Assert.True(await Ask(model, Handout, "seeTheWebsiteInYourFolder"));

        Assert.Equal("seeTheWebsiteInYourFolder", Showing(model));
        Assert.Equal(new[] { Handout }, settings.TipsKept.Used);
        Assert.Equal(new[] { "seeTheWebsiteInYourFolder" }, AppSettings.Load().TipsKept.Seen);
    }

    [Fact]
    public async Task ATipNoPageHoldsComes()
    {
        WriteAPage("---\ntitle: Factoring\n---\nFactor these.\n");
        AppSettings settings = Kept();
        TipsModel model = ModelOver(settings);
        Assert.True(await Ask(model, Handout));
        Assert.Equal(Handout, Showing(model));
        Assert.Empty(settings.TipsKept.Used);
    }

    /// <summary>
    /// Nothing is read unless such a tip is the next to come: not with another
    /// before it, with tips off, within a day of the last, or for one that has
    /// been seen. MUST FAIL with every such tip read for.
    /// </summary>
    [Fact]
    public async Task ThePagesAreReadOnlyWhenSuchATipIsNext()
    {
        var read = new List<string>();
        bool Reading(PagesToRead pages) { lock (read) read.Add(pages.TipId); return false; }

        Assert.True(await Ask(ModelOver(Kept(), Reading), Units, Handout));
        AppSettings off = Kept();
        off.TipsAreOn = false;
        Assert.False(await Ask(ModelOver(off, Reading), Handout));
        AppSettings today = Kept();
        today.TipsKept = today.TipsKept with { LastShownAtUtc = _now.AddHours(-2) };
        Assert.False(await Ask(ModelOver(today, Reading), Handout));
        Assert.False(await Ask(ModelOver(Kept(Handout), Reading), Handout));
        Assert.Empty(read);

        Assert.True(await Ask(ModelOver(Kept(), Reading), Handout));
        Assert.Equal(new[] { Handout }, read);
    }

    /// <summary>
    /// The window left the front while the pages were read: no tip comes, and
    /// what was found is kept. MUST FAIL with the tip shown on what the window
    /// had before the reading.
    /// </summary>
    [Fact]
    public async Task EverythingIsAskedAgainAfterAReading()
    {
        TipsModel model = ModelOver(Kept(), _ => false);
        int asked = 0;
        Assert.False(await model.ShowWhatIsDueAsync(_window, () => ++asked == 1 ? new TipsWindowNow([Handout], _folder) : null));
        Assert.Equal(2, asked);
        Assert.Null(Showing(model));

        asked = 0;
        Assert.True(await model.ShowWhatIsDueAsync(_window, () => new TipsWindowNow(++asked == 1 ? [Handout] : [Units, Handout], _folder)));
        Assert.Equal(Units, Showing(model));
    }

    /// <summary>
    /// While pages are read the model answers everyone else, and the reading is
    /// not on the asker's thread. MUST FAIL (it hangs, and the wait ends it)
    /// with the pages read under the lock.
    /// </summary>
    [Fact]
    public async Task ThePagesAreReadOffTheThreadAndNotUnderTheLock()
    {
        using var begun = new ManualResetEventSlim();
        using var mayEnd = new ManualResetEventSlim();
        int asker = Environment.CurrentManagedThreadId;
        int reader = 0;
        TipsModel model = ModelOver(Kept(), _ =>
        {
            Volatile.Write(ref reader, Environment.CurrentManagedThreadId);
            begun.Set();
            mayEnd.Wait(TimeSpan.FromSeconds(30));
            return false;
        });

        Task<bool> asking = Ask(model, Handout);
        Assert.False(asking.IsCompleted);
        Assert.True(begun.Wait(TimeSpan.FromSeconds(30)), "nothing was read");
        Task answered = Task.Run(() => model.Used("seeWhatYourCourseCovers"));
        bool answeredMeanwhile = await Task.WhenAny(answered, Task.Delay(TimeSpan.FromSeconds(10))) == answered;
        mayEnd.Set();

        Assert.True(await asking);
        Assert.True(answeredMeanwhile, "the model waited for the reading");
        Assert.NotEqual(asker, Volatile.Read(ref reader));
    }

    /// <summary>Two windows asking at once: one reading at a time, and one tip. MUST FAIL with nothing holding the second reading back.</summary>
    [Fact]
    public async Task OneReadingIsMadeAtATime()
    {
        int now = 0, most = 0;
        TipsModel model = ModelOver(Kept(), _ =>
        {
            int here = Interlocked.Increment(ref now);
            InterlockedMax(ref most, here);
            Thread.Sleep(100);   // long enough for a second to be met, were it let in
            Interlocked.Decrement(ref now);
            return false;
        });

        bool[] came = await Task.WhenAll(Ask(model, Handout), model.ShowWhatIsDueAsync(new object(), () => new TipsWindowNow([Handout], _folder)));

        Assert.Equal(1, Volatile.Read(ref most));
        Assert.Single(came, one => one);
    }

    private static void InterlockedMax(ref int most, int here)
    {
        int seen = Volatile.Read(ref most);
        while (here > seen)
        {
            int met = Interlocked.CompareExchange(ref most, here, seen);
            if (met == seen) return;
            seen = met;
        }
    }

    // ---- While it shows ----------------------------------------------------------------

    /// <summary>
    /// The teacher did it in Obsidian and comes back: the tip goes, and what
    /// follows a tip follows. MUST FAIL with the pages not read again.
    /// </summary>
    [Fact]
    public async Task ATipShowingGoesWhenTheTeacherComesBackHavingDoneIt()
    {
        AppSettings settings = Kept();
        TipsModel model = ModelOver(settings);
        Assert.True(await Ask(model, Handout));

        await model.ReadThePagesAgainAsync(_window, _folder);
        Assert.Equal(Handout, Showing(model));
        WriteAPage(HandoutPage);
        await model.ReadThePagesAgainAsync(new object(), _folder);
        Assert.Equal(Handout, Showing(model));

        await model.ReadThePagesAgainAsync(_window, _folder);

        Assert.Equal("tipsCanBeTurnedOff", Showing(model));
        Assert.Equal(new[] { Handout }, settings.TipsKept.Used);
    }

    /// <summary>A window coming to the front with no tip, or one not about a page, reads nothing.</summary>
    [Fact]
    public async Task ComingBackReadsNothingWithoutSuchATip()
    {
        int readings = 0;
        TipsModel model = ModelOver(Kept(), _ => { Interlocked.Increment(ref readings); return true; });
        await model.ReadThePagesAgainAsync(_window, _folder);
        Assert.True(await Ask(model, Units));
        await model.ReadThePagesAgainAsync(_window, _folder);
        Assert.Equal(0, Volatile.Read(ref readings));
        Assert.Equal(Units, Showing(model));
    }

    // ---- When counting began -------------------------------------------------------------

    /// <summary>
    /// Show Tips Again brings the tip back with the same page unchanged, and a
    /// change to it after that is use again. MUST FAIL with counting not begun
    /// again: the page then keeps the tip away.
    /// </summary>
    [Fact]
    public async Task ShowTipsAgainBeginsCountingAgain()
    {
        WriteAPage(HandoutPage);
        AppSettings settings = Kept();
        TipsModel model = ModelOver(settings);
        Assert.False(await Ask(model, Handout));
        Assert.Equal(new[] { Handout }, settings.TipsKept.Used);

        _now = _now.AddHours(1);
        await model.ShowTipsAgainAsync();
        Assert.Equal(_now, AppSettings.Load().TipsKept.CountingBeganAtUtc);
        Assert.True(await Ask(model, Handout));
        Assert.Equal(Handout, Showing(model));

        WriteAPage(HandoutPage);
        await model.ReadThePagesAgainAsync(_window, _folder);
        Assert.NotEqual(Handout, Showing(model));
    }

    /// <summary>A reading begun before Show Tips Again says nothing after it. MUST FAIL with what it found kept all the same.</summary>
    [Fact]
    public async Task AReadingFromBeforeShowTipsAgainSaysNothing()
    {
        using var begun = new ManualResetEventSlim();
        using var mayEnd = new ManualResetEventSlim();
        DateTime first = _now;
        AppSettings settings = Kept();
        TipsModel model = ModelOver(settings, pages =>
        {
            if (pages.CountingBeganAtUtc != first) return false;
            begun.Set();
            mayEnd.Wait(TimeSpan.FromSeconds(30));
            return true;
        });

        Task<bool> asking = Ask(model, Handout);
        Assert.True(begun.Wait(TimeSpan.FromSeconds(30)), "nothing was read");
        _now = _now.AddHours(1);
        await model.ShowTipsAgainAsync();
        mayEnd.Set();

        Assert.True(await asking);
        Assert.Equal(Handout, Showing(model));
        Assert.Empty(settings.TipsKept.Used);
    }

    /// <summary>Counting begins at the first launch with tips, once: no later launch moves it. MUST FAIL with every launch beginning it again.</summary>
    [Fact]
    public void CountingBeginsAtTheFirstLaunchWithTips()
    {
        var settings = new AppSettings { LastLaunchedVersion = "1.9.3" };
        DateTime before = DateTime.UtcNow;
        settings.NoteThisLaunch("2.0.0");
        Assert.True(settings.TipsKept.CountingBeganAtUtc is not null, "counting did not begin");
        DateTime began = settings.TipsKept.CountingBeganAtUtc!.Value;
        Assert.InRange(began, before, DateTime.UtcNow);

        AppSettings read = AppSettings.Load();
        read.NoteThisLaunch("2.0.0");
        read.NoteThisLaunch("2.0.1");
        Assert.Equal(began, read.TipsKept.CountingBeganAtUtc);
        Assert.Equal(began, AppSettings.Load().TipsKept.CountingBeganAtUtc);
    }

    /// <summary>A subject tip is read for as the general one is: a page drawn with a timeline keeps its tip away.</summary>
    [Fact]
    public async Task ASubjectTipIsReadForToo()
    {
        WriteAPage("```mermaid\ntimeline\n    1867 : Confederation\n```\n");
        AppSettings settings = Kept();
        Assert.False(await Ask(ModelOver(settings), Timeline));
        Assert.Equal(new[] { Timeline }, settings.TipsKept.Used);
    }
}
