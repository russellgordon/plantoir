namespace Plantoir.Core.Models;

/// <summary>
/// A course KEPT FOR REFERENCE (#241, mac #206): last year's course — or one
/// full of example content — kept in this year's sidebar to be read, and never
/// deployed. The whole rule is <c>contracts/shared-rules.json → referenceCourses</c>;
/// this class is its pure half — identity, the shelf rule, the folder name, and
/// the sentences. The lock is <see cref="ReferenceLock"/>, the copy
/// <see cref="ReferenceCopier"/>.
///
/// <para><b>The refusal never depends on the lock.</b> Every door that would
/// START a deploy asks <see cref="IsKeptForReference(Course)"/> — the marker in
/// the settings — and nothing else. An unlocked reference course (restored
/// from a backup, or carried from another computer) is refused just the same.</para>
/// </summary>
public static class ReferenceCourse
{
    // ---- Identity -------------------------------------------------------

    /// <summary>Whether this course is kept for reference: the MARKER, read strictly.</summary>
    public static bool IsKeptForReference(Course course) => course.Configuration.KeptForReference;

    /// <summary>
    /// The code a teacher reads when the course at <paramref name="courseDirectory"/>
    /// is kept for reference AS SAVED NOW, else null. What a deploy door asks
    /// at the press: the window's copy may be older than a marker written by
    /// hand or by another window. A settings file that is not valid JSON reads
    /// as ordinary here — the launcher's own "cannot tell" refusal is the
    /// backstop. One that is there and could not be read JUST NOW (held, a
    /// build's replace, a deny rule; #874) FAILS CLOSED: it answers as this
    /// app last read it, and with no earlier read, as kept (the folder's name).
    /// </summary>
    public static string? KeptOnDisk(string courseDirectory)
    {
        string configPath = Path.Combine(courseDirectory, "course_config.json");
        try
        {
            var configuration = CourseConfiguration.Load(configPath);
            var course = new Course(Path.GetFileName(courseDirectory), courseDirectory, configuration);
            return IsKeptForReference(course) ? ShownCode(course) : null;
        }
        catch (FileRefusedException)
        {
            if (Workspace.LastGoodRead(configPath) is not { } earlier) return Path.GetFileName(courseDirectory);
            var course = new Course(Path.GetFileName(courseDirectory), courseDirectory, CourseConfiguration.FromBytes(earlier));
            return IsKeptForReference(course) ? ShownCode(course) : null;
        }
        catch { return null; }
    }

    /// <summary>A deploy refused at a door because the course is kept for reference; its message is the contract's sentence.</summary>
    public sealed class Refused(string shownCode) : InvalidOperationException(RefusalSentence(shownCode));

    /// <summary>
    /// The NAME a TEACHER reads. For a reference course that is
    /// <c>course_code</c> (ICS3U) while its folder is ICS3U-2025 — the folder is
    /// identity, the code is what is shown (<c>referenceCourses.identity</c>) —
    /// and a second copy in one group carries its number, "ICS3U 2" (#1002).
    /// Every other course shows its folder name, exactly as before. Never a
    /// code to look something up by: a rule about codes reads <see cref="RealCode"/>.
    /// </summary>
    public static string ShownCode(Course course)
    {
        string recorded = RecordedCode(course);
        return recorded.Length > 0 ? ShownName(recorded, course.Configuration.ReferenceCopyNumber) : course.Code;
    }

    /// <summary>
    /// The real course code: what a rule about codes compares, and what an
    /// assistant is told the code is. For a reference course its
    /// <c>course_code</c> WITHOUT the copy number, so "ICS3U 2" is ICS3U here,
    /// or its folder when none is recorded; for any other course its folder.
    /// </summary>
    public static string RealCode(Course course)
    {
        string recorded = RecordedCode(course);
        return recorded.Length > 0 ? recorded : course.Code;
    }

    /// <summary>A reference course's <c>course_code</c>, normalised; "" when none is recorded, and for a course being taught.</summary>
    private static string RecordedCode(Course course) =>
        course.Configuration.KeptForReference ? CourseCodeValidator.Normalize(course.Configuration.CourseCode) : "";

    /// <summary>"ICS3U", or "ICS3U 2" for a second copy (<c>referenceCourses.copyNumber</c>).</summary>
    public static string ShownName(string code, int? copyNumber) =>
        copyNumber is int number ? $"{code} {number}" : code;

