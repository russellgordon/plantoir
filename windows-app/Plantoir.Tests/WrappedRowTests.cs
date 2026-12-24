using Plantoir.Core.Models;
using Xunit;
using Extent = Plantoir.Core.Models.WrappedRow.Extent;
using Place = Plantoir.Core.Models.WrappedRow.Place;

namespace Plantoir.Tests;

/// <summary>
/// A row of controls that goes on to more lines (#801, #838): whatever the
/// width, nothing is beyond the row's edge and nothing is laid over anything
/// else. The sizes are the share bar's and the empty tab's, about as wide as
/// their words are at 100% and at 225% text; the real ones are
/// <c>PlanningTabUiTests</c>'.
/// </summary>
public class WrappedRowTests
{
    private const double Between = 8, BetweenLines = 8;

    private static readonly Extent[] Ticks = { new(290, 32), new(170, 32) }, LargeTicks = { new(560, 58), new(330, 58) };
    private static readonly Extent[] Actions = { new(100, 32), new(150, 32), new(155, 32), new(105, 32) };
    private static readonly Extent[] LargeActions = { new(190, 58), new(290, 58), new(300, 58), new(200, 58) };
    private static readonly Extent[] None = Array.Empty<Extent>();

    private static WrappedRow.Laid Lay(Extent[] leading, Extent[] trailing, double available, bool isCentred = false) =>
        WrappedRow.Lay(leading, trailing, available, Between, BetweenLines, isCentred);

    private static bool Overlap(Place one, Place other) =>
        one.X < other.X + other.Width - 0.01 && other.X < one.X + one.Width - 0.01
        && one.Y < other.Y + other.Height - 0.01 && other.Y < one.Y + one.Height - 0.01;

    /// <summary>Every width from narrower than any one control to wider than all of them.</summary>
    [Fact]
    public void NothingIsCutOffOrLaidOverAnythingAtAnyWidth()
    {
        var rows = new (Extent[] Leading, Extent[] Trailing, bool IsCentred)[]
        {
            (Ticks, new[] { new Extent(130, 32) }, false), (LargeTicks, new[] { new Extent(250, 58) }, false),
            (None, Actions, false), (None, LargeActions, false), (new[] { Ticks[1] }, Actions, false),
            (LargeActions, None, true), (Actions, None, true),
        };
        foreach (var (leading, trailing, isCentred) in rows)
            for (double available = 90; available <= 1600; available += 7.5)
            {
                WrappedRow.Laid laid = Lay(leading, trailing, available, isCentred);
                Assert.Equal(leading.Length + trailing.Length, laid.Places.Count);
                Assert.True(laid.Width <= available, $"the row is {laid.Width} wide in {available}");
                for (int one = 0; one < laid.Places.Count; one++)
                {
                    Place place = laid.Places[one];
                    Assert.True(place.X >= 0 && place.X + place.Width <= available + 0.51, $"{place} runs out of {available}");
                    Assert.True(place.Y >= 0 && place.Y + place.Height <= laid.Height + 0.01, $"{place} runs out of the row's height, {laid.Height}");
                    for (int other = one + 1; other < laid.Places.Count; other++)
                        Assert.False(Overlap(place, laid.Places[other]), $"at {available}, {place} is laid over {laid.Places[other]}");
                }
            }
    }

    [Fact]
    public void WhatFitsStaysOnOneLineWithTheActionsAtTheRight()
    {
        WrappedRow.Laid laid = Lay(Ticks, new[] { new Extent(130, 32) }, 646);
        Assert.Equal(32, laid.Height);
        Assert.Equal(new[] { 0.0, 298, 516 }, laid.Places.Select(place => place.X));
        // Exactly enough is enough.
        Assert.Equal(32, Lay(Ticks, new[] { new Extent(130, 32) }, 290 + 8 + 170 + 8 + 130).Height);
        // A lower control stands in the middle of its line.
        Assert.Equal(6, Lay(new[] { new Extent(100, 20) }, new[] { new Extent(130, 32) }, 646).Places[0].Y);
    }

    [Fact]
    public void WhatDoesNotFitGoesUnderInTheSameOrder()
    {
        WrappedRow.Laid laid = Lay(Ticks, new[] { new Extent(130, 32) }, 500);
        Assert.Equal(new[] { new Place(0, 0, 290, 32), new Place(298, 0, 170, 32), new Place(370, 40, 130, 32) }, laid.Places);
        Assert.Equal(72, laid.Height);

        // The empty tab's two buttons, one under the other, each in the middle.
        laid = Lay(new[] { new Extent(300, 58), new Extent(280, 58) }, None, 460, isCentred: true);
        Assert.Equal(new[] { new Place(80, 0, 300, 58), new Place(90, 66, 280, 58) }, laid.Places);
    }

    /// <summary>A control wider than the row is given the row, where its words wrap.</summary>
    [Fact]
    public void AControlWiderThanTheRowIsGivenTheRow()
    {
        Assert.Equal(new Place(0, 0, 200, 58), Assert.Single(Lay(new[] { new Extent(560, 58) }, None, 200).Places));
        Assert.Equal(0, Lay(None, None, 200).Height);
        // Measured without a limit: one line, as wide as it is.
        Assert.Equal(290 + 8 + 170, Lay(Ticks, None, double.PositiveInfinity).Width);
    }

    /// <summary>Half the tab at most, so the plan and its own bar keep the other half in the smallest window.</summary>
    [Theory]
    [InlineData(380, 190), InlineData(150, 75), InlineData(800, 280), InlineData(0, 0)]
    public void TheShareBarLeavesThePlanHalfTheTab(double tab, double atMost) => Assert.Equal(atMost, PlanningTab.ShareBarAtMost(tab));
}
