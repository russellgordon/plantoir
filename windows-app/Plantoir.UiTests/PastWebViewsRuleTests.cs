namespace Plantoir.UiTests;

/// <summary>
/// <see cref="DrivenApp.FirstPastWebViews"/> on a tree of its own (#1203), whose
/// search ends with the first web view that holds a page, as UI Automation's does.
/// </summary>
public class PastWebViewsRuleTests
{
    // MARK: - Stored properties

    private sealed class Node(string id, params Node[] children)
    {
        public string Id { get; } = id;
        public Node[] Children { get; } = children;
        public Node? Parent { get; set; }
    }

    // MARK: - Functions

    private static Node Tree(string id, params Node[] children)
    {
        var node = new Node(id, children);
        foreach (Node child in children) child.Parent = node;
        return node;
    }

    /// <summary>Everything under a node in order, up to and with the first web view's page.</summary>
    private static bool Walk(Node node, List<Node> seen)
    {
        foreach (Node child in node.Children)
        {
            seen.Add(child);
            if (!Walk(child, seen) || (child.Id == "web" && child.Children.Length > 0)) return false;
        }
        return true;
    }

    private static Node? Search(Node root, string id)
    {
        var seen = new List<Node>();
        Walk(root, seen);
        return seen.FirstOrDefault(node => node.Id == id);
    }

    private static Node? Next(Node node)
    {
        if (node.Parent is not { } parent) return null;
        int after = Array.IndexOf(parent.Children, node) + 1;
        return after < parent.Children.Length ? parent.Children[after] : null;
    }

    private static string? Found(Node root, string id) =>
        DrivenApp.FirstPastWebViews(root, node => Search(node, id), node => Search(node, "web"), node => node.Id == id,
                                    Next, node => node.Parent, ReferenceEquals)?.Id;

    private static Node Window() =>
        Tree("window",
            Tree("site", Tree("list"), Tree("web", Tree("page")), Tree("bar", Tree("protect")), Tree("web", Tree("page")), Tree("path")),
            Tree("title"));

    [Theory]
    [InlineData("list")]
    [InlineData("page")]
    [InlineData("bar")]
    [InlineData("protect")]
    [InlineData("path")]
    [InlineData("title")]
    public void WhatIsAnywhereInTheWindowIsFound(string id) => Assert.Equal(id, Found(Window(), id));

    [Fact]
    public void WhatIsNotInTheWindowIsNotFound() => Assert.Null(Found(Window(), "gone"));

    [Fact]
    public void ASearchNeverLeavesTheElementItIsAskedIn()
    {
        Node site = Window().Children[0];
        Assert.Null(Found(site, "title"));
    }
}
