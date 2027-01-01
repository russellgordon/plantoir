namespace Plantoir.Core.Assist;

/// <summary>
/// The places the three outside doors look for their program in, asked for
/// here and nowhere else (#1242): this account's own search path and folders
/// in the app, and a test's folder alone under test, so that no test can find,
/// and so start, an assistant the computer really has. Which names and which
/// folders under these, and in what order, is each launcher's own.
/// </summary>
/// <param name="Path">The search path, as the environment writes it.</param>
/// <param name="Home">The account's home folder.</param>
/// <param name="LocalAppData">The account's local application folder.</param>
/// <param name="AppData">The account's roaming application folder.</param>
public sealed record AssistantSearch(string Path, string Home, string LocalAppData, string AppData)
{
    private static readonly object Gate = new();

    /// <summary>A test's places, or null, as it always is in the app. Under <see cref="Gate"/>.</summary>
    private static AssistantSearch? _forTests;

    /// <summary>Where to look now.</summary>
    internal static AssistantSearch Here
    {
        get
        {
            lock (Gate)
            {
                if (_forTests is { } only) return only;
            }
            return ThisAccounts;
        }
    }

    /// <summary>This account's own places, read afresh each time.</summary>
    internal static AssistantSearch ThisAccounts => new(
        Environment.GetEnvironmentVariable("PATH") ?? "",
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>The first <paramref name="name"/> on the search path, or null.</summary>
    internal string? OnPath(string name)
    {
        foreach (string directory in Path.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = System.IO.Path.Combine(directory.Trim(), name);
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    /// <summary>One folder as the whole search path, and the account's folders inside it: a test's stand-ins and nothing else.</summary>
    internal static AssistantSearch Only(string folder) => new(
        folder,
        System.IO.Path.Combine(folder, "home"),
        System.IO.Path.Combine(folder, "local"),
        System.IO.Path.Combine(folder, "roaming"));

    /// <summary>The unit tests' (<c>AssistantStandIns</c>); nothing in the app calls it.</summary>
    internal static void UseForTests(AssistantSearch? places)
    {
        lock (Gate) _forTests = places;
    }

#if DEBUG
    /// <summary>
    /// A window test's: set only by the app's
    /// <c>--assistants-only-in-for-tests</c>, in <c>App.xaml.cs</c>'s Debug
    /// block; a Debug build only.
    /// </summary>
    public static void LookOnlyInForTests(string folder) => UseForTests(Only(folder));
#endif
}
