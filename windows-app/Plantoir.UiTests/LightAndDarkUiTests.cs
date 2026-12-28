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
    private static readonly Color RedInLight = ColorTranslator.FromHtml("#BF0019");
    private static readonly Color RedInDark = ColorTranslator.FromHtml("#FF8587");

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
                                 TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result;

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
        Assert.True(Retry.WhileFalse(() => SaysTheDeployStopped(app, ended), TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(300), ignoreException: true).Result,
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
                                              TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result;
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
                                         TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result, "the triangle is not in the list");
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
        uint before = ContrastTheme.Flags();
        ContrastTheme.Set(before | ContrastTheme.On);
        try
        {
            using var app = WithAStoppedDeployInTheList(ScheduledPublishOutcome.Kind.DidNotFinish);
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
        finally { ContrastTheme.Set(before); }
    }

    /// <summary>With a contrast theme on, the signs are in the theme's own colours: none of Plantoir's four is in the window.</summary>
    [ThemeFact]
    public void InAContrastThemeTheBarsSignsAreInTheSystemsColours()
    {
        uint before = ContrastTheme.Flags();
        ContrastTheme.Set(before | ContrastTheme.On);
        try
        {
            using var app = OnASectionWithBothBars();
            // A sign not yet drawn has none of the four colours either, so each is waited for.
            foreach (string bar in new[] { "scheduledPublishNotice", "deployAccountNeedNotice" })
            {
                bool drawn = Retry.WhileFalse(() => WindowPicture.PixelsInTheSignOf(app.Window, app.Find(bar, "the bar"), ContrastTheme.Highlight()) > 0,
                                              TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result;
                if (!drawn) WindowPicture.IfAsked(app.Window, "bars-in-a-contrast-theme-no-sign");
                Assert.True(drawn, $"the sign of {bar} was never drawn in the theme's highlight colour");
            }
            WindowPicture.IfAsked(app.Window, "bars-in-a-contrast-theme");
            foreach (Color own in new[] { OrangeInLight, OrangeInDark, RedInLight, RedInDark })
                Assert.Equal(0, WindowPicture.Pixels(app.Window, own));
        }
        finally { ContrastTheme.Set(before); }
    }

    /// <summary>A screen reader moving through the red bar meets its words and its button, and no picture without a name.</summary>
    [UiFact]
    public void TheRedBarsPictureIsNotReadOut()
    {
        using var app = OnASectionWithBothBars();
        var bar = app.Find("deployAccountNeedNotice", "the red bar");
        Assert.True(Retry.WhileFalse(() => WindowPicture.PixelsInTheSignOf(app.Window, bar, RedInLight) > 0
                                           || WindowPicture.PixelsInTheSignOf(app.Window, bar, RedInDark) > 0,
                                     TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result, "the red circle was never drawn");
        Assert.Empty(bar.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Image)));
    }
}

/// <summary>Turns the computer's contrast theme on and off, as Settings does.</summary>
internal static class ContrastTheme
{
    /// <summary>HCF_HIGHCONTRASTON.</summary>
    public const uint On = 1;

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

    /// <summary>The theme's highlight colour, which an InfoBar's signs are in (COLOR_HIGHLIGHT; its red is the lowest byte).</summary>
    public static Color Highlight()
    {
        uint colour = GetSysColor(13);
        return Color.FromArgb((int)(colour & 0xFF), (int)(colour >> 8 & 0xFF), (int)(colour >> 16 & 0xFF));
    }

    public static uint Flags()
    {
        var contrast = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
        Assert.True(SystemParametersInfo(Read, contrast.Size, ref contrast, 0), "the contrast theme could not be read");
        return contrast.Flags;
    }

    public static void Set(uint flags)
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
