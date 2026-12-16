using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Undo;

/// <summary>
/// #899 Win-25: a scheduled publish as an <c>external</c> target, family
/// <c>scheduledDeploy:&lt;task name&gt;</c> (contract
/// <c>undoJournal.opKinds.external</c>: "Windows defines its own value for its
/// own job"). Its value is <c>{"xml": base64, "job": base64}</c>: <c>xml</c> the
/// task's definition as Task Scheduler gives it (its COM interface, else <c>schtasks /Query /TN /XML</c>),
/// held as the file that registers it again (UTF-16 with its byte-order mark,
/// the form <see cref="TaskScheduling.Schedule"/> writes), and <c>job</c> its job
/// file's exact bytes (<see cref="TaskScheduling.JobPath"/>), left out when there
/// is none. Step 0 measured the definition stable byte for byte across reads, a
/// re-registration and a removal and registration again (the notes file).
/// </summary>
/// <remarks>
/// <para>Reading changes nothing, and asks Task Scheduler as it is now, never
/// the two-second list (<see cref="TaskScheduling.All"/>). A task not in the
/// list is not set; a list or definition that cannot be read is cannot tell.</para>
/// <para>Removing takes the task out of Task Scheduler first (the one removal
/// that can fail; nothing else is touched until it has), then its wrapper and
/// job file: <see cref="TaskScheduling.Cancel"/>'s order. Setting writes the job
/// file, then registers the definition from its exact bytes, and takes the job
/// file away again (any job kept aside coming back) if registration is refused:
/// <see cref="TaskScheduling.Schedule"/>'s order. Neither writes a trail line;
/// the action that records the step writes its own. A refusal is false (the
/// door's couldNotWrite) with Task Scheduler's own words in
/// <see cref="LastRefusal"/>.</para>
/// <para>A value whose moment (the job's own scheduled-for time, else the
/// definition's start) has gone by is never registered again: setting it is
/// refused, nothing written, and <see cref="MomentHasGoneBy"/> lets the swap
/// leave it apart (the contract's stand-apart rule; wired by Win-26).</para>
/// <para>Nothing here belongs to a window or a thread: any thread gives the same answer.</para>
/// </remarks>
internal sealed class UndoScheduledDeployPlaces : IUndoExternalPlaces
{
    internal const string Family = "scheduledDeploy:";

    /// <summary>Task Scheduler's words for the last refusal by this place, or null.</summary>
    internal string? LastRefusal { get; private set; }

    /// <summary>The task's name, only when it is one of Plantoir's own (<see cref="TaskScheduling.NamePrefix"/>); else null.</summary>
    private static string? NameOf(string target)
    {
        if (!target.StartsWith(Family, StringComparison.Ordinal)) return null;
        string name = target[Family.Length..];
        return name.StartsWith(TaskScheduling.NamePrefix, StringComparison.Ordinal) ? name : null;
    }

