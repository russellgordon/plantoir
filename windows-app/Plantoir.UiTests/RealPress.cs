using System.Drawing;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;

namespace Plantoir.UiTests;

/// <summary>What a press asks of the control it is about to be made on, so that the rule can be tested with no window.</summary>
internal interface IPressTarget
{
    string Name { get; }
    bool IsEnabled { get; }
    /// <summary>Whether it had to be paged to, which has a limit of its own and is not counted in the patience.</summary>
    bool ComeIntoView();
    void ComeToTheFront();
    Rectangle Box { get; }
    bool IsOffscreen { get; }
    /// <summary>The window's box, for anything inside it; null for an item of an open menu, which may sit outside it.</summary>
    Rectangle? Within { get; }
    void PointAt(Point at);
    /// <summary>Null when the pointer there is on this control; otherwise what it is on, in words.</summary>
    string? InTheWayAt(Point at);
    /// <summary>The title of a dialog that is up, asked only when a press is given up: it means a search of the whole window.</summary>
    string? DialogUp { get; }
}

/// <summary>
/// The rule of every press in this suite (#1139): it is made with the mouse,
/// at a point where a pointer would really hit that control, or the test fails
/// and names what is in the way. <c>Invoke</c> presses a covered button as
/// readily as a free one, so a test that uses it passes where a teacher is stuck.
/// </summary>
internal static class RealPress
{
    /// <summary>How long a control may be greyed, moving or covered (a dialog going away) before the press is given up.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The point to press, once a press there would land; or a
    /// <see cref="ClickWouldMissException"/> with what the LAST look saw. Only
    /// the control itself being gone ends it sooner. The press itself is the
    /// caller's, so it is never made twice.
    /// </summary>
    internal static Point WhenItWouldLand(IPressTarget control, TimeSpan patience)
    {
        var until = DateTime.UtcNow + patience;
        Point? lastTime = null;
        int wentAway = 0;
        while (true)
        {
            string why;
            bool saysNothing = false;
            try
            {
                Point at = Look(control, ref until);
                // Two looks alike, one after the other: a menu still opening, or a slide just starting, gives
                // the same box twice within one look, and a press made then is lost.
                if (lastTime is null || lastTime == at)
                {
                    if (lastTime is not null) return at;
                    lastTime = at;
                    Thread.Sleep(100);
                    continue;
                }
                why = $"{control.Name} is still moving (its middle was at {lastTime} and is now at {at}), so a click might land beside it.";
                lastTime = at;
            }
            catch (ClickWouldMissException miss) { why = miss.Message; lastTime = null; }
            catch (Exception error) when (IsGone(error))
            {
                // Anything the look touched may be what went: a dialog, menu or tooltip closing over
                // the control is just what the patience is for, so the control itself is asked.
                if (IsGone(control))
                    throw new ClickWouldMissException($"{control.Name} is gone: the window drew it again, or took it away, after the test found it.");
                why = $"What was over {control.Name} went away while it was looked at, so nothing yet says a click would reach {control.Name}.";
                // Such a look answers neither yes nor no, and on a slow machine it may have used up the
                // time by itself: once the time is up, it is the last word only when five have said no more.
                saysNothing = DateTime.UtcNow >= until && ++wentAway < 5;
                lastTime = null;
            }
            catch (Exception error) when (IsNoAnswer(error))
            {
                why = $"UI Automation did not answer about {control.Name} ({error.Message}), so nothing says a click would reach it.";
                lastTime = null;
            }
            if (!saysNothing && DateTime.UtcNow >= until)
            {
                string dialog = control.DialogUp is { Length: > 0 } title && !why.Contains(title, StringComparison.Ordinal)
                    ? $" The dialog \"{title}\" is up." : "";
                throw new ClickWouldMissException($"{why} So it was for {patience.TotalSeconds:0.#} s.{dialog}");
            }
            Thread.Sleep(100);
        }
    }

    /// <summary>One look, in the order that matters: each step makes the next one's answer true.</summary>
    private static Point Look(IPressTarget control, ref DateTime until)
    {
        if (!control.IsEnabled)
            throw new ClickWouldMissException($"{control.Name} is greyed, so a click on it does nothing.");
        var asked = DateTime.UtcNow;
        if (control.ComeIntoView()) until += DateTime.UtcNow - asked;
        control.ComeToTheFront();
        Rectangle box = control.Box;
        Point at = DrivenApp.MiddleWithin(box, control.IsOffscreen, control.Within, control.Name);
        // The pointer goes there first, as a hand's does: a tooltip left by the last press goes away with it.
        control.PointAt(at);
        if (control.InTheWayAt(at) is { } inTheWay)
            throw new ClickWouldMissException($"{control.Name} is covered by {inTheWay} at ({at.X},{at.Y}), so a click there would not reach it.");
        Rectangle now = control.Box;
        if (now != box)
            throw new ClickWouldMissException($"{control.Name} is still moving (from {box} to {now}), so a click might land beside it.");
        return at;
    }

