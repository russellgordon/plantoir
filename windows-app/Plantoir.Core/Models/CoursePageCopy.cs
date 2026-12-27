using System.Text;
using System.Text.RegularExpressions;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// Copy a Page from This Course… (#247, mac #207;
/// <c>contracts/shared-rules.json → copyingAPageBetweenCourses</c>): one page
/// out of one course and into another, with the pictures and files it shows
/// and — on a checklist — the pages it links to.
///
/// <para><b>The two promises.</b> A copy ALWAYS arrives hidden from students
/// in every section of the destination (<see cref="CopyPageFrontmatter"/>),
/// and nothing already in the destination is changed, renamed or written over.
/// Anything the page names that is not carried is LISTED.</para>
///
/// <para><b>Never overwritten, and on NTFS that is this class's job, not the
/// file system's.</b> Every write is <see cref="FileMode.CreateNew"/>, never a
/// <c>File.Exists</c> check (a check has a window); an
/// <see cref="IOException"/> with HResult 0x80070050 (ERROR_FILE_EXISTS) is the
/// ordinary "already here" skip. CreateNew refuses a name differing only by
/// CASE — but MEASURED on NTFS (bundle-6 plan §0), it does NOT refuse one
/// differing only by how an accent is SPELLED (NFC against NFD): NTFS makes a
/// second file. So the name index — NFC-composed, then upper-cased, ordinal,
/// <c>.md</c> dropped — is the ONLY guard against an accent twin here, where on
/// the mac <c>O_EXCL</c> refuses it too. It is updated after EACH successful
/// write (bundle-6 ruling 5), so two twins arriving in one run cannot both be
/// written.</para>
///
/// <para><b>Names are written as the SOURCE spelled them.</b> .NET's listing
/// and <see cref="Path.Combine(string, string)"/> leave an NFD name exactly as
/// stored (measured), so a name is normalised only to COMPARE.</para>
/// </summary>
public static class CoursePageCopy
{
    /// <summary>The one folder this feature may create: Plantoir looks after it.</summary>
    public const string MediaFolder = "Media";

    /// <summary>Generated folders, never indexed (<c>neverOverwritten.theBuiltWebsiteIsNotIndexed</c>).</summary>
    public static readonly IReadOnlyList<string> NotIndexed =
        new[] { ".merged_output", "node_modules", ".git", ".quartz-cache", ".cache", ".obsidian" };

    /// <summary>How the rename search ends: a numbered name up to this, then the page is not copied.</summary>
    public const int MostNumberedNames = 50;

    private const int ErrorFileExists = unchecked((int)0x80070050);
    private const int ErrorAlreadyExists = unchecked((int)0x800700B7);

    /// <summary>A name as it is COMPARED: NFC, then upper-cased, ordinal.</summary>
    public static string Fold(string name) => name.Normalize(NormalizationForm.FormC).ToUpperInvariant();

    /// <summary>A page's name as it is compared: the file name without <c>.md</c>, folded.</summary>
    public static string PageKey(string fileName) =>
        Fold(fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? fileName[..^3] : fileName);

    // ---- What is offered ---------------------------------------------------

    /// <summary>
    /// The pages that may be copied: directly inside a TOP-LEVEL shared folder
    /// of the source, never a folder's <c>index.md</c>, never deeper, and never
    /// what Undo kept (#1068, ruling 218.3). Relative paths with forward
    /// slashes, sorted.
    /// </summary>
    public static List<string> Offered(Course source) =>
        FoldersOnDisk(source)
            .SelectMany(folder => SafeFiles(Path.Combine(source.DirectoryPath, folder), "*.md")
                .Where(file => !Path.GetFileName(file).Equals("index.md", StringComparison.OrdinalIgnoreCase))
                .Select(file => folder + "/" + Path.GetFileName(file)))
            .Where(path => !KeptByUndoName.IsInWhatUndoKeeps(path))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Why the first stage's Copy waits, or null when nothing stops it: the
    /// sentence the dialog's note shows while Copy is greyed (the mac's
    /// <c>CopyPageSheet.refusal</c>, in its order). A Rename folder of the
    /// SOURCE is asked first, before every other reason, and of the
    /// destination last (#1067: "Copy a Page refuses and greys BOTH ways"),
    /// with the same sentence the press refuses with,
    /// <see cref="CourseActivity.FolderRenameRefusal"/>. Then a deploy of the
    /// destination, by this app or by another program (#1152), with the
    /// sentence the write refuses with; a deploy only reads the source.
    /// </summary>
    public static string? WhyCopyWaits(string workspacePath, Course source, int pagesOffered, int destinationsOffered, Course? destination)
    {
        if (CourseActivity.FolderRenameRefusal(workspacePath, source.Code) is { } sourceRenaming) return sourceRenaming;
        // A whole-course restore of the source greys Copy too, with its reason (#899 Win-37, the mac's u7-23 M1).
        if (CourseActivity.CourseIsBeingRestored(workspacePath, source.Code)) return SpecialNames.RestoreCourseUnderWayMenuReason;
        string course = ReferenceCourse.ShownCode(source);
        if (pagesOffered == 0) return CopyPageWording.Say("thisCourseHasNoPagesToCopy", ("course", course));
        if (destinationsOffered == 0) return CopyPageWording.Say("thereIsNoCourseToCopyInto");
        if (destination is null) return null;
        if (FoldersOffered(destination).Count == 0)
            return CopyPageWording.Say("thatCourseHasNowhereToPutIt", ("course", ReferenceCourse.ShownCode(destination)));
        if (CourseActivity.FolderRenameRefusal(workspacePath, destination.Code) is { } destinationRenaming) return destinationRenaming;
        if (CourseActivity.CourseIsBeingRestored(workspacePath, destination.Code)) return SpecialNames.RestoreCourseUnderWayMenuReason;
        return CourseActivity.IsBeingDeployed(workspacePath, destination.Code)
            ? CopyPageWording.Say("thatCourseIsDeployingRightNow", ("course", ReferenceCourse.ShownCode(destination)))
            : null;
    }

