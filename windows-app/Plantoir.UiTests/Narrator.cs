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
/// <para><b>What a step asks.</b> The app's real state first, then that Narrator
/// said what the step owes (<see cref="SpokenChange"/>). Whatever else it said of
/// the control by then must be true as well: the last state said is the real one.
/// It waits for the words, never for a time, so it stops listening when they are
/// right: a wrong state said just after that is at the start of the next step's
/// text, for the reader of the texts to find. Strings said with no key press (an
/// announcement) come in any order, so nothing is asked of them; they are in
/// the step's text all the same.</para>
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
/// over, beside the recorder's own list of what was said and what the app told
/// Windows, each with its time.</para>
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
    private string _movedAt = "";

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
        long start = Length();
        FromHere(start);
        act();
        string wrong = "";
        bool isRight = Retry.WhileFalse(() =>
        {
            try { wrong = WhatIsWrong(control(), SaidSince(_from), change, name, tick, open); }
            catch (Exception error) { wrong = "the last look failed: " + error.Message; }
            return wrong.Length == 0;
        }, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result;

        List<string> said = SaidSince(_from);
        string state = StateOf(control);
        WriteDown(what, state, SaidSince(start, _from), said);
        if (isRight) return;
        string heard = said.Count == 0 ? "(nothing)" : string.Join(" / ", said);
        string ended = OwnerOf(ReadyFile) == _request ? "" : " Narrator was no longer running.";
        throw new Xunit.Sdk.XunitException($"{what}: {wrong}. Heard: {heard}. The app: {state}.{ended}");
    }

    private static string WhatIsWrong(AutomationElement? element, List<string> said, SpokenChange change, string name, SpokenTick? tick, bool? open)
    {
        if (element is null) return $"\"{name}\" is not on screen";
        if (!element.Properties.HasKeyboardFocus.ValueOrDefault) return $"the keyboard is not on \"{name}\"";
        if (tick is not null && TickOf(element) is var real && real != tick) return $"the app has \"{name}\" {real}, not {tick}";
        if (open is { } wanted && OpenOf(element) != wanted) return $"the app does not have \"{name}\" {SpokenWords.Expected(wanted)}";

        if (change == SpokenChange.Reached && !SpokenWords.Names(name, said))
        {
            string? other = SpokenWords.LastControl(said);
            string instead = other is null ? "nor any other control" : $"but \"{other}\"";
            return $"Narrator did not say \"{name}\", {instead}";
        }
        if (tick is not { } ticked) return "";
        SpokenTick? tickSaid = SpokenWords.LastTick(name, said);
        bool owesTheTick = change != SpokenChange.Opened;
        if (tickSaid != ticked && (owesTheTick || tickSaid is not null))
            return $"Narrator should say {SpokenWords.Expected(ticked)} of \"{name}\", and said {tickSaid?.ToString() ?? "neither that nor another state"}";
        if (open is not { } isOpen) return "";
        bool? openSaid = SpokenWords.LastOpen(name, said);
        bool owesOpen = change != SpokenChange.Ticked;
        if (openSaid != isOpen && (owesOpen || openSaid is not null))
            return $"Narrator should say {SpokenWords.Expected(isOpen)} of \"{name}\"";
        return "";
    }

    private static SpokenTick TickOf(AutomationElement element) => element.Patterns.Toggle.Pattern.ToggleState.Value switch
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

    private void WriteDown(string what, string state, List<string> earlier, List<string> said)
    {
        var text = new StringBuilder($"STEP   {what}\n  MOVED  {_movedAt}\n  STATE  {state}\n");
        foreach (string words in earlier) text.Append($"  EARLIER {words}\n");
        if (said.Count == 0) text.Append("  SAID   (nothing)\n");
        foreach (string words in said) text.Append($"  SAID   {words}\n");
        File.AppendAllText(_textFile, text.ToString(), new UTF8Encoding(false));
        File.AppendAllText(_keptFile, text.ToString(), new UTF8Encoding(false));
    }

    /// <summary>What is said from this place in the record on is the step's.</summary>
    private void FromHere(long place)
    {
        _from = place;
        _movedAt = DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
    }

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
    public static void GivesTheFrontTo(DrivenApp app)
    {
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
}