    /// <summary>
    /// After a menu's item was pressed: a menu closes when an item in it is chosen, so one that still
    /// shows the item under the pointer did not take the press, and says so here rather than in whatever
    /// the test waits for next. It also keeps the next menu from being opened while this one is closing.
    /// </summary>
    internal static void WaitForItsMenuToClose(IPressTarget item, Point at, TimeSpan patience)
    {
        var until = DateTime.UtcNow + patience;
        while (true)
        {
            bool isClosed, wasAnswered = true;
            try { isClosed = item.InTheWayAt(at) is not null; }
            catch (Exception error) when (IsGone(error)) { isClosed = true; }
            // Plantoir may be busy with what the item does: nothing is known yet, and at the end nothing is claimed.
            catch (Exception error) when (IsNoAnswer(error)) { isClosed = wasAnswered = false; }
            if (isClosed) return;
            if (DateTime.UtcNow >= until && !wasAnswered) return;
            if (DateTime.UtcNow >= until)
                throw new InvalidOperationException(
                    $"{item.Name} was pressed at ({at.X},{at.Y}) and {patience.TotalSeconds:0.#} s later its menu is still open: the menu did not take the press.");
            Thread.Sleep(50);
        }
    }

    private static bool IsGone(IPressTarget control)
    {
        try { _ = control.Box; return false; }
        catch (Exception error) when (IsGone(error)) { return true; }
        catch (Exception error) when (IsNoAnswer(error)) { return false; }
    }

    internal static bool IsGone(Exception error) =>
        error is ElementNotAvailableException || error is COMException { HResult: unchecked((int)0x80040201) };

    internal static bool IsNoAnswer(Exception error) =>
        error is COMException or TimeoutException or System.ComponentModel.Win32Exception or FlaUIException;

    /// <summary>
    /// Whether a press that hits <paramref name="hit"/> presses
    /// <paramref name="control"/>: it is the control; or something inside it;
    /// or the row, button or tab whose label the control is.
    /// <paramref name="childrenThere"/>: an element's children under the
    /// pointer. Asked last, for a web page, whose parents need not lead up to
    /// the view that shows it.
    ///
    /// <para>For something in a web page the pointer often finds only the view
    /// that shows the page (measured 2026-12-24): the page is another program's
    /// tree. So the web view the control is IN, or a whole page
    /// (<paramref name="isWholePage"/>) between the two, does not cover it.
    /// Which it is, is asked of what was HIT: the view may stand twice above
    /// the control, and only one of the two is what the pointer finds.
    /// Another web view does, and so does anything else in the page that
    /// is found there and is not the control.</para>
    /// </summary>
    internal static bool WouldLand<T>(T control, T hit, Func<T, T?> parent, Func<T, IEnumerable<T>> childrenThere,
                                      Func<T, T, bool> same, Func<T, bool> isPressedWhole,
                                      Func<T, bool> isWebView, Func<T, bool> isWholePage) where T : class
    {
        if (IsOrIsInside(hit, control, parent, same)) return true;
        // The nearest thing that is pressed as a whole, the control itself first: a button that is
        // covered is NOT reached by hitting the row it stands in.
        var pressed = AndAbove(control, parent).FirstOrDefault(isPressedWhole);
        if (pressed is not null && same(pressed, hit)) return true;

        var above = AndAbove(hit, parent);
        bool isThePageItself = isWebView(hit) || (isWholePage(hit) && above.Skip(1).Any(isWebView));
        if (isThePageItself && IsOrIsInside(control, hit, parent, same)) return true;

        var toLookAt = new Queue<T>(childrenThere(control));
        for (int looked = 0; looked < 400 && toLookAt.TryDequeue(out var below); looked++)
        {
            if (above.Any(one => same(one, below))) return true;
            foreach (var child in childrenThere(below)) toLookAt.Enqueue(child);
        }
        return false;
    }

    internal static bool IsOrIsInside<T>(T one, T outer, Func<T, T?> parent, Func<T, T, bool> same) where T : class =>
        AndAbove(one, parent).Any(above => same(above, outer));

