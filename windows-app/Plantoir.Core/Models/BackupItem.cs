using System.Globalization;

namespace Plantoir.Core.Models;

/// <summary>
/// A saved copy of a whole course, made on purpose before risky editing —
/// handing a pile of pages to an LLM, say — so there is always a way back.
///
/// Backups live beside the archives in courses/_backups/&lt;CODE&gt;/, told
/// apart by name: a backup is &lt;CODE&gt;_backup_&lt;timestamp&gt;.zip, an archive is
/// &lt;CODE&gt;_&lt;timestamp&gt;.zip, and the setup wizard's automatic zips are
/// &lt;timestamp&gt;.zip alone. Each parser accepts only its own form, so the
/// three kinds can never appear in each other's lists.
/// </summary>
public abstract record BackupMaker
{
    public sealed record Teacher : BackupMaker
    {
        public override string DescriptionFor(ClassNoun noun) => "made by you";
        public override string NameSuffix => "";
    }

    public sealed record Assistant(int SectionNumber) : BackupMaker
    {
        public override string DescriptionFor(ClassNoun noun) => $"before an assistant chat about Section {SectionNumber}";
        public override string NameSuffix => $"_assistant-section{SectionNumber}";
    }

    /// <summary>
    /// The Section menu made it, before ONE change it made to this section
    /// (#489, the mac's #457 batch B) — Publish Pages…, Hide Pages… and the
    /// rest of the assistant's functions run from the menu bar. One per
    /// change, so it clears up after itself as the assistant does: its five
    /// most recent of a course are kept, counted apart from the assistant's
    /// (<c>course-management.json</c> → <c>backups.pruneCases</c>). Never named
    /// <c>_assistant-section</c>: a teacher who declined the assistant must not
    /// find a copy said to be from a chat they never had.
    /// </summary>
    /// <remarks>
    /// <paramref name="InMenu"/> is the menu the item is in (#990, Russell's
    /// ruling "name the real menu"; <c>subjectMenus.layout</c>): a Section copy
    /// is named <c>_menu-section&lt;N&gt;</c>, as every menu copy was before
    /// the split, a Classes copy <c>_classes-section&lt;N&gt;</c>
    /// (<c>course-management.json</c> → <c>zipNames</c>). The menu has no
    /// default: a caller that forgets to name it does not compile.
    /// </remarks>
    public sealed record Menu(int SectionNumber, SubjectMenuLayout.Menu InMenu) : BackupMaker
    {
        public override string DescriptionFor(ClassNoun noun) =>
            $"before a change from the {SubjectMenuLayout.Title(InMenu, noun)} menu to Section {SectionNumber}";
        public override string NameSuffix => $"_{NamePrefix(InMenu)}{SectionNumber}";

        /// <summary>The piece before the section number: "menu-section" for Section, "classes-section" for Classes.</summary>
        public static string NamePrefix(SubjectMenuLayout.Menu inMenu) =>
            inMenu == SubjectMenuLayout.Menu.Section ? "menu-section" : "classes-section";
    }

    /// <summary>
    /// The end of the sentence a teacher reads in the Backups list.
    /// <paramref name="noun"/> is what the backup's course calls its class
    /// pages, so a menu copy names the menu as that course's menu bar titles
    /// it (Meetings in a club, #990; <see cref="SubjectMenuLayout.NounOfCourse"/>).
    /// </summary>
    public abstract string DescriptionFor(ClassNoun noun);
    public abstract string NameSuffix { get; }

    public static readonly BackupMaker DefaultTeacher = new Teacher();

    public static BackupMaker? Reading(string piece)
    {
        const string assistantPrefix = "assistant-section";
        if (piece.StartsWith(assistantPrefix, StringComparison.Ordinal))
        {
            if (int.TryParse(piece[assistantPrefix.Length..], out int sectionNumber))
                return new Assistant(sectionNumber);
        }
        foreach (var inMenu in Enum.GetValues<SubjectMenuLayout.Menu>())
        {
            string menuPrefix = Menu.NamePrefix(inMenu);
            if (piece.StartsWith(menuPrefix, StringComparison.Ordinal)
                && int.TryParse(piece[menuPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int sectionNumber))
                return new Menu(sectionNumber, inMenu);
        }
        return null;
    }
}

/// <summary>
/// Why a copy of a course is being saved: said by every caller of the backup
/// door (<see cref="CourseArchiver.BackUpCourse"/>), which has no default, so a
/// caller that forgets does not compile (#912 W12, the mac's
/// <c>BackupOccasion</c>, 785b-4). A copy saved before an action is named,
/// listed and described exactly as a pressed Back Up is, so both have the
/// teacher as their maker (<c>course-management.json</c> &#8594;
/// <c>backups.sharedMedia.whichWhy</c>).
/// </summary>
public abstract record BackupOccasion
{
    /// <summary>The teacher pressed Back Up Now (<c>SidebarPane.BackUpCourse</c>, the one caller that says so).</summary>
    public sealed record TeacherPressedBackUp : BackupOccasion
    {
        public override BackupMaker Maker => new BackupMaker.Teacher();
        public override bool KeepsPicturesOnce => false;
    }

