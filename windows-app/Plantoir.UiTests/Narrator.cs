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
/// <c>spoken-narrator.txt</c>, and <c>narrator-stop</c> asks for the end.</para>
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
/// <para>Each step is also written to <c>C:\sr\spoken\(test).txt</c>: the key, the
/// app's state and every string, for a reader to look for what no rule asks.</para>
/// </remarks>
public sealed class Narrator : IDisposable
{
    private const string Folder = @"C:\sr";
    internal const string ListeningFile = Folder + @"\narrator-listening";
    private const string StartFile = Folder + @"\narrator-start", ReadyFile = Folder + @"\narrator-ready",
                         StopFile = Folder + @"\narrator-stop", FailedFile = Folder + @"\narrator-failed",
                         SpokenFile = Folder + @"\spoken-narrator.txt";

    /// <summary>Narrator's start, and the opening of its Speech recap, which is asked for more than once.</summary>
    private static readonly TimeSpan StartsWithin = TimeSpan.FromMinutes(3);

    internal static bool IsListenedFor => File.Exists(ListeningFile);

    private readonly string _textFile;

    private Narrator(string textFile) => _textFile = textFile;

    /// <summary>Starts Narrator afresh, with nothing said yet. Dispose ends it.</summary>
    public static Narrator Started(string test)
    {
        string texts = Path.Combine(Folder, "spoken");
        Directory.CreateDirectory(texts);
        string textFile = Path.Combine(texts, test + ".txt");
        File.Delete(textFile);
        File.Delete(FailedFile);
        var narrator = new Narrator(textFile);
        File.WriteAllText(StartFile, test);
        bool isAnswered = Retry.WhileFalse(() => File.Exists(ReadyFile) || File.Exists(FailedFile), StartsWithin, TimeSpan.FromMilliseconds(200)).Result;
        if (isAnswered && File.Exists(ReadyFile)) return narrator;
        string why = File.Exists(FailedFile) ? File.ReadAllText(FailedFile).Trim() : "the listener never answered";
        narrator.Dispose();
        throw new Xunit.Sdk.XunitException("Narrator was not started: " + why);
    }

    public void Dispose()
    {
        // Asked and taken, Narrator may still be starting: it is told to end all the same.
        bool isTaken = !File.Exists(StartFile);
        File.Delete(StartFile);
        if (isTaken) File.WriteAllText(StopFile, "");
        if (!File.Exists(ReadyFile)) return;
        // Said, not thrown: an exception here would replace the test's own.
        if (!Retry.WhileFalse(() => !File.Exists(ReadyFile), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result)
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
    /// <param name="tick">Whether it is ticked.</param>
    /// <param name="open">Whether it is open; null for a control that does not open.</param>
    public void Step(string what, SpokenChange change, Action act, Func<AutomationElement?> control, string name, SpokenTick tick, bool? open = null)
    {
        long start = Length();
        act();
        string wrong = "";
        bool isRight = Retry.WhileFalse(() =>
        {
            try { wrong = WhatIsWrong(control(), SaidSince(start), change, name, tick, open); }
            catch (Exception error) { wrong = "the last look failed: " + error.Message; }
            return wrong.Length == 0;
        }, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result;

        List<string> said = SaidSince(start);
        string state = StateOf(control);
        WriteDown(what, state, said);
        if (isRight) return;
        string heard = said.Count == 0 ? "(nothing)" : string.Join(" / ", said);
        string ended = File.Exists(ReadyFile) ? "" : " Narrator was no longer running.";
        throw new Xunit.Sdk.XunitException($"{what}: {wrong}. Heard: {heard}. The app: {state}.{ended}");
    }

    private static string WhatIsWrong(AutomationElement? element, List<string> said, SpokenChange change, string name, SpokenTick tick, bool? open)
    {
        if (element is null) return $"\"{name}\" is not on screen";
        if (TickOf(element) is var real && real != tick) return $"the app has \"{name}\" {real}, not {tick}";
        if (open is { } wanted && OpenOf(element) != wanted) return $"the app does not have \"{name}\" {SpokenWords.Expected(wanted)}";

        if (change == SpokenChange.Reached && !SpokenWords.Names(name, said)) return $"Narrator did not say \"{name}\"";
        SpokenTick? tickSaid = SpokenWords.LastTick(name, said);
        bool owesTheTick = change != SpokenChange.Opened;
        if (tickSaid != tick && (owesTheTick || tickSaid is not null))
            return $"Narrator should say {SpokenWords.Expected(tick)} of \"{name}\", and said {tickSaid?.ToString() ?? "neither that nor another state"}";
        if (open is not { } isOpen) return "";
        bool? openSaid = SpokenWords.LastOpen(name, said);
        bool owesOpen = change != SpokenChange.Ticked;
        if (openSaid != isOpen && (owesOpen || openSaid is not null))
            return $"Narrator should say {SpokenWords.Expected(isOpen)} of \"{name}\"";
        return "";
    }

    private static SpokenTick? TickOf(AutomationElement element) => element.Patterns.Toggle.Pattern.ToggleState.Value switch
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

    private void WriteDown(string what, string state, List<string> said)
    {
        var text = new StringBuilder($"STEP   {what}\n  STATE  {state}\n");
        if (said.Count == 0) text.Append("  SAID   (nothing)\n");
        foreach (string words in said) text.Append($"  SAID   {words}\n");
        File.AppendAllText(_textFile, text.ToString(), new UTF8Encoding(false));
    }

    private static long Length() => File.Exists(SpokenFile) ? new FileInfo(SpokenFile).Length : 0;

    /// <summary>The whole strings said since <paramref name="start"/>. The listener may be writing another.</summary>
    private static List<string> SaidSince(long start)
    {
        var said = new List<string>();
        if (!File.Exists(SpokenFile)) return said;
        using var stream = new FileStream(SpokenFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Position = start;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string text = reader.ReadToEnd();
        int end = text.LastIndexOf('\n');
        if (end < 0) return said;
        foreach (string line in text[..end].Split('\n'))
            if (SpokenWords.WordsOf(line) is { Length: > 0 } words) said.Add(words);
        return said;
    }

    // ---- Keys ---------------------------------------------------------------

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);

    /// <summary>
    /// A key as a real keyboard sends it, with Plantoir in front. FlaUI sends an
    /// arrow as the number pad's, and a screen reader takes those as commands of
    /// its own (found 2026-12-27).
    /// </summary>
    public static void Press(DrivenApp app, VirtualKeyShort key)
    {
        const uint extended = 1, up = 2;
        CopyAPageEscapeUiTests.Front(app);
        bool isAnArrow = key is VirtualKeyShort.UP or VirtualKeyShort.DOWN or VirtualKeyShort.LEFT or VirtualKeyShort.RIGHT;
        byte code = (byte)key, scan = (byte)MapVirtualKey((uint)key, 0);
        uint flags = isAnArrow ? extended : 0;
        keybd_event(code, scan, flags, UIntPtr.Zero);
        keybd_event(code, scan, flags | up, UIntPtr.Zero);
    }
}
