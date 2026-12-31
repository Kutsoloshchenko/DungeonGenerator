using System.Drawing;

namespace DungeonGenerator.Tests;

public class StairsSpotTests
{
    [Theory]
    [InlineData(false, false, false, "mE./U../...")]
    [InlineData(true, false, false, ".Em/..U/...")]
    [InlineData(false, true, false, ".../U../mE.")]
    [InlineData(true, true, false, ".../..U/.Em")]
    [InlineData(false, false, true, "mU./E../...")]
    public void Turning_stairs_have_their_middle_in_the_corner(bool isRight, bool isBottom, bool isTurned, string expected)
    {
        FloorLinkEntry kind = new() { Item = FloorLink.Stairs, Drawing = ["mE.", "U", "."] };
        StairsSpot spot = new(kind, new HouseCorner(isRight, isBottom), isTurned, Distance: 0, IsReversed: false);

        // The layout is one square larger than the finished map, which is 3x3.
        PlacedLink stairs = spot.Place(new Rectangle(0, 0, 4, 4));

        Assert.False(kind.CanMove);
        Assert.Null(stairs.Wide);
        Assert.Equal(expected, Draw(stairs));
    }

    [Fact]
    public void Wide_stairs_get_a_second_row_away_from_the_wall()
    {
        FloorLinkEntry kind = new() { Item = FloorLink.Stairs, Drawing = [".UmE."], Width = 2 };
        StairsSpot spot = new(kind, new HouseCorner(IsRight: false, IsBottom: true), IsTurned: false, Distance: 1, IsReversed: true);

        PlacedLink stairs = spot.Place(new Rectangle(0, 0, 7, 4));

        Assert.Equal(6, spot.Length);
        Assert.Equal("....../....../..EmU.", Draw(stairs, 6));
        Assert.Equal("....../..EmU./..EmU.", Draw(stairs.Wide!, 6));
    }

    private static string Draw(PlacedLink stairs, int width = 3) => string.Join('/', Enumerable.Range(0, 3).Select(y =>
        string.Concat(Enumerable.Range(0, width).Select(x => new Point(x, y)).Select(square =>
            stairs.LowerEntrance.Contains(square) ? 'U'
            : stairs.UpperEntrance.Contains(square) ? 'E'
            : stairs.Squares.Contains(square) ? 'm' : '.'))));
}
