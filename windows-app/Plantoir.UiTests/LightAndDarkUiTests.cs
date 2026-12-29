using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.Tools;
using Microsoft.Win32;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1029: the one orange follows the PC between light and dark while Plantoir
/// is open, on the sidebar's warning triangle. The colours and who wears them
/// are <c>StatusColourTests</c>. And the signs in the bars, in light, dark and a
/// contrast theme.
/// </summary>
[Collection("drives the real app")]
public class LightAndDarkUiTests
{
    private const string Code = "MPM2D";
    private const string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string ThemeValue = "AppsUseLightTheme";

    // App.xaml's StatusWarningBrush and StatusBlockingBrush.
    private static readonly Color OrangeInLight = ColorTranslator.FromHtml("#A84300");
    private static readonly Color OrangeInDark = ColorTranslator.FromHtml("#FF9230");
    internal static readonly Color RedInLight = ColorTranslator.FromHtml("#BF0019");
    internal static readonly Color RedInDark = ColorTranslator.FromHtml("#FF8587");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr first, string second, uint flags, uint milliseconds, out IntPtr result);

    /// <summary>What Settings does when a person chooses Light or Dark: the value, then word of it to every window.</summary>
    private static void Choose(object? light)
    {
        using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(ThemeKey))
        {
            if (light is null) settings.DeleteValue(ThemeValue, throwOnMissingValue: false);
            else settings.SetValue(ThemeValue, light, RegistryValueKind.DWord);
        }
        SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "ImmersiveColorSet", 2, 2000, out _);
    }

    private static void SeedAProblem(string workspace)
    {
        string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var record = new JsonObject
        {
            ["version"] = 1, ["course"] = Code, ["section"] = 1, ["buildId"] = "B", ["builtAt"] = now, ["occasion"] = "preview",
            ["pagesShown"] = new JsonArray(), ["before"] = new JsonArray(), ["siteSaidComplete"] = true, ["alertKey"] = "B",
            ["changed"] = new JsonObject { ["new"] = new JsonArray("pageSettingsUnreadable|One"), ["gone"] = new JsonArray() },
            ["rows"] = new JsonArray(new JsonObject
            {
                ["id"] = "pageSettingsUnreadable|One", ["kind"] = "pageSettingsUnreadable", ["page"] = "One", ["reason"] = "", ["item"] = "One",
                ["sentence"] = "The settings at the top of One could not be read.", ["detail"] = "", ["fixable"] = false, ["prompt"] = "p",
                ["from"] = "build", ["firstSeen"] = now, ["lastSeen"] = now,
            }),
        };
        string path = SectionProblemsRecord.PathFor(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                         FolderContainers.FolderIdentifier(workspace)), Code, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, record.ToJsonString(), new UTF8Encoding(false));
    }

    [ThemeFact]
    public void TheSidebarsTriangleChangesItsOrangeWithThePc()
    {
        object? before;
        using (RegistryKey? settings = Registry.CurrentUser.OpenSubKey(ThemeKey)) before = settings?.GetValue(ThemeValue);
        Choose(1);
        try
        {
            using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" }, config =>
            {
                config["num_sections"] = 2;
                config["section_numbers"] = new JsonArray(1, 2);
            }), beforeLaunch: SeedAProblem);
            // Section 2 has no problem, so the triangle on Section 1's row is the only orange in the window.
            app.SelectSection(Code, 2);
            app.Find($"problemsBadge-{Code}-section1", "Section 1's triangle");

            int now = 0, other = 0;
            bool Wears(Color orange, Color not) =>
                Retry.WhileFalse(() => (now = WindowPicture.Pixels(app.Window, orange)) > 0 & (other = WindowPicture.Pixels(app.Window, not)) == 0,
                                 DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;

            bool light = Wears(OrangeInLight, OrangeInDark);
            WindowPicture.IfAsked(app.Window, "triangle-in-light");
            Assert.True(light, $"in light: {now} pixels of the light orange, {other} of the dark one");

            Choose(0);
            bool dark = Wears(OrangeInDark, OrangeInLight);
            WindowPicture.IfAsked(app.Window, "triangle-in-dark");
            Assert.True(dark, $"after the change to dark: {now} pixels of the dark orange, {other} of the light one");
        }
        finally { Choose(before); }
    }

    // ---- The signs in the bars (ruling 257.4) --------------------------------

    /// <summary>
    /// A section with an orange bar and a red one: Plantoir did not start last
    /// night's scheduled deploy, and no Account ID is saved, so Deploy is greyed.
    /// The red bar's sign is the only red in the window.
    /// </summary>
    private static DrivenApp OnASectionWithBothBars()
    {
        var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" },
                                                               config => config["deploy_target"] = "cloudflare_pages"));
        ScheduledPublishOutcome.Record(Path.Combine(app.StateDirectory, "scheduled", "unanswered"),
            Code, 1, ScheduledPublishOutcome.Kind.TooLateToRun, "Cloudflare Pages", app.WorkspacePath);
        app.SelectSection(Code, 1);
        app.Find("scheduledPublishNotice", "the orange bar");
        app.Find("deployAccountNeedNotice", "the red bar");
        return app;
    }

    [ThemeFact]
    public void ABarsSignChangesItsRedWithThePc()
    {
        object? before;
        using (RegistryKey? settings = Registry.CurrentUser.OpenSubKey(ThemeKey)) before = settings?.GetValue(ThemeValue);
        Choose(1);
        try
        {
            using var app = OnASectionWithBothBars();
            int now = 0, other = 0;
            bool Wears(Color red, Color not) =>
                Retry.WhileFalse(() => (now = WindowPicture.Pixels(app.Window, red)) > 0 & (other = WindowPicture.Pixels(app.Window, not)) == 0,
                                 DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;

            bool light = Wears(RedInLight, RedInDark);
            WindowPicture.IfAsked(app.Window, "bars-in-light");
            Assert.True(light, $"in light: {now} pixels of the light red, {other} of the dark one");

            Choose(0);
            bool dark = Wears(RedInDark, RedInLight);
            WindowPicture.IfAsked(app.Window, "bars-in-dark");
            Assert.True(dark, $"after the change to dark: {now} pixels of the dark red, {other} of the light one");
        }
        finally { Choose(before); }
    }

    // ---- A whole part of Plantoir that cannot be shown (ruling 288.5) --------

    /// <summary>The circle above "Unit Plans Can't Be Shown" changes with the PC; Help's and the map's are made by the same line of code.</summary>
    [ThemeFact]
    public void TheCircleAboveUnitPlansCannotBeShownChangesItsRedWithThePc()
    {
        object? before;
        using (RegistryKey? settings = Registry.CurrentUser.OpenSubKey(ThemeKey)) before = settings?.GetValue(ThemeValue);
        Choose(1);
        try
        {
            CannotBeShownUiTests.WithUnitPlansThatCannotBeShown((app, title) =>
            {
                foreach (var (light, name, red, other) in new[] { (1, "light", RedInLight, RedInDark), (0, "dark", RedInDark, RedInLight) })
                {
                    Choose(light);
                    bool wears = Retry.WhileFalse(() => WindowPicture.PixelsJustAbove(app.Window, title, red) > 0
                                                        && WindowPicture.PixelsJustAbove(app.Window, title, other) == 0,
                                                  DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;
                    WindowPicture.IfAsked(app.Window, "unit-plans-cannot-be-shown-in-" + name);
                    Assert.True(wears, $"in {name}: the circle is not in its red");
                }
            });
        }
        finally { Choose(before); }
    }

    /// <summary>With a contrast theme on the circle is drawn in the theme's own colours, as the other circles are: something is there, and none of Plantoir's four colours is.</summary>
    [ThemeFact]
    public void InAContrastThemeTheCircleAboveUnitPlansCannotBeShownIsInTheSystemsColours()
    {
        using IDisposable theme = ContrastTheme.TurnOn();
        CannotBeShownUiTests.WithUnitPlansThatCannotBeShown((app, title) =>
        {
            ContrastTheme.WaitUntilDrawn(app);
            bool drawn = Retry.WhileFalse(() => WindowPicture.PixelsJustAbove(app.Window, title, ContrastTheme.WindowText()) > 0
                                                || WindowPicture.PixelsJustAbove(app.Window, title, ContrastTheme.Highlight()) > 0,
                                          DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;
            WindowPicture.IfAsked(app.Window, "unit-plans-cannot-be-shown-in-a-contrast-theme");
            Assert.True(drawn, "the circle was never drawn in one of the theme's own colours");
            foreach (Color own in new[] { OrangeInLight, OrangeInDark, RedInLight, RedInDark })
                Assert.Equal(0, WindowPicture.PixelsJustAbove(app.Window, title, own));
        });
    }

    // ---- A deploy set for later that failed, in the list (ruling 278.2) ------

    /// <summary>
    /// Section 1's deploy set for later ended as <paramref name="ended"/> says,
    /// and Section 2 is the one open, so the mark on Section 1's row is the only
    /// warning or error in the window.
    /// </summary>
    private static DrivenApp WithAStoppedDeployInTheList(ScheduledPublishOutcome.Kind ended)
    {
        var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" }, config =>
        {
            config["num_sections"] = 2;
            config["section_numbers"] = new JsonArray(1, 2);
            EndToEnd.PublishesTo(Path.GetTempPath())(config);   // no account is needed, so no red bar
        }));
        ScheduledPublishOutcome.Record(Path.Combine(app.StateDirectory, "scheduled", "unanswered"),
            Code, 1, ended, "Netlify", app.WorkspacePath);
        app.SelectSection(Code, 2);
        // On the row, which Narrator reads, whether or not Windows lists a drawn
        // icon by itself.
        Assert.True(Retry.WhileFalse(() => SaysTheDeployStopped(app, ended), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300), ignoreException: true).Result,
                    "Section 1's row does not say whether its deploy failed or was not started");
        return app;
    }

    private static bool SaysTheDeployStopped(DrivenApp app, ScheduledPublishOutcome.Kind ended) =>
        app.Find($"sidebar-{Code}-section1", "Section 1's row").HelpText.StartsWith(
            SectionRowMarkWording.Stopped(ScheduledPublishOutcome.IsAFailure(ended)), StringComparison.Ordinal);

    [ThemeFact]
    public void AFailedDeploysCircleInTheListChangesItsRedWithThePcAndIsNoTriangle()
    {
        object? before;
        using (RegistryKey? settings = Registry.CurrentUser.OpenSubKey(ThemeKey)) before = settings?.GetValue(ThemeValue);
        Choose(1);
        try
        {
            using var app = WithAStoppedDeployInTheList(ScheduledPublishOutcome.Kind.DidNotFinish);
            foreach (var (light, name, red, other) in new[] { (1, "light", RedInLight, RedInDark), (0, "dark", RedInDark, RedInLight) })
            {
                Choose(light);
                bool wears = Retry.WhileFalse(() => WindowPicture.Pixels(app.Window, red) > 0 && WindowPicture.Pixels(app.Window, other) == 0,
                                              DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;
                WindowPicture.IfAsked(app.Window, "list-circle-in-" + name);
                Assert.True(wears, $"in {name}: the circle is not in its red");
                foreach (Color orange in new[] { OrangeInLight, OrangeInDark }) Assert.Equal(0, WindowPicture.Pixels(app.Window, orange));
            }
        }
        finally { Choose(before); }
    }

    /// <summary>A deploy that Plantoir did not start keeps the triangle.</summary>
    [ThemeFact]
    public void ADeployThatWasNotStartedKeepsTheTriangleInTheList()
    {
        object? before;
        using (RegistryKey? settings = Registry.CurrentUser.OpenSubKey(ThemeKey)) before = settings?.GetValue(ThemeValue);
        Choose(1);
        try
        {
            using var app = WithAStoppedDeployInTheList(ScheduledPublishOutcome.Kind.TooLateToRun);
            Assert.True(Retry.WhileFalse(() => WindowPicture.Pixels(app.Window, OrangeInLight) > 0,
                                         DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result, "the triangle is not in the list");
            Assert.Equal(0, WindowPicture.Pixels(app.Window, RedInLight));
        }
        finally { Choose(before); }
    }

    /// <summary>
    /// With a contrast theme on, the row's circle has none of Plantoir's four
    /// colours, both while its row is selected and while it is not. That it is
    /// there, and its shape, is for a person to see in the two pictures.
    /// </summary>
    [ThemeFact]
    public void InAContrastThemeTheListsCircleHasTheRowsOwnColour()
    {
        using IDisposable theme = ContrastTheme.TurnOn();
        using var app = WithAStoppedDeployInTheList(ScheduledPublishOutcome.Kind.DidNotFinish);
        ContrastTheme.WaitUntilDrawn(app);
        void LooksRight(string name)
        {
            WindowPicture.IfAsked(app.Window, name);
            Assert.True(SaysTheDeployStopped(app, ScheduledPublishOutcome.Kind.DidNotFinish), "the row no longer says so");
            foreach (Color own in new[] { OrangeInLight, OrangeInDark, RedInLight, RedInDark })
                Assert.Equal(0, WindowPicture.Pixels(app.Window, own));
        }
        LooksRight("list-circle-in-a-contrast-theme");
        app.SelectSection(Code, 1);
        app.Find("scheduledPublishNotice", "the section's bar");
        LooksRight("list-circle-on-a-selected-row-in-a-contrast-theme");
    }

    /// <summary>
    /// With a contrast theme on, each sign is in one of the theme's own colours,
    /// and none of Plantoir's four is in the window. Both signs ask for WinUI's
    /// highlight. The red bar's circle is a picture and is drawn in it. The
    /// orange bar's triangle is a glyph, and in a contrast theme WinUI draws text
    /// in the window-text colour, whatever its brush.
    /// </summary>
    [ThemeFact]
    public void InAContrastThemeTheBarsSignsAreInTheSystemsColours()
    {
        using IDisposable theme = ContrastTheme.TurnOn();
        using var app = OnASectionWithBothBars();
        ContrastTheme.WaitUntilDrawn(app);
        // A sign not yet drawn has none of the four colours either, so each is waited for.
        foreach (string bar in new[] { "scheduledPublishNotice", "deployAccountNeedNotice" })
        {
            bool drawn = Retry.WhileFalse(() => WindowPicture.PixelsInTheSignOf(app.Window, app.Find(bar, "the bar"), ContrastTheme.WindowText()) > 0
                                                || WindowPicture.PixelsInTheSignOf(app.Window, app.Find(bar, "the bar"), ContrastTheme.Highlight()) > 0,
                                          DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;
            if (!drawn)
            {
                WindowPicture.IfAsked(app.Window, "bars-in-a-contrast-theme-no-sign");
                ContrastTheme.IsStillOn();
            }
            Assert.True(drawn, $"the sign of {bar} was never drawn in the theme's window-text or highlight colour");
        }
        WindowPicture.IfAsked(app.Window, "bars-in-a-contrast-theme");
        foreach (Color own in new[] { OrangeInLight, OrangeInDark, RedInLight, RedInDark })
            Assert.Equal(0, WindowPicture.Pixels(app.Window, own));
    }

    /// <summary>A screen reader moving through the red bar meets its words and its button, and no picture without a name.</summary>
    [UiFact]
    public void TheRedBarsPictureIsNotReadOut()
    {
        using var app = OnASectionWithBothBars();
        var bar = app.Find("deployAccountNeedNotice", "the red bar");
        Assert.True(Retry.WhileFalse(() => WindowPicture.PixelsInTheSignOf(app.Window, bar, RedInLight) > 0
                                           || WindowPicture.PixelsInTheSignOf(app.Window, bar, RedInDark) > 0,
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result, "the red circle was never drawn");
        Assert.Empty(bar.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Image)));
    }
}

/// <summary>
/// Turns the computer's contrast theme on and off, as Settings does, and waits
/// for Windows each time: it can draw the theme after the setting is written.
/// Two tests that each turn it on run one after the other. With no wait between
/// the first's "off" and the second's "on", the second's pictures showed the
/// ordinary look (2026-12-28).
/// </summary>
internal static class ContrastTheme
{
    /// <summary>HCF_HIGHCONTRASTON.</summary>
    private const uint On = 1;

    private const uint Read = 0x0042;    // SPI_GETHIGHCONTRAST
    private const uint Write = 0x0043;   // SPI_SETHIGHCONTRAST
    private const uint TellEveryWindow = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrast { public uint Size; public uint Flags; public IntPtr Scheme; }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint size, ref HighContrast contrast, uint tell);

    [DllImport("user32.dll")]
    private static extern uint GetSysColor(int index);

    /// <summary>The theme's highlight colour, which an InfoBar's signs ask for (COLOR_HIGHLIGHT).</summary>
    public static Color Highlight() => SystemColour(13);

    /// <summary>The theme's colour for words, which a sign that is a glyph is drawn in (COLOR_WINDOWTEXT).</summary>
    public static Color WindowText() => SystemColour(8);

    /// <summary>What a window is filled with in the theme (COLOR_WINDOW).</summary>
    private static Color WindowColour() => SystemColour(5);

    /// <summary>One of Windows' colours as they are now; its red is the lowest byte.</summary>
    private static Color SystemColour(int index)
    {
        uint colour = GetSysColor(index);
        return Color.FromArgb((int)(colour & 0xFF), (int)(colour >> 8 & 0xFF), (int)(colour >> 16 & 0xFF));
    }

    /// <summary>The window's fill, its words' colour and the highlight: a contrast theme brings its own.</summary>
    private static string Colours() => $"{WindowColour()} {WindowText()} {Highlight()}";

    /// <summary>
    /// The contrast theme on, once Windows says that it is and its colours have
    /// come. Disposing puts back what was there, and waits for that too, so the
    /// next test starts from the ordinary look.
    /// </summary>
    public static IDisposable TurnOn()
    {
        uint before = Flags();
        Assert.True((before & On) == 0, "a contrast theme is on already, so this test cannot turn one on");
        var putBack = new PutBack(before, Colours());
        try
        {
            Set(before | On);
            Assert.True(Comes(() => (Flags() & On) != 0 && Colours() != putBack.Colours),
                        $"Windows never drew its contrast theme: the setting reads {Flags()}, and the colours are {Colours()}, as before");
            return putBack;
        }
        catch
        {
            putBack.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Until the window is filled with the theme's own colour. Windows has the
    /// theme on by now, so a window that never is does not take it.
    /// </summary>
    /// <remarks>
    /// The fill is counted exactly, because Plantoir's ordinary dark look is
    /// within a hair of it: 2.6 million pixels in the theme and 0.12 million in
    /// the dark look, in the pictures of 2026-12-28.
    /// </remarks>
    public static void WaitUntilDrawn(DrivenApp app)
    {
        IsStillOn();
        bool drawn = Comes(() => WindowPicture.Pixels(app.Window, WindowColour(), within: 0) > 1_000_000);
        if (!drawn) WindowPicture.IfAsked(app.Window, "window-not-in-the-contrast-theme");
        Assert.True(drawn, "Windows has its contrast theme on, and Plantoir's window is not drawn in it");
    }

    /// <summary>Fails, in words of its own, when the setting is no longer on: what is wrong then is not Plantoir's.</summary>
    public static void IsStillOn() => Assert.True((Flags() & On) != 0, "Windows' contrast theme went off again");

    private static bool Comes(Func<bool> what) => Retry.WhileFalse(what, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;

    private sealed class PutBack(uint flags, string colours) : IDisposable
    {
        public string Colours { get; } = colours;

        public void Dispose()
        {
            // Said and not thrown: it would take the place of the test's own failure.
            try
            {
                Set(flags);
                if (!Comes(() => (Flags() & On) == 0 && ContrastTheme.Colours() == Colours))
                    Console.WriteLine($"The contrast theme did not go away: the setting reads {Flags()}, and the colours are {ContrastTheme.Colours()}.");
            }
            catch (Exception problem) { Console.WriteLine("The contrast theme could not be put back: " + problem.Message); }
        }
    }

    private static uint Flags()
    {
        var contrast = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
        Assert.True(SystemParametersInfo(Read, contrast.Size, ref contrast, 0), "the contrast theme could not be read");
        return contrast.Flags;
    }

    private static void Set(uint flags)
    {
        IntPtr scheme = Marshal.StringToHGlobalUni("High Contrast Black");
        try
        {
            var contrast = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>(), Flags = flags, Scheme = scheme };
            Assert.True(SystemParametersInfo(Write, contrast.Size, ref contrast, TellEveryWindow), "the contrast theme could not be set");
        }
        finally { Marshal.FreeHGlobal(scheme); }
    }
}

/// <summary>A window test that changes the whole computer between light and dark: only in a virtual machine, by the switch <see cref="TextSizeFactAttribute"/> reads.</summary>
public sealed class ThemeFactAttribute : FactAttribute
{
    public ThemeFactAttribute() =>
        Skip = UiFactAttribute.WhySkipped
               ?? (TextSizeFactAttribute.WhyNotHere(Environment.GetEnvironmentVariable(TextSizeFactAttribute.Switch)) is null
                   ? null
                   : $"Changes the whole computer between light and dark: only in a virtual machine, with {TextSizeFactAttribute.Switch}=1.");
}