    /// <summary>
    /// Whether Copy is greyed because a whole-course change outside Undo is
    /// being made in the source or the destination (#1070): with no line, as
    /// everything such a change greys. The press says why.
    /// </summary>
    public static bool AnotherChangeGreysCopy(string workspacePath, Course source, Course? destination) =>
        CourseActivity.CourseIsChangingOutsideUndo(workspacePath, source.Code)
        || (destination is not null && CourseActivity.CourseIsChangingOutsideUndo(workspacePath, destination.Code));

    /// <summary>
    /// Copy a Page's refusal while a whole-course change outside Undo is being
    /// made in the source or the destination (#1070), naming whichever is
    /// changing, the source first; or null. Asked at the press and again
    /// after the backup, since a change can begin meanwhile.
    /// </summary>
    public static string? WhyAnotherChangeWaits(string workspacePath, Course source, Course destination, string page)
    {
        foreach (Course course in new[] { source, destination })
        {
            if (!CourseActivity.CourseIsChangingOutsideUndo(workspacePath, course.Code)) continue;
            return Undo.RefusedForAnotherChange.Said(Undo.RefusedForAnotherChange.CopyPage(
                Path.GetFileNameWithoutExtension(page), ReferenceCourse.ShownCode(course), listIsBusy: false));
        }
        return null;
    }

    /// <summary>The destination's shared folders that are listed AND on disk — the only places a page may land.</summary>
    public static List<string> FoldersOffered(Course destination) => FoldersOnDisk(destination);

    private static List<string> FoldersOnDisk(Course course) =>
        course.Configuration.SharedFolders
            .Where(folder => folder.Length > 0 && !folder.Contains('/') && !folder.Contains('\\')
                             && Directory.Exists(Path.Combine(course.DirectoryPath, folder)))
            .ToList();

    /// <summary>The destinations a source can be copied into: courses being taught, never a reference course, never itself.</summary>
    public static List<Course> Destinations(Course source, IEnumerable<Course> courses) =>
        courses.Where(course => !ReferenceCourse.IsKeptForReference(course)
                                && !string.Equals(course.DirectoryPath, source.DirectoryPath, StringComparison.OrdinalIgnoreCase))
            .ToList();

    // ---- The plan --------------------------------------------------------------

    /// <param name="Page">The source page, relative, forward slashes ("Concepts/Recursion.md").</param>
    /// <param name="IntoFolder">The destination shared folder the chosen page lands in.</param>
    /// <param name="Unticked">Linked pages the teacher unticked, by name; required pages ignore it.</param>
    public sealed record Request(Course Source, Course Destination, string Page, string IntoFolder,
                                 bool AlsoCopiesLinkedPages, IReadOnlySet<string>? Unticked = null);

    public enum MediaKind { Created, Reused, Renamed }

    /// <summary>One picture or file the copied pages show.</summary>
    /// <param name="SourcePath">The file in the source's Media, as listed.</param>
    /// <param name="NameAsWritten">The name the page's text uses, which a rename rewrites.</param>
    /// <param name="DestinationName">The name it has in the destination's Media.</param>
    public sealed record PlannedMedia(string SourcePath, string NameAsWritten, string DestinationName, MediaKind Kind, long Bytes)
    {
        public string SourceName => Path.GetFileName(SourcePath);
    }

    /// <summary>One page that will be copied.</summary>
    public sealed record PlannedPage(string Name, string SourcePath, string DestinationRelative, bool IsChosen, bool Required,
                                     IReadOnlyList<PlannedMedia> Media);

    /// <summary>A page or file not copied, and the contract key (result tense) that says why.</summary>
    public sealed record Skip(string Name, string Reason);

    /// <summary>A page's reason when the copy was refused because another change is still being made: said as <c>refusedForAnotherChange.copyPage</c>, the wait once at the end (#899 Win-36, Round 23 number 1).</summary>
    public const string RefusedForAnotherChangeReason = "refusedForAnotherChange";

    /// <summary>A page's reason when a full disk stopped the copy, which stops the whole of it (<c>whenTheDiskIsFull</c>, ruling 222.1).</summary>
    public const string TheDiskIsFullReason = "thePageCouldNotBeWrittenTheDiskIsFull";

    /// <summary>
    /// The skips in the order the result says them (#949 E7, the mac's order
    /// since 30de77381; Round 23 number 1): the pages refused for another
    /// change first, then null where <c>waitAMoment</c> is said, once, straight
    /// after them, then every other skip in its own order. No null when no
    /// page was refused. The pages a full disk stopped come last, and only the
    /// last of them keeps that reason, so the disk is said once.
    /// </summary>
    public static List<Skip?> SkipsInTheOrderSaid(IReadOnlyList<Skip> skipped)
    {
        var said = new List<Skip?>();
        foreach (Skip skip in skipped)
            if (skip.Reason == RefusedForAnotherChangeReason) said.Add(skip);
        if (said.Count > 0) said.Add(null);
        var stoppedByTheDisk = new List<Skip>();
        foreach (Skip skip in skipped)
        {
            if (skip.Reason == TheDiskIsFullReason) stoppedByTheDisk.Add(skip);
            else if (skip.Reason != RefusedForAnotherChangeReason) said.Add(skip);
        }
        for (int index = 0; index < stoppedByTheDisk.Count; index++)
        {
            bool isTheLast = index == stoppedByTheDisk.Count - 1;
            said.Add(isTheLast ? stoppedByTheDisk[index] : stoppedByTheDisk[index] with { Reason = "thePageCouldNotBeWritten" });
        }
        return said;
    }

    public sealed record Plan(
        IReadOnlyList<PlannedPage> Pages,
        IReadOnlyList<PlannedMedia> Media,
        IReadOnlyList<Skip> Skipped,
        IReadOnlyList<string> LinksLeadingNowhere,
        IReadOnlyList<string> LinkedPageRows)
    {
        public IEnumerable<PlannedMedia> Brought => Media.Where(m => m.Kind != MediaKind.Reused);
        public long BytesBrought => Brought.Sum(m => m.Bytes);
        public IReadOnlyDictionary<string, string> Renamed =>
            Media.Where(m => m.Kind == MediaKind.Renamed).ToDictionary(m => m.SourceName, m => m.DestinationName);
    }