    /// <summary>
    /// Plantoir, before an action: getting a course ready for a new year,
    /// renaming the word for a unit, Copy a Page. One case for all: nothing
    /// differs between them.
    /// </summary>
    public sealed record BeforeAnAction : BackupOccasion
    {
        public override BackupMaker Maker => new BackupMaker.Teacher();
        public override bool KeepsPicturesOnce => true;
    }

    /// <summary>The assistant, before a change it makes to this section.</summary>
    public sealed record Assistant(int SectionNumber) : BackupOccasion
    {
        public override BackupMaker Maker => new BackupMaker.Assistant(SectionNumber);
        public override bool KeepsPicturesOnce => true;
    }

    /// <summary>A menu, before one change it makes to this section.</summary>
    public sealed record Menu(int SectionNumber, SubjectMenuLayout.Menu InMenu) : BackupOccasion
    {
        public override BackupMaker Maker => new BackupMaker.Menu(SectionNumber, InMenu);
        public override bool KeepsPicturesOnce => true;
    }

    /// <summary>
    /// Who the copy is named for: the only way a maker is chosen for a new
    /// copy, so its name, its words in Backups and its pruning come from one
    /// place and cannot disagree with why it was made.
    /// </summary>
    public abstract BackupMaker Maker { get; }

    /// <summary>
    /// Whether the copy keeps each Media file once, in the working folder's shared
    /// store (#912 W13a, the mac's <c>keepsPicturesOnce</c>, Russell's ruling
    /// 2026-11-13): every copy Plantoir saves on its own does; a Back Up the teacher
    /// pressed is a whole zip that can be carried anywhere. Read by the backup door
    /// alone (<see cref="CourseArchiver.BackUpCourse"/>).
    /// </summary>
    public abstract bool KeepsPicturesOnce { get; }

    /// <summary>
    /// Whether Plantoir saved the copy on its own, rather than at a press of
    /// Back Up: only then may the limit on backup space make room (#1063,
    /// <c>backups.spaceLimit.why</c>).
    /// </summary>
    public bool IsPlantoirsOwn => this is not TeacherPressedBackUp;
}

public sealed record BackupItem(string CourseCode, DateTime BackedUpAt, string FilePath, BackupMaker Maker)
{
    public BackupItem(string courseCode, DateTime backedUpAt, string filePath)
        : this(courseCode, backedUpAt, filePath, BackupMaker.DefaultTeacher)
    {
    }

    public string Id => FilePath;

    /// <summary>
    /// Whether this is a small backup (its Media pictures kept once, in the store,
    /// rather than in the zip). Read from the file's own name by the store's rule,
    /// so it cannot disagree with the file. Read by code only: nothing a teacher
    /// sees changes with it (#912 W11a, the mac's 785b-5a-1).
    /// </summary>
    public bool IsSmall => SharedMedia.SharedMediaNames.IsSmallBackupName(Path.GetFileName(FilePath));

    /// <summary>
    /// A backup's file name as every sentence that names it shows it: a small
    /// backup's name without <see cref="SharedMedia.SharedMediaNames.SmallBackupEnding"/>,
    /// which is exactly the name its whole twin has; any other name unchanged.
    /// The one place the ending is taken off (#912 W11a, the mac's
    /// <c>BackupItem.nameAsShown</c>). <see cref="FilePath"/> keeps the real name.
    /// </summary>
    public static string NameAsShown(string fileName)
    {
        if (!SharedMedia.SharedMediaNames.IsSmallBackupName(fileName))
        {
            return fileName;
        }
        string ending = SharedMedia.SharedMediaNames.SmallBackupEnding + ".zip";
        return fileName[..^ending.Length] + ".zip";
    }

    public string Title => CourseCode;

    /// <summary>
    /// "11 August 2026 at 10:15 PM" — the moment alone, with the time,
    /// because a careful teacher may make several backups in one evening.
    /// </summary>
    public string WhenDescription =>
        BackedUpAt.ToString("d MMMM yyyy 'at' h:mm tt", CultureInfo.CurrentCulture);