    /// <summary>
    /// Every course kept for reference that <paramref name="asked"/> could
    /// mean: its real code OR the name a teacher reads
    /// (<c>referenceCourses.interface.theMCPSurface</c>), so "ICS3U" finds
    /// both copies and "ICS3U 2" only its own.
    /// </summary>
    public static List<Course> Showing(string asked, IEnumerable<Course> courses)
    {
        string wanted = asked.Trim();
        var showing = new List<Course>();
        foreach (Course course in courses)
        {
            if (!IsKeptForReference(course)) continue;
            if (string.Equals(RealCode(course), wanted, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ShownCode(course), wanted, StringComparison.OrdinalIgnoreCase))
                showing.Add(course);
        }
        return showing;
    }

    /// <summary>
    /// The name a teacher reads for the reference course <paramref name="asked"/>
    /// names — by its folder, its real code or that name — or null when it names
    /// none, or a course being taught. One read exactly as asked comes first, so
    /// "ICS3U" is not answered as ICS3U 2 while the first copy is there.
    /// </summary>
    public static string? NamedForReference(string asked, IReadOnlyList<Course> courses)
    {
        string wanted = asked.Trim();
        string? named = null;
        foreach (Course course in courses)
        {
            bool isItsFolder = string.Equals(course.Code, wanted, StringComparison.OrdinalIgnoreCase);
            if (!IsKeptForReference(course))
            {
                if (isItsFolder) return null;
                continue;
            }
            if (isItsFolder) named = ShownCode(course);
        }
        if (named is not null) return named;
        foreach (Course course in Showing(wanted, courses))
        {
            string shown = ShownCode(course);
            if (string.Equals(shown, wanted, StringComparison.OrdinalIgnoreCase)) return shown;
            named ??= shown;
        }
        return named;
    }

    /// <summary>
    /// The courses of one group in the order they are drawn (<c>groups.order</c>):
    /// by the name a teacher reads, as File Explorer sorts names, so ICS3U 2
    /// follows ICS3U and ICS3U 10 follows ICS3U 9; the folder breaks a tie.
    /// </summary>
    public static List<Course> InOrder(IEnumerable<Course> courses)
    {
        var sorted = new List<Course>(courses);
        sorted.Sort((first, second) =>
        {
            int order = ReferenceShelf.CompareNames(ShownCode(first), ShownCode(second));
            return order != 0 ? order : string.CompareOrdinal(first.Code, second.Code);
        });
        return sorted;
    }