    /// <summary>The future-tense twin of each skip reason, for the checklist (<c>hidden.readBackAndDelete.theChecklistIsInTheFUTURE</c>).</summary>
    public static string FutureOf(string reason) => reason switch
    {
        "aPageOfThatNameIsAlreadyHere" => "willBeLeftAsItIs",
        "aClassPageWasLeftAlone" => "aClassPageWillBeLeftAlone",
        "anIndexPageIsNotCopied" => "anIndexPageWillNotBeCopied",
        "aPageAtTheCourseRootIsNotCopied" => "aPageAtTheCourseRootWillNotBeCopied",
        "aPageInsideOneSectionsFolderIsNotCopied" => "aPageInsideOneSectionsFolderWillNotBeCopied",
        _ => reason,
    };

    private enum PageKind { Copyable, Class, Index, Root, Section }

    /// <summary>
    /// What a copy WOULD do, reading both courses and writing nothing. A
    /// linked page is followed when the teacher asked for linked pages and has
    /// not unticked it; a page shown INSIDE a copied page always comes, and is
    /// required while that page comes. A class page stops the walk.
    /// </summary>
    public static Plan MakePlan(Request request)
    {
        var source = request.Source;
        var destination = request.Destination;
        var unticked = request.Unticked ?? new HashSet<string>();
        var destinationPages = PageIndex(destination.DirectoryPath);
        var sourcePages = PageIndexWithPaths(source.DirectoryPath);
        var sourceMedia = MediaIn(source.DirectoryPath);
        var destinationMedia = MediaIn(destination.DirectoryPath).ToDictionary(file => Fold(Path.GetFileName(file)), file => file);
        var foldersOffered = FoldersOffered(destination);
        var classFolders = ClassFolderRule.Names(source.Configuration.ClassFolder, source.Configuration.PerSectionFolders);

        var pages = new List<PlannedPage>();
        var media = new List<PlannedMedia>();
        var skipped = new List<Skip>();
        var nowhere = new List<string>();
        var rows = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<(string Relative, bool IsChosen, bool Required)>();
        queue.Enqueue((request.Page, true, true));
        visited.Add(PageKey(Path.GetFileName(request.Page)));

        while (queue.Count > 0)
        {
            var (relative, isChosen, required) = queue.Dequeue();
            string fileName = relative.Split('/')[^1];
            string name = fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? fileName[..^3] : fileName;
            if (destinationPages.Contains(PageKey(fileName)))
            {
                skipped.Add(new Skip(name, "aPageOfThatNameIsAlreadyHere"));
                if (isChosen) break;
                continue;
            }
            string sourcePath = Path.Combine(source.DirectoryPath, relative.Replace('/', Path.DirectorySeparatorChar));
            // A page that is not UTF-8 cannot be read either: a copy would lose its letters (#1197).
            string? text;
            try { text = PageToRewrite.TextAt(sourcePath); }
            catch { text = null; }
            if (text is null)
            {
                skipped.Add(new Skip(name, "thePageCouldNotBeRead"));
                if (isChosen) break;
                continue;
            }

            // The pictures and files it shows, settled now.
            var shown = new List<PlannedMedia>();
            bool namesRanOut = false;
            foreach (var reference in References(text).Where(r => r.IsFile))
            {
                var found = FindInSource(reference.Name, sourceMedia);
                if (found is null) { AddOnce(nowhere, reference.Written); continue; }
                if (found.Value.ByFoldingSpaces) AddOnce(nowhere, reference.Written);
                var already = media.Concat(shown).FirstOrDefault(m => string.Equals(m.SourcePath, found.Value.Path, StringComparison.OrdinalIgnoreCase));
                if (already is not null)
                {
                    if (!shown.Contains(already)) shown.Add(already with { NameAsWritten = reference.Name });
                    continue;
                }
                var planned = Settle(found.Value.Path, reference.Name, source.Code, destinationMedia, media.Concat(shown));
                if (planned is null) { namesRanOut = true; break; }
                shown.Add(planned);
            }
            if (namesRanOut)
            {
                skipped.Add(new Skip(name, "thePicturesCouldNotBePointedAtTheirNewNames"));
                if (isChosen) break;
                continue;
            }

            string topFolder = relative.Contains('/') ? relative.Split('/')[0] : "";
            string landsIn = isChosen
                ? request.IntoFolder
                : foldersOffered.FirstOrDefault(f => f.Equals(topFolder, StringComparison.OrdinalIgnoreCase)) ?? request.IntoFolder;
            pages.Add(new PlannedPage(name, sourcePath, landsIn + "/" + fileName, isChosen, required, shown));
            foreach (var m in shown.Where(m => !media.Any(x => string.Equals(x.SourcePath, m.SourcePath, StringComparison.OrdinalIgnoreCase))))
                media.Add(m);

            // The pages it links to.
            foreach (var reference in References(text).Where(r => !r.IsFile))
            {
                string key = PageKey(reference.Name);
                if (key == PageKey(fileName)) continue;                         // a page naming itself
                if (destinationPages.Contains(key)) continue;                  // the link works already
                if (!sourcePages.TryGetValue(key, out string? linked))
                {
                    AddOnce(nowhere, reference.Written);
                    continue;
                }
                string linkedName = linked.Split('/')[^1][..^3];
                var kind = Classify(linked, classFolders);
                if (kind != PageKind.Copyable)
                {
                    if (!skipped.Any(s => PageKey(s.Name) == key)) skipped.Add(new Skip(linkedName, ReasonFor(kind)));
                    continue;
                }
                if (!reference.IsEmbed && !rows.Contains(linkedName)) rows.Add(linkedName);
                bool follow = reference.IsEmbed
                              || (request.AlsoCopiesLinkedPages && !unticked.Contains(linkedName));
                if (!follow)
                {
                    if (!visited.Contains(key)) AddOnce(nowhere, reference.Written);
                    continue;
                }
                if (visited.Add(key)) queue.Enqueue((linked, false, reference.IsEmbed));
            }
        }

        // A page that did not come along takes nothing with it.
        var used = pages.SelectMany(p => p.Media).Select(m => m.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        media.RemoveAll(m => !used.Contains(m.SourcePath));
        return new Plan(pages, media, skipped, nowhere, rows);
    }

    private static void AddOnce(List<string> list, string item)
    {
        if (!list.Contains(item)) list.Add(item);
    }

    private static string ReasonFor(PageKind kind) => kind switch
    {
        PageKind.Class => "aClassPageWasLeftAlone",
        PageKind.Index => "anIndexPageIsNotCopied",
        PageKind.Root => "aPageAtTheCourseRootIsNotCopied",
        PageKind.Section => "aPageInsideOneSectionsFolderIsNotCopied",
        _ => "",
    };

    private static PageKind Classify(string relative, IReadOnlyList<string> classFolders)
    {
        var segments = relative.Split('/');
        if (segments[^1].Equals("index.md", StringComparison.OrdinalIgnoreCase)) return PageKind.Index;
        if (segments.Length == 1) return PageKind.Root;
        if (Regex.IsMatch(segments[0], @"^section[0-9]+$", RegexOptions.IgnoreCase))
            return ClassFolderRule.IsClassPage(string.Join("/", segments.Skip(1)), classFolders) ? PageKind.Class : PageKind.Section;
        return PageKind.Copyable;
    }

    /// <summary>
    /// Where one picture lands: under its own name when the destination has
    /// none of that name; REUSED when it has one with the same bytes; under
    /// "&lt;name&gt; (from &lt;source folder&gt;)&lt;ext&gt;" — then numbered — when the
    /// name holds something different. Null when the bounded search finds no
    /// free name, which means the PAGE is not copied: written with the
    /// original name it would show the teacher their own different picture.
    /// </summary>
    private static PlannedMedia? Settle(string sourcePath, string nameAsWritten, string sourceFolder,
        IReadOnlyDictionary<string, string> destinationMedia, IEnumerable<PlannedMedia> alreadyPlanned)
    {
        string sourceName = Path.GetFileName(sourcePath);
        long bytes = new FileInfo(sourcePath).Length;
        var planned = alreadyPlanned.Select(m => Fold(m.DestinationName)).ToHashSet(StringComparer.Ordinal);
        // Only the DESTINATION is consulted here. Two incoming pictures that
        // are accent twins of each other both plan "created"; the write-time
        // index, updated after each write, is what stops the second (ruling 5).
        if (!destinationMedia.TryGetValue(Fold(sourceName), out string? existing))
            return new PlannedMedia(sourcePath, nameAsWritten, sourceName, MediaKind.Created, bytes);
        if (SameBytes(sourcePath, existing))
            return new PlannedMedia(sourcePath, nameAsWritten, Path.GetFileName(existing), MediaKind.Reused, bytes);

        string stem = Path.GetFileNameWithoutExtension(sourceName), extension = Path.GetExtension(sourceName);
        foreach (string candidate in Enumerable.Range(1, MostNumberedNames)
                     .Select(n => n == 1 ? $"{stem} (from {sourceFolder}){extension}" : $"{stem} (from {sourceFolder}) {n}{extension}"))
        {
            if (planned.Contains(Fold(candidate))) continue;
            if (!destinationMedia.TryGetValue(Fold(candidate), out string? taken))
                return new PlannedMedia(sourcePath, nameAsWritten, candidate, MediaKind.Renamed, bytes);
            if (SameBytes(sourcePath, taken))
                return new PlannedMedia(sourcePath, nameAsWritten, Path.GetFileName(taken), MediaKind.Reused, bytes);
        }
        return null;
    }

    /// <summary>Same size, then the same bytes, read in chunks: a real picture can be hundreds of megabytes.</summary>
    public static bool SameBytes(string a, string b)
    {
        try
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            using var first = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var second = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var left = new byte[1 << 16];
            var right = new byte[1 << 16];
            while (true)
            {
                int read = first.ReadAtLeast(left, left.Length, throwOnEndOfStream: false);
                int other = second.ReadAtLeast(right, right.Length, throwOnEndOfStream: false);
                if (read != other || !left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, other))) return false;
                if (read == 0) return true;
            }
        }
        catch { return false; }
    }

    // ---- Reading what a page names ------------------------------------------

    /// <summary>One thing a page names: a page or a file, as written and as a bare name.</summary>
    public sealed record Reference(string Written, string Name, bool IsEmbed, bool IsFile);

    private static readonly Regex HtmlAttribute = new(@"\b(?:src|href)\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)')",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Every page and file the page names OUTSIDE code and <c>%%</c> comments
    /// (<c>readingALink</c>): wikilinks and embeds (an escaped table pipe ends
    /// the name), Markdown destinations — angle-bracketed ones too — and HTML
    /// <c>src</c>/<c>href</c>. A name with an extension other than <c>.md</c>
    /// is a FILE; a link with a scheme names nothing here.
    /// </summary>
    public static List<Reference> References(string text)
    {
        var found = new List<Reference>();
        foreach (var link in WikiLinks.Parse(text))
        {
            string bare = link.Target.Replace('\\', '/').Split('/')[^1].Trim();
            found.Add(new Reference(link.Target, bare, link.IsEmbed, IsFileName(bare)));
        }
        var ranges = MarkdownCode.NotALinkRanges(text);
        var destinations = MarkdownCode.MatchesOutside(FolderPathRewriter.AngleLink, text, ranges)
            .Select(m => (m.Index, Value: m.Groups[2].Value, Embed: m.Index > 0 && IsEmbedBefore(text, m.Index)))
            .Concat(MarkdownCode.MatchesOutside(FolderPathRewriter.MarkdownLink, text, ranges)
                .Select(m => (m.Index, Value: m.Groups[2].Value, Embed: IsEmbedBefore(text, m.Index))))
            .Concat(MarkdownCode.MatchesOutside(HtmlAttribute, text, ranges)
                .Select(m => (m.Index, Value: m.Groups["v"].Value, Embed: true)))
            .OrderBy(d => d.Index);
        foreach (var (_, value, embed) in destinations)
        {
            string destination = value.Trim();
            if (destination.Length == 0 || destination.StartsWith('#') || destination.StartsWith("//", StringComparison.Ordinal)) continue;
            if (FolderPathRewriter.Scheme.IsMatch(destination)) continue;
            int cut = destination.IndexOfAny(new[] { '#', '?' });
            if (cut >= 0) destination = destination[..cut];
            string decoded;
            try { decoded = Uri.UnescapeDataString(destination); } catch { decoded = destination; }
            string bare = decoded.Replace('\\', '/').Split('/')[^1].Trim();
            if (bare.Length == 0) continue;
            found.Add(new Reference(decoded, bare, embed, IsFileName(bare)));
        }
        return found;
    }

    /// <summary>Whether the <c>](</c> at <paramref name="index"/> closes an image <c>![…]</c>.</summary>
    private static bool IsEmbedBefore(string text, int index)
    {
        int open = text.LastIndexOf('[', Math.Max(0, index));
        return open > 0 && text[open - 1] == '!';
    }

    private static readonly HashSet<string> FileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp", ".avif", ".bmp", ".ico", ".tif", ".tiff", ".heic",
        ".pdf", ".mp4", ".mov", ".webm", ".m4v", ".mp3", ".m4a", ".wav", ".ogg",
        ".zip", ".doc", ".docx", ".ppt", ".pptx", ".xls", ".xlsx", ".csv", ".txt", ".py", ".java", ".swift", ".json", ".html",
    };

    /// <summary>
    /// A FILE rather than a page: an extension from a fixed list, because a
    /// curriculum page is genuinely called <c>E2.6</c> and its ".6" is not one.
    /// </summary>
    private static bool IsFileName(string name)
    {
        string extension = Path.GetExtension(name);
        return extension.Length > 1 && !extension.Equals(".md", StringComparison.OrdinalIgnoreCase) && FileExtensions.Contains(extension);
    }

    /// <summary>The three spaces a typed link carries as an ordinary one: no-break, narrow no-break, figure.</summary>
    private static string FoldSpaces(string name) =>
        name.Replace((char)0x00A0, ' ').Replace((char)0x202F, ' ').Replace((char)0x2007, ' ');

    /// <summary>The file in the source's Media a name points at: exactly, by its folded spelling, then by folding invisible spaces.</summary>
    private static (string Path, bool ByFoldingSpaces)? FindInSource(string name, IReadOnlyList<string> sourceMedia)
    {
        string exact = sourceMedia.FirstOrDefault(file => Path.GetFileName(file) == name) ?? "";
        if (exact.Length > 0) return (exact, false);
        string folded = sourceMedia.FirstOrDefault(file => Fold(Path.GetFileName(file)) == Fold(name)) ?? "";
        if (folded.Length > 0) return (folded, false);
        string spaced = sourceMedia.FirstOrDefault(file => Fold(FoldSpaces(Path.GetFileName(file))) == Fold(FoldSpaces(name))) ?? "";
        return spaced.Length > 0 ? (spaced, true) : null;
    }

    // ---- The indexes --------------------------------------------------------------

    /// <summary>Every page name ANYWHERE in a course, folded — what "a page of that name is already here" asks.</summary>
    public static HashSet<string> PageIndex(string courseDirectory) =>
        Walk(courseDirectory).Where(path => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select(path => PageKey(Path.GetFileName(path))).ToHashSet(StringComparer.Ordinal);

    private static Dictionary<string, string> PageIndexWithPaths(string courseDirectory)
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        // What Undo kept is no page of the course (#1068): a link reaches the
        // page the website has, never the kept one of its name.
        foreach (string path in Walk(courseDirectory).Where(p => p.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                                                                 && !PagePaths.IsKeptByUndo(courseDirectory, p))
                     .OrderBy(p => p.Count(c => c == Path.DirectorySeparatorChar)).ThenBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string key = PageKey(Path.GetFileName(path));
            if (!index.ContainsKey(key))
                index[key] = Path.GetRelativePath(courseDirectory, path).Replace(Path.DirectorySeparatorChar, '/');
        }
        return index;
    }

    private static List<string> MediaIn(string courseDirectory) =>
        SafeFiles(Path.Combine(courseDirectory, MediaFolder), "*").ToList();

    private static IEnumerable<string> SafeFiles(string folder, string pattern)
    {
        try { return Directory.EnumerateFiles(folder, pattern, ReferenceLock.Unfiltered).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<string> Walk(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string folder = pending.Pop();
            List<FileSystemInfo> entries;
            try { entries = new DirectoryInfo(folder).EnumerateFileSystemInfos("*", ReferenceLock.Unfiltered).ToList(); }
            catch { continue; }
            foreach (var entry in entries)
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (entry is DirectoryInfo)
                {
                    if (!NotIndexed.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)) pending.Push(entry.FullName);
                }
                else yield return entry.FullName;
            }
        }
    }

    // ---- The copy ------------------------------------------------------------------

    /// <summary>What a copy did.</summary>
    public sealed class Outcome
    {
        public List<string> PagesCreated { get; } = new();
        public List<Skip> Skipped { get; } = new();
        /// <summary>Null unless the copy was refused because another change is still being made; then whether the list's lock was held (no course named) (#899 Win-36).</summary>
        public bool? AnotherChangeListIsBusy { get; set; }
        public List<string> MediaCreated { get; } = new();
        public List<string> MediaReused { get; } = new();
        public Dictionary<string, string> MediaRenamed { get; } = new();
        public List<string> MediaLeftAlone { get; } = new();
        public List<string> LinksLeadingNowhere { get; } = new();
        /// <summary>Copies that could not be shown hidden AND could not be removed — must not be deployed.</summary>
        public List<string> MustBeRemoved { get; } = new();
        /// <summary>Pages whose source had settings the build could not read, given a block of their own.</summary>
        public int CopiedHiddenBecauseUnreadable { get; set; }
        /// <summary>Set when nothing was written because the act was refused (a contract wording key).</summary>
        public string? Refusal { get; set; }
        /// <summary>Set when nothing was written because a whole-course change outside Undo began during the backup (#1070): the sentence itself.</summary>
        public string? RefusedForAChange { get; set; }
        public string? BackupName { get; set; }

        /// <summary>The disk was full, so nothing was copied (ruling 222.1).</summary>
        public bool WasStoppedByAFullDisk
        {
            get
            {
                foreach (Skip skip in Skipped)
                    if (skip.Reason == TheDiskIsFullReason) return true;
                return false;
            }
        }
    }

    /// <summary>
    /// One Copy a Page window's session: the backup is taken ONCE, before its
    /// first write (<c>theBackup.oncePerSheetNotOncePerPress</c>) — five
    /// presses of "Copy another" are not five backups of a growing course.
    /// </summary>
    public sealed class Session
    {
        private readonly Func<Course, string> _backUp;
        public Session(Func<Course, string> backUp) => _backUp = backUp;
        public string? BackupName { get; private set; }
        public int BackupsTaken { get; private set; }

        /// <summary>The backup's file name, taking it if this session has not; throws when it could not be saved.</summary>
        public string BackUpOnce(Course destination)
        {
            if (BackupName is null)
            {
                BackupName = Path.GetFileName(_backUp(destination));
                BackupsTaken++;
            }
            return BackupName;
        }
    }

    /// <summary>
    /// Writes the plan: the destination's settings re-read for its sections,
    /// the backup once per session, then each page composed hidden and judged
    /// on its exact bytes (hidden for every section, read the same way by the
    /// builder) before anything is written; a page that fails is never
    /// written. The pages that pass and their pictures land as ONE Undo step
    /// (<c>copyAPage</c>, #899 Win-15), all or none. Writes ONE trail line at
    /// the end in every outcome but a refusal.
    /// </summary>
    /// <param name="isDeploying">Asked immediately before the first write; a deploy of the destination refuses.</param>
    public static Outcome Copy(Plan plan, Request request, Session session, Func<bool>? isDeploying = null) =>
        Copy(plan, request, session, isDeploying, undo: null, door: null);

    /// <param name="undo">The list the step is made on: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static Outcome Copy(Plan plan, Request request, Session session, Func<bool>? isDeploying,
                                 Plantoir.Core.Undo.UndoForThisProcess? undo, Plantoir.Core.Undo.UndoDoor? door)
    {
        // Counted as reading from the source for the whole pass, so a replace
        // of that reference course waits (#826, the mac's CopyPageSheet).
        using IDisposable reading = PageCopySourceReads.Begin(request.Source.DirectoryPath);
        var outcome = new Outcome();
        var destination = request.Destination;
        if (isDeploying?.Invoke() == true)
        {
            outcome.Refusal = "thatCourseIsDeployingRightNow";
            return outcome;
        }
        try { outcome.BackupName = session.BackUpOnce(destination); }
        catch
        {
            outcome.Refusal = "theCopyOfTheCourseCouldNotBeSaved";
            return outcome;
        }
        string workingFolder = HowITeachSettingsRow.WorkingFolderOf(Path.GetFullPath(destination.DirectoryPath));
        if (WhyAnotherChangeWaits(workingFolder, request.Source, destination, request.Page) is { } changing)
        {
            outcome.RefusedForAChange = changing;
            return outcome;
        }

        // Re-read immediately before composing: a section added in another
        // window since the plan would otherwise get nothing said about it.
        // The form of its Curriculum connections too, as the settings have it now (#1070).
        CourseConfiguration settings;
        IReadOnlyList<int> sections;
        try
        {
            settings = CourseConfiguration.Load(destination.ConfigFilePath);
            sections = settings.SectionNumbers;
        }
        catch
        {
            settings = destination.Configuration;
            sections = destination.SectionNumbers;
        }

        outcome.Skipped.AddRange(plan.Skipped);
        outcome.LinksLeadingNowhere.AddRange(plan.LinksLeadingNowhere);
        var pageIndex = PageIndex(destination.DirectoryPath);
        string mediaFolder = Path.Combine(destination.DirectoryPath, MediaFolder);

        // Each page judged on the EXACT bytes the step would write, before
        // anything is written (#899 Win-15; the mac's U4d-1): hidden for
        // every section AND read the same way by the builder. A page that
        // fails is never written: no write, read back and delete any more.
        var pagesToWrite = new List<(PlannedPage Page, string Target, byte[] Bytes, bool Unreadable)>();
        // A page as it came where it was is as it came here too: the teacher has not changed it (#1194).
        var whereItWas = new PagesAsTheyCameInAStep(request.Source.DirectoryPath);
        var asTheyCame = new PagesAsTheyCameInAStep(destination.DirectoryPath);
        foreach (var page in plan.Pages)
        {
            string fileName = page.DestinationRelative.Split('/')[^1];
            string target = Path.Combine(destination.DirectoryPath, page.DestinationRelative.Replace('/', Path.DirectorySeparatorChar));
            if (pageIndex.Contains(PageKey(fileName)))
            {
                outcome.Skipped.Add(new Skip(page.Name, "aPageOfThatNameIsAlreadyHere"));
                continue;
            }
            byte[] sourceBytes;
            try { sourceBytes = File.ReadAllBytes(page.SourcePath); }
            catch { outcome.Skipped.Add(new Skip(page.Name, "thePageCouldNotBeRead")); continue; }
            if (PageToRewrite.TextOf(sourceBytes) is not { } source)
            {
                outcome.Skipped.Add(new Skip(page.Name, "thePageCouldNotBeRead"));
                continue;
            }
            source = PagesThatComeIn.CopiedPage(source, page.DestinationRelative, settings);

            var renamed = page.Media.Where(m => !string.Equals(m.NameAsWritten, m.DestinationName, StringComparison.Ordinal)
                                                && m.Kind != MediaKind.Created)
                .GroupBy(m => m.NameAsWritten).ToDictionary(g => g.Key, g => g.First().DestinationName);
            string rewritten = PointedAt(source, renamed);
            if (References(rewritten).Any(r => r.IsFile && renamed.ContainsKey(r.Name) && !renamed.ContainsValue(r.Name)))
            {
                outcome.Skipped.Add(new Skip(page.Name, "thePicturesCouldNotBePointedAtTheirNewNames"));
                continue;
            }
            bool unreadableBlock = PageVisibilityReader.FenceIndices(rewritten) is null && PageVisibilityReader.OpensAFence(rewritten);
            string? composed = CopyPageFrontmatter.Compose(rewritten, sections);
            if (composed is null)
            {
                outcome.Skipped.Add(new Skip(page.Name, "theCopyCouldNotBeMadeHidden"));
                continue;
            }
            byte[] bytes = new UTF8Encoding(false).GetBytes(composed);
            string judged = new UTF8Encoding(false).GetString(bytes);
            if (!CopyPageFrontmatter.IsCertainlyHidden(judged, sections))
            {
                outcome.Skipped.Add(new Skip(page.Name,
                    CopyPageFrontmatter.BuilderAgrees(judged) ? "theCopyCouldNotBeMadeHidden" : "thePageIsWrittenInAWayPlantoirCannotBeSureOf"));
                continue;
            }
            if (!CopyPageFrontmatter.BuilderAgrees(judged))
            {
                outcome.Skipped.Add(new Skip(page.Name, "thePageIsWrittenInAWayPlantoirCannotBeSureOf"));
                continue;
            }
            pageIndex.Add(PageKey(fileName));                                    // after EACH page planned (ruling 5)
            pagesToWrite.Add((page, target, bytes, unreadableBlock));
            if (whereItWas.IsAsItCame(sourceBytes)) asTheyCame.Made(bytes);
        }

        // A copy that plans no page makes no step, and brings no picture.
        if (pagesToWrite.Count == 0)
        {
            ActivityTrail.Note(ActivityTrail.Event.PagesCopiedFromAnotherCourse, TrailLine(request, outcome));
            return outcome;
        }

        // The pictures, read now by their exact names, only because a page passed.
        var mediaIndex = SafeFiles(mediaFolder, "*").Select(f => Fold(Path.GetFileName(f))).ToHashSet(StringComparer.Ordinal);
        var picturesToWrite = new List<(PlannedMedia File, byte[] Bytes)>();
        foreach (var file in plan.Media)
        {
            if (file.Kind == MediaKind.Reused) { outcome.MediaReused.Add(file.DestinationName); continue; }
            if (mediaIndex.Contains(Fold(file.DestinationName)))
            {
                // A twin spelled another way, or one that appeared since the
                // plan: never a second file, never an overwrite.
                outcome.MediaLeftAlone.Add(file.DestinationName);
                outcome.Skipped.Add(new Skip(file.DestinationName, "aPictureCouldNotBeCopied"));
                continue;
            }
            byte[] pictureBytes;
            try { pictureBytes = ReadShared(file.SourcePath); }
            catch
            {
                outcome.Skipped.Add(new Skip(file.DestinationName, "aPictureCouldNotBeCopied"));
                continue;
            }
            mediaIndex.Add(Fold(file.DestinationName));                           // after EACH picture planned (ruling 5)
            picturesToWrite.Add((file, pictureBytes));
        }

        // ONE step (#899 Win-15): each page a new file, then each picture a
        // new file in Media, or ONE createTree of Media when there is none.
        // The destination's files are written only by the door: fresh files
        // carry no lock, so nothing is cleared after the write.
        string courseDirectory = Path.GetFullPath(destination.DirectoryPath);
        var step = new Plantoir.Core.Undo.UndoActionStep(new Plantoir.Core.Undo.UndoStepMaker("sheet", CopyAPageActionKey),
            HowITeachSettingsRow.WorkingFolderOf(courseDirectory),
            Path.GetFileName(Path.TrimEndingDirectorySeparator(courseDirectory)),
            section: null, holds: "course", undo: undo, door: door);
        bool somethingThereWhenPlanned = false;
        bool theDiskIsFull = false;
        try
        {
            foreach (var (_, target, bytes, _) in pagesToWrite)
            {
                step.WriteBytes(target, bytes);
                if (step.WasThereWhenPlanned(target)) somethingThereWhenPlanned = true;
            }
            if (picturesToWrite.Count > 0)
            {
                if (Directory.Exists(mediaFolder))
                {
                    foreach (var (file, bytes) in picturesToWrite)
                    {
                        string target = Path.Combine(mediaFolder, file.DestinationName);
                        step.WriteBytes(target, bytes);
                        if (step.WasThereWhenPlanned(target)) somethingThereWhenPlanned = true;
                    }
                }
                else
                {
                    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                    foreach (var (file, bytes) in picturesToWrite) files[file.DestinationName] = bytes;
                    step.MakeTree(mediaFolder, [], files);
                }
            }
            if (!somethingThereWhenPlanned)
            {
                asTheyCame.PlanInto(step);
                foreach (var (_, target, _, _) in pagesToWrite) BeforeWritingAPage?.Invoke(target);
                step.Make();
            }
        }
        catch (Plantoir.Core.Undo.UndoStepAnotherChangeException another)
        {
            // Another change still being made (#899 Win-36, Round 23 number
            // 1): each page named as refused for it, the wait said once at the
            // end by the dialog; each picture as not copied, as today.
            outcome.AnotherChangeListIsBusy = another.ListIsBusy;
            foreach (var (page, _, _, _) in pagesToWrite)
                outcome.Skipped.Add(new Skip(page.Name, RefusedForAnotherChangeReason));
            foreach (var (file, _) in picturesToWrite)
                outcome.Skipped.Add(new Skip(file.DestinationName, "aPictureCouldNotBeCopied"));
            ActivityTrail.Note(ActivityTrail.Event.PagesCopiedFromAnotherCourse, TrailLine(request, outcome));
            return outcome;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            somethingThereWhenPlanned = true;
            // Told by the system's error, never by its words: every other cause keeps today's line.
            theDiskIsFull = error is Plantoir.Core.Undo.UndoStepRefusedException { IsForAFullDisk: true };
        }
        if (somethingThereWhenPlanned)
        {
            // Refused: nothing created. Each page is said by what is at its
            // place now, each picture as not copied; no counts, no renames.
            foreach (var (page, target, _, _) in pagesToWrite)
            {
                bool somethingHere = File.Exists(target) || Directory.Exists(target);
                outcome.Skipped.Add(new Skip(page.Name, somethingHere ? "aPageOfThatNameIsAlreadyHere"
                    : theDiskIsFull ? TheDiskIsFullReason : "thePageCouldNotBeWritten"));
            }
            // After a full disk there is no page to show a picture that was not copied.
            foreach (var (file, _) in picturesToWrite)
                if (!theDiskIsFull) outcome.Skipped.Add(new Skip(file.DestinationName, "aPictureCouldNotBeCopied"));
            ActivityTrail.Note(ActivityTrail.Event.PagesCopiedFromAnotherCourse, TrailLine(request, outcome));
            return outcome;
        }

        foreach (var (page, _, _, unreadable) in pagesToWrite)
        {
            if (unreadable) outcome.CopiedHiddenBecauseUnreadable++;
            outcome.PagesCreated.Add(page.DestinationRelative);
        }
        foreach (var (file, _) in picturesToWrite)
        {
            if (file.Kind == MediaKind.Renamed) outcome.MediaRenamed[file.SourceName] = file.DestinationName;
            outcome.MediaCreated.Add(file.DestinationName);
        }

        ActivityTrail.Note(ActivityTrail.Event.PagesCopiedFromAnotherCourse, TrailLine(request, outcome));
        return outcome;
    }

    /// <summary>A size as a teacher reads it: "820 KB", "1.4 MB", "2.1 GB".</summary>
    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{Math.Max(1, (bytes + 1023) / 1024)} KB",
        < 1024L * 1024 * 1024 => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.#} MB", bytes / 1048576.0),
        _ => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.#} GB", bytes / 1073741824.0),
    };

    /// <summary>A test's racing creator: called with each planned page's path after every check and planning, just before the step is made.</summary>
    internal static Action<string>? BeforeWritingAPage { get; set; }

    /// <summary><c>undo-action-steps.json</c> → <c>copyAPage</c>'s action key.</summary>
    internal const string CopyAPageActionKey = "copyAPage";

    /// <summary>A picture's bytes, read with every kind of sharing, so a locked or open source still reads: no attribute and no access entry travels.</summary>
    private static byte[] ReadShared(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var bytes = new MemoryStream();
        input.CopyTo(bytes, 1 << 20);
        return bytes.ToArray();
    }

    /// <summary>
    /// The page with every reference to a renamed file pointed at its new name:
    /// a wikilink's name, an angle-bracketed destination written PLAIN, a
    /// Markdown or HTML destination with its spaces escaped as written.
    /// </summary>
    public static string PointedAt(string text, IReadOnlyDictionary<string, string> renamed)
    {
        if (renamed.Count == 0) return text;
        string Replace(string written, bool escapeSpaces)
        {
            string decoded;
            try { decoded = Uri.UnescapeDataString(written); } catch { decoded = written; }
            int slash = Math.Max(decoded.LastIndexOf('/'), decoded.LastIndexOf('\\'));
            string bare = decoded[(slash + 1)..];
            if (!renamed.TryGetValue(bare, out string? to)) return written;
            string head = written[..Math.Max(0, Math.Max(written.LastIndexOf('/'), written.LastIndexOf('\\')) + 1)];
            return head + (escapeSpaces ? to.Replace(" ", "%20") : to);
        }
        var ranges = MarkdownCode.NotALinkRanges(text);
        var edits = new List<(int Start, int Length, string Text)>();
        foreach (Match m in MarkdownCode.MatchesOutside(WikiLinks.TargetPattern, text, ranges))
        {
            string updated = Replace(m.Groups[2].Value, escapeSpaces: false);
            if (updated != m.Groups[2].Value) edits.Add((m.Groups[2].Index, m.Groups[2].Length, updated));
        }
        foreach (Match m in MarkdownCode.MatchesOutside(FolderPathRewriter.AngleLink, text, ranges))
        {
            string updated = Replace(m.Groups[2].Value, escapeSpaces: false);
            if (updated != m.Groups[2].Value) edits.Add((m.Groups[2].Index, m.Groups[2].Length, updated));
        }
        foreach (Match m in MarkdownCode.MatchesOutside(FolderPathRewriter.MarkdownLink, text, ranges))
        {
            string updated = Replace(m.Groups[2].Value, escapeSpaces: true);
            if (updated != m.Groups[2].Value) edits.Add((m.Groups[2].Index, m.Groups[2].Length, updated));
        }
        foreach (Match m in MarkdownCode.MatchesOutside(HtmlAttribute, text, ranges))
        {
            string updated = Replace(m.Groups["v"].Value, escapeSpaces: true);
            if (updated != m.Groups["v"].Value) edits.Add((m.Groups["v"].Index, m.Groups["v"].Length, updated));
        }
        var builder = new StringBuilder(text);
        foreach (var (start, length, replacement) in edits.OrderByDescending(e => e.Start))
            builder.Remove(start, length).Insert(start, replacement);
        return builder.ToString();
    }

    /// <summary>
    /// The trail line: from-folder, to course and folder, the counts, the
    /// backup's name — never a page's title or a picture's name.
    /// </summary>
    public static string TrailLine(Request request, Outcome outcome)
    {
        int pagesLeft = outcome.Skipped.Count(s => s.Reason != "aPictureCouldNotBeCopied");
        string line = $"copied from {request.Source.Code} into {ReferenceCourse.ShownCode(request.Destination)} " +
                      $"({request.Destination.Code}), {request.IntoFolder}: {outcome.PagesCreated.Count} pages created, " +
                      $"{pagesLeft} left alone; pictures and files: {outcome.MediaCreated.Count - outcome.MediaRenamed.Count} created, " +
                      $"{outcome.MediaReused.Count} reused, {outcome.MediaRenamed.Count} under a new name, " +
                      $"{outcome.MediaLeftAlone.Count} left alone; backup {outcome.BackupName}";
        if (outcome.CopiedHiddenBecauseUnreadable > 0)
            line += $"; {outcome.CopiedHiddenBecauseUnreadable} copied hidden because their settings could not be read";
        if (outcome.MustBeRemoved.Count > 0)
            line += $"; {outcome.MustBeRemoved.Count} could not be removed and must not be deployed";
        return line;
    }
}