    public UndoExternalReading Read(string target)
    {
        if (NameOf(target) is not { } name) return UndoExternalReading.Unknown;
        var (given, text, lossless) = TaskScheduling.DefinitionOf(name);
        if (!given)
        {
            return TaskScheduling.IsListedNow(name) switch
            {
                false => UndoExternalReading.Unset,
                _ => UndoExternalReading.Unknown,
            };
        }
        // Read through schtasks' pipe (COM not available): text it may have changed is never held (review M1).
        if (!lossless && !TaskScheduling.DefinitionCanBeTrusted(text)) return UndoExternalReading.Unknown;
        byte[] definition = AsAFile(text);
        var members = new Dictionary<string, UndoJson>(StringComparer.Ordinal)
        {
            ["xml"] = new UndoJson.Text(Convert.ToBase64String(definition)),
        };
        try
        {
            string jobPath = TaskScheduling.JobPath(name);
            if (File.Exists(jobPath)) members["job"] = new UndoJson.Text(Convert.ToBase64String(File.ReadAllBytes(jobPath)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return UndoExternalReading.Unknown;
        }
        return UndoExternalReading.Holding(new UndoJson.Members(members));
    }

    public bool Write(string target, UndoJson? value)
    {
        LastRefusal = null;
        if (NameOf(target) is not { } name) return false;
        if (value is null)
        {
            LastRefusal = TaskScheduling.RemoveByName(name);
            return LastRefusal is null;
        }

        if (Parts(value) is not { } parts) return false;
        if (MomentHasGoneBy(value, DateTimeOffset.Now)) return false;
        try
        {
            if (parts.Job is { } job) TaskScheduling.WriteJobExactly(name, job);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            TaskScheduling.TakeTheJobBack(name);
            LastRefusal = error.Message;
            return false;
        }
        if (TaskScheduling.RegisterExactly(name, parts.Xml) is { } refused)
        {
            if (parts.Job is not null) TaskScheduling.TakeTheJobBack(name);
            LastRefusal = refused;
            return false;
        }
        if (parts.Job is not null) TaskScheduling.ForgetTheKeptJob(name);
        return true;
    }

    /// <summary>
    /// Whether the value's moment has gone by: the job's own <c>scheduledFor</c>,
    /// or, with no job that names one, the definition's first <c>StartBoundary</c>
    /// (local time, as Task Scheduler reads it). A value with no readable moment
    /// has not gone by.
    /// </summary>
    internal static bool MomentHasGoneBy(UndoJson value, DateTimeOffset now)
    {
        if (Parts(value) is not { } parts) return false;
        DateTimeOffset? moment = null;
        if (parts.Job is { } job)
        {
            try
            {
                string jobText = Encoding.UTF8.GetString(job).TrimStart('﻿');
                if (JsonNode.Parse(jobText) is JsonObject read && read["scheduledFor"]?.GetValue<string>() is { } stored
                    && DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset when))
                {
                    moment = when;
                }
            }
            catch (Exception error) when (error is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        }
        if (moment is null)
        {
            string definition = Encoding.Unicode.GetString(parts.Xml).TrimStart('﻿');
            Match start = Regex.Match(definition, "<StartBoundary>([^<]+)</StartBoundary>");
            if (start.Success && DateTime.TryParse(start.Groups[1].Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal, out DateTime local))
            {
                moment = new DateTimeOffset(local);
            }
        }
        return moment is { } known && known < now;
    }

    /// <summary>The definition as the file that registers it: UTF-16 with its byte-order mark.</summary>
    private static byte[] AsAFile(string text)
    {
        byte[] mark = Encoding.Unicode.GetPreamble();
        byte[] body = Encoding.Unicode.GetBytes(text);
        var file = new byte[mark.Length + body.Length];
        mark.CopyTo(file, 0);
        body.CopyTo(file, mark.Length);
        return file;
    }

    /// <summary>The value's two parts, or null when it is not this family's shape.</summary>
    private static (byte[] Xml, byte[]? Job)? Parts(UndoJson value)
    {
        if (value is not UndoJson.Members members) return null;
        foreach (string key in members.Items.Keys)
        {
            if (key != "xml" && key != "job") return null;
        }
        try
        {
            if (!members.Items.TryGetValue("xml", out UndoJson? xml) || xml is not UndoJson.Text xmlText) return null;
            byte[]? job = null;
            if (members.Items.TryGetValue("job", out UndoJson? jobValue))
            {
                if (jobValue is not UndoJson.Text jobText) return null;
                job = Convert.FromBase64String(jobText.Value);
            }
            return (Convert.FromBase64String(xmlText.Value), job);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>
/// The app's places for an <c>external</c> op, one for each family this
/// version knows: <c>preference:</c> (<see cref="UndoAppSettingsPlaces"/>) and
/// <c>scheduledDeploy:</c> (<see cref="UndoScheduledDeployPlaces"/>). The door
/// takes one place; this is it. A family neither knows is cannot tell.
/// </summary>
internal sealed class UndoAppExternalPlaces : IUndoExternalPlaces
{
    private readonly IUndoExternalPlaces _preferences;
    private readonly IUndoExternalPlaces _scheduledDeploys;

    /// <summary>The app's own: its settings store and Task Scheduler.</summary>
    internal UndoAppExternalPlaces() : this(new UndoAppSettingsPlaces(), new UndoScheduledDeployPlaces()) { }

    internal UndoAppExternalPlaces(IUndoExternalPlaces preferences, IUndoExternalPlaces scheduledDeploys)
    {
        _preferences = preferences;
        _scheduledDeploys = scheduledDeploys;
    }

    private IUndoExternalPlaces? For(string target)
    {
        if (target.StartsWith("preference:", StringComparison.Ordinal)) return _preferences;
        if (target.StartsWith(UndoScheduledDeployPlaces.Family, StringComparison.Ordinal)) return _scheduledDeploys;
        return null;
    }

    public UndoExternalReading Read(string target) => For(target) is { } place ? place.Read(target) : UndoExternalReading.Unknown;

    public bool Write(string target, UndoJson? value) => For(target) is { } place && place.Write(target, value);
}
