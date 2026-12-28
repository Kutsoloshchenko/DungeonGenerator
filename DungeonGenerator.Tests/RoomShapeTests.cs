using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>How round rooms and caves look.</summary>
public class RoomShapeTests
{
    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, 12)]
    [InlineData(10, 8)]
    [InlineData(15, 15)]
    [InlineData(120, 8)]
    public void Round_rooms_are_symmetric_and_reach_every_side(int width, int height)
    {
        Rectangle bounds = new(3, 5, width, height);
        RoomPlace place = RoomPlace.MakeRound(bounds);

        AssertCurved(place, bounds);
        Assert.True(place.Squares.Count < bounds.Width * bounds.Height);
        Assert.True(place.Floor.SetEquals(place.Floor.Select(square => square with { X = bounds.Left + bounds.Right - 1 - square.X })));
        Assert.True(place.Floor.SetEquals(place.Floor.Select(square => square with { Y = bounds.Top + bounds.Bottom - 1 - square.Y })));
        Assert.Equal(Rectangle.Inflate(bounds, -1, -1), SquareGeometry.GetBounds(place.Floor));
        Assert.DoesNotContain(new Point(bounds.X + 1, bounds.Y + 1), place.Floor);
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, 12)]
    [InlineData(9, 9)]
    [InlineData(20, 15)]
    public void Caves_are_in_one_piece_without_holes_and_reach_the_corridor(int width, int height)
    {
        Rectangle bounds = new(3, 5, width, height);
        Rectangle inside = Rectangle.Inflate(bounds, -1, -1);
        List<double> shares = [];
        HashSet<string> different = [];

        for (long seed = 0; seed < 1000; seed++)
        {
            Size side = seed % 5 == 4 ? Size.Empty : SquareGeometry.Directions[seed % 5];
            RoomPlace place = RoomPlace.MakeCave(new SeededRandom(seed), bounds, side);

            AssertCurved(place, bounds);
            Assert.Contains(place.Floor, square => side.IsEmpty || !inside.Contains(square + side));
            shares.Add(100.0 * place.Floor.Count / (inside.Width * inside.Height));
            different.Add(string.Join(" ", place.Floor.OrderBy(square => square.Y).ThenBy(square => square.X)));
        }

        Assert.True(shares.Min() >= 65);
        Assert.True(shares.Average() < 80, $"Caves fill {shares.Average():0}% on average.");
        Assert.True(different.Count > 500);

        // Now and then, filling the gaps of a very small cave leaves nothing out.
        Assert.InRange(shares.Count(share => share == 100), 0, 10);
    }

    private static void AssertCurved(RoomPlace place, Rectangle bounds)
    {
        Assert.True(place.Squares.All(bounds.Contains));
        Assert.True(place.Floor.SelectMany(SquareGeometry.GetSquaresAround).ToHashSet().SetEquals(place.Squares));
        Assert.Equal(place.Floor.Count, CountConnected(place.Floor));

        // Everything around the floor is linked to the outside, so there is no hole.
        Rectangle around = Rectangle.Inflate(SquareGeometry.GetBounds(place.Floor), 1, 1);
        Assert.Equal(around.Width * around.Height, SquareGeometry.GetOutside(place.Floor).Count + place.Floor.Count);
    }

    private static int CountConnected(HashSet<Point> squares)
    {
        HashSet<Point> left = [.. squares];
        Stack<Point> next = new([squares.First()]);

        while (next.TryPop(out Point square))
        {
            if (left.Remove(square))
            {
                Array.ForEach(SquareGeometry.Directions, step => next.Push(square + step));
            }
        }

        return squares.Count - left.Count;
    }
}