    /// <summary>An element and everything it is inside, nearest first.</summary>
    internal static List<T> AndAbove<T>(T one, Func<T, T?> parent) where T : class
    {
        var chain = new List<T>();
        for (T? at = one; at is not null && chain.Count < 100; at = parent(at)) chain.Add(at);
        return chain;
    }
}

/// <summary>A real control, asked through UI Automation.</summary>
internal sealed class ControlOnScreen : IPressTarget
{
    private readonly AutomationElement _element;
    private readonly Action _toTheFront;
    private readonly Func<Rectangle?> _within;
    private readonly Func<string?> _dialogUp;
    private bool _hasBeenPagedTo;

    /// <param name="toTheFront">Brings its window forward; does nothing for an open menu's item, which that could close.</param>
    /// <param name="dialogUp">The title of a dialog that is up, for a message: its shade has no name of its own.</param>
    public ControlOnScreen(AutomationElement element, Action toTheFront, Func<Rectangle?> within, Func<string?> dialogUp)
    {
        _element = element;
        _toTheFront = toTheFront;
        _within = within;
        _dialogUp = dialogUp;
        Name = NameOf(element);
    }

    public string Name { get; }

    public bool IsEnabled
    {
        get { try { return _element.Properties.IsEnabled.Value; } catch (PropertyNotSupportedException) { return true; } }
    }

    public Rectangle Box
    {
        get { try { return _element.Properties.BoundingRectangle.Value; } catch (PropertyNotSupportedException) { return Rectangle.Empty; } }
    }

    public bool IsOffscreen => _element.Properties.IsOffscreen.ValueOrDefault;
    public Rectangle? Within => _within();
    public void ComeToTheFront() => _toTheFront();

    public string? DialogUp
    {
        get { try { return _dialogUp(); } catch (Exception error) when (RealPress.IsNoAnswer(error)) { return null; } }
    }

    /// <summary>
    /// Always by a movement, as a hand's: a menu that opens under a pointer already there is not told
    /// that the pointer is on its item, which happens when the same item is pressed twice running.
    /// </summary>
    public void PointAt(Point at)
    {
        FlaUI.Core.Input.Mouse.Position = new Point(at.X - 1, at.Y);
        FlaUI.Core.Input.Mouse.Position = at;
    }

    /// <summary>
    /// Scrolled to only when it cannot be seen, by its own ScrollItem or, for a
    /// plain button in a form, which has none, by the nearest thing round it that
    /// scrolls: that one once only, for half a minute at the most. What scrolls
    /// is looked for no further out than the menu, list or dialog it is in:
    /// moving the form behind an open list closes the list.
    /// </summary>
    public bool ComeIntoView()
    {
        AutomationElement? view = RealPress.AndAbove(_element, Above).Skip(1).TakeWhile(outer => !IsAPopupOrAList(outer)).FirstOrDefault(
            outer => outer.Patterns.Scroll.PatternOrDefault?.VerticallyScrollable.ValueOrDefault == true);
        if (IsSeen(view)) return false;
        if (_element.Patterns.ScrollItem.PatternOrDefault is { } item)
        {
            item.ScrollIntoView();
            // A page scrolls in another program, which tells its new places later. The pointer finds only the
            // web view there, so an old place would go unnoticed: looked at again until the new one is told.
            if (WebViewRound(_element) is not null && !IsSeen(view))
                throw new ClickWouldMissException($"{Name} was scrolled to in its page and is not in sight yet, so a click might land beside it.");
        }
        else if (view is not null && !_hasBeenPagedTo)
        {
            _hasBeenPagedTo = true;
            DrivenApp.ScrollUntilSeen(view, () => _element, TimeSpan.FromSeconds(30));
            return true;
        }
        return false;
    }

    private bool IsSeen(AutomationElement? view)
    {
        Rectangle box = Box;
        return !IsOffscreen && box.Width > 0 && box.Height > 0
               && (view is null || view.BoundingRectangle.Contains(new Point(box.Left + box.Width / 2, box.Top + box.Height / 2)));
    }

    public string? InTheWayAt(Point at)
    {
        AutomationElement? hit = _element.Automation.FromPoint(at);
        if (hit is null) return "something UI Automation cannot name";
        if (RealPress.WouldLand(_element, hit, Above, one => ChildrenAt(one, at), Same, IsPressedWhole, IsAWebView, IsAWholePage)) return null;
        return WhatIsThere(hit, at);
    }

