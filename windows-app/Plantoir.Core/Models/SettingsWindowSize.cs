namespace Plantoir.Core.Models;

/// <summary>
/// The size the Settings window opens at (#903; ruling 340, page forty-seven,
/// 8a): tall enough for Other Assistants with its longest sentences, so all of
/// its buttons show, and never larger than the screen's work area. The window
/// can still be resized, and every pane still scrolls.
/// </summary>
public static class SettingsWindowSize
{
    /// <summary>In effective pixels, as <see cref="Height"/> is.</summary>
    public const int Width = 760;

    /// <summary>
    /// The introduction and three assistants, each with a sentence of four
    /// lines over its buttons, under the pane's title and over the Help button.
    /// </summary>
    public const int Height = 820;

    /// <summary>The size in raw pixels, for a display of this scale and work area.</summary>
    public static (int Width, int Height) Opening(double scale, int workAreaWidth, int workAreaHeight) =>
        (Math.Min((int)(Width * scale), workAreaWidth), Math.Min((int)(Height * scale), workAreaHeight));
}
