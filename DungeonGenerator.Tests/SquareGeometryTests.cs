using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>The geometry that floors are made of.</summary>
public class SquareGeometryTests
{
    [Theory]
    [InlineData(FloorShape.Rectangle, 100, 1)]
    [InlineData(FloorShape.LShape, 75, 2)]
    [InlineData(FloorShape.TShape, 70, 2)]
    [InlineData(FloorShape.UShape, 75, 3)]
    public void A_floor_shape_covers_its_share_of_the_map(FloorShape shape, int percent, int parts)
    {
        for (long seed = 0; seed < 300; seed++)
        {
            Size map = new(41, 31);
            FloorOutline outline = FloorOutline.Make(new SeededRandom(seed), shape, map);
            Assert.Equal(parts, outline.Parts.Count);
            Assert.Equal(new Rectangle(Point.Empty, map), outline.Parts.Aggregate(Rectangle.Union));

            // Rounding the walls to whole squares changes the share a little.
            int covered = outline.Parts.Sum(part => (part.Width - 1) * (part.Height - 1)) * 100 / (40 * 30);
            Assert.InRange(covered, percent - 4, percent + 4);

            HashSet<Point> squares = SquareGeometry.GetSquares(outline.Parts);
            Assert.All(outline.FloorSpaces, space => Assert.Subset(squares, SquareGeometry.GetSquares([space])));
        }
    }

    [Fact]
    public void A_closed_gap_is_not_outside()
    {
        // A ring of walls with an empty middle.
        HashSet<Point> ring = SquareGeometry.GetSquares([new Rectangle(0, 0, 5, 5)]);
        ring.ExceptWith(SquareGeometry.GetSquares([new Rectangle(1, 1, 3, 3)]));

        HashSet<Point> outside = SquareGeometry.GetOutside(ring);

        Assert.DoesNotContain(new Point(2, 2), outside);
        Assert.Contains(new Point(2, -1), outside);
        Assert.Contains(new Point(5, 5), outside);
    }
}
