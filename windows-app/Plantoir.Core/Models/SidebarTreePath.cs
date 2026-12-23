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
}
