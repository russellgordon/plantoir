using System.Text.Json;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// What <c>typeset_pdf</c> and <c>picture_of_pdf_page</c> answer (#1254; the
/// mac's <c>AssistMaterials.swift</c> and <c>setup.sh</c>'s MATERIALS BLOCK): a
/// <c>.tex</c> file in the course's folder for materials made into a PDF, and a
/// page of a PDF made into a picture, with the programs Plantoir carries and
/// nothing installed on the PC. The sentences are <c>assist-cases.json</c> →
/// <c>outsideAssistantTools.materials.says</c>; the ones not here are said by
/// <c>scripts\typeset.py</c>, the same program as on a Mac.
/// </summary>
public static class AssistMaterials
{
    // MARK: - Stored properties

    /// <summary>What begins each line of the program's that is for the assistant.</summary>
    public const string SaidAfter = "PLANTOIR_MATERIALS: ";

    /// <summary>This copy of Plantoir has no runtime folder, or its Python could not be started.</summary>
    public const string BuilderNotReady =
        "Nothing was made, because Plantoir’s website builder could not be started on this computer. " +
        "Ask the teacher to preview a section in Plantoir, which says what is wrong, then try again.";

    public const string InsideACourse =
        "“{folder}” is inside a course. Handouts and vocabulary sets are kept outside the courses. " +
        "Use the course’s folder for materials.";

    public const string FolderHoldsTooMuch =
        "“{folder}” holds the teacher’s whole home folder, and a .tex file can read everything in the folder " +
        "it is given. Use the course’s folder for materials.";

    public const string CouldNotSave =
        "The PDF was made, but it could not be saved in {folder}. Check that the folder can be changed, then try again.";

    public const string CouldNotSavePicture =
        "The picture was made, but it could not be saved on this computer. Check that the disk is not full, then try again.";

    public const string CouldNotFinish =
        "“{file}” could not be finished, and no reason was given. Try once more. If it happens again, make the file simpler.";

    public const string PictureAt = "The picture is at {picture}";

    // MARK: - Functions

    /// <summary>
    /// The folder may be a name, which is a folder inside the working folder
    /// (#1257 records it so), and an assistant may write the home folder as <c>~</c>.
    /// </summary>
    public static string WholePath(string folder, string workingFolder, string? home = null)
    {
        if (folder == "~" || folder.StartsWith("~/", StringComparison.Ordinal) || folder.StartsWith("~\\", StringComparison.Ordinal))
            return Path.GetFullPath(folder[1..].TrimStart('/', '\\'), home ?? Home);
        return Path.GetFullPath(folder, Path.GetFullPath(workingFolder));
    }

    /// <summary>
    /// Why a PDF may not be made here, or null. <c>typeset_pdf</c> names no
    /// course, so no gate on a course holds it back; this is what keeps it out
    /// of one. A file inside a course can reach the class website, and a course
    /// kept for reference stays as it is.
    /// </summary>
    public static string? ReasonNotToWrite(string folder, string file, string workingFolder, string? home = null)
    {
        string place = WholePath(folder, workingFolder, home);
        string pdf = Path.GetFullPath(file, place);
        string courses = Path.GetFullPath(Workspace.CoursesDirectory(workingFolder));
        if (Holds(courses, pdf) || IsInsideACourse(pdf)) return InsideACourse.Replace("{folder}", folder);
        // A .tex file may run programs (minted does), and they can read all of
        // the folder it is given.
        if (Holds(place, Path.GetFullPath(home ?? Home))) return FolderHoldsTooMuch.Replace("{folder}", folder);
        return null;
    }

    /// <summary>
    /// The page a call asked for: the SDK answers a null or a word with its own
    /// error, and the tool can say which pages there are. 0, which no PDF has,
    /// for anything that is no page.
    /// </summary>
    public static int PageAsked(JsonElement? value) =>
        value is not { ValueKind: JsonValueKind.Number or JsonValueKind.String } ? 0 : AssistGuides.PartAsked(value);

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Whether <paramref name="outer"/> is <paramref name="inner"/> or has it somewhere inside.</summary>
    private static bool Holds(string outer, string inner) =>
        WithItsEnd(inner).StartsWith(WithItsEnd(outer), StringComparison.OrdinalIgnoreCase);

    private static string WithItsEnd(string folder) =>
        Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;

    /// <summary>A course of any working folder, known by its settings file.</summary>
    private static bool IsInsideACourse(string file)
    {
        string? folder = Path.GetDirectoryName(file);
        while (folder is not null)
        {
            if (File.Exists(Path.Combine(folder, "course_config.json"))) return true;
            folder = Path.GetDirectoryName(folder);
        }
        return false;
    }
}

