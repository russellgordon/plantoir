using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;

namespace Plantoir.UiTests;

/// <summary>
/// What the end-to-end tests (bundle 11) share: the contract's sentences read
/// rather than retyped, courses written as a teacher would have them, the
/// served preview and the published folder READ BACK rather than trusted from
/// a label, and the system folder picker driven like any other window.
/// </summary>
internal static class EndToEnd
{
    // ---- The contract, deserialised (ruling U3) ---------------------------

    public static JsonNode Contract(string file = "shared-rules.json") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", file)))!;

    /// <summary>A sentence from the contract with its {placeholders} filled.</summary>
    public static string Say(JsonNode template, params (string Key, string Value)[] fills)
    {
        string text = template.ToString();
        foreach (var (key, value) in fills) text = text.Replace("{" + key + "}", value);
        return text;
    }

    public static JsonNode CopyPageWording => Contract()["copyingAPageBetweenCourses"]!["wording"]!;
    public static JsonNode ReferenceWording => Contract()["referenceCourses"]!["wording"]!;
    public static JsonNode ImportWording => Contract()["referenceCourses"]!["importing"]!["wording"]!;

    // ---- Courses, written as a teacher would have them --------------------

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>A one-section course with the shared folders named, each made on disk.</summary>
    public static string WriteCourse(string coursesDir, string code, string name, string[] sharedFolders,
                                     Action<JsonObject>? more = null, string? frontPage = null)
    {
        string dir = Path.Combine(coursesDir, code);
        Directory.CreateDirectory(Path.Combine(dir, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(dir, "Media"));
        foreach (string folder in sharedFolders) Directory.CreateDirectory(Path.Combine(dir, folder));
        var config = new JsonObject
        {
            ["course_code"] = code,
            ["course_name"] = name,
            ["num_sections"] = 1,
            ["section_numbers"] = new JsonArray(1),
            ["shared_folders"] = new JsonArray(sharedFolders.Select(f => (JsonNode?)JsonValue.Create(f)).ToArray()),
            ["per_section_folders"] = new JsonArray("All Classes"),
            ["shared_files"] = new JsonArray(),
            ["per_section_files"] = new JsonArray(),
        };
        more?.Invoke(config);
        File.WriteAllText(Path.Combine(dir, "course_config.json"),
            config.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), Utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"),
            frontPage ?? $"---\ntitle: {code}\n---\n# {name}\n", Utf8);
        return dir;
    }

    /// <summary>Publish this course to a folder on this PC (the folder must exist, as one a teacher chose would).</summary>
    public static Action<JsonObject> PublishesTo(string folder) => config =>
    {
        config["deploy_target"] = "local_folder";
        config["deploy_folder_path"] = folder;
    };

