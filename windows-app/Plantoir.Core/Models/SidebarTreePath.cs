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
    /// Whether every row of <paramref name="path"/> has its node in a TreeView, <paramref name="roots"/> being the
    /// outermost. A group's rows have none until the group has been drawn, and a row highlighted before it has one is
    /// never drawn as selected, though the TreeView says it is (#1165). False for an empty path.
    /// </summary>
    public static bool IsInTheTree<TRow, TNode>(IReadOnlyList<TRow> path, IEnumerable<TNode> roots,
                                                Func<TNode, object?> rowOf, Func<TNode, IEnumerable<TNode>> below)
        where TRow : class where TNode : class
    {
        IEnumerable<TNode> level = roots;
        foreach (TRow row in path)
        {
            TNode? found = null;
            foreach (TNode node in level)
            {
                if (ReferenceEquals(rowOf(node), row)) found = node;
            }
            if (found is null) return false;
            level = below(found);
        }
        return path.Count > 0;
    }
}