/// <summary>How one run of the program ended, and the lines it had for the assistant.</summary>
public sealed record AssistMaterialsRun(int ExitCode, IReadOnlyList<string> Said);

/// <summary>Runs <c>typeset.py</c>. A seam, so a test can ask for a PDF without a runtime folder.</summary>
public interface IAssistMaterialsProgram
{
    /// <summary>
    /// Runs the program with <paramref name="arguments"/>; what it makes is
    /// written to <paramref name="madeAt"/>. Null when it could not be started.
    /// </summary>
    Task<AssistMaterialsRun?> Run(IReadOnlyList<string> arguments, string madeAt, CancellationToken cancellation);
}

/// <summary>
/// Makes the PDF or the picture and puts it where it belongs, as
/// <c>setup.sh</c>'s MATERIALS BLOCK does on a Mac. What was made is complete
/// before it takes its place, so a failure leaves the PDF that was there.
/// </summary>
/// <param name="picturesFolder">Where pictures are kept; a test's own, or null for the PC's temporary folder.</param>
public sealed class AssistMaterialsMaker(IAssistMaterialsProgram program, string? picturesFolder = null)
{
    // MARK: - Stored properties

    /// <summary>A picture nobody has made again for this long is cleared away, as macOS clears its own.</summary>
    private static readonly TimeSpan PicturesAreKept = TimeSpan.FromDays(3);

    private readonly string _pictures = picturesFolder ?? Path.Combine(Path.GetTempPath(), "plantoir-pages");

    // MARK: - Functions

    /// <param name="folder">The folder's whole path (<see cref="AssistMaterials.WholePath"/>).</param>
    public Task<string> MakePdf(string folder, string file, CancellationToken cancellation) =>
        Make(["pdf", folder, file], file, made => PutThePdf(made, folder, file), cancellation);

    /// <param name="folder">The folder's whole path (<see cref="AssistMaterials.WholePath"/>).</param>
    public Task<string> MakePicture(string folder, string file, int page, CancellationToken cancellation)
    {
        string asked = page.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Make(["picture", folder, file, asked], file, made => PutThePicture(made, file, asked), cancellation);
    }

    /// <param name="put">Puts what was made in its place, and says so after the program's own lines;
    /// its answer's first half is a sentence to say INSTEAD of them.</param>
    private async Task<string> Make(IReadOnlyList<string> arguments, string file,
                                    Func<string, (string? Instead, string? After)> put, CancellationToken cancellation)
    {
        string? work = null;
        try
        {
            work = Directory.CreateTempSubdirectory("plantoir-materials-").FullName;
            string made = Path.Combine(work, "made");
            var run = await program.Run(arguments, made, cancellation);
            if (run is null) return AssistMaterials.BuilderNotReady;
            // Success with nothing said is not believed.
            if (run.Said.Count == 0) return AssistMaterials.CouldNotFinish.Replace("{file}", file);
            if (run.ExitCode != 0) return string.Join("\n", run.Said);

            var (instead, after) = put(made);
            if (instead is not null) return instead;
            var lines = new List<string>(run.Said);
            if (after is not null) lines.Add(after);
            return string.Join("\n", lines);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return AssistMaterials.CouldNotFinish.Replace("{file}", file);
        }
        finally
        {
            try { if (work is not null) Directory.Delete(work, recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static (string?, string?) PutThePdf(string made, string folder, string file)
    {
        string place = Path.ChangeExtension(Path.Combine(folder, file), ".pdf");
        // Beside its place and under a name of its own, so the PDF is replaced
        // whole, and two at once never write in one file.
        string beside = place + ".making-" + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(made, beside);
            File.Move(beside, place, overwrite: true);
            return (null, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RemoveIfThere(beside);
            return (AssistMaterials.CouldNotSave.Replace("{folder}", folder), null);
        }
    }

    private (string?, string?) PutThePicture(string made, string file, string page)
    {
        string place = Path.Combine(_pictures, $"{Path.GetFileNameWithoutExtension(file)} - page {page}.png");
        try
        {
            Directory.CreateDirectory(_pictures);
            foreach (string picture in Directory.EnumerateFiles(_pictures, "*.png"))
                if (File.GetLastWriteTimeUtc(picture) < DateTime.UtcNow - PicturesAreKept) RemoveIfThere(picture);
            File.Move(made, place, overwrite: true);
            return (null, AssistMaterials.PictureAt.Replace("{picture}", place));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (AssistMaterials.CouldNotSavePicture, null);
        }
    }

    private static void RemoveIfThere(string file)
    {
        try { File.Delete(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