    /// <summary>"Backed up … · made by you"; <paramref name="noun"/> as in <see cref="BackupMaker.DescriptionFor"/>.</summary>
    public string SubtitleFor(ClassNoun noun) => $"Backed up {WhenDescription} · {Maker.DescriptionFor(noun)}";

    /// <summary>The label of the row, and the title of the column, that says how long a backup stays (<c>backups.howLongItStays.label</c>).</summary>
    public const string KeptLabel = "Kept";

    /// <summary>How long this copy stays, as its own pane says it (<c>backups.howLongItStays.inThePane</c>, ruling 200).</summary>
    public string KeptDescription => Maker is BackupMaker.Teacher
        ? "Until you delete it"
        : "Until there are five newer ones, or backups reach their space limit";

    /// <summary>The same, as All Backups' Kept column says it (<c>backups.howLongItStays.inAllBackups</c>).</summary>
    public string KeptInAllBackups => Maker is BackupMaker.Teacher ? "Until you delete it" : "Until newer ones replace it";

    /// <summary>
    /// The rows of this backup's own pane, in order: when it was made, who or
    /// what made it, how long it stays (<c>backups.howLongItStays.paneRowsCases</c>,
    /// rulings 178 and 200). <paramref name="noun"/> as in <see cref="BackupMaker.DescriptionFor"/>.
    /// </summary>
    public IReadOnlyList<(string Label, string Value)> PaneRowsFor(ClassNoun noun)
    {
        string why = Maker.DescriptionFor(noun);
        (string Label, string Value) made = Maker is BackupMaker.Teacher
            ? ("Made by", "You")
            : ("Made", char.ToUpperInvariant(why[0]) + why[1..]);
        return [("Backed up", WhenDescription), made, (KeptLabel, KeptDescription)];
    }

    /// <summary>
    /// Reads a backup's name: &lt;CODE&gt;_backup_&lt;timestamp&gt;.zip for one the
    /// teacher made, and &lt;CODE&gt;_backup_&lt;timestamp&gt;_assistant-section&lt;N&gt;.zip
    /// for one the assistant made, &lt;…&gt;_menu-section&lt;N&gt;.zip for one the
    /// Section menu made. Returns null for anything else — archives
    /// and the wizard's automatic zips included. A small backup
    /// (&lt;…&gt;_shared-media.zip) is read through <see cref="NameAsShown"/>.
    /// </summary>
    public static BackupItem? From(string filePath, string courseCode)
    {
        if (!filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return null;
        // A small backup's name is read as its whole twin's, so it lists, sorts
        // and prunes exactly as that backup would (#912 W11a, the mac's 785b-5a-1).
        string name = Path.GetFileNameWithoutExtension(NameAsShown(Path.GetFileName(filePath)));
        string expectedPrefix = courseCode + "_backup_";
        if (!name.StartsWith(expectedPrefix, StringComparison.Ordinal)) return null;

        string remainder = name[expectedPrefix.Length..];
        string[] pieces = remainder.Split('_');
        if (pieces.Length < 2 || pieces.Length > 3) return null;

        // A second copy saved within the same second carries "-2" (then "-3")
        // after its time — the mac's CourseArchiver.unusedBackupName (#489,
        // mac #457 batch B; course-management.json → zipNames). Read past it
        // as the same moment, and nothing else: "-1" and "-x" leave the whole
        // name unrecognised. This app's small copies take the same counter
        // (CourseArchiver.UnusedBackupName, #912 W13a); only the zips
        // CourseArchiver.Archive writes, Back Up Now's whole copy among them,
        // still WAIT for the next second (#187).
        string timePiece = pieces[1];
        int dash = timePiece.IndexOf('-');
        if (dash >= 0)
        {
            if (!int.TryParse(timePiece[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int counter)
                || counter < 2)
                return null;
            timePiece = timePiece[..dash];
        }
        string stamp = pieces[0] + "_" + timePiece;
        if (!DateTime.TryParseExact(stamp, ArchivedItem.StampFormat, CultureInfo.InvariantCulture,
                                    DateTimeStyles.None, out DateTime backedUpAt))
            return null;

        BackupMaker maker = BackupMaker.DefaultTeacher;
        if (pieces.Length == 3)
        {
            if (BackupMaker.Reading(pieces[2]) is not { } namedMaker)
                return null;
            maker = namedMaker;
        }

        return new BackupItem(courseCode, backedUpAt, filePath, maker);
    }
}
