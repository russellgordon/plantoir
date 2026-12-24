namespace Plantoir.Core.Models;

/// <summary>
/// Where the controls of one row go when they may not all fit beside each
/// other (#801, #838): on one line while they do, and on as many lines as they
/// need when a narrow window or Windows' larger text leaves too little room,
/// so none is ever cut off, laid over another or beyond the window's edge.
/// The view is <c>WrapRow</c>; this is its arithmetic, in effective pixels.
/// </summary>
public static class WrappedRow
{
    /// <summary>The size a control asks for.</summary>
    public readonly record struct Extent(double Width, double Height);

    /// <summary>Where a control goes, from the row's top left corner.</summary>
    public readonly record struct Place(double X, double Y, double Width, double Height);

    /// <param name="Places">One for each control: the leading ones in their order, then the trailing ones.</param>
    /// <param name="Width">The widest line, never wider than the row was given.</param>
    /// <param name="Height">All the lines and the spaces between them.</param>
    public sealed record Laid(IReadOnlyList<Place> Places, double Width, double Height);

    /// <summary>
    /// All on one line, the trailing controls at its right end, when they fit.
    /// Otherwise the leading ones from the left on as many lines as they need,
    /// and the trailing ones on lines of their own under them, at the right.
    /// </summary>
    /// <param name="leading">What the row says or asks, such as its tick boxes.</param>
    /// <param name="trailing">The buttons at its right end.</param>
    /// <param name="available">How wide the row may be; infinite when nothing limits it.</param>
    /// <param name="between">The space between two controls of a line.</param>
    /// <param name="betweenLines">The space between two lines.</param>
    /// <param name="isCentred">Each line in the middle, as the empty tab's buttons are.</param>
    public static Laid Lay(IReadOnlyList<Extent> leading, IReadOnlyList<Extent> trailing, double available,
                           double between, double betweenLines, bool isCentred = false)
    {
        // A control wider than the row is given the row; its words wrap inside it.
        List<Extent> first = Limited(leading, available), last = Limited(trailing, available);
        List<Extent> all = first.Concat(last).ToList();
        if (all.Count == 0) return new Laid(Array.Empty<Place>(), 0, 0);

        double inOneLine = WidthOf(all, between);
        bool fits = inOneLine <= available + Rounding;
        double right = double.IsInfinity(available) ? inOneLine : available;

        var places = new List<Place>();
        double widest = 0, y = 0;

        void PutALine(List<Extent> line, bool atTheRight, double height)
        {
            double width = WidthOf(line, between);
            double x = isCentred ? Math.Max(0, (right - width) / 2) : atTheRight ? Math.Max(0, right - width) : 0;
            foreach (Extent control in line)
            {
                places.Add(new Place(x, y + (height - control.Height) / 2, control.Width, control.Height));
                x += control.Width + between;
            }
        }

        if (fits && !isCentred)
        {
            double height = Tallest(all);
            PutALine(first, atTheRight: false, height);
            PutALine(last, atTheRight: true, height);
            return new Laid(places, Math.Min(inOneLine, right), height);
        }

        void PutTheLinesOf(List<Extent> controls, bool atTheRight)
        {
            foreach (List<Extent> line in Lines(controls, available, between))
            {
                double height = Tallest(line);
                PutALine(line, atTheRight, height);
                widest = Math.Max(widest, WidthOf(line, between));
                y += height + betweenLines;
            }
        }

        if (isCentred) PutTheLinesOf(all, atTheRight: false);
        else
        {
            PutTheLinesOf(first, atTheRight: false);
            PutTheLinesOf(last, atTheRight: true);
        }
        return new Laid(places, Math.Min(widest, right), y - betweenLines);
    }

    /// <summary>What the layout's rounding to whole pixels may take from a row: a line that much too wide still fits.</summary>
    private const double Rounding = 0.5;

    private static List<Extent> Limited(IReadOnlyList<Extent> controls, double available) =>
        controls.Select(control => control with { Width = Math.Min(control.Width, available) }).ToList();

    private static double WidthOf(IReadOnlyCollection<Extent> line, double between) =>
        line.Count == 0 ? 0 : line.Sum(control => control.Width) + between * (line.Count - 1);

    private static double Tallest(List<Extent> line) => line.Max(control => control.Height);

    private static IEnumerable<List<Extent>> Lines(IReadOnlyList<Extent> controls, double available, double between)
    {
        var line = new List<Extent>();
        foreach (Extent control in controls)
        {
            if (line.Count > 0 && WidthOf(line, between) + between + control.Width > available + Rounding)
            {
                yield return line;
                line = new List<Extent>();
            }
            line.Add(control);
        }
        if (line.Count > 0) yield return line;
    }
}
