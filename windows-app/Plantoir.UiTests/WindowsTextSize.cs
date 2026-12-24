using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Win32;

namespace Plantoir.UiTests;

/// <summary>
/// Windows' own "Text size" (Settings, Accessibility), changed for the length
/// of one test and always put back. The setting belongs to the computer, not to
/// the run, and a <c>finally</c> does not run when the test host is killed, so
/// the earlier value is saved in a file first. Whoever comes next puts it back:
/// this project as it is loaded, before any test, and as its host ends;
/// <c>run-ui-tests.ps1</c> at its start and its end, through
/// <c>PutTextSizeBack.ps1</c>, which reads the same file.
/// </summary>
internal sealed class WindowsTextSize
{
    // MARK: - Stored properties

    internal const string ValueName = "TextScaleFactor";

    /// <summary>What the file says when Windows had no value of its own, which is 100%.</summary>
    internal const string NoValue = "none";

    /// <summary>The real setting, its file outside every run's temporary folders.</summary>
    internal static readonly WindowsTextSize Real = new(
        @"Software\Microsoft\Accessibility",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir-ui-tests", "text-size-before.txt"));

    private readonly string _key;
    private readonly string _savedIn;

    // MARK: - Initializer

    /// <param name="key">Under HKEY_CURRENT_USER.</param>
    /// <param name="savedIn">The file that holds the earlier value while it is changed.</param>
    internal WindowsTextSize(string key, string savedIn)
    {
        _key = key;
        _savedIn = savedIn;
    }

    // MARK: - Functions

    [ModuleInitializer]
    internal static void PutBackAroundEveryRun()
    {
        Real.PutBack();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Real.PutBack();
    }

    /// <summary>Runs <paramref name="drive"/> with the text at <paramref name="percent"/>.</summary>
    internal void During(int percent, Action drive)
    {
        Change(percent);
        try { drive(); }
        finally { PutBack(); }
    }

    /// <summary>Saves the earlier value, then changes it. An earlier run's is put back first, so its size is never taken for the computer's own.</summary>
    internal void Change(int percent)
    {
        PutBack();
        using RegistryKey settings = Registry.CurrentUser.CreateSubKey(_key);
        string before = settings.GetValue(ValueName) is int size ? size.ToString(CultureInfo.InvariantCulture) : NoValue;
        Directory.CreateDirectory(Path.GetDirectoryName(_savedIn)!);
        // Whole or not at all: a file half written would lose the earlier value.
        string beside = _savedIn + ".writing";
        File.WriteAllText(beside, before);
        File.Move(beside, _savedIn, overwrite: true);
        settings.SetValue(ValueName, percent, RegistryValueKind.DWord);
    }

    /// <summary>If a run changed the size and did not put it back, puts it back. Otherwise nothing.</summary>
    internal void PutBack()
    {
        if (!File.Exists(_savedIn)) return;
        string before = File.ReadAllText(_savedIn).Trim();
        using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(_key))
        {
            if (int.TryParse(before, NumberStyles.None, CultureInfo.InvariantCulture, out int size)) settings.SetValue(ValueName, size, RegistryValueKind.DWord);
            else settings.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        File.Delete(_savedIn);
    }
}

/// <summary>
/// A window test that changes Windows' text size for the whole computer. It
/// needs a second switch besides <c>PLANTOIR_UI_TESTS</c>, which only a run in
/// a virtual machine sets (<c>win-proof.ps1</c>), so it never runs on the
/// physical PC or on a teacher's computer. <c>run-ui-tests.ps1</c> does not set
/// it.
/// </summary>
public sealed class TextSizeFactAttribute : FactAttribute
{
    internal const string Switch = "PLANTOIR_UI_TEXT_SIZE_IN_A_VM";

    public TextSizeFactAttribute() =>
        Skip = UiFactAttribute.WhySkipped ?? WhyNotHere(Environment.GetEnvironmentVariable(Switch));

    /// <summary>Why the text size may not be changed here, or null when it may.</summary>
    internal static string? WhyNotHere(string? theSwitch) =>
        theSwitch == "1" ? null : $"Changes Windows' text size for the whole computer: only in a virtual machine, with {Switch}=1.";
}
