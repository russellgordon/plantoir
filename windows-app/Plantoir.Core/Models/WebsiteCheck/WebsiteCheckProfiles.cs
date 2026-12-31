namespace Plantoir.Core.Models;

/// <summary>
/// The names of the browser profiles that website checks have open (#1233):
/// each try of each check has one to itself, as each has a store to itself on
/// the mac. A try clears its profile before its first page, and two sections
/// may be checked at once, so a shared one would be cleared under the other.
/// </summary>
/// <remarks>The lowest free number is used again, so there are never more names than checks at once.</remarks>
public static class WebsiteCheckProfiles
{
    private static readonly object Gate = new();
    private static readonly HashSet<string> Taken = new(StringComparer.Ordinal);

    /// <summary>A name that no other try has now; given back with <see cref="GiveBack"/> once its browser is closed.</summary>
    /// <param name="tries">0 for the first try, 1 for the second, which has nothing of the first.</param>
    public static string Take(int tries)
    {
        string kind = tries == 0 ? "website-check" : "website-check-again";
        lock (Gate)
        {
            string name = kind;
            for (int number = 2; !Taken.Add(name); number++) name = $"{kind}-{number}";
            return name;
        }
    }

    public static void GiveBack(string name)
    {
        lock (Gate) Taken.Remove(name);
    }
}
