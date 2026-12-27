namespace Plantoir.Core.Models.SetUp;

/// <summary>One program a set-up must leave behind, and whose it must be.</summary>
/// <param name="Path">Relative to the home folder, with <c>/</c>.</param>
/// <param name="SignedOrganisation">The organisation its signer's certificate names, as <see cref="Assist.CopilotIdentity.SignedOrganisation"/> does.</param>
/// <param name="Required">False for a program only some versions leave: checked when it is there, not missed when it is not.</param>
/// <param name="UpdatesLeave">The name its own update gives the older program it leaves beside the new one, <c>&lt;number&gt;</c> being digits alone; null when it leaves none.</param>
public sealed record SetUpProgram(string Path, string SignedOrganisation, bool Required, string? UpdatesLeave = null);

/// <summary>
/// A maker that has no set-up for Windows publishes its program in an archive
/// instead (GitHub's Copilot): Plantoir puts that one program in its place
/// itself, and starts it once when it is known to be the maker's.
/// </summary>
/// <param name="Holds">The program's name in the archive. Nothing else in it is unpacked.</param>
/// <param name="StartedOnceWith">What it is started with, so that all it unpacks for itself is there before the record is finished.</param>
/// <param name="SettingsFolderVariable">Names the program's own settings folder: for that one start it is Plantoir's work folder, so the teacher's gains nothing.</param>
/// <param name="Checksums">Where the maker publishes the SHA-256 of each of its files, the archive's among them: the archive is never opened unless it matches.</param>
public sealed record SetUpArchive(string Holds, IReadOnlyList<string> StartedOnceWith, string SettingsFolderVariable, Uri Checksums);

/// <summary>
/// Everything Plantoir needs to know to set up ONE program from its maker
/// (#903; the mac's <c>SetUpRecipe</c>). Nothing here knows about signing in,
/// menus or assistants: that is <see cref="AssistantSetUpAgent"/>. Every path is
/// relative to the home folder, so a record never names a teacher's home.
/// </summary>
public sealed record SetUpRecipe(string Key, string DisplayName, string Maker)
{
    /// <summary>The maker's own documented set-up address, or its archive's.</summary>
    public required Uri InstallerAddress { get; init; }

    /// <summary>What <see cref="InstallerAddress"/> is when it is the program itself, in an archive; null for a set-up that is run.</summary>
    public SetUpArchive? Archive { get; init; }

    /// <summary>Every address the fetch may pass through, down to the path; a redirect anywhere else is refused.</summary>
    public required IReadOnlyList<string> AllowedAddresses { get; init; }

    /// <summary>The hosts the set-up downloads from, asked first so that no connection is told apart from every other failure.</summary>
    public required IReadOnlyList<string> ReachabilityHosts { get; init; }

    /// <summary>Added to the environment Plantoir builds, never inherited.</summary>
    public required IReadOnlyDictionary<string, string> ExtraEnvironment { get; init; }

    /// <summary>What must be there afterwards, and whose.</summary>
    public required IReadOnlyList<SetUpProgram> Programs { get; init; }

    /// <summary>What Plantoir may take away again: only those of these its own set-up made.</summary>
    public required IReadOnlyList<string> Removes { get; init; }

    /// <summary>What Plantoir never takes away: the teacher's sign-in and settings.</summary>
    public required IReadOnlyList<string> Keeps { get; init; }

    /// <summary>
    /// The folders its set-up may add to the teacher's own search path, which is
    /// what the start-up file's line is on the mac. Only these are looked for,
    /// recorded and taken away.
    /// </summary>
    public required IReadOnlyList<string> PathEntries { get; init; }
}

/// <summary>Where a set-up works: the account's own folders, or a test's.</summary>
/// <param name="Home">The account's home folder.</param>
/// <param name="Roaming">The account's roaming folder, which a school may keep elsewhere.</param>
/// <param name="UserName">The account's name.</param>
/// <param name="State">Where the record and the sign-in's files are kept.</param>
/// <param name="Temporary">Where a set-up's own work folder is made.</param>
public sealed record SetUpPlaces(string Home, string Roaming, string UserName, string State, string Temporary)
{
    /// <summary>The app's own, under <see cref="AppDataRoot"/>.</summary>
    public static SetUpPlaces Live => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.UserName,
        AppDataRoot.Combine("set-up"),
        Path.GetTempPath());

    /// <summary>A path of the recipe's as a full one.</summary>
    public string InHome(string relative) =>
        Path.Combine(Home, relative.Replace('/', Path.DirectorySeparatorChar));
}
