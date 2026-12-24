using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Assist;

/// <summary>
/// Which assistant a busy sentence names (<c>shared-rules.json</c> →
/// <c>doorCourseHold.naming</c>, #884, the mac's #783): what fills the one
/// <c>{assistant}</c> slot of the nine hold sentences and of the trail's
/// "outside session held a course". The keys come from the live assist leases'
/// fifth lines (<see cref="WorkLease.ReadAssistant"/>). The mac's
/// <c>AssistWording.outsideAssistantNamed</c>; here in a class of its own,
/// since every member of <see cref="AssistWording"/> is a contract key.
/// </summary>
public static class OutsideAssistantNaming
{
    /// <summary>Each door's key and the name teachers see, in the menus' order (<c>naming.names</c>).</summary>
    public static readonly IReadOnlyList<(string Key, string Name)> Names = new[]
    {
        (ClaudeCodeLauncher.DoorKey, "Claude"),
        (CodexLauncher.DoorKey, "Codex"),
        (CopilotLauncher.DoorKey, "GitHub Copilot"),
    };

    /// <summary>True of any hold, so it is said when a hold does not say which door it is (<c>naming.anyAssistant</c>).</summary>
    public const string AnyAssistant = "Claude, Codex or GitHub Copilot";

    /// <summary>A door's key as it is written, or null for none or one no door has. Read without regard to case or the spaces around it.</summary>
    public static string? KeyOf(string? value)
    {
        string wanted = (value ?? "").Trim();
        foreach (var (key, _) in Names)
            if (string.Equals(key, wanted, StringComparison.OrdinalIgnoreCase)) return key;
        return null;
    }

    /// <summary>
    /// The name for these holds: one when they all name the same door, the
    /// names of different doors joined with "or", and
    /// <see cref="AnyAssistant"/> when any names none or there are none.
    /// PURE: <c>naming.cases</c>.
    /// </summary>
    public static string Named(IEnumerable<string?> keys)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? value in keys)
        {
            if (KeyOf(value) is not { } key) return AnyAssistant;
            seen.Add(key);
        }
        var names = Names.Where(door => seen.Contains(door.Key)).Select(door => door.Name).ToList();
        return names.Count switch
        {
            0 => AnyAssistant,
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " or " + names[^1],
        };
    }
}
