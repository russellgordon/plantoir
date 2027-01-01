using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Microsoft.Win32;

namespace Plantoir.UiTests;

/// <summary>
/// A window test that runs Narrator and reads what it said (#1217). Only in a
/// virtual machine whose sound is cut, where whoever runs the tests has
/// started the listener (<see cref="Narrator"/>): anywhere else it is skipped.
/// </summary>
public sealed class NarratorFactAttribute : FactAttribute
{
    public NarratorFactAttribute() => Skip = UiFactAttribute.WhySkipped ?? WhyNotHere(IsAVirtualMachine(), Narrator.IsListenedFor);

    /// <summary>Why Narrator may not be started here, or null when it may. The physical PC must never make a sound.</summary>
    internal static string? WhyNotHere(bool isAVirtualMachine, bool isListenedFor)
    {
        if (!isAVirtualMachine) return "Starts Narrator: only in a virtual machine whose sound is cut.";
        if (!isListenedFor) return $"Starts Narrator: nothing has made {Narrator.ListeningFile}, so its words could not be read.";
        return null;
    }

    private static bool IsAVirtualMachine()
    {
        using RegistryKey? machine = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return machine?.GetValue("SystemManufacturer") is string maker && maker.Contains("Parallels", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>What a step does to the control, which decides what Narrator has to say of it.</summary>
public enum SpokenChange
{
    /// <summary>The keyboard comes to it: its name, its tick and whether it is open.</summary>
    Reached,
    /// <summary>Its tick changes under the keyboard: the new tick.</summary>
    Ticked,
    /// <summary>It is opened or closed under the keyboard: which.</summary>
    Opened,
    /// <summary>
    /// A view opens, by a menu or a button, and the keyboard comes to it: what <see cref="Reached"/> owes. A kind of
    /// its own, because it is not asked whether Windows was told: what takes the keyboard as a view opens is told
    /// before it has a name. In its place a test opens the view more than once (<see cref="Narrator.SaidByItself"/>).
    /// </summary>
    ViewOpened,
}

/// <summary>
/// Narrator, running for one test, and what it has said, as text (#1217).
/// </summary>
/// <remarks>
/// <para><b>Where the words come from.</b> Narrator's own "Speech recap" window
/// (Windows 11 24H2 and later). Windows lets only a program with administrator
/// rights read it, which a test is not, so a listener started beforehand does:
/// <c>narrator-start</c> asks it to start Narrator, <c>narrator-ready</c> is
/// there while Narrator runs, each string is added to
/// <c>spoken-narrator.txt</c>, and <c>narrator-stop</c> asks for the end. The
/// first line of each of these requests and answers says whose it is. Narrator
/// also ends by itself when the test's process is gone.</para>
///
/// <para><b>What a step asks.</b> The app's real state first, and that Windows was
/// told of it (<see cref="WhenWindowsWasTold"/>): both are Plantoir's to do. Then that
/// Narrator said what the step owes (<see cref="SpokenChange"/>). Whatever else it
/// said of the control by then must be true as well: the last state said is the
/// real one. It waits for the words, never for a time, so it stops listening when
/// they are right: a wrong state said just after that is at the start of the next step's
/// text, for the reader of the texts to find. Strings said with no key press (an
/// announcement) come in any order, so nothing is asked of them; they are in
/// the step's text all the same.</para>
///
/// <para><b>When Narrator says nothing.</b> Windows is told, and now and then
/// Narrator keeps the words back: its voice stops after "Space" and stays silent
/// until something else happens, a minute later if need be. Measured by its own
/// sound on 2027-01-01: 9 of 88 presses of Space on a row, as often when
/// Narrator had finished speaking before the key as when it had not, so no
/// rhythm of the keys avoids it. The step then does what a teacher can do: it
/// asks Narrator to say where the keyboard is (<see cref="Ask"/>). The words must
/// be right all the same, the step's text says <c>ASKED</c>, and a wrong state or
/// another control's name, said before the asking, is never asked about
/// (<see cref="SpokenWords.IsSilent"/>). So that silence cannot hide a fault, a
/// test ends with <see cref="SaidByItself"/>. A green run does NOT mean that every
/// tick was heard: whoever runs these counts the <c>ASKED</c> lines.</para>
///
/// <para><b>Which words count.</b> Only those that came after the keyboard was
/// moved: <see cref="Press"/> and <see cref="PutTheKeyboardOn"/> take the place
/// in the record at the last moment before they move it. What came before, in
/// the same step, is in the step's text as <c>EARLIER</c>.</para>
///
/// <para><b>When a dialog opens</b> Narrator says where the keyboard is and then
/// reads the dialog through. A control given the keyboard by a program, not by a
/// key, while that goes on was sometimes never said (2027-01-01). So a test
/// first waits for Narrator to say where the dialog put the keyboard, and goes
/// into the dialog by a real key.</para>
///
/// <para>Each step is also written to <c>C:\sr\spoken\(test).txt</c>: the key, the
/// app's state and every string, for a reader to look for what no rule asks.
/// The same is kept for each start in <c>C:\sr\raw</c>, which no later run writes
/// over, beside the recorder's own list of what was said, with its times (and of
/// what Windows was told, only when whoever runs it has made the file
/// <c>C:\sr\narrator-watch</c>). In the step's text, <c>TOLD</c> is how long after
/// the key Windows was told, and <c>DONE</c> when the step ended: there is no limit
/// on either but the step's own, so a late one is for the reader to see.</para>
/// </remarks>
public sealed class Narrator : IDisposable
{
    private const string Folder = @"C:\sr";
    internal const string ListeningFile = Folder + @"\narrator-listening";
    private const string StartFile = Folder + @"\narrator-start", ReadyFile = Folder + @"\narrator-ready",
                         StopFile = Folder + @"\narrator-stop", FailedFile = Folder + @"\narrator-failed",
                         SpokenFile = Folder + @"\spoken-narrator.txt";

    /// <summary>Narrator's start, and the opening of its Speech recap, which is asked for more than once.</summary>
    private static readonly TimeSpan StartsWithin = TimeSpan.FromMinutes(4);

    internal static bool IsListenedFor => File.Exists(ListeningFile);

    private readonly string _textFile;

    /// <summary>The same text, for this start alone.</summary>
    private readonly string _keptFile;

    /// <summary>The test, a mark of its own, and this process: the files say whose they are, so one test never takes another's Narrator for its own.</summary>
    private readonly string _request;

    /// <summary>Where the record stood when this step moved the keyboard: what was said before is not the step's.</summary>
    private long _from;

    /// <summary>When that was, by the clock the recorder writes beside each string.</summary>
    private DateTime _movedAt;

    /// <summary>Where the record stood when the step before this one moved the keyboard.</summary>
    private long _fromBefore;

    private DrivenApp? _app;

    /// <summary>The steps so far, and whether Narrator had to be asked.</summary>
    private readonly List<(SpokenChange Change, bool IsAsked)> _steps = new();

    private Narrator(string textFile, string request)
    {
        _textFile = textFile;
        _request = request;
        string kept = Path.Combine(Folder, "raw");
        Directory.CreateDirectory(kept);
        _keptFile = Path.Combine(kept, $"{DateTime.Now:HHmmss}-{Path.GetFileNameWithoutExtension(textFile)}-steps.txt");
    }

    /// <summary>Starts Narrator afresh, with nothing said yet. Dispose ends it.</summary>
    public static Narrator Started(string test)
    {
        string texts = Path.Combine(Folder, "spoken");
        Directory.CreateDirectory(texts);
        string textFile = Path.Combine(texts, test + ".txt");
        File.Delete(textFile);
        string request = $"{test} {Guid.NewGuid():N} {Environment.ProcessId}";
        var narrator = new Narrator(textFile, request);
        File.WriteAllText(StartFile, request);
        bool isTaken = Retry.WhileFalse(() =>
        {
            EndAnother(request);
            return !File.Exists(StartFile);
        }, StartsWithin, TimeSpan.FromMilliseconds(200)).Result;
        bool isAnswered = isTaken && Retry.WhileFalse(() => OwnerOf(ReadyFile) == request || OwnerOf(FailedFile) == request,
                                                      StartsWithin, TimeSpan.FromMilliseconds(200)).Result;
        if (isAnswered && OwnerOf(ReadyFile) == request) return narrator;
        string why = isAnswered ? string.Join(" ", LinesOf(FailedFile).Skip(1))
                   : isTaken ? "the listener took the request and never answered it" : "the listener never took the request";
        narrator.Dispose();
        throw new Xunit.Sdk.XunitException("Narrator was not started: " + why);
    }

    /// <summary>A Narrator that is running for another request, one a killed run left, say, is told to end: the listener serves one at a time.</summary>
    private static void EndAnother(string request)
    {
        if (OwnerOf(ReadyFile) is not { } owner || owner == request || OwnerOf(StopFile) == owner) return;
        try { File.WriteAllText(StopFile, owner); }
        catch (IOException) { }   // the recorder is reading it: asked again at the next look
    }

    /// <summary>Whose a file is: its first line. Null when it is not there.</summary>
    private static string? OwnerOf(string file) => LinesOf(file) is { Count: > 0 } lines ? lines[0].Trim() : null;

    /// <summary>A file's lines; none when it is not there. Read so that the listener can still write it or take it away.</summary>
    private static List<string> LinesOf(string file)
    {
        var lines = new List<string>();
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line) lines.Add(line);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { lines.Clear(); }   // not there, or going
        return lines;
    }

    public void Dispose()
    {
        // Asked and taken, Narrator may still be starting: it is told to end all the same.
        bool isTaken = !File.Exists(StartFile);
        File.Delete(StartFile);
        if (isTaken) File.WriteAllText(StopFile, _request);
        // Said, not thrown: an exception here would replace the test's own.
        if (!Retry.WhileFalse(() => OwnerOf(ReadyFile) != _request, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result)
            Console.WriteLine("Narrator was asked to end and did not.");
    }

    /// <summary>
    /// One step: does it, waits until the control is in the state it should be in
    /// and Narrator has said so, and fails with the step, the words expected, the
    /// words heard and the app's state.
    /// </summary>
    /// <param name="what">The step, as a person would say it: "Space on Unit 1".</param>
    /// <param name="change">What the step does to the control.</param>
    /// <param name="control">Finds the control the words are about.</param>
    /// <param name="name">What it must be called aloud.</param>
    /// <param name="tick">Whether it is ticked; null for a control with no box.</param>
    /// <param name="open">Whether it is open; null for a control that does not open.</param>
    public void Step(string what, SpokenChange change, Action act, Func<AutomationElement?> control, string name, SpokenTick? tick, bool? open = null)
    {
        bool isAViewOpening = change == SpokenChange.ViewOpened;
        // Written by UI Automation's own threads, read by this one.
        var told = new ConcurrentQueue<Telling>();
        using IDisposable? listening = isAViewOpening ? null : Listen(change, control, told);
        long start = Length();
        _fromBefore = _from;
        FromHere(start);
        act();
        string wrong = "";
        bool isAsked = false;
        long askedFrom = 0;
        long? thereFrom = null;
        DateTime? toldAt = null;
        var silentFor = new System.Diagnostics.Stopwatch();
        bool isRight = Retry.WhileFalse(() =>
        {
            try
            {
                wrong = WhatIsWrongInTheApp(control(), name, tick, open);
                if (wrong.Length > 0) return false;
                // What a view's opening passes on its way, the menu say, is said truly: only what comes once the keyboard is there can be a wrong name.
                thereFrom ??= isAViewOpening ? Length() : _from;
                if (!isAViewOpening)
                {
                    toldAt ??= WhenWindowsWasTold(control(), change, tick, open, told);
                    if (toldAt is null) wrong = $"Windows was not told of \"{name}\": {WhatToTell(change, tick, open)}";
                    if (wrong.Length > 0) return false;
                }
                List<string> saidSoFar = SaidSince(_from);
                wrong = SpokenWords.WhatIsMissing(change, name, tick, open, saidSoFar);
                if (wrong.Length == 0) return true;
                // From here on only Narrator owes anything. Silence is asked about; a wrong word is not.
                if (!silentFor.IsRunning) silentFor.Restart();
                bool isSilent = SpokenWords.IsSilent(name, saidSoFar, SaidSince(thereFrom.Value, isAsked ? askedFrom : null));
                if (isSilent && silentFor.Elapsed >= AskAgainAfter && OwnerOf(ReadyFile) == _request)
                {
                    if (!isAsked) askedFrom = Length();
                    isAsked = true;
                    Ask();
                    silentFor.Restart();
                }
            }
            catch (Exception error) { wrong = "the last look failed: " + error.Message; }
            return false;
        }, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result;

        DateTime endedAt = DateTime.Now;
        List<string> said = SaidSince(_from);
        string state = StateOf(control);
        List<string> unasked = isAsked ? SaidSince(_from, askedFrom) : said;
        string times = $"  TOLD   {(isAViewOpening ? "not asked of a view's opening" : Since(toldAt))}\n  DONE   {Since(endedAt)}\n";
        WriteDown(what, times + $"  STATE  {state}\n", SaidSince(start, _from), unasked, isAsked ? SaidSince(askedFrom) : null);
        _steps.Add((change, isAsked));
        if (isRight) return;
        string heard = said.Count == 0 ? "(nothing)" : string.Join(" / ", said);
        string asked = isAsked ? " Narrator was asked where the keyboard is." : "";
        string ended = OwnerOf(ReadyFile) == _request ? "" : " Narrator was no longer running.";
        throw new Xunit.Sdk.XunitException($"{what}: {wrong}. Heard: {heard}.{asked} The app: {state}.{ended}");
    }

    /// <summary>
    /// The end of a test: of each kind of step it had, Narrator said at least one
    /// with no asking. A change that Narrator never says by itself is a fault a
    /// teacher would meet, and asking would hide it. So a view is opened more than
    /// once in a test, with another step between: the step after an asked one does
    /// not count as said by itself, for Narrator's second answer may fall into it.
    /// </summary>
    public void SaidByItself()
    {
        string wrong = SpokenWords.NeverSaidByItself(_steps);
        if (wrong.Length > 0) throw new Xunit.Sdk.XunitException(wrong);
    }

    /// <summary>
    /// The step just done made Narrator say these words no more than once. A second
    /// saying can come behind the words the step waited for, so this watches for it
    /// (<see cref="DrivenApp.StaysSo"/>); one that comes later still is
    /// <see cref="TheStepBeforeSaidNoMoreThanOnce"/>'s. True when they were heard once
    /// and nobody asked for them. When Narrator was asked, in this step or the one
    /// before, its answers are among the words, and only one string that holds them
    /// twice is a fault.
    /// </summary>
    public bool SaidNoMoreThanOnce(string words)
    {
        bool isAsked = WasAskedInTheLast(2);
        int times = 0;
        try { DrivenApp.StaysSo(() => (times = SpokenWords.TimesSaid(words, SaidSince(_from), isAsked)) <= 1, $"Narrator said \"{words}\" more than once"); }
        catch (InvalidOperationException error)
        {
            throw new Xunit.Sdk.XunitException($"{error.Message}. Heard: {string.Join(" / ", SaidSince(_from))}");
        }
        return !isAsked && times == 1;
    }

    /// <summary>
    /// The step BEFORE the one just done made Narrator say these words no more than
    /// once, up to now. That the next step has been heard is what was waited for, so
    /// a late second saying is not lost. Only for words the next step has no cause to say.
    /// </summary>
    public void TheStepBeforeSaidNoMoreThanOnce(string words)
    {
        List<string> said = SaidSince(_fromBefore);
        if (SpokenWords.TimesSaid(words, said, WasAskedInTheLast(3)) > 1)
            throw new Xunit.Sdk.XunitException($"Narrator said \"{words}\" more than once, by the end of the next step. Heard: {string.Join(" / ", said)}");
    }

    private bool WasAskedInTheLast(int steps)
    {
        for (int index = Math.Max(0, _steps.Count - steps); index < _steps.Count; index++)
            if (_steps[index].IsAsked) return true;
        return false;
    }

    private static string WhatIsWrongInTheApp(AutomationElement? element, string name, SpokenTick? tick, bool? open)
    {
        if (element is null) return $"\"{name}\" is not on screen";
        if (!element.Properties.HasKeyboardFocus.ValueOrDefault) return $"the keyboard is not on \"{name}\"";
        if (tick is not null && TickOf(element) is var real && real != tick) return $"the app has \"{name}\" {real}, not {tick}";
        if (open is { } wanted && OpenOf(element) != wanted) return $"the app does not have \"{name}\" {SpokenWords.Expected(wanted)}";
        return "";
    }

    /// <summary>One thing Windows was told: when, of which control, and what.</summary>
    private sealed record Telling(DateTime At, AutomationElement Element, string What);

    /// <summary>
    /// When Plantoir told Windows what this step owes, or null when it has not:
    /// that the keyboard came to the control, that its tick changed, that it
    /// opened or closed. A screen reader can say a change only when it is told.
    /// </summary>
    private static DateTime? WhenWindowsWasTold(AutomationElement? element, SpokenChange change, SpokenTick? tick, bool? open, ConcurrentQueue<Telling> told)
    {
        string what = WhatToTell(change, tick, open);
        foreach (Telling telling in told)
            if (telling.What == what && IsTheSame(telling.Element, element)) return telling.At;
        return null;
    }

    private static string WhatToTell(SpokenChange change, SpokenTick? tick, bool? open) => change switch
    {
        SpokenChange.Ticked => ToldOfATick(tick),
        SpokenChange.Opened => ToldOfOpening(open),
        _ => TheKeyboard,
    };

    private static bool IsTheSame(AutomationElement one, AutomationElement? other)
    {
        try { return other is not null && one.Properties.AutomationId.Value == other.Properties.AutomationId.Value; }
        catch (Exception) { return false; }   // gone before it could be asked its name
    }

    private const string TheKeyboard = "the keyboard is on it";
    private static string ToldOfATick(SpokenTick? tick) => $"its tick is {tick}";
    private static string ToldOfOpening(bool? open) => open == true ? "it is open" : "it is closed";

    /// <summary>
    /// Listens, for one step, to what Windows is told of it. No more than that
    /// is listened to, and nothing is asked of Plantoir while it is telling:
    /// every listener is one more that Plantoir waits for, as it waits for Narrator.
    /// </summary>
    private IDisposable Listen(SpokenChange change, Func<AutomationElement?> control, ConcurrentQueue<Telling> told)
    {
        var automation = (_app ?? throw new InvalidOperationException("GivesTheFrontTo comes before the first step")).Window.Automation;
        if (change == SpokenChange.Reached) return automation.RegisterFocusChangedEvent(element => told.Enqueue(new Telling(DateTime.Now, element, TheKeyboard)));
        AutomationElement element = control() ?? throw new InvalidOperationException("the control is not on screen before its step");
        bool isATick = change == SpokenChange.Ticked;
        var property = isATick ? automation.PropertyLibrary.Toggle.ToggleState : automation.PropertyLibrary.ExpandCollapse.ExpandCollapseState;
        return element.RegisterPropertyChangedEvent(TreeScope.Element, (sender, _, value) =>
        {
            DateTime at = DateTime.Now;
            int number = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            told.Enqueue(new Telling(at, sender, isATick ? ToldOfATick(TickFor((ToggleState)number))
                                                         : ToldOfOpening((ExpandCollapseState)number == ExpandCollapseState.Expanded)));
        }, property);
    }

    private static SpokenTick TickOf(AutomationElement element) => TickFor(element.Patterns.Toggle.Pattern.ToggleState.Value);

    private static SpokenTick TickFor(ToggleState state) => state switch
    {
        ToggleState.On => SpokenTick.On,
        ToggleState.Off => SpokenTick.Off,
        _ => SpokenTick.Mixed,
    };

    private static bool OpenOf(AutomationElement element) =>
        element.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value == ExpandCollapseState.Expanded;

    /// <summary>The control as the app has it, for the step's text and a failure's message.</summary>
    private static string StateOf(Func<AutomationElement?> control)
    {
        try
        {
            if (control() is not { } element) return "the control is not on screen";
            var state = new StringBuilder($"name=\"{element.Properties.Name.ValueOrDefault}\" type={element.Properties.ControlType.ValueOrDefault}");
            state.Append($" enabled={element.Properties.IsEnabled.ValueOrDefault} keyboard={element.Properties.HasKeyboardFocus.ValueOrDefault}");
            if (element.Patterns.Toggle.IsSupported) state.Append($" tick={element.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault}");
            if (element.Patterns.ExpandCollapse.IsSupported) state.Append($" open={element.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault}");
            if (element.Patterns.SelectionItem.IsSupported) state.Append($" selected={element.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault}");
            if (element.Properties.ItemStatus.ValueOrDefault is { Length: > 0 } status) state.Append($" status=\"{status}\"");
            return state.ToString();
        }
        catch (Exception error) { return "could not be read: " + error.Message; }
    }

    private void WriteDown(string what, string timesAndState, List<string> earlier, List<string> said, List<string>? afterAsking)
    {
        var text = new StringBuilder($"STEP   {what}\n  MOVED  {_movedAt.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)}\n{timesAndState}");
        foreach (string words in earlier) text.Append($"  EARLIER {words}\n");
        if (said.Count == 0) text.Append("  SAID   (nothing)\n");
        foreach (string words in said) text.Append($"  SAID   {words}\n");
        if (afterAsking is not null) text.Append("  ASKED  Narrator was silent, and was asked where the keyboard is\n");
        foreach (string words in afterAsking ?? []) text.Append($"  SAID   {words}\n");
        File.AppendAllText(_textFile, text.ToString(), new UTF8Encoding(false));
        File.AppendAllText(_keptFile, text.ToString(), new UTF8Encoding(false));
    }

    /// <summary>What is said from this place in the record on is the step's.</summary>
    private void FromHere(long place)
    {
        _from = place;
        _movedAt = DateTime.Now;
    }

    /// <summary>How long after the keyboard was moved that was.</summary>
    private string Since(DateTime? time) =>
        time is { } at ? (at - _movedAt).TotalSeconds.ToString("+0.00;-0.00", CultureInfo.InvariantCulture) + " s" : "never";

    private static long Length() => File.Exists(SpokenFile) ? new FileInfo(SpokenFile).Length : 0;

    /// <summary>
    /// The whole strings said since <paramref name="start"/>, up to <paramref name="until"/>
    /// when that is given. The listener may be writing another.
    /// </summary>
    private static List<string> SaidSince(long start, long? until = null)
    {
        var said = new List<string>();
        if (!File.Exists(SpokenFile)) return said;
        using var stream = new FileStream(SpokenFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long stop = until ?? stream.Length;
        if (stop <= start) return said;
        var bytes = new byte[stop - start];
        stream.Position = start;
        stream.ReadExactly(bytes);
        string text = Encoding.UTF8.GetString(bytes);
        int end = text.LastIndexOf('\n');
        if (end < 0) return said;
        foreach (string line in text[..end].Split('\n'))
            if (SpokenWords.WordsOf(line) is { Length: > 0 } words) said.Add(words);
        return said;
    }

    // ---- The front, and the keyboard ----------------------------------------

    /// <summary>
    /// Puts Plantoir in front before a test's first click. The listener has
    /// already put Narrator's own windows out of the way (Windows lets no
    /// ordinary program do that); if one is in front all the same, this says so.
    /// </summary>
    public void GivesTheFrontTo(DrivenApp app)
    {
        _app = app;
        try { app.BringToFront(); }
        catch (InvalidOperationException error)
        {
            throw new Xunit.Sdk.XunitException("Before the test began, Plantoir could not be put in front, so nothing was tested: " + error.Message);
        }
    }

    /// <summary>Gives a control the keyboard as a program does. Only what is said after that counts for the step.</summary>
    public void PutTheKeyboardOn(DrivenApp app, Func<AutomationElement?> control, string describedAs)
    {
        CopyAPageEscapeUiTests.Front(app);
        AutomationElement? found = null;
        DrivenApp.Until(() => (found = control()) is not null, $"{describedAs} never appeared");
        FromHere(Length());
        DrivenApp.FocusOn(found!, describedAs);
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);

    /// <summary>
    /// A key as a real keyboard sends it, with Plantoir in front. FlaUI sends an
    /// arrow as the number pad's, and a screen reader takes those as commands of
    /// its own (found 2026-12-27). Only what is said after it counts for the step.
    /// </summary>
    public void Press(DrivenApp app, VirtualKeyShort key)
    {
        const uint extended = 1, up = 2;
        CopyAPageEscapeUiTests.Front(app);
        bool isAnArrow = key is VirtualKeyShort.UP or VirtualKeyShort.DOWN or VirtualKeyShort.LEFT or VirtualKeyShort.RIGHT;
        byte code = (byte)key, scan = (byte)MapVirtualKey((uint)key, 0);
        uint flags = isAnArrow ? extended : 0;
        FromHere(Length());
        keybd_event(code, scan, flags, UIntPtr.Zero);
        keybd_event(code, scan, flags | up, UIntPtr.Zero);
    }

    /// <summary>How long Narrator may be silent of what Windows was told before it is asked. Not a wait for anything to settle: words that come later still count.</summary>
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Asks Narrator to say the control the keyboard is on, by its own commands:
    /// Narrator key + [ ("Move Narrator cursor to system cursor") and Narrator
    /// key + Tab ("Read item"). Microsoft, "Appendix B: Narrator keyboard commands
    /// and touch gestures", read 2027-01-01. Narrator takes both keys; Plantoir
    /// gets neither.
    /// </summary>
    private static void Ask()
    {
        const byte insert = 0x2D, leftBracket = 0xDB, tab = 0x09;
        const uint extended = 1, up = 2;
        byte insertScan = (byte)MapVirtualKey(insert, 0);
        foreach (byte key in new[] { leftBracket, tab })
        {
            byte scan = (byte)MapVirtualKey(key, 0);
            keybd_event(insert, insertScan, extended, UIntPtr.Zero);
            keybd_event(key, scan, 0, UIntPtr.Zero);
            keybd_event(key, scan, up, UIntPtr.Zero);
            keybd_event(insert, insertScan, extended | up, UIntPtr.Zero);
        }
    }
}
