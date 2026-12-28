using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Turns the extra space of rooms that are larger than their range into secret paddings. Only for floors where rooms
/// share walls. Secret rooms and other paddings give up space in the same way, because a large one would stand out.
/// Planning step 12.
/// </summary>
internal sealed class ExtraPaddings(TypeRules rules, MapDraft map, FloorStack.Placed placed)
{
    /// <summary>The rules that give a padding its size. Without any, nothing is added.</summary>
    private readonly List<RoomRules> _secretRules = rules.Rooms.Where(rule => rule.IsSecret).ToList();

    public void Add()
    {
        foreach (int floor in map.Floors.Where(floor => map.GetSplitter(floor).SharesWalls))
        {
            // Filling a UShape matters more than the size of its rooms.
            bool onlySecret = floor == map.LargestFloor && map.Shape == FloorShape.UShape;

            foreach (PlannedRoom room in placed.Layouts[floor].Rooms.Keys.Where(room => room.IsSecret || !onlySecret).ToList())
            {
                // A room that is too wide and too long needs more than one.
                while (TryCut(floor, room))
                {
                }
            }
        }
    }

    /// <summary>Cuts one strip off a room, if that brings it closer to its range and everything can still be reached.</summary>
    private bool TryCut(int floor, PlannedRoom room)
    {
        FloorLayout layout = placed.Layouts[floor];
        RoomPlace place = layout.Rooms[room];
        RoomRules rule = rules.GetRoom(room.Purpose);

        // The spec does not say which strip is used. The one that helps most is, and then the smallest one. A secret
        // room or padding first of all keeps a size that the next strips can bring into its range.
        foreach ((RoomPlace rest, Rectangle strip) in GetCuts(rule, place)
            .Where(cut => GetExcess(cut.Room) < GetExcess(place)
                && RoomPiece.IsLargeEnough(RoomPiece.GetSmallest(rule, room), cut.Room.Bounds.Size)
                && _secretRules.Exists(secret => map.CanBeOn(secret, floor) && RoomPiece.IsInRange(secret, cut.Strip.Size)
                    && RoomPiece.IsLargeEnough(RoomPiece.GetSmallest(secret), cut.Strip.Size)))
            .OrderBy(cut => room.IsSecret && !RoomPiece.CanDivide(rule, cut.Room.Bounds.Size))
            .ThenBy(cut => GetExcess(cut.Room)).ThenBy(cut => RoomPiece.GetArea(cut.Strip.Size)))
        {
            FloorStack.Placed next = placed.Copy();
            next.Layouts[floor] = layout.Replace(room, rest, strip);

            // The doors are added later, so it is enough that there is a place for them.
            if (!map.Stack.HasLinkIn(placed, floor, strip) && map.Stack.HasPlaceForLinks(next, floor))
            {
                placed.Layouts[floor] = next.Layouts[floor];
                return true;
            }
        }

        return false;

        int GetExcess(RoomPlace place) => RoomPiece.GetExcess(rule, place.Bounds.Size);
    }

    /// <summary>Every strip along a side of a room that leaves it in its shape. Both parts have the wall between them.</summary>
    private static IEnumerable<(RoomPlace Room, Rectangle Strip)> GetCuts(RoomRules rule, RoomPlace place)
    {
        foreach (Size side in FloorLayout.Directions)
        {
            int length = side.Width == 0 ? place.Bounds.Height : place.Bounds.Width;

            // The rest of the room needs both walls and floor between them.
            for (int depth = 1; length - depth > 2; depth++)
            {
                Rectangle rest = Shorten(place.Bounds, side, depth);
                Rectangle other = Shorten(place.Bounds, side * -1, length - depth - 1);
                HashSet<Point> squares = [.. place.Squares.Where(other.Contains)];
                Rectangle strip = FloorLayout.GetBounds(squares);

                // The missing corner of an L-shape can leave a strip that is not a rectangle.
                if (strip.Width * strip.Height != squares.Count)
                {
                    continue;
                }

                RoomPlace room = new(place.Shape, rest, [.. place.Squares.Where(rest.Contains)]);

                if (place.Shape == RoomShape.Rectangle || IsLShape(rule, room))
                {
                    yield return (room, strip);
                }
            }
        }
    }

    /// <summary>Takes rows or columns off one side.</summary>
    /// <param name="side">The side, as a step towards it.</param>
    private static Rectangle Shorten(Rectangle space, Size side, int depth) => Rectangle.FromLTRB(
        space.Left + (side.Width < 0 ? depth : 0), space.Top + (side.Height < 0 ? depth : 0),
        space.Right - (side.Width > 0 ? depth : 0), space.Bottom - (side.Height > 0 ? depth : 0));

    /// <summary>Whether a corner is missing, and both arms are as wide as they have to be.</summary>
    private static bool IsLShape(RoomRules rule, RoomPlace place)
    {
        HashSet<Point> missing = [.. FloorLayout.GetSquares([place.Bounds]).Except(place.Squares)];
        return missing.Count > 0 && FloorLayout.GetBounds(missing) is var corner
            && place.Bounds.Width - corner.Width - 2 >= rule.MinArmWidth
            && place.Bounds.Height - corner.Height - 2 >= rule.MinArmWidth;
    }
}