    private string WhatIsThere(AutomationElement hit, Point at)
    {
        var chain = RealPress.AndAbove(hit, Above);
        string said;
        if (RealPress.IsOrIsInside(_element, hit, Above, Same))
            said = $"something with no name of its own (the pointer finds only {Describe(hit)}, which is behind both)";
        else
        {
            var named = chain.FirstOrDefault(HasAName) ?? hit;
            said = Same(named, hit) ? Describe(hit) : $"something in {Describe(named)}";
        }

        string? dialog = chain.FirstOrDefault(IsADialog)?.Name;
        if (!string.IsNullOrEmpty(dialog) && !said.Contains(dialog, StringComparison.Ordinal)) said += $", with the dialog \"{dialog}\" up,";

        int owner = hit.Properties.ProcessId.ValueOrDefault;
        // A page's elements are the browser's, so Plantoir's own dialog over one would be called another program's.
        int own = (WebViewRound(_element) ?? _element).Properties.ProcessId.ValueOrDefault;
        if (owner != 0 && owner != own && owner != _element.Properties.ProcessId.ValueOrDefault) said += $", which belongs to {ProgramName(owner)},";

        // The other reading of a miss: nothing is in the way, and the two do not count pixels alike (#1139, the 150% question).
        Rectangle box = hit.BoundingRectangle;
        if (!box.IsEmpty && !box.Contains(at)) said += $" (whose own box, {box}, does not hold that point: UI Automation and the pointer disagree about where things are)";
        return said;
    }

    internal static string ProgramName(int process)
    {
        try { using var program = System.Diagnostics.Process.GetProcessById(process); return program.ProcessName; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException) { return $"process {process}"; }
    }

    internal static AutomationElement? Above(AutomationElement element) => element.Parent;

    /// <summary>UI Automation's own comparison, which is of the two runtime ids.</summary>
    internal static bool Same(AutomationElement one, AutomationElement other) => one.Automation.Compare(one, other);

    private static IEnumerable<AutomationElement> ChildrenAt(AutomationElement element, Point at) =>
        element.FindAllChildren().Where(child => child.BoundingRectangle.Contains(at));

    private static bool IsPressedWhole(AutomationElement element) => element.Properties.ControlType.ValueOrDefault is
        ControlType.Button or ControlType.SplitButton or ControlType.CheckBox or ControlType.RadioButton or ControlType.Hyperlink
        or ControlType.ListItem or ControlType.TreeItem or ControlType.TabItem or ControlType.MenuItem or ControlType.DataItem;

    /// <summary>One of Plantoir's three: previewWebView, coverageWebView, planningWebView.</summary>
    private static bool IsAWebView(AutomationElement element) =>
        element.Properties.ControlType.ValueOrDefault == ControlType.Pane
        && element.Properties.AutomationId.ValueOrDefault?.EndsWith("WebView", StringComparison.Ordinal) == true;

    private static bool IsAWholePage(AutomationElement element) =>
        element.Properties.ControlType.ValueOrDefault is ControlType.Document or ControlType.Pane;

    private static AutomationElement? WebViewRound(AutomationElement element) =>
        RealPress.AndAbove(element, Above).Skip(1).FirstOrDefault(IsAWebView);

    private static bool IsAPopupOrAList(AutomationElement element) =>
        element.Properties.ClassName.ValueOrDefault == "Popup"
        || element.Properties.ControlType.ValueOrDefault is ControlType.Menu or ControlType.ComboBox;

    private static bool IsADialog(AutomationElement element) =>
        element.Properties.ControlType.ValueOrDefault == ControlType.Window
        && element.Properties.ClassName.ValueOrDefault == "Popup" && !string.IsNullOrEmpty(element.Properties.Name.ValueOrDefault);

    private static bool HasAName(AutomationElement element) =>
        !string.IsNullOrEmpty(element.Properties.Name.ValueOrDefault) || !string.IsNullOrEmpty(element.Properties.AutomationId.ValueOrDefault);

    /// <summary>An element as a failure names it: what it is, what it says, and its automation id.</summary>
    internal static string Describe(AutomationElement element)
    {
        string name = element.Properties.Name.ValueOrDefault ?? "", id = element.Properties.AutomationId.ValueOrDefault ?? "";
        return $"the {element.Properties.ControlType.ValueOrDefault} \"{name}\"" + (id.Length > 0 ? $" ({id})" : "");
    }

    /// <summary>Its automation id, or what it says.</summary>
    internal static string NameOf(AutomationElement element)
    {
        try
        {
            if (element.Properties.AutomationId.ValueOrDefault is { Length: > 0 } id) return id;
            return element.Properties.Name.ValueOrDefault is { Length: > 0 } name ? name : "an element";
        }
        catch (Exception error) when (RealPress.IsNoAnswer(error)) { return "an element"; }
    }
}
