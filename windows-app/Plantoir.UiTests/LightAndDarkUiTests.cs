using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.Tools;
using Microsoft.Win32;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1029: the one orange follows the PC between light and dark while Plantoir
/// is open, on the sidebar's warning triangle. The colours and who wears them
/// are <c>StatusColourTests</c>.
/// </summary>
[Collection("drives the real app")]
public class LightAndDarkUiTests
{
    private const string Code = "MPM2D";
    private const string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string ThemeValue = "AppsUseLightTheme";

    // App.xaml's StatusWarningBrush.
    private static readonly Color OrangeInLight = ColorTranslator.FromHtml("#A84300");
    private static readonly Color OrangeInDark = ColorTranslator.FromHtml("#FF9230");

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
                                 TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result;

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
