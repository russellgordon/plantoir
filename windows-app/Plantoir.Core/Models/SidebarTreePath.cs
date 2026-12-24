namespace Plantoir.Core.Models;

/// <summary>Where a row sits in the sidebar's tree: the groups to unfold so it can be seen (#1002, Round 42 number 24).</summary>
public static class SidebarTreePath
{
    /// <summary>The rows above the first one that <paramref name="isIt"/>, outermost first, then the row itself; empty when it is not there.</summary>
    public static IReadOnlyList<TRow> To<TRow>(IEnumerable<TRow> roots, Func<TRow, IEnumerable<TRow>> children, Func<TRow, bool> isIt)
    {
        foreach (TRow row in roots)
        {
            if (isIt(row)) return [row];
            IReadOnlyList<TRow> below = To(children(row), children, isIt);
            if (below.Count > 0) return [row, .. below];
        }
        return [];
    }

    /// <summary>
    /// The first row that <paramref name="isIt"/>, only while it is IN the list
    /// (ruling 213.10, #1164): every row above it <paramref name="isOpen"/>.
    /// Null under a folded heading, and when the filter left it out of the
    /// tree. A row scrolled out of view is in the list.
    /// </summary>
    public static TRow? InTheList<TRow>(IEnumerable<TRow> roots, Func<TRow, IEnumerable<TRow>> children, Func<TRow, bool> isIt, Func<TRow, bool> isOpen)
        where TRow : class
    {
        IReadOnlyList<TRow> path = To(roots, children, isIt);
        return path.Count > 0 && path.Take(path.Count - 1).All(isOpen) ? path[^1] : null;
    }
}