    public static void WritePage(string path, string frontmatter, string body)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"---\n{frontmatter.TrimEnd()}\n---\n{body}\n", Utf8);
    }

    /// <summary>A word no page would contain by accident: what a test greps a built site for.</summary>
    public static string Marker(string what) => $"UIE2E{what}{Guid.NewGuid().ToString("N")[..8]}";

    // ---- Reading a site back ----------------------------------------------

    /// <summary>Every file under a folder whose text contains <paramref name="marker"/>.</summary>
    public static List<string> FilesContaining(string folder, string marker)
    {
        var found = new List<string>();
        if (!Directory.Exists(folder)) return found;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is not (".html" or ".json" or ".xml" or ".txt" or ".js" or ".md")) continue;
            try { if (File.ReadAllText(file).Contains(marker, StringComparison.Ordinal)) found.Add(file); } catch { }
        }
        return found;
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

    /// <summary>The preview ports a launcher can pick (app-rules.json → previewPorts: from 8081, ten apart, forty blocks).</summary>
    public static IEnumerable<int> PreviewPorts => Enumerable.Range(0, 40).Select(k => 8081 + 10 * k);

    public static HashSet<int> Listening() =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port).ToHashSet();

    /// <summary>The address of a preview whose front page carries <paramref name="marker"/>, or null.</summary>
    public static string? ServedFrontPage(string marker)
    {
        var listening = Listening();
        foreach (int port in PreviewPorts.Where(listening.Contains))
        {
            foreach (string host in new[] { "127.0.0.1", "localhost" })
            {
                string url = $"http://{host}:{port}/";
                try
                {
                    string body = Http.GetStringAsync(url).GetAwaiter().GetResult();
                    if (body.Contains(marker, StringComparison.Ordinal)) return url;
                }
                catch { }
            }
        }
        return null;
    }

    /// <summary>
    /// Press Preview and wait until the front page carrying <paramref name="marker"/>
    /// is SERVED, not only begun (#1022): the button reads Stop Preview before the
    /// launcher has been read, and a launcher taken away by then ends that preview.
    /// A preview that ends without serving fails this at once: the button no longer
    /// reads Stop Preview, on two looks in a row, and nothing is left to wait for.
    /// </summary>
    public static void PreviewUntilItServes(DrivenApp app, string marker)
    {
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        // The words are made only for a failure: asking for them opens the section's details.
        if (!app.WaitAnsweringDialogs(() => app.Find("previewButton", "the Preview button").Name == "Stop Preview", DrivenApp.LongEnough))
            throw new Xunit.Sdk.XunitException("the first preview never started, or ended at once." + WhatThePreviewLastSaid(app));

        var waited = System.Diagnostics.Stopwatch.StartNew();
        bool isServed = false;
        int looksThatSayEnded = 0;
        app.WaitAnsweringDialogs(() =>
        {
            isServed = ServedFrontPage(marker) is not null;
            if (isServed) return true;
            string reads = app.FindOrNull("previewButton", TimeSpan.FromMilliseconds(300))?.Name ?? "";
            looksThatSayEnded = (reads is "" or "Stop Preview") ? 0 : looksThatSayEnded + 1;   // no answer says nothing
            return looksThatSayEnded >= 2;
        }, TimeSpan.FromMinutes(15));
        if (isServed) return;
        throw new Xunit.Sdk.XunitException(
            (looksThatSayEnded >= 2 ? "the first preview ended without serving" : "the first preview is still up and never served")
            + $", {waited.Elapsed.TotalSeconds:0} s after it began." + WhatThePreviewLastSaid(app));
    }

    /// <summary>
    /// For a failure only: how the preview stands and what its own run last printed,
    /// the newest facts first and on one line, because a machine's report keeps only
    /// the first 300 characters. All of the console's end follows, for the whole log.
    /// </summary>
    public static string WhatThePreviewLastSaid(DrivenApp app)
    {
        string console = NewCourseWizardUiTests.ConsoleTail(app);
        // Its first two lines are an empty one and its heading, when it has lines of the console at all.
        string[] printed = console.Split('\n');
        int first = console.StartsWith('\n') ? 2 : 0;
        // Of a program that failed under Python, its own words come before Python's, and say why.
        int python = Array.FindIndex(printed, line => line.Contains("Traceback (most recent call last)", StringComparison.Ordinal));
        List<string> newest = NewestBefore(printed.Length, python > first ? 1 : 2);
        if (python > first) newest.AddRange(NewestBefore(python, 2));
        return $" Button \"{Reads("previewButton")}\", section \"{Reads("taskPhaseLabel")}\"."
               + $" Its run last printed: {string.Join(" / before it: ", newest)}."
               + MenuBar.TrailNewestFirst(app) + MenuBar.LogNewestFirst(app) + app.AnsweredSoFar + console;

        List<string> NewestBefore(int end, int count)
        {
            var found = new List<string>();
            for (int at = end - 1; at >= first && found.Count < count; at--)
                if (printed[at].Trim().Length > 0) found.Add(MenuBar.ItsEnd(app, printed[at]));
            return found;
        }

        string Reads(string automationId)
        {
            try { return app.FindOrNull(automationId, TimeSpan.FromSeconds(1))?.Name ?? "not there"; }
            catch (Exception error) { return "no answer: " + error.Message; }
        }
    }

    public static bool Answers(string url)
    {
        try { using var r = Http.GetAsync(url).GetAwaiter().GetResult(); return true; }
        catch { return false; }
    }

    // ---- The section's own progress view ----------------------------------

    /// <summary>
    /// Press Deploy and wait for its ENDING, answering ordinary dialogs on the
    /// way; fail with the app's own words and the console's tail when the
    /// ending is not "Done".
    /// </summary>
    public static void DeployAndWait(DrivenApp app, TimeSpan within)
    {
        var deploy = app.Find("deployButton", "the Deploy button");
        deploy.AsButton().Invoke();
        // TaskProgressView's own endings; while a leg runs (or sits between
        // its build and its deploy halves) the label is a step, never these.
        string[] endings = { "Done", "Stopped", "Cancelled", "Some destinations failed", "Something went wrong" };
        string phase = "";
        bool ended = app.WaitAnsweringDialogs(() =>
        {
            phase = app.FindOrNull("taskPhaseLabel", TimeSpan.FromMilliseconds(300))?.Name ?? "";
            return endings.Contains(phase);
        }, within);
        if (ended && phase == "Done") return;
        throw new Xunit.Sdk.XunitException(
            (ended ? $"the deploy ended, but not well: the section said \"{phase}\"."
                   : $"the deploy never finished within {within.TotalMinutes} minutes; it last said \"{phase}\".")
            + NewCourseWizardUiTests.Explanation(app) + app.AnsweredSoFar + NewCourseWizardUiTests.ConsoleTail(app));
    }

    // ---- The system folder picker -----------------------------------------

    /// <summary>
    /// Choose <paramref name="folder"/> in the Windows folder picker the app
    /// just opened. It is the common item dialog (class #32770): its folder
    /// box is control 1152 and "Select Folder" is control 1. A full path typed
    /// into the box and Select Folder chooses that folder; on a system where
    /// the first press only navigates INTO it, the second press chooses it.
    /// </summary>
    public static void ChooseInFolderPicker(DrivenApp app, string folder)
    {
        var picker = OpenFolderPicker(app);
        var box = Retry.WhileNull(
            () => picker.FindFirstDescendant(cf => cf.ByAutomationId("1152").And(cf.ByControlType(ControlType.Edit)))
                  ?? picker.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit).And(cf.ByName("Folder:"))),
            DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result
            ?? throw new Xunit.Sdk.XunitException("the folder picker has no folder box");
        box.Patterns.Value.Pattern.SetValue(folder);

        for (int press = 1; press <= 3; press++)
        {
            var select = picker.FindFirstDescendant(cf => cf.ByAutomationId("1").And(cf.ByControlType(ControlType.Button)));
            if (select is null) break;
            try { select.AsButton().Invoke(); } catch { }
            if (Retry.WhileFalse(() => FolderPickerIsGone(app), TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(250)).Result) return;
        }
        if (!FolderPickerIsGone(app)) throw new Xunit.Sdk.XunitException($"the folder picker would not take {folder}");
    }

    /// <summary>The folder picker's own window, once it is open.</summary>
    public static AutomationElement OpenFolderPicker(DrivenApp app) =>
        Retry.WhileNull(() => DrivenApp.Once("the folder picker", () => FolderPickerOrNull(app)), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result
        ?? throw new Xunit.Sdk.XunitException("the folder picker never opened");

    public static AutomationElement? FolderPickerOrNull(DrivenApp app) =>
        app.Window.FindFirstDescendant(cf => cf.ByClassName("#32770"))
        ?? app.Desktop.FindFirstChild(cf => cf.ByClassName("#32770").And(cf.ByProcessId(app.ProcessId)));

    /// <summary>
    /// Whether the folder picker has closed. While it opens or closes, UI Automation can refuse to
    /// answer at all, which says nothing: only an answer with no picker in it is "gone".
    /// </summary>
    public static bool FolderPickerIsGone(DrivenApp app)
    {
        try { return FolderPickerOrNull(app) is null; }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or TimeoutException) { return false; }
    }

    /// <summary>
    /// Open a top-level menu of the window's menu bar and press one of its items,
    /// once it is lit. Not for an item that is to be greyed: that one is pressed
    /// with <see cref="DrivenApp.PressMenuItem"/>, straight from <see cref="MenuBar.Open"/>.
    /// </summary>
    public static void PressMenuBarItem(DrivenApp app, string menu, string itemAutomationId)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            var top = MenuBar.Menu(app, menu);
            if (top.Patterns.ExpandCollapse.IsSupported) top.Patterns.ExpandCollapse.Pattern.Expand();
            else app.ClickMiddleOf(top);
            var item = Retry.WhileNull(
                () => DrivenApp.Once(itemAutomationId, () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(itemAutomationId))),
                TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;
            if (item is null) continue;
            // Just after something began (a preview, say) an item is still greyed;
            // the open menu lights it as soon as the window has judged it again.
            AutomationElement toPress = item;
            string last = "";
            var waited = System.Diagnostics.Stopwatch.StartNew();
            bool isLit = Retry.WhileFalse(() =>
            {
                try
                {
                    if (toPress.IsEnabled) return true;
                    last = "stayed greyed";
                }
                catch (Exception error) { last = "gave no answer: " + error.Message; }
                // Greyed, or gone with its menu: which of the two is what a failure says.
                try
                {
                    if (app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(itemAutomationId)) is { } again) toPress = again;
                    else last = "was never lit: its menu had closed";
                }
                catch (Exception error) { last += " (the last look for it failed: " + error.Message + ")"; }
                return false;
            }, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result;
            if (!isLit) throw new Xunit.Sdk.XunitException($"{menu} > {itemAutomationId} {last}, {waited.Elapsed.TotalSeconds:0} s after the menu opened");
            if (waited.Elapsed > TimeSpan.FromSeconds(2))
                Console.WriteLine($"SLOW TO LIGHT: {menu} > {itemAutomationId} was lit {waited.Elapsed.TotalSeconds:0.0} s after the menu opened");
            DrivenApp.PressMenuItem(toPress);
            return;
        }
        throw new Xunit.Sdk.XunitException($"the {menu} menu never offered {itemAutomationId}");
    }

    /// <summary>
    /// Edit ▸ Undo or Redo, pressed once it is lit and names <paramref name="title"/>
    /// (" (CODE)" may follow). A step's files are in place before the step is finished
    /// and the menu judged again, so what is on disk does not say the item can be
    /// pressed. One that never is says what both items read and what has the keyboard:
    /// a text box that has it gives the items its own undo.
    /// </summary>
    public static void PressEditItemOnceLit(DrivenApp app, string itemAutomationId, string title) =>
        DrivenApp.PressMenuItem(EditItemOnceLit(app, itemAutomationId, title));

    /// <summary>What has the keyboard, for a failure's words: a look that gets no answer says so, and never takes away the rest of them.</summary>
    internal static string WhatHasTheKeyboard(DrivenApp app)
    {
        try
        {
            AutomationElement? focused = app.Desktop.Automation.FocusedElement();
            return $"\"{focused?.Properties.AutomationId.ValueOrDefault}\" ({focused?.Properties.ClassName.ValueOrDefault})";
        }
        catch (Exception error) { return $"something that did not answer ({error.GetType().Name})"; }
    }

    /// <summary>
    /// The item <see cref="PressEditItemOnceLit"/> presses, in the open menu. Lit, it says the
    /// step it names has been judged: every file of it has been read, and let go.
    /// </summary>
    public static AutomationElement EditItemOnceLit(DrivenApp app, string itemAutomationId, string title)
    {
        string last = "the Edit menu was never read";
        AutomationElement? lit = Retry.WhileNull(() => DrivenApp.Once(itemAutomationId, () =>
        {
            CopyAPageEscapeUiTests.Front(app);
            var items = MenuBar.Open(app, "Edit", itemAutomationId);
            AutomationElement item = items[itemAutomationId];
            if (item.IsEnabled && item.Name.StartsWith(title, StringComparison.Ordinal)) return item;
            last = string.Join(", ", new[] { "editUndo", "editRedo" }.Where(items.ContainsKey)
                .Select(id => $"\"{items[id].Name}\" {(items[id].IsEnabled ? "lit" : "greyed")}"));
            last += $"; the trail ends \"{MenuBar.Trail(app).TrimEnd().Split('\n')[^1].Trim()}\"";
            MenuBar.Close(app);
            last += "; the keyboard is in " + WhatHasTheKeyboard(app);
            return null;
        }), TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(500)).Result;
        Assert.True(lit is not null, $"Edit > {title} was never lit: {last}");
        return lit!;
    }

    /// <summary>
    /// Back Up Now from the course's row, and OK on the alert that says it is
    /// backed up: while that alert is up it covers the sidebar's rows.
    /// </summary>
    public static void BackUpNow(DrivenApp app, string courseFolder)
    {
        app.PressRowMenuItem("sidebar-" + courseFolder, "Back Up Now");
        string title = Plantoir.Core.Models.AlertTitles.BackedUp(courseFolder);
        bool IsUp() => app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Append(dialog.Name).Contains(title);
        Assert.True(Retry.WhileFalse(IsUp, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(300)).Result, $"\"{title}\" never came");
        app.Find("CloseButton", "OK").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => !IsUp(), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result, $"\"{title}\" did not close");
    }

    /// <summary>
    /// The automation id of the row of <paramref name="courseFolder"/>'s own backup, its
    /// zip named <c>FOLDER_backup_…</c>, with Backups open. Looked for in the whole
    /// window: the rows of the sidebar are one flat list to UI Automation, never one
    /// inside another.
    /// </summary>
    public static string BackupRow(DrivenApp app, string courseFolder)
    {
        AutomationElement group = app.Find("backupsGroup", "the Backups group");
        List<string> seen = new();
        string? row = Retry.WhileNull(() => DrivenApp.Once("a backup's row", () =>
        {
            if (group.Patterns.ExpandCollapse.PatternOrDefault is { } fold && fold.ExpandCollapseState.ValueOrDefault != ExpandCollapseState.Expanded)
                fold.Expand();
            seen = app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem))
                .Select(one => one.Properties.AutomationId.ValueOrDefault ?? "").ToList();
            return seen.FirstOrDefault(id => id.StartsWith($"backup-{courseFolder}_backup_", StringComparison.Ordinal)
                                             && id.EndsWith(".zip", StringComparison.Ordinal));
        }), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(500)).Result;
        return row ?? throw new Xunit.Sdk.XunitException($"no backup of {courseFolder} is listed; the sidebar's rows are {string.Join(", ", seen)}");
    }

    /// <summary>
    /// Press Copy a Page's own Cancel/Done — by its documented id
    /// <c>copyPageClose</c> and nothing else — and wait for the dialog to go.
    /// FAILS when no dialog is up or its button lacks the id (bundle 11, W1:
    /// the "whichever id" fallback hid an app race).
    /// </summary>
    public static void CloseCopyAPage(DrivenApp app)
    {
        var dialog = Retry.WhileNull(() => app.OpenDialog(), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
                     ?? throw new Xunit.Sdk.XunitException("there was no Copy a Page dialog to close");
        var close = Retry.WhileNull(() => dialog.FindFirstDescendant(cf => cf.ByAutomationId(CopyAPageDialogIds.Close)),
                                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
                    ?? throw new Xunit.Sdk.XunitException($"the dialog \"{dialog.Name}\" has no button with the id {CopyAPageDialogIds.Close}");
        close.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    "Copy a Page would not close");
    }

    /// <summary>Whether writing to a file is refused — the reference lock, measured on disk.</summary>
    public static bool WritingIsRefused(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return false;
        }
        catch (UnauthorizedAccessException) { return true; }
    }
}