    /// <summary>
    /// How a reference course is named wherever a sheet, a summary or a trail
    /// line has to tell it from the live one of the same code: "ICS4U · 2025–26".
    /// A live course is named by its code alone.
    /// </summary>
    public static string NameWithYear(Course course, DateOnly today)
    {
        if (!course.Configuration.KeptForReference) return course.Code;
        int? year = SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today);
        return $"{ShownCode(course)} · {SchoolYear.Name(year, NoSchoolYear)}";
    }

    // ---- The shelf rule: codeUniqueWithinAGroup ---------------------------

    /// <summary>One course on the shelf, as the uniqueness rule sees it.</summary>
    /// <param name="MadeGroupId">The made group it is in (#827), or null: a course in one is in no school year's group.</param>
    public sealed record Shelved(string ShownCode, int? SchoolYear, string FolderName, string? MadeGroupId = null);

    /// <summary>
    /// The shelf as it stands: every reference course, with the year it reads
    /// as today, and the made group <paramref name="arrangement"/> puts it in.
    /// </summary>
    public static List<Shelved> Shelf(IEnumerable<Course> courses, DateOnly today, ReferenceShelf.Arrangement? arrangement = null)
    {
        var entries = new List<ReferenceShelf.Entry>();
        foreach (Course course in courses)
        {
            if (!IsKeptForReference(course)) continue;
            entries.Add(new ReferenceShelf.Entry(course.Code, ShownCode(course),
                SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today)));
        }
        return ReferenceShelfStore.Shelved(entries, arrangement ?? new ReferenceShelf.Arrangement());
    }

    /// <summary>
    /// The sentence refusing <paramref name="code"/> in <paramref name="schoolYear"/>
    /// when the shelf already holds that name in that group — "Other"
    /// included — or null. <paramref name="code"/> is the whole name a teacher
    /// reads ("ICS3U 2" for a second copy, #1002), compared whole and never as
    /// code and number apart: a real code may hold a space. Courses being TAUGHT are never consulted.
    /// <paramref name="ignoringFolder"/> is the course being re-filed, so it
    /// does not find itself where it is moving from.
    /// </summary>
    public static string? ShelfTrouble(string code, int? schoolYear, IEnumerable<Shelved> shelf, string? ignoringFolder = null) =>
        ShelfTrouble(code, ReferenceShelf.Place.ForYear(schoolYear), "", shelf, ignoringFolder);

    /// <summary>The same, for any group: <paramref name="groupTitle"/> names a made one in its sentence.</summary>
    public static string? ShelfTrouble(string code, ReferenceShelf.Place place, string groupTitle, IEnumerable<Shelved> shelf, string? ignoringFolder = null)
    {
        string wanted = CourseCodeValidator.Normalize(code);
        if (CourseInTheWay(code, place, shelf, ignoringFolder) is null) return null;
        return place switch
        {
            ReferenceShelf.Place.Year year => CodeAlreadyInThatYear(wanted, SchoolYear.Label(year.StartingYear)),
            ReferenceShelf.Place.Made => CodeAlreadyInThatGroup(wanted, groupTitle),
            _ => CodeAlreadyWithNoYear(wanted),
        };
    }

    /// <summary>The course on the shelf that has the name <paramref name="code"/> in that group, or null: the one <see cref="ShelfTrouble(string, ReferenceShelf.Place, string, IEnumerable{Shelved}, string?)"/> refuses because of, and the one a Replace replaces.</summary>
    public static Shelved? CourseInTheWay(string code, ReferenceShelf.Place place, IEnumerable<Shelved> shelf, string? ignoringFolder = null)
    {
        string wanted = CourseCodeValidator.Normalize(code);
        if (wanted.Length == 0) return null;
        return shelf.FirstOrDefault(existing =>
            !(ignoringFolder is not null && string.Equals(existing.FolderName, ignoringFolder, StringComparison.OrdinalIgnoreCase))
            && (existing.MadeGroupId is { } id ? new ReferenceShelf.Place.Made(id) : ReferenceShelf.Place.ForYear(existing.SchoolYear)) == place
            && CourseCodeValidator.Normalize(existing.ShownCode) == wanted);
    }

    /// <summary>A name a course being brought in would take: the folder of the course that has it, and the name Keep Both gives the new one ("ICS3U 2").</summary>
    public sealed record TakenName(string FolderName, string KeepBothAdds);

    /// <summary>
    /// What a door asks about when its own button is pressed
    /// (<c>replacing.question</c>, #1002), or null when nothing is asked. A
    /// row in an import of several courses is never asked about: it keeps the
    /// rule's sentence.
    /// </summary>
    public static TakenName? NameTaken(string code, ReferenceShelf.Place place, IReadOnlyCollection<Shelved> shelf, int rowsInTheSheet = 1)
    {
        if (rowsInTheSheet != 1 || CourseInTheWay(code, place, shelf) is not { } inTheWay) return null;
        return new TakenName(inTheWay.FolderName,
            ShownName(CourseCodeValidator.Normalize(code), CopyNumberForAnArrival(code, place, shelf)));
    }

    /// <summary>
    /// The number a course of <paramref name="code"/> is given when it arrives
    /// in <paramref name="schoolYear"/> (<c>referenceCourses.copyNumber.rule</c>):
    /// none while the code by itself is free there, and otherwise the smallest
    /// from 2 whose name no course there has. Asked once, at the arrival; a
    /// course keeps its number afterwards.
    /// </summary>
    public static int? CopyNumberForAnArrival(string code, int? schoolYear, IReadOnlyCollection<Shelved> shelf) =>
        CopyNumberForAnArrival(code, ReferenceShelf.Place.ForYear(schoolYear), shelf);

    /// <summary>The same, for any group, a made one (#827) included.</summary>
    public static int? CopyNumberForAnArrival(string code, ReferenceShelf.Place place, IReadOnlyCollection<Shelved> shelf)
    {
        string realCode = CourseCodeValidator.Normalize(code);
        if (ShelfTrouble(realCode, place, "", shelf) is null) return null;
        int number = 2;
        while (ShelfTrouble(ShownName(realCode, number), place, "", shelf) is not null) number++;
        return number;
    }

    // ---- The folder name: importing.folderNameProduced --------------------

    /// <summary>
    /// CODE-YYYY in upper case, or CODE-REF with no school year, with -2 to -9
    /// tried in turn when the name is taken. Upper case always: the launchers
    /// upper-case their course argument, so a lower-case folder is not found.
    /// The code is shortened, never the suffix, to stay within twelve.
    /// </summary>
    public static string ProposedFolderName(string code, int? schoolYear, IEnumerable<string> existingFolderNames)
    {
        string baseCode = CourseCodeValidator.Normalize(code);
        var existing = existingFolderNames.ToList();
        var suffixes = schoolYear is int year
            ? new[] { $"-{year}" }.Concat(Enumerable.Range(2, 8).Select(n => $"-{year}-{n}")).ToList()
            : new[] { "-REF" }.Concat(Enumerable.Range(2, 8).Select(n => $"-REF{n}")).ToList();
        foreach (string suffix in suffixes)
        {
            string candidate = Fitting(baseCode, suffix);
            if (CourseCodeValidator.Problem(candidate, existing) is null) return candidate;
        }
        // Nine tries all taken is not a state a teacher reaches by accident;
        // the sheet validates the field and says what is wrong.
        return Fitting(baseCode, suffixes[0]);
    }

    private static string Fitting(string baseCode, string suffix)
    {
        int room = CourseCodeValidator.MostCharacters - suffix.Length;
        if (room < 1) return CourseCodeValidator.Normalize(suffix[1..]);
        string shortened = baseCode.Length > room ? baseCode[..room] : baseCode;
        return CourseCodeValidator.Normalize(shortened + suffix);
    }

    // ---- The sentences: referenceCourses.wording and .refusal.sentence ----
    // Each is the contract's own sentence; ReferenceCourseTests compares every
    // key with the contract, so a sentence changed there fails here.

    public const string RefusalSentenceTemplate =
        "{course} is kept for reference, so it is never deployed. Deploy the course you are teaching instead.";

    /// <summary>What every deploy door says, BEFORE anything is stopped, built or uploaded.</summary>
    public static string RefusalSentence(string course) => RefusalSentenceTemplate.Replace("{course}", course);

    /// <summary>The templates of <c>referenceCourses.wording</c>, by key.</summary>
    public static readonly IReadOnlyDictionary<string, string> Wording = new Dictionary<string, string>
    {
        ["staysAsItIs"] = "{course} is kept for reference, so it stays as it is.",
        ["couldNotSetSchoolYear"] = "{course}'s school year could not be saved. Try again in a moment.",
        ["cannotTellHeadline"] = "Plantoir cannot tell whether {course} is kept for reference",
        ["cannotTellBecauseUnreadable"] =
            "Plantoir could not read {course}’s settings, so it could not tell whether the course is kept for reference. Nothing was deployed. Open Course Settings and check them.",
        ["cannotTellBecauseUnreadableToChange"] =
            "Plantoir could not read {course}’s settings, so it could not tell whether the course is kept for reference. Open Course Settings and check them.",
        ["cannotTellBecauseUnreadableToShare"] =
            "Plantoir could not read {course}’s settings, so it could not tell whether the course is kept for reference. Nothing was shared. Open Course Settings and check them.",
        ["cannotTellBecauseOddValue"] = "its settings say something other than true or false",
        ["pagesAreLocked"] = "Plantoir keeps this course's pages locked, so they stay as they were.",
        ["obsidianOpensThemForReading"] =
            "Obsidian opens them for reading. If you switch a page to editing and type, Obsidian will say it couldn’t save, and the page stays as it was.",
        ["neverDeployed"] = "{course} is kept for reference. Preview it to read its pages; it is never deployed.",
        ["copyIsASnapshot"] =
            "This records {course} as it is today. You can keep teaching it as usual — nothing here changes. To take a fresher copy later, delete this one first, then copy again.",
        ["keepACopyLeavesAddOnsBehind"] =
            "The copy is made without {course}'s Obsidian add-ons and their settings, so nothing in them can put it online. {course} keeps them.",
        ["codeAlreadyInThatYear"] = "You already have a {code} kept for reference from {year}. Choose a different school year.",
        ["codeAlreadyWithNoYear"] = "You already have a {code} kept for reference with no school year. Choose a school year for this one.",
        ["codeAlreadyInThatGroup"] = "You already have a {code} kept for reference in {group}. Choose a different group.",
        ["groupTitle"] = "Reference Courses",
        ["keepACopyMenuItem"] = "Keep a Copy for Reference…",
        ["setSchoolYearMenuItem"] = "Set School Year…",
        // #899 W8c-1b: the alert a one-file settings change that stopped part
        // way and could not be finished shows (SettingPutBackOffer).
        ["settingCouldNotBeChanged"] = "The {setting} could not be changed.",
        ["settingCanBePutBack"] = "Plantoir can put it back to {value}.",
        ["settingsCanBePutBack"] = "Plantoir can put them back as they were.",
    };

    /// <summary>The lists of <c>referenceCourses.wording</c>, by key: each compared with the contract as a list.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> WordingLists = new Dictionary<string, IReadOnlyList<string>>
    {
        // Not Now (the close button, Escape), then Put It Back (the primary and default, Enter).
        ["settingCouldNotBeChangedButtons"] = ["Not Now", "Put It Back"],
    };

    private static string Say(string key, params (string Name, string Value)[] fills) =>
        fills.Aggregate(Wording[key], (text, fill) => text.Replace("{" + fill.Name + "}", fill.Value));

    public static string StaysAsItIs(string course) => Say("staysAsItIs", ("course", course));
    public static string CouldNotSetSchoolYear(string course) => Say("couldNotSetSchoolYear", ("course", course));
    public static string NeverDeployed(string course) => Say("neverDeployed", ("course", course));
    public static string CopyIsASnapshot(string course) => Say("copyIsASnapshot", ("course", course));
    public static string KeepACopyLeavesAddOnsBehind(string course) => Say("keepACopyLeavesAddOnsBehind", ("course", course));
    public static string CodeAlreadyInThatYear(string code, string year) => Say("codeAlreadyInThatYear", ("code", code), ("year", year));
    public static string CodeAlreadyWithNoYear(string code) => Say("codeAlreadyWithNoYear", ("code", code));
    public static string CodeAlreadyInThatGroup(string code, string group) => Say("codeAlreadyInThatGroup", ("code", code), ("group", group));
    public static string PagesAreLocked => Wording["pagesAreLocked"];
    public static string ObsidianOpensThemForReading => Wording["obsidianOpensThemForReading"];
    public static string GroupTitle => Wording["groupTitle"];
    public static string KeepACopyMenuItem => Wording["keepACopyMenuItem"];
    public static string SetSchoolYearMenuItem => Wording["setSchoolYearMenuItem"];
    public static string SettingCouldNotBeChanged(string setting) => Say("settingCouldNotBeChanged", ("setting", setting));
    public static string SettingCanBePutBack(string value) => Say("settingCanBePutBack", ("value", value));
    public static string SettingsCanBePutBack => Wording["settingsCanBePutBack"];
    public static string NotNowButton => WordingLists["settingCouldNotBeChangedButtons"][0];
    public static string PutItBackButton => WordingLists["settingCouldNotBeChangedButtons"][1];

    /// <summary>
    /// What a screen reader says for a reference course's sidebar row: "ICS3U,
    /// kept for reference, 2025–26", or "ICS3U, kept for reference" with no
    /// year (#426). The row SHOWS only the code, which is faithful but leaves
    /// the reference ICS3U and the live ICS3U announced identically. Windows'
    /// own (no contract key): the mac's VoiceOver reads SwiftUI rows by their
    /// labels, and #426 records no mac obligation.
    /// </summary>
    public static string SpokenRowName(string shownCode, int? schoolYear) =>
        schoolYear is int year
            ? $"{shownCode}, kept for reference, {SchoolYear.Label(year)}"
            : $"{shownCode}, kept for reference";

    /// <summary><c>referenceCourses.importing.wording.noSchoolYear</c> — how a year that is not set reads in a sentence.</summary>
    public const string NoSchoolYear = "no school year";

    /// <summary>
    /// This app's own sentence for a Keep a Copy name already on disk (the
    /// mac's <c>ReferenceCopier.Problem.folderAlreadyExists</c>, which is not
    /// contract data).
    /// </summary>
    public static string FolderAlreadyThere(string folder) =>
        $"There is already a course folder called {folder}. Choose a different name.";

    /// <summary>This app's own sentence for a copy that failed part way, carrying the system's reason.</summary>
    public static string CopyCouldNotBeMade(string reason) => $"The copy could not be made: {reason}";
}
