using System.Diagnostics;
using Microsoft.Win32;

namespace Plantoir.UiTests;

/// <summary>
/// A run killed while Windows' text size is changed leaves nothing behind
/// (#801, M5). Plain facts, not [UiFact]s: each has a registry key and a file
/// of its own, and the real setting is never written here.
/// </summary>
public sealed class WindowsTextSizeTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _key = @"Software\Plantoir-ui-tests-" + Guid.NewGuid().ToString("N");
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-text-size").FullName;
    private readonly WindowsTextSize _size;

    // MARK: - Computed properties

    private string SavedIn => Path.Combine(_folder, "before.txt");

    private object? Now
    {
        get
        {
            using RegistryKey? settings = Registry.CurrentUser.OpenSubKey(_key);
            return settings?.GetValue(WindowsTextSize.ValueName);
        }
    }

    // MARK: - Initializer

    public WindowsTextSizeTests() => _size = new WindowsTextSize(_key, SavedIn);

    // MARK: - Functions

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        Directory.Delete(_folder, recursive: true);
    }

    private void Set(int? size)
    {
        using RegistryKey settings = Registry.CurrentUser.CreateSubKey(_key);
        if (size is { } percent) settings.SetValue(WindowsTextSize.ValueName, percent, RegistryValueKind.DWord);
    }

    /// <summary>What a run that comes after a killed one does: this project as it loads, or run-ui-tests.ps1.</summary>
    private void TheNextRunBegins(bool isTheScript)
    {
        if (!isTheScript)
        {
            new WindowsTextSize(_key, SavedIn).PutBack();
            return;
        }
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "PutTextSizeBack.ps1"))) folder = Path.GetDirectoryName(folder);
        Assert.True(folder is not null, "no PutTextSizeBack.ps1 above the tests");
        var info = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (string word in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(folder!, "PutTextSizeBack.ps1"), "-Key", _key, "-SavedIn", SavedIn })
            info.ArgumentList.Add(word);
        using Process script = Process.Start(info)!;
        string problems = script.StandardError.ReadToEnd();
        script.WaitForExit();
        Assert.True(script.ExitCode == 0 && problems.Trim().Length == 0, problems);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(150, false)]
    [InlineData(null, true)]
    [InlineData(150, true)]
    public void AKilledRunsTextSizeIsPutBackByTheNext(int? before, bool isTheScript)
    {
        Set(before);
        _size.Change(225);   // and the run is killed here
        Assert.Equal(225, Now);

        TheNextRunBegins(isTheScript);
        Assert.Equal((object?)before, Now);
        Assert.False(File.Exists(SavedIn));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithNothingLeftBehindTheSettingIsNotTouched(bool isTheScript)
    {
        Set(175);
        TheNextRunBegins(isTheScript);
        Assert.Equal(175, Now);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(150)]
    public void AKilledRunsSizeIsNeverTakenForTheComputersOwn(int? before)
    {
        Set(before);
        _size.Change(225);   // killed
        new WindowsTextSize(_key, SavedIn).During(225, () => Assert.Equal(225, Now));
        Assert.Equal((object?)before, Now);
    }

    [Fact]
    public void ATestThatFailsPutsItBack()
    {
        Set(150);
        Assert.Throws<InvalidOperationException>(() => _size.During(225, () => throw new InvalidOperationException()));
        Assert.Equal(150, Now);
        Assert.False(File.Exists(SavedIn));
    }

    [Fact]
    public void ItNeedsASwitchOfItsOwn()
    {
        Assert.Contains(TextSizeFactAttribute.Switch, TextSizeFactAttribute.WhyNotHere(null));
        Assert.NotNull(TextSizeFactAttribute.WhyNotHere("0"));
        Assert.Null(TextSizeFactAttribute.WhyNotHere("1"));
    }
}
