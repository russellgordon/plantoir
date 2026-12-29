using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// The in-memory copy of one course's course_config.json.
///
/// Deliberately NOT a typed model: the decoded JSON lives in a mutable
/// JObject and edits happen key by key, so keys written by a newer
/// toolchain version survive a settings round trip untouched. The CLI
/// scripts own the format; this class is a careful guest in their file.
///
/// Written form matches what the toolchain leaves on disk: 2-space indent,
/// keys sorted ascending (ordinal), raw non-ASCII (emoji stay emoji),
/// LF newlines, one trailing newline.
/// </summary>
public sealed class CourseConfiguration
{
    private JObject _values;
    private byte[] _lastSavedData;

    private CourseConfiguration(JObject values, byte[] lastSavedData)
    {
        _values = values;
        _lastSavedData = lastSavedData;
    }

    /// <summary>
    /// Reads and parses a course_config.json. Throws
    /// <see cref="FileNotFoundException"/> when it is not there,
    /// <see cref="FileInUseException"/> when another program held it past the
    /// bound, <see cref="FileRefusedException"/> when it is there and could
    /// not be read for another reason (could not read just now — never "no
    /// settings"), and
    /// <see cref="InvalidDataException"/> or a JSON reader's exception when it
    /// is not valid JSON (#874).
    /// </summary>
    public static CourseConfiguration Load(string path) => FromBytes(BytesOnDisk(path));

    /// <summary>
    /// THE one reader of course_config.json's bytes (#874): every reader in
    /// the product comes through here, so each asks again while a build, an
    /// editor, a scanner or another window holds the file
    /// (<see cref="HeldFiles.ReadBytes"/>), and answers read, not there, or
    /// could not read just now. A source-text test holds every other reader
    /// to it (<c>CourseSettingsHeldFileTests</c>).
    /// </summary>
    public static HeldFiles.FileBytes ReadBytes(string path) => HeldFiles.ReadBytes(path);

    /// <summary>The file's bytes, or the exception that says which of the other two answers it was.</summary>
    private static byte[] BytesOnDisk(string path)
    {
        var read = ReadBytes(path);
        return read.Outcome switch
        {
            HeldFiles.ReadOutcome.Read => read.Data!,
            HeldFiles.ReadOutcome.NotThere => throw new FileNotFoundException("course_config.json is not there.", Path.GetFileName(path)),
            _ => throw HeldFiles.Refusal(path, read),
        };
    }

    public static CourseConfiguration FromBytes(byte[] data)
    {
        // A byte-order mark is not part of the JSON: Notepad writes one, and
        // Encoding.GetString keeps it as U+FEFF, which the parser refuses — so a
        // settings file saved there made its course vanish from the sidebar,
        // and a reference course read as ordinary (markerAgreement, "a
        // byte-order mark at the head of the file").
        string text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        var token = JToken.Parse(text);
        if (token is not JObject obj)
            throw new InvalidDataException("course_config.json does not hold a JSON object.");
        return new CourseConfiguration(obj, data);
    }

    public static CourseConfiguration FromDictionary(JObject values)
    {
        var config = new CourseConfiguration(values, Array.Empty<byte>());
        config._lastSavedData = config.SerializedBytes();
        return config;
    }

    // ---- Round-trip contract -------------------------------------------

    public byte[] SerializedBytes()
    {
        var text = new StringWriter { NewLine = "\n" };
        using (var writer = new JsonTextWriter(text)
        {
            Formatting = Formatting.Indented,
            Indentation = 2,
            IndentChar = ' ',
        })
        {
            SortedCopy(_values).WriteTo(writer);
        }
        return Encoding.UTF8.GetBytes(text.ToString() + "\n");
    }

