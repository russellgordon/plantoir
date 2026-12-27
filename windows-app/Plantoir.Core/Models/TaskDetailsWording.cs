namespace Plantoir.Core.Models;

/// <summary>
/// The button that shows and hides what a task printed, in every place that has
/// one (<c>shared-rules.json</c> → <c>taskDetails</c>, ruling 269.3);
/// <c>TaskDetailsTests</c> compares both words.
/// </summary>
public static class TaskDetailsWording
{
    public const string Show = "Show Details";
    public const string Hide = "Hide Details";

    /// <summary>What the button says now.</summary>
    public static string For(bool isOpen) => isOpen ? Hide : Show;
}