    private static JToken SortedCopy(JToken node) => node switch
    {
        JObject obj => new JObject(obj.Properties()
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => new JProperty(p.Name, SortedCopy(p.Value)))),
        JArray array => new JArray(array.Select(SortedCopy)),
        _ => node.DeepClone(),
    };

    /// <summary><c>shared-rules.json → specialNames.settingsSaveReplacedSidebarChange.message</c>.</summary>
    public const string SaveReplacedSidebarChange =
        "Which items the sidebar hides had also been changed somewhere else since this window read them \u2014 most " +
        "likely in another Plantoir window. This save replaced that change with the switches shown here.";

    /// <summary>What a Save kept from elsewhere and what it replaced (<c>savingSettings.cases</c>).</summary>
    public sealed record SaveReport(IReadOnlyList<string> KeptFromElsewhere, IReadOnlyList<string> ReplacedChangesFromElsewhere)
    {
        /// <summary>The settings the write changed in the file, by top-level key, sorted (#986). Filled by <see cref="WriteOneChangeAsync(Course, SettingsAutosave.Change)"/>.</summary>
        public IReadOnlyList<string> SettingsWritten { get; init; } = [];

        /// <summary>The folders the same step made on disk, each with what was made for it (#986).</summary>
        public IReadOnlyList<(SettingsAutosave.FolderToMake Folder, FolderScaffold.Outcome Made)> FoldersMade { get; init; } = [];
    }

    /// <summary>
    /// Every writer of course_config.json that is not yet one step on the
    /// undo list writes through here (Add Section, archive, restore, rename,
    /// Rename folder's settings write); Course Settings' Save
    /// (<see cref="SaveCourseSettings"/>) and Set School Year
    /// (<see cref="WriteMemberAsOneStep"/>) plan the same merge
    /// (<see cref="WholeOver"/>) into one step instead (#899 W8-11, W8-12).
    /// The rule lives in ONE place (#272 / mac #265,
    /// <c>shared-rules.json → savingSettings</c>): a write keeps only the
    /// TOP-LEVEL keys this copy changed since it last read or wrote the file,
    /// and keeps the file's value — including being gone — for every other key.
    ///
    /// <para>MEASURED here before it was written (2026-09-30): a WinUI window
    /// DOES hold its own copy. Ctrl+N opens a second window on the same
    /// working folder (<c>Workspace.FolderForNewWindow</c>), each window's
    /// <c>WorkspaceViewModel</c> loads its own <see cref="Course"/> list, and
    /// each course its own <see cref="CourseConfiguration"/>; the old Write
    /// serialised the whole object, so window B's Save put back the hides
    /// window A had just saved — the mac's reported failure, now pinned on the
    /// window's Save by
    /// <c>TwoWindowSettingsTests.TheOtherWindowsHidesSurviveAStaleWindowsSave</c>.</para>
    ///
    /// <para><b>A held file (#874).</b> A merge read that could not be made
    /// just now refuses the write — nothing written, <see cref="FileInUseException"/>,
    /// whose message is the sentence the caller shows — rather than
    /// writing this whole copy over what a build may just have written. The
    /// write goes through a hidden temporary of its own beside the file and
    /// one rename, asked again while the file is held; still refused, the
    /// file is as it was and the temporary is gone.</para>
    /// </summary>
    public SaveReport Write(string path)
    {
        // Any refusal of a file that is there (held, a build's replace in
        // flight, a deny rule) refuses the Save: nothing is written blind over
        // what is on disk (#874).
        var read = ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(path, read);
        var (written, data, kept, replaced) = WholeOver(read);
        ReplaceWith(path, data);
        _values = written;
        _lastSavedData = data;
        return new SaveReport(kept, replaced);
    }

    /// <summary>
    /// The whole file a Save writes over what <paramref name="read"/> found:
    /// this copy's changes merged per key over the file (<see cref="Merged"/>),
    /// or this copy alone when the file is not there or not valid JSON.
    /// </summary>
    private (JObject Written, byte[] Data, List<string> Kept, List<string> Replaced) WholeOver(HeldFiles.FileBytes read) =>
        WholeOver(read, _values, _lastSavedData);

    /// <summary>The same, for <paramref name="mine"/> asked to be written over a file last read as <paramref name="lastSaved"/>. It reads no copy's own state, so it may run off the window's thread (#986).</summary>
    private static (JObject Written, byte[] Data, List<string> Kept, List<string> Replaced) WholeOver(
        HeldFiles.FileBytes read, JObject mine, byte[] lastSaved)
    {
        JObject? onDisk = null;
        try { if (read.Outcome == HeldFiles.ReadOutcome.Read) onDisk = ParseObject(read.Data!); }
        catch { onDisk = null; }   // not valid JSON: this copy is the only truth left
        JObject? lastRead = null;
        try { if (lastSaved.Length > 0) lastRead = ParseObject(lastSaved); } catch { lastRead = null; }

        var (written, kept, replaced) = onDisk is null || lastRead is null
            ? ((JObject)mine.DeepClone(), new List<string>(), new List<string>())
            : Merged(lastRead, onDisk, mine);
        // Every Save writes the name cleaned, whatever was edited (#821, the
        // mac's write(to:)): the per-key merge above keeps the FILE's value
        // for a key this copy did not change, which would keep a raw name.
        if (written["course_name"] is JValue { Type: JTokenType.String } storedName)
            written["course_name"] = OneLineText.CourseName((string)storedName!);
        CleanLabels(written);   // and both labels, for the same reason (#880)
        return (written, Serialize(written), kept, replaced);
    }

    /// <summary>
    /// Writes ONE top-level member as this copy holds it, as ONE step through
    /// the door (#899 W8-11, Set School Year; the mac's <c>writeAsOneStep</c>
    /// for its one member, U4a). Each try plans into a new step from
    /// <paramref name="newStep"/>, the caller's maker and list
    /// (<see cref="PlanMemberWrite"/>) and makes it; a step refused because
    /// the member changed between the plan and the make is planned again from
    /// the file, up to three times. False when the file already holds the
    /// member's value: nothing written, no step.
    /// </summary>
    internal bool WriteMemberAsOneStep(string path, string member, Func<UndoActionStep> newStep)
    {
        int attempts = 0;
        while (true)
        {
            UndoActionStep step = newStep();
            if (!PlanMemberWrite(path, member, step)) return false;
            try { step.Make(); }
            catch (UndoStepRefusedException refused) when (refused.Refusal.Kind == UndoRefusalKind.ChangedSince && attempts < 3)
            {
                attempts++;
                continue;
            }
            FollowTheFile(path);
            return true;
        }
    }

    /// <summary>
    /// Plans the member into <paramref name="step"/> from the file as it is
    /// NOW, the step's before (never read again at the make): one
    /// <c>editJSON</c> whose before is the member as the file holds it (none
    /// when it is absent) and whose bytes move by the member rule
    /// (<c>undo-json-cases.json</c> → <c>editJSONCases</c>), so nothing else
    /// of the file is re-spelled. A file that is missing, not one JSON
    /// object, or that the member rule cannot move is planned whole: today's
    /// whole bytes, as <see cref="Write"/> writes them. False, and nothing
    /// planned, when the file already holds this copy's value of the member.
    /// </summary>
    internal bool PlanMemberWrite(string path, string member, UndoActionStep step)
    {
        // A settings file that is a link is planned where it leads, as Save's is (W8-12).
        path = FileALinkLeadsTo(path);
        var read = ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(path, read);
        JToken? wanted = _values[member];
        JObject? onDisk = null;
        try { if (read.Outcome == HeldFiles.ReadOutcome.Read) onDisk = ParseObject(read.Data!); }
        catch { onDisk = null; }
        // A choice that changes nothing writes nothing and makes no step,
        // whatever else the file holds or however it is spelled.
        if (onDisk is not null && JToken.DeepEquals(onDisk[member], wanted)) return false;
        if (read.Outcome == HeldFiles.ReadOutcome.Read && MemberMoved(read.Data!, member, wanted) is { } moved)
        {
            step.EditJson(path, read.Data!, [moved.Change], moved.Bytes);
            return true;
        }
        PlanWhole(step, path, read, WholeOver(read).Data);
        return true;
    }

    /// <summary>
    /// Plans <paramref name="whole"/> as the file's whole bytes, one
    /// <c>writeFile</c>, its before the bytes the plan was built from
    /// (<paramref name="read"/>), never a second read of the disk (W8-11 to 13
    /// review 1, LOW 1; the mac's <c>editJSON(at:read:members:[] leaving:
    /// whole)</c>). Bytes another program writes after the plan's read are a
    /// change since the plan, refused at the make. A file the plan found not
    /// there is planned as new, as the mac's <c>write(_:to:)</c> plans it.
    /// </summary>
    internal static void PlanWhole(UndoActionStep step, string path, HeldFiles.FileBytes read, byte[] whole)
    {
        if (read.Outcome == HeldFiles.ReadOutcome.Read) step.EditJson(path, read.Data!, [], whole);
        else step.WriteBytes(path, whole);
    }

    /// <summary>
    /// Save of Course Settings as ONE step on the list (#899 W8-12; the mac's
    /// <c>writeAsOneStep</c>, U4a): made by <c>sheet</c>, held by the course,
    /// planned by <see cref="PlanWrite"/> and made through the door. A step
    /// refused because one of its own members changed between the plan and
    /// the make is planned again from the file, up to three times (four tries
    /// in all); any other refusal, and the fourth, throws with nothing
    /// written, this copy's edits left unsaved. Once made, this copy is the
    /// file as it is then (<see cref="TakeTheFile"/>).
    /// </summary>
    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static SaveReport SaveCourseSettings(Course course, UndoForThisProcess? undo = null, UndoDoor? door = null)
    {
        string? workingFolder = HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath);
        CourseConfiguration configuration = course.Configuration;
        int attempts = 0;
        while (true)
        {
            var step = new UndoActionStep(new UndoStepMaker("sheet", SaveCourseSettingsActionKey), workingFolder, course.Code,
                                          section: null, holds: "course", undo: undo, door: door);
            PlannedSave planned = configuration.PlanWrite(course.ConfigFilePath, step);
            try { step.Make(); }
            catch (UndoStepRefusedException refused) when (refused.Refusal.Kind == UndoRefusalKind.ChangedSince && attempts < 3)
            {
                attempts++;
                continue;
            }
            catch (UndoStepCouldNotFinishException couldNotFinish)
            {
                // Stopped part way and not finished at once: left in flight,
                // offered to be put back (#899 W8c-1b), this copy's edits left
                // unsaved. Never a sentence naming the file.
                throw StoppedPartWay(couldNotFinish, planned, course.Code);
            }
            configuration.TakeTheFile(course.ConfigFilePath, planned);
            return planned.Report;
        }
    }

    private static SettingCouldNotFinishException StoppedPartWay(UndoStepCouldNotFinishException couldNotFinish, PlannedSave planned, string courseCode)
    {
        SettingPutBackOffer offer = PutBackOffer(couldNotFinish.Seq, planned.Before, planned.Values);
        ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
            "could not save the settings for " + courseCode + " — stopped part way, offered to put back");
        return new SettingCouldNotFinishException(offer);
    }

    /// <summary>
    /// Writes ONE finished change in Course Settings, and nothing else this
    /// copy holds, as ONE step (#986, <c>savingSettings.whenAChangeIsWritten</c>;
    /// the mac's <c>writeAsOneStepOffTheMainActor(only:)</c>). A folder the
    /// change added is made by the same step, which is then an Add folder, so
    /// one Undo takes both back. The file is read, planned and written off the
    /// caller's thread; this copy is changed only on it, once the step is made:
    /// a setting typed or changed meanwhile stays, not written yet. Planned
    /// again as <see cref="SaveCourseSettings"/> is. A change that
    /// changes nothing makes no step.
    /// <para>It never makes a settings file that is not there: the course was
    /// removed or renamed meanwhile, and writing would bring a nearly empty one
    /// back.</para>
    /// </summary>
    public static Task<SaveReport> WriteOneChangeAsync(Course course, SettingsAutosave.Change change) =>
        WriteOneChangeAsync(course, change, null, null);

    internal static async Task<SaveReport> WriteOneChangeAsync(Course course, SettingsAutosave.Change change,
                                                               UndoForThisProcess? undo, UndoDoor? door)
    {
        CourseConfiguration configuration = course.Configuration;
        int attempts = 0;
        while (true)
        {
            byte[] lastSaved = configuration._lastSavedData;
            JObject saved = configuration.LastReadOrWritten() ?? (JObject)configuration._values.DeepClone();
            JObject asked = change.AppliedTo(saved);
            if (JToken.DeepEquals(asked, saved)) return new SaveReport([], []);
            PlannedSave planned;
            HeldFiles.FileBytes now;
            try
            {
                (planned, now) = await Task.Run(() => MakeOneChange(course, change, asked, lastSaved, undo, door));
            }
            catch (UndoStepRefusedException refused) when (refused.Refusal.Kind == UndoRefusalKind.ChangedSince && attempts < 3)
            {
                attempts++;
                continue;
            }
            configuration.TakeTheFileKeepingWhatChangedMeanwhile(asked, planned, now);
            return planned.Report;
        }
    }

    /// <summary>Plans and makes the step of one change, then reads the file as it left it. Runs off the window's thread: it touches no copy of the settings.</summary>
    private static (PlannedSave Planned, HeldFiles.FileBytes Now) MakeOneChange(
        Course course, SettingsAutosave.Change change, JObject asked, byte[] lastSaved, UndoForThisProcess? undo, UndoDoor? door)
    {
        string path = course.ConfigFilePath;
        if (ReadBytes(path).Outcome == HeldFiles.ReadOutcome.NotThere)
            throw new FileNotFoundException("the course's settings file is not there any more");

        var askedSettings = new CourseConfiguration((JObject)asked.DeepClone(), []);
        List<int> sections = askedSettings.SectionNumbers;
        var toMake = new List<SettingsAutosave.FolderToMake>();
        bool wasAdded = false;   // one already on disk too: the step is Add folder's all the same
        foreach (SettingsAutosave.FolderToMake folder in change.Folders)
        {
            // Added, then taken off the list again before it was written.
            if (!folder.IsListedIn(asked)) continue;
            wasAdded = true;
            if (SpecialFolderRenamer.FoldersNotThereYet(folder.Name, folder.Scope, course.DirectoryPath, sections).Count > 0) toMake.Add(folder);
        }
        var step = new UndoActionStep(
            new UndoStepMaker("sheet", wasAdded ? SpecialFolderRenamer.AddFolderActionKey : SaveCourseSettingsActionKey),
            HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath), course.Code, section: null, holds: "course", undo: undo, door: door);
        var made = new List<(SettingsAutosave.FolderToMake, FolderScaffold.Outcome)>();
        foreach (SettingsAutosave.FolderToMake folder in toMake)
        {
            made.Add((folder, SpecialFolderRenamer.PlanFolders(folder.Name, folder.Scope, course.DirectoryPath, sections,
                                                               folder.Template, folder.CurriculumPageNames, askedSettings.CurriculumConnections, folder.Created, step)));
        }
        PlannedSave planned = PlanWrite(path, step, asked, lastSaved);
        var written = SettingsThatDiffer(planned.Before, planned.Values);
        planned = planned with { Report = planned.Report with { SettingsWritten = written, FoldersMade = made } };
        if (written.Count > 0 || made.Count > 0)
        {
            try { step.Make(); }
            catch (UndoStepCouldNotFinishException couldNotFinish) { throw StoppedPartWay(couldNotFinish, planned, course.Code); }
        }
        return (planned, ReadBytes(path));
    }

    private static List<string> SettingsThatDiffer(byte[]? before, JObject after)
    {
        JObject was;
        try { was = before is null ? new JObject() : ParseObject(before); }
        catch { was = new JObject(); }
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var property in was.Properties().Concat(after.Properties()))
        {
            if (!JToken.DeepEquals(was[property.Name], after[property.Name])) keys.Add(property.Name);
        }
        return keys.ToList();
    }

    /// <summary>
    /// This copy follows the file as the write left it (<paramref name="now"/>),
    /// keeping every setting that is no longer what was handed over
    /// (<paramref name="handedOver"/>): it was typed or changed meanwhile, or
    /// is not written yet.
    /// </summary>
    private void TakeTheFileKeepingWhatChangedMeanwhile(JObject handedOver, PlannedSave planned, HeldFiles.FileBytes now)
    {
        JObject onDisk = planned.Values;
        byte[] bytes = planned.Bytes;
        if (now.Outcome == HeldFiles.ReadOutcome.Read)
        {
            try
            {
                onDisk = ParseObject(now.Data!);
                bytes = now.Data!;
            }
            catch { }
        }
        _values = Merged(handedOver, onDisk, _values).Written;
        _lastSavedData = bytes;
    }

    /// <summary>A copy of these settings as they are now, unsaved edits included, that no later edit changes (#986: read off the window's thread).</summary>
    public CourseConfiguration ACopy() => new((JObject)_values.DeepClone(), _lastSavedData);

    /// <summary>These settings as this copy last read or wrote them, a copy with nothing unsaved in it (#986: what a write reports, never what is being typed); this copy itself when that is unknown.</summary>
    public CourseConfiguration AsLastSaved() =>
        LastReadOrWritten() is { } saved ? new CourseConfiguration(saved, _lastSavedData) : this;

    /// <summary>
    /// The settings a Put It Back alert can name one at a time, by their key
    /// in <c>course_config.json</c>, with the name the alert says (#899
    /// W8c-1b; the mac's <c>settingsNamedOneAtATime</c>). Kept here, beside
    /// the course name's rule. #986 adds each field as it comes to save as it
    /// changes; a Save that changed anything else, or several settings, offers
    /// the course settings back together.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> SettingsNamedOneAtATime = new Dictionary<string, string>
    {
        ["course_name"] = "course name",
    };

    /// <summary>A setting's old value as the alert says it: the course name cleaned by its rule, then trimmed (the mac's <c>oldValueAsTheAlertSaysIt</c>).</summary>
    internal static string OldValueAsTheAlertSaysIt(string key, string text)
    {
        string read = text;
        if (key == "course_name") read = OneLineText.CourseName(text);
        return read.Trim();
    }

    /// <summary>
    /// The offer for a Save that stopped part way (the mac's
    /// <c>putBackOffer</c>): one setting by its own name and old value when
    /// exactly one top-level member changed, it is named in
    /// <see cref="SettingsNamedOneAtATime"/>, and its old value is text a
    /// teacher can read; otherwise "course settings", put back together.
    /// </summary>
    internal static SettingPutBackOffer PutBackOffer(long seq, byte[]? before, JObject wanted)
    {
        var together = new SettingPutBackOffer(seq, "course settings", null);
        JObject? onDisk = null;
        try { if (before is not null) onDisk = ParseObject(before); } catch { onDisk = null; }
        if (onDisk is null) return together;
        var changed = new List<string>();
        foreach (string key in onDisk.Properties().Select(p => p.Name).Concat(wanted.Properties().Select(p => p.Name)).Distinct(StringComparer.Ordinal))
            if (!JToken.DeepEquals(onDisk[key], wanted[key])) changed.Add(key);
        if (changed.Count != 1) return together;
        if (!SettingsNamedOneAtATime.TryGetValue(changed[0], out string? name)) return together;
        if (onDisk[changed[0]] is not JValue { Type: JTokenType.String } old) return together;
        string shown = OldValueAsTheAlertSaysIt(changed[0], (string)old!);
        return shown.Length == 0 ? together : new SettingPutBackOffer(seq, name, shown);
    }

    /// <summary>
    /// Save's failure line (#899 W8c-1b, the mac's LOW A2): a step refused or
    /// not made names no file (it is the course's settings file every time;
    /// the trail keeps the full sentence); any other error as it came.
    /// </summary>
    public static string SaveFailureLine(Exception error) =>
        error is UndoStepRefusedException or UndoStepNotMadeException
            ? "Could not save: " + SettingPutBack.NamingNoFile
            : "Could not save: " + error.Message;

    /// <summary>
    /// Save's failure line for <paramref name="courseCode"/>: a Save refused
    /// because another change is still being made says <c>saveCourseSettings</c>
    /// and <c>waitAMoment</c> (#899 Win-36, Round 27 item 2); any other failure
    /// as <see cref="SaveFailureLine(Exception)"/> says it.
    /// </summary>
    public static string SaveFailureLine(Exception error, string courseCode) =>
        error is UndoStepAnotherChangeException another
            ? RefusedForAnotherChange.Said(RefusedForAnotherChange.SaveCourseSettings(courseCode, another.ListIsBusy))
            : SaveFailureLine(error);

    /// <summary>Whether a write was refused because another change is still being made: it has its own words (#986).</summary>
    public static bool IsRefusedForAnotherChange(Exception error) => error is UndoStepAnotherChangeException;

    /// <summary><c>undo-action-steps.json</c> → <c>saveCourseSettings</c>'s action key.</summary>
    internal const string SaveCourseSettingsActionKey = "saveCourseSettings";

    /// <summary>What a Save's plan says the file will hold, and what it kept or replaced from elsewhere.</summary>
    internal sealed record PlannedSave(SaveReport Report, JObject Values, byte[] Bytes, byte[]? Before = null);

    /// <summary>
    /// Plans this copy's Save into <paramref name="step"/> from the file as it
    /// is NOW, read once here and never again at the make: this copy's
    /// changes merged per key over the file (<see cref="WholeOver"/>, the
    /// same merge <see cref="Write"/> makes), then one <c>editJSON</c> per
    /// top-level member whose VALUE that changes, keys sorted, each moved by
    /// the member rule (<c>undo-json-cases.json</c> → <c>editJSONCases</c>),
    /// a member absent before having no before. A file that is missing, not
    /// one JSON object, or that the member rule cannot move is one
    /// <c>writeFile</c> of the whole bytes. A Save that changes no value plans
    /// nothing, so the step writes nothing and is no step. A settings file
    /// that is a link is planned at the file it leads to
    /// (<see cref="FileALinkLeadsTo"/>), and the link stays a link.
    /// </summary>
    internal PlannedSave PlanWrite(string path, UndoActionStep step) => PlanWrite(path, step, _values, _lastSavedData);

    /// <summary>The same plan for <paramref name="mine"/>, over a file last read as <paramref name="lastSaved"/> (#986); it reads no copy's own state.</summary>
    private static PlannedSave PlanWrite(string path, UndoActionStep step, JObject mine, byte[] lastSaved)
    {
        string place = FileALinkLeadsTo(path);
        var read = ReadBytes(place);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(place, read);
        var (written, whole, kept, replaced) = WholeOver(read, mine, lastSaved);
        var report = new SaveReport(kept, replaced);
        JObject? onDisk = null;
        try { if (read.Outcome == HeldFiles.ReadOutcome.Read) onDisk = ParseObject(read.Data!); }
        catch { onDisk = null; }
        if (onDisk is not null && JToken.DeepEquals(onDisk, written)) return new PlannedSave(report, written, read.Data!, read.Data);
        if (onDisk is not null && MembersMoved(read.Data!, onDisk, written) is { } moved)
        {
            step.EditJson(place, read.Data!, moved.Changes, moved.Bytes);
            return new PlannedSave(report, written, moved.Bytes, read.Data);
        }
        PlanWhole(step, place, read, whole);
        return new PlannedSave(report, written, whole, read.Outcome == HeldFiles.ReadOutcome.Read ? read.Data : null);
    }

    /// <summary>
    /// Every top-level member whose value differs between the file and
    /// <paramref name="wanted"/>, keys sorted, each as its change, and the
    /// bytes the file holds once each is moved in turn by the member rule;
    /// null when any one cannot be moved, or the bytes moved do not read back
    /// as <paramref name="wanted"/> (the mac's <c>memberChanges</c>).
    /// </summary>
    private static (List<UndoMemberChange> Changes, byte[] Bytes)? MembersMoved(byte[] read, JObject onDisk, JObject wanted)
    {
        var keys = onDisk.Properties().Select(p => p.Name)
            .Concat(wanted.Properties().Select(p => p.Name))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal);
        var changes = new List<UndoMemberChange>();
        byte[] bytes = read;
        foreach (string key in keys)
        {
            if (JToken.DeepEquals(onDisk[key], wanted[key])) continue;
            if (MemberMoved(bytes, key, wanted[key]) is not { } moved) return null;
            changes.Add(moved.Change);
            bytes = moved.Bytes;
        }
        try { return JToken.DeepEquals(ParseObject(bytes), wanted) ? (changes, bytes) : null; }
        catch { return null; }
    }

    /// <summary>What a rename's change to the settings plans: the bytes the file holds once the step is made.</summary>
    internal sealed record PlannedRecord(byte[] Bytes);

    /// <summary>
    /// Plans ONE change to the file, made from a fresh read of it, into
    /// <paramref name="step"/> (#899 W8b-15b, Rename folder; the mac's
    /// <c>planRecordOnDisk</c>): the step's own write, never a second one
    /// after it. The file is read once, here, and never again at the make;
    /// <paramref name="change"/> is applied to that read, so this copy's other
    /// unsaved edits stay unsaved (<see cref="RecordOnDisk"/>'s rule). Then
    /// one <c>editJSON</c> per top-level member whose value it changes, keys
    /// sorted, by the same member planner Save uses (<see cref="MembersMoved"/>);
    /// a file the member rule cannot move is one <c>writeFile</c> of the whole
    /// bytes. A change that changes nothing plans nothing. A settings file
    /// that is a link is planned where it leads (<see cref="FileALinkLeadsTo"/>).
    /// </summary>
    internal PlannedRecord PlanRecordOnDisk(Func<JObject, JObject> change, string path, UndoActionStep step)
    {
        string place = FileALinkLeadsTo(path);
        var read = ReadBytes(place);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(place, read);
        if (read.Outcome != HeldFiles.ReadOutcome.Read) throw new FileNotFoundException(null, place);
        JObject onDisk = ParseObject(read.Data!);
        JObject wanted = change(onDisk);
        if (JToken.DeepEquals(onDisk, wanted)) return new PlannedRecord(read.Data!);
        if (MembersMoved(read.Data!, onDisk, wanted) is { } moved)
        {
            step.EditJson(place, read.Data!, moved.Changes, moved.Bytes);
            return new PlannedRecord(moved.Bytes);
        }
        byte[] whole = Serialize(wanted);
        PlanWhole(step, place, read, whole);
        return new PlannedRecord(whole);
    }

    /// <summary>
    /// <see cref="PlanRecordOnDisk(Func{JObject, JObject}, string, UndoActionStep)"/>
    /// planned from bytes the caller has ALREADY read and compared (#899
    /// Win-18, a preview's report; the mac's <c>planRecordOnDisk(_:at:read:into:)</c>):
    /// the file is not read again here, so what the caller compared is what
    /// the step's write is planned from, and a file saved since is refused by
    /// the door at the make, never written over.
    /// </summary>
    internal PlannedRecord PlanRecordOnDisk(Func<JObject, JObject> change, string path, byte[] read, UndoActionStep step)
    {
        string place = FileALinkLeadsTo(path);
        JObject onDisk = ParseObject(read);
        JObject wanted = change(onDisk);
        if (JToken.DeepEquals(onDisk, wanted)) return new PlannedRecord(read);
        if (MembersMoved(read, onDisk, wanted) is { } moved)
        {
            step.EditJson(place, read, moved.Changes, moved.Bytes);
            return new PlannedRecord(moved.Bytes);
        }
        byte[] whole = Serialize(wanted);
        step.EditJson(place, read, [], whole);
        return new PlannedRecord(whole);
    }

    /// <summary>
    /// Once the step <see cref="PlanRecordOnDisk"/> planned into is made, the
    /// change is applied to this copy too, and the file as it is now becomes
    /// its last-saved state (the plan's bytes when it cannot be read back), so
    /// <see cref="RevertToFile"/> keeps the change and drops only what was never written, as after
    /// <see cref="RecordOnDisk"/>.
    /// </summary>
    internal void FinishRecord(PlannedRecord planned, Func<JObject, JObject> change, string path)
    {
        _values = change(_values);
        var read = ReadBytes(FileALinkLeadsTo(path));
        _lastSavedData = read.Outcome == HeldFiles.ReadOutcome.Read ? read.Data! : planned.Bytes;
    }

    /// <summary>
    /// The file a settings file that is a link leads to, or
    /// <paramref name="path"/> itself when it is not a link (the mac's
    /// <c>fileALinkLeadsTo</c>, the U4a sweep's LOW 2): a link is told by
    /// <see cref="UndoLinks.Look"/>, and followed to its final target. The
    /// door never writes over a link, so a plan made at the link's own place
    /// would be refused, or would replace the link with a file.
    /// </summary>
    internal static string FileALinkLeadsTo(string path)
    {
        if (UndoLinks.Look(path) != UndoLinks.What.Link) return path;
        try { return File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return path; }
    }

    /// <summary>This copy's settings as they are now, a copy to put back when a step that changed them is not made (#899 Win-16; the mac's <c>configuration.values</c>).</summary>
    internal JObject ValuesForPuttingBack() => (JObject)_values.DeepClone();

    /// <summary>Puts back the settings <see cref="ValuesForPuttingBack"/> gave: nothing landed, so this copy keeps what it had.</summary>
    internal void PutValuesBack(JObject values) => _values = values;

    /// <summary>Once a step that <see cref="PlanWrite"/> planned into is made, this copy is the file as it is then (the mac's <c>finishWrite</c>).</summary>
    internal void FinishWrite(string path, PlannedSave planned) => TakeTheFile(path, planned);

    /// <summary>
    /// Once a Save's step is made, this copy IS the file as it is then, read
    /// again, not the plan's read (the mac's <c>finishWrite</c>, U4a review 1,
    /// LOW 2): the door moves each member on the file as it is at the make, so
    /// a setting another program changed between the plan and the make is in
    /// this copy too. Only when the file cannot be read back as one object
    /// does this copy take what the plan said it would hold.
    /// </summary>
    private void TakeTheFile(string path, PlannedSave planned)
    {
        var read = ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.Read)
        {
            try
            {
                _values = ParseObject(read.Data!);
                _lastSavedData = read.Data!;
                return;
            }
            catch { }
        }
        _values = planned.Values;
        _lastSavedData = planned.Bytes;
    }

    /// <summary>The member's change and the bytes the member rule leaves the file holding, or null when the rule cannot move it.</summary>
    private static (UndoMemberChange Change, byte[] Bytes)? MemberMoved(byte[] bytes, string member, JToken? wanted)
    {
        if (UndoJsonMember.TopLevel(bytes) is not { } tree) return null;
        string[] keyPath = [member];
        UndoJsonMember.Reading found = UndoJsonMember.ReadingOf(keyPath, tree);
        if (found.CannotTell) return null;
        UndoJson? after = null;
        if (wanted is not null)
        {
            using var document = System.Text.Json.JsonDocument.Parse(wanted.ToString(Formatting.None));
            after = UndoJson.From(document.RootElement);
            if (after is null) return null;
        }
        UndoJson? before = found.Absent ? null : found.Value;
        if (before?.Spelled() is null && before is not null) return null;
        if (after?.Spelled() is null && after is not null) return null;
        var change = new UndoMemberChange(keyPath, before, after);
        UndoOp op = UndoLineOps.Read(change.Op("course_config.json"));
        return UndoJsonMember.Moved(op, bytes, backward: false) is { } moved ? (change, moved) : null;
    }

    /// <summary>
    /// Once the step is made, this copy follows the file AS IT IS NOW, read
    /// again (the mac's <c>finishWrite</c>, U4a review 1, LOW 2): a member
    /// another window changed between the plan and the make is on disk, and
    /// in this copy too, while this copy's own unsaved edits stay unsaved.
    /// </summary>
    private void FollowTheFile(string path)
    {
        var read = ReadBytes(path);
        if (read.Outcome != HeldFiles.ReadOutcome.Read) return;
        JObject now;
        try { now = ParseObject(read.Data!); }
        catch { return; }
        JObject? lastRead = null;
        try { if (_lastSavedData.Length > 0) lastRead = ParseObject(_lastSavedData); } catch { lastRead = null; }
        _values = lastRead is null ? now : Merged(lastRead, now, _values).Written;
        _lastSavedData = read.Data!;
    }

    /// <summary>
    /// Re-bases this copy, which holds unsaved edits, on the file as
    /// <paramref name="fromTheFile"/> has just read it (#949 E4, the mac's
    /// <c>rebaseOnTheFile</c>): each key changed here stays as typed, every
    /// other key takes the file, by <see cref="Merged"/>, the rule a Save
    /// writes with (#265). The file then counts as what this copy last read.
    /// </summary>
    public void RebaseOn(CourseConfiguration fromTheFile)
    {
        byte[] data = fromTheFile._lastSavedData;
        if (data.Length == 0 || data.AsSpan().SequenceEqual(_lastSavedData)) return;
        JObject onDisk;
        try { onDisk = ParseObject(data); }
        catch { return; }
        JObject? lastRead = null;
        try { if (_lastSavedData.Length > 0) lastRead = ParseObject(_lastSavedData); } catch { lastRead = null; }
        JObject mine = _values;
        _values = lastRead is null ? onDisk : Merged(lastRead, onDisk, mine).Written;
        if (lastRead is not null) KeepOnlyTheAddressesTyped(mine, lastRead, onDisk);
        _lastSavedData = data;
    }

    /// <summary>
    /// The custom domains are one setting for every section: only the
    /// addresses typed in <paramref name="mine"/> since <paramref name="lastRead"/>
    /// are kept, the rest are the file's (the mac's <c>takeWhatWasTyped</c>).
    /// </summary>
    private void KeepOnlyTheAddressesTyped(JObject mine, JObject lastRead, JObject onDisk)
    {
        const string key = "custom_domains";
        if (JToken.DeepEquals(mine[key], lastRead[key])) return;   // nothing typed: already the file's
        if (onDisk[key] is { } stored) _values[key] = stored.DeepClone();
        else _values.Remove(key);

        var typedCopy = new CourseConfiguration(mine, []);
        var earlierCopy = new CourseConfiguration(lastRead, []);
        var sectionKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JObject values in new[] { mine, lastRead })
        {
            if (values[key] is not JObject outer || outer["sections"] is not JObject sections) continue;
            foreach (JProperty each in sections.Properties()) sectionKeys.Add(each.Name);
        }
        foreach (string sectionKey in sectionKeys)
        {
            if (!sectionKey.StartsWith("section", StringComparison.Ordinal)
                || !int.TryParse(sectionKey["section".Length..], out int section)) continue;
            foreach (string destinationType in DestinationTypesWithAnAddress)
            {
                string typed = typedCopy.CustomDomain(section, destinationType);
                if (typed != earlierCopy.CustomDomain(section, destinationType)) SetCustomDomain(section, destinationType, typed);
            }
        }
    }

    /// <summary>
    /// The per-key merge: <paramref name="lastRead"/> is what this copy last
    /// read or wrote, <paramref name="onDisk"/> the file now, <paramref name="mine"/>
    /// this copy. A key this copy changed is written as this copy has it (the
    /// Save being made wins, whole list — said, not merged); every other key
    /// follows the file.
    /// </summary>
    public static (JObject Written, List<string> KeptFromElsewhere, List<string> Replaced) Merged(
        JObject lastRead, JObject onDisk, JObject mine)
    {
        var written = (JObject)onDisk.DeepClone();
        var kept = new List<string>();
        var replaced = new List<string>();
        var keys = lastRead.Properties().Select(p => p.Name)
            .Concat(mine.Properties().Select(p => p.Name))
            .Concat(onDisk.Properties().Select(p => p.Name))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal);
        foreach (string key in keys)
        {
            JToken? before = lastRead[key], now = onDisk[key], ours = mine[key];
            bool iChanged = !JToken.DeepEquals(before, ours);
            bool elsewhereChanged = !JToken.DeepEquals(before, now);
            if (iChanged)
            {
                if (ours is null) written.Remove(key); else written[key] = ours.DeepClone();
                if (elsewhereChanged && !JToken.DeepEquals(now, ours)) replaced.Add(key);
            }
            else if (elsewhereChanged)
            {
                kept.Add(key);
            }
        }
        return (written, kept, replaced);
    }

    /// <summary>
    /// Reads the FILE again (#272 / mac #265, 3a), as after a Put It Back, not
    /// this copy's remembered last save: with two windows, B going back to its own old copy
    /// showed A's saved hides as gone and "nothing unsaved", and B's next hide
    /// then wrote them away. Falls back to the remembered copy when the file
    /// is not there or is not valid JSON. When it could not be read JUST NOW
    /// (held past the bound, #874) the window's copy is kept exactly as it is,
    /// edits included, and the answer is false: the teacher's edits are never
    /// thrown away because a build was swapping the file.
    /// </summary>
    public bool RevertToFile(string path)
    {
        var read = ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) return false;
        try
        {
            if (read.Outcome != HeldFiles.ReadOutcome.Read) throw new FileNotFoundException();
            _values = ParseObject(read.Data!);
            _lastSavedData = read.Data!;
        }
        catch { DiscardChanges(); }
        return true;
    }

    /// <summary>
    /// After ANOTHER copy saved this course: read the file again, unless this
    /// copy holds unsaved changes — those are left alone, and its own write
    /// follows the merge rule. True when it re-read; false, with this copy
    /// left as it is, when the file is not there, not valid JSON, or could
    /// not be read just now (#874: a held file is not a file that has gone).
    /// </summary>
    public bool RereadIfNothingUnsaved(string path) =>
        !HasUnsavedChanges && TakeWhatWasRead(ReadBytes(path));

    /// <summary>
    /// <see cref="RereadIfNothingUnsaved"/> with the file read off the
    /// window's thread (#986). A copy changed, read or written meanwhile is
    /// left as it is: it holds something newer.
    /// </summary>
    public async Task<bool> RereadIfNothingUnsavedAsync(string path)
    {
        if (HasUnsavedChanges) return false;
        byte[] lastSaved = _lastSavedData;
        var read = await Task.Run(() => ReadBytes(path));
        return ReferenceEquals(lastSaved, _lastSavedData) && !HasUnsavedChanges && TakeWhatWasRead(read);
    }

    private bool TakeWhatWasRead(HeldFiles.FileBytes read)
    {
        if (read.Outcome != HeldFiles.ReadOutcome.Read) return false;
        try
        {
            _values = ParseObject(read.Data!);
            _lastSavedData = read.Data!;
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Writes ONE change to the file on disk from a fresh read, leaving every
    /// other unsaved edit in this object unsaved — the recorder a folder
    /// rename uses, because the folder has really moved and a Cancel that
    /// appeared to undo it would be a lie. <see cref="Write"/> writes this
    /// object's WHOLE set of changes (merged per key since #272); this writes
    /// one change and leaves the rest of this object's edits unsaved.
    ///
    /// <para>Read, change, and write only if nothing else wrote in between. A
    /// build's own <c>preflight_update_course_config</c> writes this same
    /// file, and the loser of that race used to be silent; the Python side
    /// does the same compare-and-swap, so a rename and a build can no longer
    /// quietly undo each other. Three tries, then write anyway — a folder
    /// that has MOVED with a configuration that does not say so is the worse
    /// state, so this ends by recording the truth — but from the FRESHEST
    /// bytes, never the computation the compare just proved stale.</para>
    ///
    /// <para>Afterwards the change is applied to this object too, and the
    /// bytes written become its last-saved state, so <see cref="RevertToFile"/>
    /// keeps the rename (it is on disk) and drops only what was never written.</para>
    /// </summary>
    public void RecordOnDisk(Func<JObject, JObject> change, string path)
    {
        byte[] before;
        byte[] written;
        int attempts = 0;
        while (true)
        {
            // Held past the bound: nothing is written, and the caller hears it (#874).
            before = BytesOnDisk(path);
            written = Serialize(change(ParseObject(before)));
            byte[] nowOnDisk;
            // A second read that is refused refuses the write (#874); only a
            // file that has gone since the first read counts as unchanged.
            try { nowOnDisk = BytesOnDisk(path); } catch (FileNotFoundException) { nowOnDisk = before; }
            if (nowOnDisk.AsSpan().SequenceEqual(before)) break;
            attempts++;
            if (attempts < 3) continue;
            written = Serialize(change(ParseObject(nowOnDisk)));
            break;
        }
        ReplaceWith(path, written);

        _values = change(_values);
        _lastSavedData = written;
    }

    /// <summary>
    /// The one replace of course_config.json: a hidden temporary of its own
    /// beside it (<see cref="HeldFiles.TemporaryBeside"/>), then one rename,
    /// asked again while the file is held (<see cref="HeldFiles.Replace"/>).
    /// On any failure the temporary is removed and the file is as it was; a
    /// hold that outlasts the bound throws <see cref="FileInUseException"/>.
    /// </summary>
    private static void ReplaceWith(string path, byte[] data)
    {
        string temporary = HeldFiles.TemporaryBeside(path);
        try
        {
            File.WriteAllBytes(temporary, data);
            HeldFiles.Hide(temporary);
            HeldFiles.Replace(temporary, path, () => File.Move(temporary, path, overwrite: true));
            HeldFiles.Unhide(path);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    private static JObject ParseObject(byte[] data) =>
        JToken.Parse(Encoding.UTF8.GetString(data)) as JObject
        ?? throw new InvalidDataException("course_config.json does not hold a JSON object.");

    private static byte[] Serialize(JObject values) =>
        new CourseConfiguration(values, Array.Empty<byte>()).SerializedBytes();

    /// <summary>Puts the values back as this copy last read or wrote them.</summary>
    public void DiscardChanges()
    {
        if (_lastSavedData.Length == 0) return;
        if (JToken.Parse(Encoding.UTF8.GetString(_lastSavedData)) is JObject obj) _values = obj;
    }

    public bool HasUnsavedChanges
    {
        get
        {
            if (_lastSavedData.Length == 0) return true;
            try
            {
                var saved = JToken.Parse(Encoding.UTF8.GetString(_lastSavedData));
                return !JToken.DeepEquals(SortedCopy(_values), SortedCopy(saved));
            }
            catch { return true; }
        }
    }

    public JObject Values => _values;

    /// <summary>The settings as this copy last read or wrote them, or null when unknown.</summary>
    public JObject? LastReadOrWritten()
    {
        try { return _lastSavedData.Length == 0 ? null : ParseObject(_lastSavedData); }
        catch { return null; }
    }

    // ---- Flat keys ------------------------------------------------------

    public string CourseCode => StringValue("course_code");

    public void SetCourseCode(string code) => _values["course_code"] = code;

    // ---- Kept for reference (#241; shared-rules.json → referenceCourses) ----

    /// <summary>
    /// Whether this course is KEPT FOR REFERENCE — never deployed, its pages
    /// locked. Read STRICTLY: a JSON <c>true</c> at the top level and nothing
    /// else. Newtonsoft hands back an Integer for <c>1</c>, a Float for
    /// <c>1.0</c> and a String for <c>"true"</c>, so all three read false here
    /// (the mac read <c>1</c> as true through NSNumber's bridging and froze a
    /// course every launcher then deployed — <c>markerAgreement</c>,
    /// <c>appReadsAsReference</c>). Absent means false: the reverse would make
    /// a live course silently undeployable. The launchers refuse the odd
    /// values with their own "cannot tell" sentence, which is the direction
    /// that publishes nothing and freezes nothing.
    /// </summary>
    public bool KeptForReference =>
        _values["kept_for_reference"] is JValue { Type: JTokenType.Boolean } kept && (bool)kept!;

    /// <summary>
    /// The school year a reference course was taught in, AS STORED — the
    /// calendar year it started in, or whatever a hand edit left there. Read
    /// it through <see cref="SchoolYear.Read"/>, which turns anything out of
    /// range into "Other".
    /// </summary>
    public JToken? StoredReferenceSchoolYear => _values["reference_school_year"];

    /// <summary>
    /// Files the course under <paramref name="startingYear"/>, or under no
    /// year. Null clears the key rather than writing a JSON null, so a course
    /// nobody filed writes the file it always did.
    /// </summary>
    public void SetReferenceSchoolYear(int? startingYear)
    {
        if (startingYear is int year) _values["reference_school_year"] = year;
        else _values.Remove("reference_school_year");
    }

    /// <summary>
    /// Which copy of its code a reference course is within its group (#1002,
    /// <c>referenceCourses.copyNumber</c>): null for the first, 2 for the one a
    /// teacher reads as "ICS3U 2". A whole number of 2 or more and nothing
    /// else, never coerced: 1, 0, 2.5, <c>true</c>, a word and a null all read
    /// as none, and stay in the file as they are. <see cref="CourseCode"/> is
    /// the real code, so the website never says the number.
    /// </summary>
    public int? ReferenceCopyNumber =>
        _values["reference_copy_number"] is JValue { Type: JTokenType.Integer, Value: long number } && number is >= 2 and <= int.MaxValue
            ? (int)number
            : null;

    /// <summary>
    /// Makes this the settings of a reference course in ONE act: the marker,
    /// the year, the copy number, and the neutralisation (<c>referenceCourses.neutralises</c>)
    /// that leaves an OLDER Plantoir — one that has never heard of the marker
    /// — with nowhere to deploy to either. Per-page visibility is untouched.
    /// With no <paramref name="copyNumber"/> the key is REMOVED (#1002): one
    /// carried in from another working folder was given among other courses.
    /// </summary>
    public void MarkKeptForReference(int? startingYear, int? copyNumber = null)
    {
        _values["kept_for_reference"] = true;
        SetReferenceSchoolYear(startingYear);
        if (copyNumber is int number) _values["reference_copy_number"] = (long)number;
        else _values.Remove("reference_copy_number");
        _values["deploy_target"] = "local_folder";
        _values["deploy_folder_path"] = "";
        _values.Remove("additional_deploy_targets");
        // Never claim last year's domain: the live course that replaced it may use it.
        _values.Remove("custom_domains");
    }

    /// <summary>The number a course kept for reference comes back from Archived under when its name is taken (#1162), none when the code by itself is free; nothing else of its settings changes.</summary>
    internal void SetReferenceCopyNumber(int? number)
    {
        if (number is int given) _values["reference_copy_number"] = (long)given;
        else _values.Remove("reference_copy_number");
    }

    public string CourseName
    {
        // Cleaned where it is read and where it is set (#821, the mac's #780):
        // a control character becomes a space and a bidirectional control is
        // removed, by shared-rules.json → courseNameCharacters. Not trimmed.
        get => OneLineText.CourseName(StringValue("course_name"));
        set => _values["course_name"] = OneLineText.CourseName(value);
    }

    /// <summary>
    /// The course's name wherever it is SHOWN or searched: while the file
    /// holds no name, the one its code gives (<see cref="NameShown"/>). Only
    /// the box a teacher types the name into reads <see cref="CourseName"/>.
    /// </summary>
    public string ShownCourseName => NameShown(CourseName, CourseCode, CourseNameCatalog.Shared.DefaultName);

    /// <summary>
    /// A club's short label, cleaned where it is read and where it is set, as
    /// <see cref="CourseName"/> is (#880, the mac's #822). Not trimmed.
    /// </summary>
    public string CustomShortName
    {
        get => OneLineText.Cleaned(StringValue("custom_short_name"));
        set => _values["custom_short_name"] = OneLineText.Cleaned(value);
    }

    /// <summary>
    /// The short label the New Course window writes: cleaned BEFORE it is
    /// trimmed (<c>courseNameCharacters.noTrimming</c>), and none for a course
    /// that is not a club (the mac's <c>shortLabelToWrite</c>).
    /// </summary>
    public static string NewCourseShortLabel(string typed, bool isClub) =>
        isClub ? OneLineText.Cleaned(typed).Trim() : "";

    /// <summary>The label the New Course window writes for each section, cleaned (the mac's <c>sectionLabelToWrite</c>).</summary>
    public static string NewCourseSectionLabel(string chosen) => OneLineText.Cleaned(chosen);

    /// <summary>
    /// Where publishes go: "netlify" (the default) or "local_folder" — a
    /// folder on this computer, for teachers who upload to their own web
    /// host themselves (e.g. over SFTP). Course-level: every section of the
    /// course publishes the same way.
    /// </summary>
    public string DeployTarget
    {
        get { var raw = StringValue("deploy_target"); return raw.Length == 0 ? "netlify" : raw; }
        set
        {
            // Choosing again what the SAVED settings already meant leaves the
            // key as it was saved — absent stays absent — so a teacher who
            // picks a folder and then Netlify again has nothing to write.
            // Writing "netlify" over an absent key read as a change (found
            // through the real window, bundle 11).
            var saved = LastReadOrWritten();
            var savedRaw = saved?["deploy_target"];
            string savedMeant = savedRaw?.Type == JTokenType.String && ((string)savedRaw!).Length > 0 ? (string)savedRaw! : "netlify";
            if (saved is not null && value == savedMeant)
            {
                if (savedRaw is null) _values.Remove("deploy_target");
                else _values["deploy_target"] = savedRaw.DeepClone();
            }
            else _values["deploy_target"] = value;
            // A destination can never be both primary and additional at
            // once — deploying to the same place twice makes no sense.
            AdditionalDeployTargets = PruningAdditionalTargets(AdditionalDeployTargets, value);
        }
    }

    /// <summary>
    /// One additional (non-primary) destination this course also publishes
    /// to, for redundancy — <see cref="DeployTarget"/> remains the primary.
    /// <c>Type</c> uses the same spellings as <see cref="DeployTarget"/>;
    /// <c>Path</c> is only meaningful when <c>Type</c> is "local_folder".
    /// </summary>
    public readonly record struct AdditionalDeployTarget(string Type, string Path);

    /// <summary>One place this course publishes to — either the primary or one of <see cref="AdditionalDeployTargets"/>.</summary>
    public readonly record struct DeployDestination(string Type, string Path);

    /// <summary>
    /// The four destinations Plantoir knows how to publish to, in the order
    /// they are offered — shared by the primary picker and the
    /// additional-targets list, so "one of each type" has a single place
    /// that defines what a "type" even is. Mirrors the mac's
    /// `CourseConfiguration.knownDeployTargetTypes`. Cloudflare Pages first
    /// since #739 (the mac's #668), the recommended choice
    /// (<c>publishingDestinations.pickerOrder</c>, <see cref="PublishingDestinations"/>);
    /// GitHub Pages third (#669, ruling 303.1).
    /// </summary>
    public static readonly IReadOnlyList<string> KnownDeployTargetTypes =
        new[] { "cloudflare_pages", "netlify", "github_pages", "local_folder" };

    /// <summary>
    /// Removes <paramref name="type"/> from <paramref name="targets"/> if
    /// present — the one place that knows how to keep a primary choice and
    /// an additional-targets list from ever agreeing on the same
    /// destination twice. A plain function rather than an instance method,
    /// so it is usable both by this class's own <see cref="DeployTarget"/>
    /// setter and by a wizard's plain in-memory list, which has no
    /// <see cref="CourseConfiguration"/> to route through until the course
    /// is actually created.
    /// </summary>
    public static List<AdditionalDeployTarget> PruningAdditionalTargets(
        IReadOnlyList<AdditionalDeployTarget> targets, string type) =>
        targets.Where(t => t.Type != type).ToList();

    /// <summary>Types available to add as an ADDITIONAL target for a given primary — every known type except that one.</summary>
    public static List<string> AvailableAdditionalDeployTargetTypes(string primaryType) =>
        KnownDeployTargetTypes.Where(t => t != primaryType).ToList();

    /// <summary>Whether <paramref name="type"/> is present in <paramref name="targets"/>.</summary>
    public static bool HasAdditionalDeployTarget(IReadOnlyList<AdditionalDeployTarget> targets, string type) =>
        targets.Any(t => t.Type == type);

    /// <summary>The stored path for an additional local-folder target, or "" when that type is not configured.</summary>
    public static string AdditionalDeployTargetPath(IReadOnlyList<AdditionalDeployTarget> targets, string type)
    {
        foreach (var target in targets)
            if (target.Type == type) return target.Path;
        return "";
    }

    /// <summary>
    /// Turns an additional target on or off. Turning one off drops it
    /// entirely, including any path it carried — re-enabling it later starts
    /// from a blank path rather than resurrecting the old one, so a stale
    /// folder from months ago can never come back silently.
    /// </summary>
    public static List<AdditionalDeployTarget> SettingAdditionalDeployTarget(
        IReadOnlyList<AdditionalDeployTarget> targets, bool enabled, string type)
    {
        var result = targets.Where(t => t.Type != type).ToList();
        if (enabled) result.Add(new AdditionalDeployTarget(type, ""));
        return result;
    }

    /// <summary>Updates the folder path for an additional local-folder target. A no-op if that type is not currently enabled.</summary>
    public static List<AdditionalDeployTarget> SettingAdditionalDeployTargetPath(
        IReadOnlyList<AdditionalDeployTarget> targets, string path, string type) =>
        targets.Select(t => t.Type == type ? t with { Path = path } : t).ToList();

    /// <summary>
    /// Extra places this course ALSO publishes to, beyond <see cref="DeployTarget"/> —
    /// for redundancy against one host having a bad day, never a replacement
    /// for the primary choice: <see cref="DeployTarget"/> still decides where
    /// the "Live URL" link on a finished deploy points.
    ///
    /// Empty for every course that has not opted in, which is the
    /// overwhelming majority: the key is OMITTED from course_config.json
    /// entirely rather than written as [], so a course nobody has touched
    /// writes the exact same file this app has always written. At most one
    /// entry per known type, and never a type that already IS the primary.
    /// </summary>
    public List<AdditionalDeployTarget> AdditionalDeployTargets
    {
        get
        {
            var result = new List<AdditionalDeployTarget>();
            if (_values["additional_deploy_targets"] is not JArray array) return result;
            foreach (var entry in array)
            {
                if (entry is not JObject obj) continue;
                if (obj["type"] is not JValue { Type: JTokenType.String } typeValue) continue;
                string type = (string)typeValue!;
                if (type.Length == 0) continue;
                string path = obj["path"] is JValue { Type: JTokenType.String } pathValue ? (string)pathValue! : "";
                result.Add(new AdditionalDeployTarget(type, path));
            }
            return result;
        }
        set
        {
            if (value.Count == 0)
            {
                _values.Remove("additional_deploy_targets");
                return;
            }
            var encoded = new JArray();
            foreach (var target in value)
            {
                var entry = new JObject { ["type"] = target.Type };
                if (target.Path.Length > 0) entry["path"] = target.Path;
                encoded.Add(entry);
            }
            _values["additional_deploy_targets"] = encoded;
        }
    }

    /// <summary>
    /// Every destination this course publishes to, in deploy order — the
    /// primary first, then each additional target in the order it was
    /// added. This is the one list a multi-destination deploy walks; the
    /// primary is not special beyond going first, which is only how the
    /// "Live URL" link on a finished deploy is chosen.
    /// </summary>
    public List<DeployDestination> AllDeployDestinations
    {
        get
        {
            var result = new List<DeployDestination> { new(DeployTarget, DeployFolderPath) };
            foreach (var target in AdditionalDeployTargets)
                result.Add(new DeployDestination(target.Type, target.Path));
            return result;
        }
    }

    /// <summary>
    /// <see cref="AllDeployDestinations"/> of the settings as last read or
    /// written, not as edited: what a deploy pressed now would use (#986).
    /// </summary>
    public List<DeployDestination> SavedDeployDestinations => AsSavedToRead().AllDeployDestinations;

    /// <summary>
    /// These settings as last read or written, TO READ ONLY: made once for each
    /// read or write, since a section's page asks each time it is drawn
    /// (#1129). <see cref="AsLastSaved"/> is the copy a caller may change. This
    /// copy itself when what was last saved is unknown.
    /// </summary>
    public CourseConfiguration AsSavedToRead()
    {
        byte[] data = _lastSavedData;
        if (_savedToRead is { } made && ReferenceEquals(made.Data, data)) return made.Saved;
        if (LastReadOrWritten() is not { } saved) return this;
        var copy = FromDictionary(saved);
        _savedToRead = new SavedToRead(data, copy);
        return copy;
    }

    private sealed record SavedToRead(byte[] Data, CourseConfiguration Saved);

    /// <summary>Replaced whole, so a reader on another thread meets the old one or the new one.</summary>
    private volatile SavedToRead? _savedToRead;

    /// <summary>
    /// The folder local-folder publishes land in; each section gets its own
    /// sectionN subfolder inside it.
    /// </summary>
    public string DeployFolderPath
    {
        get => StringValue("deploy_folder_path");
        set => _values["deploy_folder_path"] = value;
    }

    /// <summary>True when this course publishes to a folder rather than Netlify.</summary>
    public bool DeploysToLocalFolder =>
        DeployTarget == "local_folder" && DeployFolderPath.Trim().Length > 0;

    /// <summary>True when this course publishes to Cloudflare Pages.</summary>
    public bool DeploysToCloudflare => DeployTarget == "cloudflare_pages";

    /// <summary>
    /// What is wrong with a Cloudflare account ID, or null when it looks
    /// usable. A token scoped to Pages cannot list its own account — verified
    /// against a real token — so the teacher supplies it once here, and the
    /// app checks the shape before a publish can fail on it.
    /// </summary>
    public static string? CloudflareAccountProblem(string rawId)
    {
        string id = rawId.Trim();
        if (id.Length == 0) return "Paste your Cloudflare Account ID.";
        if (id.Length != 32 || !id.All(Uri.IsHexDigit))
            return "That doesn’t look like an Account ID — it’s 32 letters and digits.";
        return null;
    }

    /// <summary>
    /// What is wrong with a folder chosen for local-folder publishing, or
    /// null when the folder is usable. Both the settings form and the wizard
    /// check this live — and block saving — so a publish never discovers the
    /// problem after the fact.
    /// </summary>
    public static string? DeployFolderProblem(string rawPath)
    {
        if (DeployFolderLocationProblem(rawPath) is { } problem) return problem;
        string path = rawPath.Trim();
        if (File.Exists(path)) return "That’s a file — deploying needs a folder.";
        if (!Directory.Exists(path)) return "That folder doesn’t exist — use Choose… to pick or create one.";
        try
        {
            string probe = Path.Combine(path, ".plantoir-write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "");
            File.Delete(probe);
        }
        catch
        {
            return "That folder can’t be written to — choose a different one.";
        }
        return null;
    }

    /// <summary>
    /// The part of <see cref="DeployFolderProblem"/> the location's text
    /// answers by itself, without asking the disk (#986): nothing chosen, or a
    /// partial path.
    /// </summary>
    public static string? DeployFolderLocationProblem(string rawPath)
    {
        string path = rawPath.Trim();
        if (path.Length == 0) return "Choose the folder this course deploys into.";
        // #304 (mac #227): a partial path is refused BEFORE the folder is looked
        // for. Directory.Exists would resolve it against THIS app's current
        // folder while deploy.ps1 publishes from the working folder - checked
        // in one place and published into another. IsPathFullyQualified also
        // refuses drive-relative "C:out" and root-relative "\out".
        if (!Path.IsPathFullyQualified(path))
            return "That isn’t a full folder location — use Choose… to pick the folder.";
        return null;
    }

    public string Locale
    {
        get { var raw = StringValue("locale"); return raw.Length == 0 ? "en-US" : raw; }
        set => _values["locale"] = value;
    }

    public bool ExpandOnFolderClick
    {
        get => BoolValue("expandOnFolderClick", false);
        set => _values["expandOnFolderClick"] = value;
    }

    public bool ShowReadingTime
    {
        get => BoolValue("show_reading_time", false);
        set => _values["show_reading_time"] = value;
    }

    public string FooterHtml
    {
        get => StringValue("footer_html");
        set => _values["footer_html"] = value;
    }

    // ---- Printing (#454 on the mac, #496 here) ---------------------------
    // Course-wide, read by the build on every build (scripts/print_settings.py)
    // for the corners of a printed page: contracts/file-formats.json →
    // courseConfigKeys ("print_school_name", "print_blanks",
    // "print_school_name_at", "print_course_code_at") and shared-rules.json →
    // printablePages.corners.
    //
    // GETTERS NEVER WRITE: HasUnsavedChanges compares the raw values, so a
    // getter that tidied an unknown blank or place into the file would make
    // a freshly opened course dirty (savingSettings.freshOpenCases, "printing
    // settings, with an unknown blank and an unknown place"). And a SETTER
    // given the value it would read back is a no-op, because WinUI raises
    // TextChanged / SelectionChanged for values set in code (plan review L9):
    // a stored "   " school name would otherwise be removed on open.

    /// <summary>The places a school name or course code can print.</summary>
    public static readonly IReadOnlyList<string> PrintPlaces = ["header_left", "footer_left", "none"];

    /// <summary>The blanks a student can be asked to fill in, in the order they print.</summary>
    public static readonly IReadOnlyList<string> PrintBlankOrder = ["name", "date", "class_number"];

    /// <summary>The school name as stored ("" when none). Set to blank or
    /// spaces and the key is REMOVED, as the mac does.</summary>
    public string PrintSchoolName
    {
        get => StringValue("print_school_name");
        set
        {
            if (value == PrintSchoolName) return;
            if (string.IsNullOrWhiteSpace(value)) _values.Remove("print_school_name");
            else _values["print_school_name"] = value;
        }
    }

    /// <summary>
    /// The blanks, in print order, each once. Absent — or JSON null, which
    /// the build reads as absent (print_settings._blanks; the corners case
    /// "blanks of null are the default") — means Name and Date; a list keeps
    /// its known names; anything else is no blanks. Written in print order.
    /// </summary>
    public List<string> PrintBlanks
    {
        get
        {
            var stored = _values["print_blanks"];
            if (stored is null || stored.Type == JTokenType.Null) return ["name", "date"];
            if (stored is not JArray list) return [];
            var named = list.OfType<JValue>().Where(v => v.Type == JTokenType.String)
                .Select(v => (string)v!).ToHashSet(StringComparer.Ordinal);
            return PrintBlankOrder.Where(named.Contains).ToList();
        }
        set
        {
            var ordered = PrintBlankOrder.Where(value.Contains).ToList();
            if (ordered.SequenceEqual(PrintBlanks)) return;
            _values["print_blanks"] = new JArray(ordered);
        }
    }

    /// <summary>Where the school name prints: header_left (the default), footer_left or none.</summary>
    public string PrintSchoolNameAt
    {
        get => PrintPlace("print_school_name_at", "header_left");
        set { if (value != PrintSchoolNameAt) _values["print_school_name_at"] = value; }
    }

    /// <summary>Where the course code prints: footer_left (the default), header_left or none.</summary>
    public string PrintCourseCodeAt
    {
        get => PrintPlace("print_course_code_at", "footer_left");
        set { if (value != PrintCourseCodeAt) _values["print_course_code_at"] = value; }
    }

    private string PrintPlace(string key, string fallback) =>
        _values[key] is JValue { Type: JTokenType.String } stored && PrintPlaces.Contains((string)stored!)
            ? (string)stored!
            : fallback;

    /// <summary>The window when nothing usable is stored: a week.</summary>
    public const int DefaultMayRunLateDays = 7;

    /// <summary>The windows a teacher is offered, in days, in the order shown (<c>theSetting.offered</c>).</summary>
    public static readonly IReadOnlyList<int> OfferedMayRunLateDays = Array.AsReadOnly(new[] { 1, 3, 7, 14 });

    /// <summary>
    /// How long after its moment a scheduled deploy of this course is still
    /// worth running (#239; <c>scheduledDeployCancellation.theSetting</c>): 1,
    /// 3, 7 or 14 days, and anything else — absent, 0, 5, 365, not a number —
    /// means a week. Read at the run, off disk; chosen in Course Settings,
    /// under Deploying (#1172).
    /// </summary>
    public int ScheduledDeployMayRunLateDays
    {
        get => _values["scheduled_deploy_may_run_late_days"] is JValue { Type: JTokenType.Integer } stored
            ? MayRunLateDaysMeantBy(stored.ToObject<long>())
            : DefaultMayRunLateDays;
        set => _values["scheduled_deploy_may_run_late_days"] = MayRunLateDaysMeantBy(value);
    }

    private static int MayRunLateDaysMeantBy(long days)
    {
        foreach (int offered in OfferedMayRunLateDays)
        {
            if (offered == days) return offered;
        }
        return DefaultMayRunLateDays;
    }

    public List<string> SharedFolders { get => StringList("shared_folders"); set => SetStringList("shared_folders", value); }
    public List<string> SharedFiles { get => StringList("shared_files"); set => SetStringList("shared_files", value); }
    public List<string> PerSectionFolders { get => StringList("per_section_folders"); set => SetStringList("per_section_folders", value); }
    public List<string> PerSectionFiles { get => StringList("per_section_files"); set => SetStringList("per_section_files", value); }
    public List<string> HiddenItems { get => StringList("hidden"); set => SetStringList("hidden", value); }
    public List<string> ExpandableItems { get => StringList("expandable"); set => SetStringList("expandable", value); }

    // ---- Marks and the curriculum folder --------------------------------

    /// <summary>
    /// What this course calls the folder holding one page per curriculum
    /// expectation. Declared by every payload and skeleton manifest and
    /// carried here at creation; empty for a course made from scratch, which
    /// has no manifest to declare anything.
    /// </summary>
    public string CurriculumFolder
    {
        get => StringValue("curriculum_folder");
        set => _values["curriculum_folder"] = value;
    }

    /// <summary>
    /// Every curriculum folder this course DECLARES, in order (#345, the mac's
    /// #128): <c>curriculum_folders</c>, then the legacy
    /// <c>curriculum_folder</c> when it is not already there. Written as BOTH
    /// keys — the list, and the legacy key naming the list's first (primary)
    /// folder, because an older Plantoir on another machine reads only that
    /// one and would otherwise lose the map. An empty list removes both.
    /// </summary>
    public List<string> CurriculumFolders
    {
        get => CurriculumFolderRule.Declared(_values["curriculum_folders"], _values["curriculum_folder"]);
        set
        {
            var names = CurriculumFolderRule.Declared(new JArray(value ?? new List<string>()), null);
            if (names.Count == 0)
            {
                _values.Remove("curriculum_folders");
                _values.Remove("curriculum_folder");
                return;
            }
            _values["curriculum_folders"] = new JArray(names);
            _values["curriculum_folder"] = names[0];
        }
    }

    /// <summary>
    /// Which per-section folder holds this course's class pages, or empty when
    /// the course never recorded one.
    ///
    /// <para>ABSENT or unmatched falls back to the old GUESS — see
    /// <see cref="ClassFolderRule.Name(string?, IEnumerable{string})"/> — which
    /// is what every course made before this key existed relies on. The key
    /// exists because the guess quietly decided what a teacher was allowed to
    /// CALL this folder: a teacher whose vocabulary is "Thread 2, Day 3" would
    /// sensibly call it "All Days", and under the guess alone that folder is
    /// found only by the accident of being first — the moment the list is
    /// ordered the other way, class pages are written somewhere else and the
    /// curriculum map counts the wrong pages. The map does not FAIL when that
    /// happens: it falls back to counting every published page, which is a
    /// wrong map that reports success.</para>
    ///
    /// <para>Written by the wizard at creation, and MATERIALISED by a rename —
    /// renaming the class folder writes this key even on a course that never
    /// had one, because a rename is the one moment Plantoir witnesses the
    /// change.</para>
    /// </summary>
    public string ClassFolder
    {
        get => StringValue("class_folder");
        set => _values["class_folder"] = value;
    }

    /// <summary>
    /// What this course calls the first half of a class page's name — "Unit 2,
    /// Day 3", or "Module 2, Day 3".
    ///
    /// <para>ABSENT means "Unit", which is what every course made before this
    /// key existed says. Empty means the same, and the two are deliberately
    /// NOT distinguished the way <see cref="GradedFolders"/> distinguishes
    /// them: there is no sensible reading of "the teacher cleared the word",
    /// and a course whose class pages had no name could not be built.</para>
    ///
    /// <para>"Day" is deliberately not configurable — a teacher who says
    /// "Thread" almost certainly still says "Day 3".</para>
    /// </summary>
    public string UnitWord
    {
        get { var raw = StringValue("unit_word"); return raw.Length == 0 ? ClassPageTerm.DefaultWord : raw; }
        set => _values["unit_word"] = value;
    }

    /// <summary>
    /// The raw <c>class_page_scheme</c> (#274, mac #267), or null when absent.
    /// Written by the wizard for a CLUB only and never switchable afterwards.
    /// </summary>
    public string? ClassPageSchemeRaw
    {
        get => _values["class_page_scheme"] is JValue { Type: JTokenType.String } v ? (string)v! : null;
        set { if (value is null) _values.Remove("class_page_scheme"); else _values["class_page_scheme"] = value; }
    }

    /// <summary>
    /// The heading a section's front page was CREATED with, or null when the
    /// course never recorded one. Read only at creation and by the front-page
    /// pointer's insert fallback; never shown as "Most Recent Class" for a
    /// course that did not record it (<c>settingsRows.shownWhen</c>, #376).
    /// </summary>
    public string? FrontPageHeading
    {
        get => _values["front_page_heading"] is JValue { Type: JTokenType.String } v ? (string)v! : null;
        set { if (value is null) _values.Remove("front_page_heading"); else _values["front_page_heading"] = value; }
    }

    /// <summary>The raw <c>class_noun</c>, or null when absent.</summary>
    public string? ClassNounRaw
    {
        get => _values["class_noun"] is JValue { Type: JTokenType.String } v ? (string)v! : null;
        set { if (value is null) _values.Remove("class_noun"); else _values["class_noun"] = value; }
    }

    /// <summary>What the assistant calls a class page to THIS course's teacher.</summary>
    public ClassNoun ClassNoun => ClassPageSchemes.NounReading(ClassNounRaw);

    /// <summary>
    /// How this course names its class pages — word and scheme together. Every
    /// path that parses or WRITES a class-page title reads this, never the
    /// word alone (<see cref="ClassPageNaming"/>).
    /// </summary>
    public ClassPageNaming Naming => new(UnitWord, ClassPageSchemes.Reading(ClassPageSchemeRaw));

    /// <summary>
    /// The folder this app protects as the curriculum folder, or null.
    /// Name-only — see <see cref="CurriculumFolderRule"/>.
    /// </summary>
    public string? ResolvedCurriculumFolder =>
        CurriculumFolderRule.Resolve(CurriculumFolders, SharedFolders, null).Resolved.FirstOrDefault();

    /// <summary>
    /// The folders whose contents count for marks, or <b>null</b> when the key
    /// is ABSENT — a course that has never been asked, to which the historical
    /// substring rule still applies.
    ///
    /// <para>An explicit JSON <c>null</c> reads as a CLEARED list rather than
    /// an unset one: the key is present, and the absent case is reserved for a
    /// course nobody has asked. Pinned by <c>gradedFolders</c>'s case "an
    /// explicit null is a CLEARED list, not an unset one", which exists
    /// because the two implementations once agreed by accident and nothing
    /// said which answer was intended.</para>
    /// </summary>
    public List<string>? GradedFolders
    {
        get
        {
            var token = _values["graded_folders"];
            if (token is null) return null;
            var result = new List<string>();
            if (token is JArray array)
                foreach (var element in array)
                    if (element is JValue { Type: JTokenType.String } v) result.Add((string)v!);
            return result;
        }
        set
        {
            if (value is null) _values.Remove("graded_folders");
            else _values["graded_folders"] = new JArray(value);
        }
    }

    /// <summary>
    /// The marks pool as a list that can be edited — materialising the pool a
    /// never-asked course is ALREADY working to, rather than starting from
    /// empty.
    ///
    /// <para>Without this, a teacher's first tick on a legacy course would
    /// silently narrow it from "every folder mentioning tasks" to the one box
    /// they touched, taking the assessed marks off every other one. Called on
    /// the way in to any edit of the pool — a tick, an untick, or a folder
    /// leaving the list.</para>
    ///
    /// <param name="choices">
    /// Every folder that could hold work counting for marks — normally
    /// <see cref="GradedFolderChoices.For(CourseConfiguration, string)"/>,
    /// which walks the course folder.
    ///
    /// <para><b>Required rather than defaulted, on purpose.</b> This used to
    /// infer from <c>shared_folders</c> + <c>per_section_folders</c> alone,
    /// which is narrower than what the build counts — the build matches a
    /// folder at ANY depth — so a teacher with <c>Portfolios/Tasks</c> had it
    /// silently dropped by their first tick. A parameter with a default would
    /// read as "the pool" and be picked by the next caller without thought,
    /// which is the same silent narrowing arriving a second time. Passing the
    /// top-level lists is still a legitimate answer where there is no course
    /// folder to walk; it just has to be a visible choice at the call
    /// site.</para>
    /// </param>
    /// </summary>
    public List<string> MaterializedGradedFolders(IEnumerable<string> choices) =>
        GradedFolders ?? GradedFolderRule.InferredPool(choices);

    /// <summary>Whether a page counts for marks in this course.</summary>
    public bool CountsForMarks(string relativePath) =>
        GradedFolderRule.CountsForMarks(GradedFolders, relativePath);

    // ---- Excluded items -------------------------------------------------

    /// <summary>The scope keys inside <c>excluded_items</c>.</summary>
    public const string SharedScope = "shared";
    public const string PerSectionScope = "per_section";

    /// <summary>
    /// How a scope is written on the activity trail. NOT the JSON key: the
    /// contract asks for "per-section" in a teacher-readable line and
    /// <c>per_section</c> in the file, and writing the file's spelling into a
    /// sentence is how machinery leaks in front of a teacher.
    /// </summary>
    public static string ScopeInWords(string scope) =>
        scope == PerSectionScope ? "per-section" : "shared";

    /// <summary>
    /// Names this course has excluded from previews and deploys, by scope.
    ///
    /// <para>An OBJECT keyed by scope rather than a flat list, because the two
    /// scopes are matched by different scans in the build and the same bare
    /// name can legitimately exist in both. The key is ABSENT — never
    /// <c>{}</c> — when nothing is excluded, so a course nobody has touched
    /// writes the same file it always has.</para>
    ///
    /// <para>Matching is EXACT, case included, because
    /// <c>preflight_update_course_config</c> tests membership of a plain
    /// Python set. A case-insensitive answer here would have the app believe a
    /// folder is excluded while the build cheerfully publishes it — the two
    /// must agree or the feature reports a state that is not real.</para>
    /// </summary>
    public List<string> ExcludedItems(string scope)
    {
        var result = new List<string>();
        if (_values["excluded_items"] is JObject map && map[scope] is JArray array)
            foreach (var element in array)
                if (element is JValue { Type: JTokenType.String } v) result.Add((string)v!);
        return result;
    }

    public bool IsExcluded(string scope, string name) =>
        ExcludedItems(scope).Contains(name, StringComparer.Ordinal);

    /// <summary>
    /// Record that a name is excluded. Idempotent.
    ///
    /// <para>The CALLER must also take the name out of its copy list
    /// (<c>shared_folders</c> and friends). Absence from the copy list is the
    /// actual mechanism of exclusion; this key is what stops preflight putting
    /// it back. Preflight does reconcile the two, but only at the next build —
    /// a teacher reading the list in Settings before then would see a folder
    /// they had just removed.</para>
    /// </summary>
    public void Exclude(string scope, string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        var items = ExcludedItems(scope);
        if (items.Contains(name, StringComparer.Ordinal)) return;
        items.Add(name);
        SetExcludedItems(scope, items);
    }

    /// <summary>
    /// Stop excluding a name, and say whether it HAD been excluded.
    ///
    /// <para>The answer is the point. An ordinary new folder is not a
    /// re-inclusion, and a trail line saying it was would be believed — the
    /// caller records "item re-included" only on a true here.</para>
    /// </summary>
    public bool ReInclude(string scope, string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        var items = ExcludedItems(scope);
        int removed = items.RemoveAll(i => string.Equals(i, name, StringComparison.Ordinal));
        if (removed == 0) return false;
        SetExcludedItems(scope, items);
        return true;
    }

    /// <summary>
    /// Writes one scope's list, dropping the scope when it empties and the
    /// whole key when every scope has. Absent, not empty — see the property
    /// above and <c>contracts/file-formats.json</c>.
    ///
    /// <para>Scopes this app does not know about are PRESERVED: handoff item
    /// 11 promises the object is additive, so a future
    /// <c>"sections": {"4": [...]}</c> has to survive a teacher removing a
    /// folder in a build that has never heard of it. An <c>excluded_items</c>
    /// that is not an object AT ALL is replaced rather than read around —
    /// there is nothing here that could preserve it meaningfully, and this
    /// class is a careful guest in the toolchain's file rather than a
    /// validator of it.</para>
    /// </summary>
    private void SetExcludedItems(string scope, IReadOnlyList<string> items)
    {
        if (_values["excluded_items"] is not JObject map) { map = new JObject(); }

        if (items.Count == 0) map.Remove(scope);
        else map[scope] = new JArray(items);

        if (map.Count == 0) _values.Remove("excluded_items");
        else _values["excluded_items"] = map;
    }

    /// <summary>sharedFolders + sharedFiles + perSectionFolders + perSectionFiles, in that order.</summary>
    public List<string> AllSidebarItems =>
        SharedFolders.Concat(SharedFiles).Concat(PerSectionFolders).Concat(PerSectionFiles).ToList();

    /// <summary>
    /// Whether this is a club (<see cref="ClubShortLabel"/>). Only "This is a
    /// club" writes a numbered scheme, so that records one.
    /// </summary>
    public bool IsAClub(Plantoir.Core.Catalogs.CourseNameCatalog catalog) =>
        ClubShortLabel.IsAClub(CourseCode, Naming.IsNumbered, catalog);

    /// <summary>Whether Course Settings has the box for the short label.</summary>
    public bool HasAShortLabelBox(Plantoir.Core.Catalogs.CourseNameCatalog catalog) =>
        ClubShortLabel.HasABox(CourseCode, Naming.IsNumbered, CustomShortName, catalog);

    // ---- Section numbers (matching the mac app's three tiers) -----------

    public List<int> SectionNumbers
    {
        get
        {
            if (_values["section_numbers"] is JArray array)
            {
                // An empty stored list IS the answer (a course whose every
                // section was archived); only an unreadable list falls through.
                var parsed = array
                    .Where(t => t.Type is JTokenType.Integer or JTokenType.Float)
                    .Select(t => (int)t)
                    .OrderBy(n => n)
                    .ToList();
                if (array.Count == 0 || parsed.Count > 0) return parsed;
            }
            int count = IntValue("num_sections", 1);
            return Enumerable.Range(1, Math.Max(count, 1)).ToList();
        }
    }

    /// <summary>Writes BOTH section_numbers and num_sections = count.</summary>
    public void SetSectionNumbers(IReadOnlyList<int> numbers)
    {
        var sorted = numbers.OrderBy(n => n).ToList();
        _values["section_numbers"] = new JArray(sorted);
        _values["num_sections"] = sorted.Count;
    }

    // ---- Per-section nested maps ({key: {"sections": {"sectionN": v}}}) --

    /// <summary>
    /// A section's label beside the title as the build shows it: cleaned, then
    /// trimmed, and the book when nothing is left
    /// (<c>courseNameCharacters.labelCases</c>, #880). Trimmed because the
    /// field compares its first character with this one's: a stray control
    /// read as a leading space would be saved over merely by passing through.
    /// </summary>
    public string Emoji(int section)
    {
        string label = OneLineText.Cleaned(NestedString("emojis", "sections", SectionKey(section))).Trim();
        return label.Length == 0 ? "📚" : label;
    }

    public void SetEmoji(int section, string emoji) =>
        SetNestedValue("emojis", "sections", SectionKey(section), OneLineText.Cleaned(emoji));

    /// <summary>
    /// The short label and every section's label in <paramref name="settings"/>,
    /// cleaned (#880, the mac's <c>cleanLabels(in:)</c>). A key that is absent,
    /// or not text, is left as it is.
    /// </summary>
    private static void CleanLabels(JObject settings)
    {
        if (settings["custom_short_name"] is JValue { Type: JTokenType.String } shortLabel)
            settings["custom_short_name"] = OneLineText.Cleaned((string)shortLabel!);
        if (settings["emojis"] is not JObject emojis || emojis["sections"] is not JObject sections) return;
        foreach (var section in sections.Properties())
        {
            if (section.Value is JValue { Type: JTokenType.String } label)
                section.Value = OneLineText.Cleaned((string)label!);
        }
    }

    /// <summary>
    /// The destination types that have a site address, so the only ones a
    /// custom domain can belong to (<see cref="CustomDomain(int, string)"/>,
    /// #904, #955). The Mac's
    /// `CourseConfiguration.destinationTypesWithAnAddress` and the shared
    /// Python's `custom_domains.DESTINATION_TYPES_WITH_AN_ADDRESS`, in the
    /// same order.
    /// </summary>
    public static readonly IReadOnlyList<string> DestinationTypesWithAnAddress = new[] { "netlify", "cloudflare_pages" };

    /// <summary>
    /// The teacher's own domain for ONE DESTINATION of a section's published
    /// site. Keyed by destination TYPE, not just by section, because a course
    /// publishing to more than one destination for redundancy may want a
    /// domain on one and not another — mirrors
    /// `CourseConfiguration.customDomain(forSection:destinationType:)` on the
    /// mac side; see documentation/08-course-config-reference.md.
    ///
    /// Reads an OLDER shape too: `custom_domains.sections.sectionN` used to
    /// be a bare string, written before a course could have more than one
    /// destination. That value is treated as belonging to the section's
    /// PRIMARY destination (<see cref="DeployTarget"/>) — the only
    /// destination that existed when it could have been set — and is
    /// invisible to every other destination type.
    ///
    /// A folder on this computer has no site address, so `local_folder`
    /// (any type not in <see cref="DestinationTypesWithAnAddress"/>) never
    /// has a domain, whatever the setting says (#904, #955; the rule and its
    /// cases are `contracts/file-formats.json` → `customDomainReading`, which
    /// the Mac's reader and the shared Python's
    /// `custom_domains.for_destination` run too). Before #955 a
    /// folder-primary course's bare string, or a value written under
    /// `local_folder`, was handed to its folder leg.
    /// </summary>
    public string CustomDomain(int section, string destinationType)
    {
        if (!DestinationTypesWithAnAddress.Contains(destinationType)) return "";
        if (_values["custom_domains"] is not JObject outer) return "";
        if (outer["sections"] is not JObject sections) return "";
        var entry = sections[SectionKey(section)];
        if (entry is JObject perDestination)
            return perDestination[destinationType] is JValue { Type: JTokenType.String } v ? (string)v! : "";
        // Old shape: a bare string, meant for whichever destination was
        // primary when it was set — never for any other type.
        if (entry is JValue { Type: JTokenType.String } legacy && destinationType == DeployTarget)
            return (string)legacy!;
        return "";
    }

    /// <summary>Convenience for the primary destination — what a course with a single destination always means.</summary>
    public string CustomDomain(int section) => CustomDomain(section, DeployTarget);

    /// <summary>
    /// Writes ONE destination's domain, never clobbering another
    /// destination's entry. A stray old-shape bare string already on disk
    /// (set before this course had more than one destination) is carried
    /// forward into the new per-destination map, attributed to the PRIMARY
    /// destination, rather than silently discarded the first time any
    /// destination's domain is set here — found by the 2026-09-06 audit,
    /// which caught the mac side losing exactly this data before the map
    /// shape existed. Setting an empty domain removes that destination's own
    /// entry rather than storing an empty string.
    /// </summary>
    public void SetCustomDomain(int section, string destinationType, string domain)
    {
        if (_values["custom_domains"] is not JObject outer) { outer = new JObject(); _values["custom_domains"] = outer; }
        if (outer["sections"] is not JObject sections) { sections = new JObject(); outer["sections"] = sections; }
        string sectionKey = SectionKey(section);

        JObject perDestination;
        if (sections[sectionKey] is JObject existing)
        {
            perDestination = existing;
        }
        else
        {
            perDestination = new JObject();
            if (sections[sectionKey] is JValue { Type: JTokenType.String } legacy && ((string)legacy!).Length > 0)
                perDestination[DeployTarget] = (string)legacy!;
            sections[sectionKey] = perDestination;
        }

        string normalized = NormalizedCustomDomain(domain);
        if (normalized.Length == 0) perDestination.Remove(destinationType);
        else perDestination[destinationType] = normalized;
    }

    /// <summary>Convenience for the primary destination — what a course with a single destination always means.</summary>
    public void SetCustomDomain(int section, string domain) => SetCustomDomain(section, DeployTarget, domain);

    public bool ShowsSectionMarker(int section) =>
        NestedBool("show_section_marker", "sections", SectionKey(section), true);

    public void SetShowsSectionMarker(int section, bool value) =>
        SetNestedValue("show_section_marker", "sections", SectionKey(section), value);

    /// <summary>
    /// Legacy rule: a plain course-wide Bool wins for every section until the
    /// first per-section write replaces it with a map.
    /// </summary>
    public bool ShowsGradeInTitle(int section)
    {
        if (_values["show_grade_in_title"] is JValue { Type: JTokenType.Boolean } legacy)
            return (bool)legacy;
        return NestedBool("show_grade_in_title", "sections", SectionKey(section), true);
    }

    /// <summary>
    /// What to save about the grade for a section about to be added: false when every section the course has
    /// is saved as off, as a new club's are, and otherwise null, for nothing (<c>shared-rules.json</c> →
    /// <c>wizard.clubToggle.gradeInTitle.addingASection</c>).
    /// </summary>
    public bool? GradeSwitchForAnAddedSection(int section)
    {
        var sections = SectionNumbers;
        if (_values["show_grade_in_title"] is not JObject switches || switches["sections"] is not JObject saved) return null;
        if (sections.Count == 0 || sections.Contains(section) || saved.ContainsKey(SectionKey(section))) return null;
        foreach (int each in sections)
            if (saved[SectionKey(each)] is not JValue { Type: JTokenType.Boolean } stored || (bool)stored) return null;
        return false;
    }

    public void SetShowsGradeInTitle(int section, bool value)
    {
        // The legacy course-wide Bool is replaced by the per-section map
        // SEEDED with it for every section (#387, mac #373 perSectionEditCases):
        // an EMPTY map let section 1 silently read the default, true, so
        // toggling section 2 turned section 1's grade back on.
        if (_values["show_grade_in_title"] is JValue { Type: JTokenType.Boolean } legacy)
        {
            _values["show_grade_in_title"] = new JObject();
            foreach (int each in SectionNumbers)
                SetNestedValue("show_grade_in_title", "sections", SectionKey(each), (bool)legacy);
        }
        SetNestedValue("show_grade_in_title", "sections", SectionKey(section), value);
    }

    public bool IncludesCurriculumCoverage(int section)
    {
        if (_values["include_curriculum_coverage"] is JValue { Type: JTokenType.Boolean } legacy)
            return (bool)legacy;
        return NestedBool("include_curriculum_coverage", "sections", SectionKey(section), true);
    }

    public void SetIncludesCurriculumCoverage(int section, bool value)
    {
        // Seeded with the legacy value for every section, for the reason
        // SetShowsGradeInTitle gives.
        if (_values["include_curriculum_coverage"] is JValue { Type: JTokenType.Boolean } legacy)
        {
            _values["include_curriculum_coverage"] = new JObject();
            foreach (int each in SectionNumbers)
                SetNestedValue("include_curriculum_coverage", "sections", SectionKey(each), (bool)legacy);
        }
        SetNestedValue("include_curriculum_coverage", "sections", SectionKey(section), value);
        if (!value)
        {
            SetIncludesCoverageNotes(section, false);
        }
    }

    /// <summary>
    /// Whether a section gets the My Progress page (#599, mac #545;
    /// <c>file-formats.json</c> → <c>include_my_progress</c>, cases in
    /// <c>shared-rules.json</c> → <c>myProgress.config.cases</c>). Read as the BUILD reads it
    /// (<c>build_site._resolve_section_switch</c>): a map's <c>sections</c>
    /// entry, then its <c>sectionN</c>, then its <c>default</c>, else on; any
    /// other value by its truth, as Python's <c>bool()</c> (so the string
    /// "false" is on). Absent is on.
    /// </summary>
    /// <remarks>
    /// Deliberately NOT <see cref="IncludesCurriculumCoverage"/>'s reader,
    /// which honours only a boolean or <c>sections.sectionN</c>: the build
    /// honours the flat and <c>default</c> forms for both keys, and the
    /// contract's cases pin those forms for this one. That reader's narrower
    /// reading is left as it is (reported on #599, for #595).
    /// </remarks>
    public bool IncludesMyProgress(int section)
    {
        if (_values["include_my_progress"] is not { } stored) return true;
        if (stored is not JObject map) return PythonTruth(stored);
        string key = SectionKey(section);
        if (map["sections"] is JObject sections && sections.TryGetValue(key, out var entry)) return PythonTruth(entry);
        if (map.TryGetValue(key, out var flat)) return PythonTruth(flat);
        if (map.TryGetValue("default", out var fallback)) return PythonTruth(fallback);
        return true;
    }

    /// <summary>
    /// Which form this course's Curriculum connections take (#1070), so what
    /// Plantoir writes into the course is in the same form as its pages. Setup
    /// records it for a new course; absent, or a value this app does not know,
    /// is listed in full (<c>shared-rules.json</c> →
    /// <c>curriculumRules.connectionForms.setting</c>).
    /// </summary>
    public CurriculumConnectionForm CurriculumConnections =>
        CurriculumConnectionForms.Named(StringValue("curriculum_connections"));

    /// <summary>
    /// Course Settings' switch (#595; <c>myProgress.settings.switch</c>): one
    /// plain boolean for every section, which replaces a per-section map
    /// written by hand.
    /// </summary>
    public void SetIncludesMyProgress(bool value) => _values["include_my_progress"] = value;

    /// <summary>The three headings My Progress counts when a course names none (<c>myProgress.headings.defaults</c>).</summary>
    public static readonly IReadOnlyList<string> DefaultSuccessCriteriaHeadings =
        new[] { "Test of success", "Tests of success", "Success criteria" };

    /// <summary>
    /// The headings whose task items My Progress counts (<c>success_criteria_headings</c>):
    /// a list with at least one heading that is not blank REPLACES the
    /// defaults; absent, not a list, or nothing but blanks gives the defaults.
    /// Entries that are not strings, and blank ones, are left out.
    /// </summary>
    public IReadOnlyList<string> SuccessCriteriaHeadings =>
        OwnSuccessCriteriaHeadings is { Count: > 0 } own ? own : DefaultSuccessCriteriaHeadings;

    /// <summary>
    /// The teacher's own headings alone, none when he has none (#595): what
    /// Course Settings' list shows and writes, so that the three defaults are
    /// never written as his.
    /// </summary>
    public IReadOnlyList<string> OwnSuccessCriteriaHeadings
    {
        get => (_values["success_criteria_headings"] as JArray ?? new JArray())
            .Where(entry => entry.Type == JTokenType.String)
            .Select(entry => (string)entry!)
            .Where(heading => !string.IsNullOrWhiteSpace(heading))
            .ToList();
        set => _values["success_criteria_headings"] = new JArray(value);
    }

    /// <summary>A stored value's truth as Python's <c>bool()</c> reads it: false, 0, "", [], {} and null are false.</summary>
    private static bool PythonTruth(JToken value) => value.Type switch
    {
        JTokenType.Null or JTokenType.Undefined => false,
        JTokenType.Boolean => (bool)value,
        JTokenType.Integer => (long)value != 0,
        JTokenType.Float => (double)value != 0,
        JTokenType.String => ((string?)value ?? "").Length > 0,
        JTokenType.Array => ((JArray)value).Count > 0,
        JTokenType.Object => ((JObject)value).Count > 0,
        _ => true,
    };

    public bool IncludesCoverageNotes(int section)
    {
        if (!IncludesCurriculumCoverage(section)) return false;
        if (_values["include_coverage_notes"] is JValue { Type: JTokenType.Boolean } legacy)
            return (bool)legacy;
        return NestedBool("include_coverage_notes", "sections", SectionKey(section), true);
    }

    public void SetIncludesCoverageNotes(int section, bool value)
    {
        if (_values["include_coverage_notes"] is JValue { Type: JTokenType.Boolean })
            _values["include_coverage_notes"] = new JObject();
        SetNestedValue("include_coverage_notes", "sections", SectionKey(section), value);
    }

    public bool OverallIncludesCurriculumCoverage =>
        SectionNumbers.All(IncludesCurriculumCoverage);

    public bool OverallIncludesCoverageNotes =>
        SectionNumbers.All(IncludesCoverageNotes);

    public static bool CoverageNotesEnabled(bool coverageEnabled, bool notesEnabled) =>
        coverageEnabled && notesEnabled;

    /// <summary>
    /// Whether the wizard's curriculum-coverage switch is one the teacher can
    /// actually REACH — which is the only sense in which a blocked-removal
    /// sentence may name it.
    ///
    /// <para><b>All four gates matter, and dropping them deadlocks the
    /// wizard.</b> The switch is only created when the code has example
    /// content that includes curriculum, and it is only enabled while
    /// pre-populate and curriculum pages are both on. The first cut of this
    /// helper returned the switch value alone, so on the commonest
    /// from-scratch path — a code with no example content, where the switch is
    /// never created at all — the ⓘ told a teacher to turn off a control that
    /// was not on the screen, and there was no way out of it inside the
    /// wizard. Found by adversarial review, after a real drive of the app had
    /// walked into it without noticing.</para>
    ///
    /// <para><b>A tension worth knowing about, deliberately left alone.</b>
    /// `NewCourseDialog.BuildConfiguration` writes `include_curriculum_coverage`
    /// from the raw switch, so a from-scratch course is created with the map
    /// ON while this returns false — meaning the wizard will let its curriculum
    /// folder be removed after a confirmation. That is the better failure:
    /// the build's `curriculumCoverageFoundNothing` health check tells the
    /// teacher the map could not be built, whereas a deadlock tells them
    /// nothing and offers no way forward. Changing what the config CARRIES is
    /// a product decision rather than a port detail, and is raised as an issue
    /// instead of being taken here.</para>
    /// </summary>
    public static bool CurriculumCoverageEnabled(bool hasExampleContent, bool prepopulating,
                                                 bool contentIncludesCurriculum,
                                                 bool curriculumPagesSwitchIsOn,
                                                 bool coverageSwitchIsOn) =>
        hasExampleContent && prepopulating && contentIncludesCurriculum &&
        curriculumPagesSwitchIsOn && coverageSwitchIsOn;

    /// <summary>
    /// The EFFECTIVE value of "include curriculum pages", which unlike the
    /// coverage map IS gated on there being example content to take them from
    /// and on the teacher pre-populating with it. Mirrors what
    /// `NewCourseDialog.BuildConfiguration` writes for
    /// `include_curriculum_pages`.
    /// </summary>
    public static bool CurriculumPagesEnabled(bool hasExampleContent, bool prepopulating,
                                              bool contentIncludesCurriculum, bool curriculumSwitchIsOn) =>
        hasExampleContent && prepopulating && contentIncludesCurriculum && curriculumSwitchIsOn;

    /// <summary>
    /// Whether a NEW course is offered the curriculum pages written for its
    /// code (<c>file-formats.json</c> → <c>include_curriculum_pages</c>, GitHub
    /// issue #252, the mac's #251): the code has a payload, that payload
    /// declares a curriculum folder, AND either the teacher is taking the
    /// payload or a skeleton is offered and wanted.
    /// </summary>
    /// <remarks>
    /// <para>Beside <see cref="Catalogs.SkeletonCatalog.HasSkeleton"/> and
    /// calling it rather than re-deriving it, for the same reason that one
    /// exists: three surfaces ask — the toggles' enabled state, the three keys
    /// written, and the <c>course created</c> line. Until #252 the wizard wrote
    /// <c>hasContent &amp;&amp; prepopulate &amp;&amp; …</c>, so a teacher who
    /// declined the ready-made pages and kept the subject's skeleton got the
    /// skeleton's placeholder Curriculum folder (one fake expectation, A1.1)
    /// instead of the payload's: MEASURED on the mac by driving the real
    /// <c>setup_course.py</c>, ICS4U 2 curriculum pages against 61, MCMPR11 2
    /// against 59. Nothing on either platform goes red when this is left out —
    /// the Python's branch simply never runs — which is the trap.</para>
    /// </remarks>
    public static bool CurriculumPagesOffered(string exampleContentRoot, string skeletonsRoot, string code,
                                              bool takingExampleContent, bool skeletonWanted)
    {
        if (!Catalogs.ExampleContentCatalog.HasContent(exampleContentRoot, code)) return false;
        if (!Catalogs.ExampleContentCatalog.IncludesCurriculum(exampleContentRoot, code)) return false;
        if (takingExampleContent) return true;
        return Catalogs.SkeletonCatalog.HasSkeleton(exampleContentRoot, skeletonsRoot, code, takingExampleContent)
               && skeletonWanted;
    }

    /// <summary>
    /// Whether a NEW course's coverage map is switched on: only when the
    /// curriculum pages are offered and kept, since the map is drawn from
    /// them. The mac's <c>curriculumCoverageEnabled(curriculumPagesOffered:…)</c>.
    /// </summary>
    public static bool NewCourseCoverageEnabled(bool curriculumPagesOffered, bool includesCurriculumPages,
                                                bool includesCurriculumCoverage) =>
        curriculumPagesOffered && includesCurriculumPages && includesCurriculumCoverage;

    /// <summary>color_schemes is FLAT — {"color_schemes": {"sectionN": "id"}}, no "sections" wrapper.</summary>
    public string ColourSchemeId(int section) =>
        _values["color_schemes"] is JObject map && map[SectionKey(section)] is JValue { Type: JTokenType.String } v
            ? (string)v! : "";

    public void SetColourSchemeId(int section, string id)
    {
        if (_values["color_schemes"] is not JObject map)
        {
            map = new JObject();
            _values["color_schemes"] = map;
        }
        map[SectionKey(section)] = id;
    }

    /// <summary>fonts.sections.sectionN → fonts.default → system default.</summary>
    public FontChoice Font(int section)
    {
        if (_values["fonts"] is JObject fonts)
        {
            if (fonts["sections"] is JObject sections && sections[SectionKey(section)] is JObject perSection)
                return FontChoice.FromJson(perSection);
            if (fonts["default"] is JObject fallback)
                return FontChoice.FromJson(fallback);
        }
        return FontChoice.SystemDefault;
    }

    public void SetFont(int section, FontChoice choice)
    {
        if (_values["fonts"] is not JObject fonts) { fonts = new JObject(); _values["fonts"] = fonts; }
        if (fonts["sections"] is not JObject sections) { sections = new JObject(); fonts["sections"] = sections; }
        sections[SectionKey(section)] = choice.ToJson();
    }

    // ---- Rules ----------------------------------------------------------

    /// <summary>Trim → strip a leading https:// then http:// → cut at the first slash.</summary>
    public static string NormalizedCustomDomain(string raw)
    {
        string s = raw.Trim();
        // A scheme means the same in capitals (#986).
        if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = s["https://".Length..];
        else if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = s["http://".Length..];
        int slash = s.IndexOf('/');
        if (slash >= 0) s = s[..slash];
        return s;
    }

    /// <summary>
    /// Whether a custom domain, already reduced to its domain, can be an
    /// address (<c>shared-rules.json</c> →
    /// <c>savingSettings.customDomainAtTheEndOfAnEdit.canBeAnAddress</c>).
    /// Empty is good: the host's own address.
    /// </summary>
    public static bool CanBeAnAddress(string domain) =>
        domain.Length == 0 || (!domain.Contains(' ') && domain.Contains('.'));

    /// <summary>Whether a custom domain this section has for a website the course deploys to cannot be an address (ruling 209.4).</summary>
    public bool HasACustomDomainThatCannotBeAnAddress(int section)
    {
        foreach (DeployDestination destination in AllDeployDestinations)
        {
            if (destination.Type != "local_folder"
                && CustomDomainEntry.MarksTheBox(CustomDomain(section, destination.Type), editHasEnded: true)) return true;
        }
        return false;
    }

    /// <summary>
    /// Puts a typed setting right as its edit ends, saying nothing (#986):
    /// true when that changed it. A setting that takes whatever is typed is
    /// left alone.
    /// </summary>
    /// <param name="lastGood">Every setting as its last finished edit left it.</param>
    public bool PutRightAtTheEndOfAnEdit(string key, JObject lastGood)
    {
        if (key == "custom_domains") return PutCustomDomainsRight(new CourseConfiguration(lastGood, []));
        if (key != "course_name" || !string.IsNullOrWhiteSpace(CourseName)) return false;
        // An empty name stays empty (Round 43 ruling 84). One that was already
        // empty is given back exactly as it was stored, so nothing is written.
        JToken? typed = _values["course_name"];
        if (!string.IsNullOrWhiteSpace(new CourseConfiguration(lastGood, []).CourseName)) CourseName = "";
        else if (lastGood["course_name"] is { } stored) _values["course_name"] = stored.DeepClone();
        else _values.Remove("course_name");
        return !JToken.DeepEquals(typed, _values["course_name"]);
    }

    /// <summary>
    /// The course's name, or while it is empty the short title looked up for
    /// its code, else the code itself (<c>course-management.json</c> →
    /// <c>defaultCourseName.whenEmptied</c>): the one rule for the name shown
    /// and for an empty name box's placeholder.
    /// </summary>
    public static string NameShown(string courseName, string courseCode, Func<string, string?> titleForCode) =>
        string.IsNullOrWhiteSpace(courseName) ? titleForCode(courseCode) ?? courseCode : courseName;

    /// <summary>
    /// Whether a new course has something to be called with nothing more
    /// typed: a name, or a code whose title is known. A club's code is in no
    /// lookup, so Enter never makes a club with no name
    /// (<c>whenEmptied.newCourse</c>).
    /// </summary>
    public static bool NameIsSettled(string typed, string courseCode, Func<string, string?> titleForCode) =>
        !string.IsNullOrWhiteSpace(typed) || titleForCode(courseCode) is not null;

    /// <summary>
    /// Every custom domain that cannot be an address goes back to the last
    /// good one, or is emptied when the one before it cannot be an address
    /// either: released versions saved one with only a warning. One that was
    /// not changed stays as it was stored. When that leaves each domain as it
    /// was, the setting is given back exactly as it was stored (absent, or an
    /// older bare string), so nothing is written.
    /// </summary>
    private bool PutCustomDomainsRight(CourseConfiguration lastGood)
    {
        JToken? stored = lastGood._values["custom_domains"];
        if (JToken.DeepEquals(_values["custom_domains"], stored)) return false;
        bool isAsItWas = true, wasPutRight = false;
        if (_values["custom_domains"] is JObject { } outer && outer["sections"] is JObject sections)
        {
            foreach (string sectionKey in sections.Properties().Select(section => section.Name).ToList())
            {
                if (!sectionKey.StartsWith("section", StringComparison.Ordinal)
                    || !int.TryParse(sectionKey["section".Length..], out int section)) continue;
                foreach (string destinationType in DestinationTypesWithAnAddress)
                {
                    string typed = CustomDomain(section, destinationType);
                    string earlier = lastGood.CustomDomain(section, destinationType);
                    if (typed == earlier) continue;
                    if (CanBeAnAddress(typed)) { isAsItWas = false; continue; }
                    bool earlierWasGood = CanBeAnAddress(earlier);
                    SetCustomDomain(section, destinationType, earlierWasGood ? earlier : "");
                    wasPutRight = true;
                    if (!earlierWasGood) isAsItWas = false;
                }
            }
        }
        if (!isAsItWas) return wasPutRight;
        if (stored is null) _values.Remove("custom_domains");
        else _values["custom_domains"] = stored.DeepClone();
        return true;
    }

    /// <summary>
    /// The quiet orange warning: the switch stays literal, but when it is on
    /// and the course name already carries its grade label, say so.
    /// </summary>
    public static string? GradeInTitleWarning(string courseName, string courseCode, bool showsGrade)
    {
        if (!showsGrade) return null;
        string label = SectionAdder.GradeLabel(courseCode);
        if (label.Length == 0 || !courseName.Contains(label, StringComparison.Ordinal)) return null;
        return $"The course name already includes “{label}”, so the site title would repeat it. Edit the name, or turn this off.";
    }

    /// <summary>
    /// The site title as course_names.py's computed_landing_title will compute
    /// it at build time — [Grade X ]Name[, Section N], deliberately literal:
    /// the grade switch alone decides the prefix, the marker switch alone
    /// decides the suffix, and an empty name falls back to the code.
    /// </summary>
    public static string ComputedSiteTitle(string courseName, string courseCode, int sectionNumber,
                                           bool showsGrade, bool showsMarker)
    {
        string code = courseCode.Trim().ToUpperInvariant();
        string name = courseName.Trim();
        if (name.Length == 0) name = code;
        string label = SectionAdder.GradeLabel(code);
        string prefix = showsGrade && label.Length > 0 ? label + " " : "";
        string suffix = showsMarker ? $", Section {sectionNumber}" : "";
        return prefix + name + suffix;
    }

    // ---- Helpers --------------------------------------------------------

    internal static string SectionKey(int section) => "section" + section;

    private string StringValue(string key) =>
        _values[key] is JValue { Type: JTokenType.String } v ? (string)v! : "";

    private bool BoolValue(string key, bool fallback) =>
        _values[key] is JValue { Type: JTokenType.Boolean } v ? (bool)v : fallback;

    private int IntValue(string key, int fallback) =>
        _values[key] is JValue { Type: JTokenType.Integer } v ? (int)v : fallback;

    private List<string> StringList(string key)
    {
        var result = new List<string>();
        if (_values[key] is JArray array)
            foreach (var element in array)
                if (element is JValue { Type: JTokenType.String } v) result.Add((string)v!);
        return result;
    }

    private void SetStringList(string key, IReadOnlyList<string> items) =>
        _values[key] = new JArray(items);

    private string NestedString(string key, string childKey, string entryKey) =>
        _values[key] is JObject outer && outer[childKey] is JObject inner &&
        inner[entryKey] is JValue { Type: JTokenType.String } v ? (string)v! : "";

    private bool NestedBool(string key, string childKey, string entryKey, bool fallback) =>
        _values[key] is JObject outer && outer[childKey] is JObject inner &&
        inner[entryKey] is JValue { Type: JTokenType.Boolean } v ? (bool)v : fallback;

    private void SetNestedValue(string key, string childKey, string entryKey, JToken value)
    {
        if (_values[key] is not JObject outer) { outer = new JObject(); _values[key] = outer; }
        if (outer[childKey] is not JObject inner) { inner = new JObject(); outer[childKey] = inner; }
        inner[entryKey] = value;
    }
}

/// <summary>Header, body, and code font display names for one section.</summary>
public readonly record struct FontChoice(string Header, string Body, string Code)
{
    public static FontChoice SystemDefault { get; } = new("Helvetica, Arial", "Helvetica, Arial", "IBM Plex Mono");

    public static FontChoice FromJson(JObject obj) => new(
        Field(obj, "header", SystemDefault.Header),
        Field(obj, "body", SystemDefault.Body),
        Field(obj, "code", SystemDefault.Code));

    private static string Field(JObject obj, string key, string fallback) =>
        obj[key] is JValue { Type: JTokenType.String } v ? (string)v! : fallback;

    public JObject ToJson() => new()
    {
        ["header"] = Header,
        ["body"] = Body,
        ["code"] = Code,
    };
}
