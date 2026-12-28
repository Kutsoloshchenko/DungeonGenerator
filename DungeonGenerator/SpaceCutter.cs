using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a rectangle into one piece per room, for rooms that share walls.</summary>
[Obsolete(OldWorkflow.Message)]
internal static class SpaceCutter
{
    /// <summary>Rooms that are cut out together: a room, and the one in its missing corner if it is an L-shape.</summary>
    private sealed record Unit(PlannedRoom Room, PlannedRoom? InCorner);

    /// <summary>
    /// Splits the rooms and the space together until each piece holds one room. Neighboring pieces share a wall.
    /// The bounds of the rooms are their target sizes and are not changed.
    /// </summary>
    /// <param name="isCompact">Whether all rooms are rectangles, which leaves the most space.</param>
    /// <returns>
    /// One piece per room, or two that together make an L-shape. Null if a room would be smaller than its range,
    /// so the caller can try again.
    /// </returns>
    [Obsolete(OldWorkflow.Message)]
    public static Dictionary<PlannedRoom, List<Rectangle>>? Cut(
        SeededRandom random, TypeRules rules, List<PlannedRoom> rooms, Rectangle space, bool isCompact = false)
    {
        Dictionary<PlannedRoom, List<Rectangle>> pieces = [];
        List<Unit> units = MakeUnits(random, rooms, isCompact);
        return TryCut(random, rules, units, space, pieces) ? pieces : null;
    }

    /// <summary>Puts the rooms in random order and rolls which of them are L-shapes.</summary>
    private static List<Unit> MakeUnits(SeededRandom random, List<PlannedRoom> rooms, bool isCompact)
    {
        List<PlannedRoom> left = rooms.OrderBy(_ => random.NextUInt64()).ToList();
        List<Unit> units = [];

        while (left.Count > 0)
        {
            PlannedRoom room = left[0];
            left.RemoveAt(0);
            PlannedRoom? inCorner = null;

            // An L-shape needs another room to fill its missing corner.
            if (!isCompact && random.Pick(room.Shapes) == RoomShape.LShape && left.Count > 0)
            {
                inCorner = random.Pick(left);
                left.Remove(inCorner);
            }

            units.Add(new Unit(room, inCorner));
        }

        return units;
    }

    [Obsolete(OldWorkflow.Message)]
    private static bool TryCut(
        SeededRandom random, TypeRules rules, List<Unit> units, Rectangle space,
        Dictionary<PlannedRoom, List<Rectangle>> pieces)
    {
        if (units.Count == 1)
        {
            return TryPlace(random, rules, units[0], space, pieces);
        }

        int firstCount = random.NextInt(1, units.Count - 1);
        List<Unit> first = units.Take(firstCount).ToList();
        List<Unit> second = units.Skip(firstCount).ToList();

        // Cutting across the longer side keeps the pieces from getting narrow.
        bool acrossWidth = space.Width == space.Height ? random.NextInt(0, 1) == 0 : space.Width > space.Height;
        int? cut = FindCut(rules, first, second, acrossWidth, space);

        if (cut is null)
        {
            acrossWidth = !acrossWidth;
            cut = FindCut(rules, first, second, acrossWidth, space);
        }

        if (cut is not { } position)
        {
            return false;
        }

        (Rectangle firstSpace, Rectangle secondSpace) = acrossWidth
            ? (space with { Width = position + 1 },
                space with { X = space.X + position, Width = space.Width - position })
            : (space with { Height = position + 1 },
                space with { Y = space.Y + position, Height = space.Height - position });

        return TryCut(random, rules, first, firstSpace, pieces) && TryCut(random, rules, second, secondSpace, pieces);
    }

    /// <summary>
    /// Where the shared wall goes, counted from the start of the space. It follows the target sizes of both groups,
    /// moved as far as their smallest sizes need. Null if the space is too small for both.
    /// </summary>
    [Obsolete(OldWorkflow.Message)]
    private static int? FindCut(
        TypeRules rules, List<Unit> first, List<Unit> second, bool acrossWidth, Rectangle space)
    {
        int side = acrossWidth ? space.Width : space.Height;
        int otherSide = acrossWidth ? space.Height : space.Width;
        int? lowest = GetSmallestSide(rules, first, otherSide) - 1;
        int? highest = side - GetSmallestSide(rules, second, otherSide);

        if (lowest is null || highest is null || lowest > highest)
        {
            return null;
        }

        int firstArea = first.Sum(GetTargetArea);
        int totalArea = firstArea + second.Sum(GetTargetArea);
        int proportional = ((side - 1) * firstArea + totalArea / 2) / totalArea;
        return Math.Clamp(proportional, lowest.Value, highest.Value);
    }

    /// <summary>Puts the last room of a space in it, or an L-shaped room and the one in its corner.</summary>
    [Obsolete(OldWorkflow.Message)]
    private static bool TryPlace(
        SeededRandom random, TypeRules rules, Unit unit, Rectangle space,
        Dictionary<PlannedRoom, List<Rectangle>> pieces)
    {
        if (!(GetSmallestSide(rules, unit, space.Height) <= space.Width))
        {
            return false;
        }

        if (unit.InCorner is not { } inCorner)
        {
            pieces[unit.Room] = [space];
            return true;
        }

        // The corner gets its share of the space, but leaves both arms of the L wide enough.
        int arm = GetNarrowestArm(rules, unit.Room);
        int area = (space.Width - 1) * (space.Height - 1) * RoomPiece.GetArea(inCorner.Bounds.Size) / GetTargetArea(unit);
        int narrowest = GetSmallestSide(rules, inCorner, space.Height - arm)!.Value;
        int width = random.NextInt(narrowest, space.Width - arm);
        int shortest = GetSmallestSide(rules, inCorner, width)!.Value;
        int height = Math.Clamp(area / (width - 1) + 1, shortest, space.Height - arm);

        bool isLeft = random.NextInt(0, 1) == 0;
        bool isTop = random.NextInt(0, 1) == 0;
        int cornerX = isLeft ? space.Left : space.Right - width;
        int cornerY = isTop ? space.Top : space.Bottom - height;

        pieces[inCorner] = [new Rectangle(cornerX, cornerY, width, height)];
        pieces[unit.Room] =
        [
            // The full height beside the corner, and the rest above or below it.
            new Rectangle(isLeft ? space.Left + width - 1 : space.Left, space.Top, space.Width - width + 1, space.Height),
            new Rectangle(cornerX, isTop ? space.Top + height - 1 : space.Top, width, space.Height - height + 1)
        ];
        return true;
    }

    /// <summary>The smallest one side can be for all units, if the other side has this length. Null if it is too short.</summary>
    [Obsolete(OldWorkflow.Message)]
    private static int? GetSmallestSide(TypeRules rules, List<Unit> units, int otherSide)
    {
        int smallest = 0;
        int area = 0;

        foreach (Unit unit in units)
        {
            if (GetSmallestSide(rules, unit, otherSide) is not { } side)
            {
                return null;
            }

            smallest = Math.Max(smallest, side);
            area += RoomPiece.GetArea(GetSmallestSize(rules, unit.Room));
        }

        return Math.Max(smallest, (area + otherSide - 2) / (otherSide - 1) + 1);
    }

    // The spec does not say how an L-shaped room is measured. Its size here is that of the rectangle around it.
    [Obsolete(OldWorkflow.Message)]
    private static int? GetSmallestSide(TypeRules rules, Unit unit, int otherSide)
    {
        int? side = GetSmallestSide(rules, unit.Room, otherSide);

        if (unit.InCorner is null)
        {
            return side;
        }

        int arm = GetNarrowestArm(rules, unit.Room);
        int? withCorner = GetSmallestSide(rules, unit.InCorner, otherSide - arm) + arm;
        return side is null || withCorner is null ? null : Math.Max(side.Value, withCorner.Value);
    }

    /// <summary>The space an arm of an L-shaped room needs beside its corner: its floor and one wall. The other is shared.</summary>
    private static int GetNarrowestArm(TypeRules rules, PlannedRoom room) => rules.GetRoom(room.Purpose).MinArmWidth + 1;

    /// <summary>
    /// Shares out a length between rooms that lie next to each other. Every room gets its smallest side, and a
    /// share of what is left that follows its target size.
    /// </summary>
    /// <param name="depth">The other side of the space every room gets, walls included.</param>
    /// <param name="sharedWalls">How many walls of each room do not take up length, because a neighbor has them too.</param>
    /// <returns>The part of each room. Null if they do not fit.</returns>
    [Obsolete(OldWorkflow.Message)]
    public static List<int>? ShareLength(
        TypeRules rules, List<PlannedRoom> rooms, int depth, int length, int sharedWalls)
    {
        List<int?> smallest = rooms.Select(room => GetSmallestSide(rules, room, depth) - sharedWalls).ToList();
        int? spare = length - smallest.Aggregate((int?)0, (sum, side) => sum + side);

        if (spare is null or < 0)
        {
            return null;
        }

        int totalArea = rooms.Sum(room => RoomPiece.GetArea(room.Bounds.Size));
        int areaBefore = 0;
        List<int> lengths = [];

        for (int i = 0; i < rooms.Count; i++)
        {
            int areaAfter = areaBefore + RoomPiece.GetArea(rooms[i].Bounds.Size);
            lengths.Add(smallest[i]!.Value + spare.Value * areaAfter / totalArea - spare.Value * areaBefore / totalArea);
            areaBefore = areaAfter;
        }

        return lengths;
    }

    /// <summary>The smallest one side of a room can be, if the other side has this length. Null if that is too short.</summary>
    [Obsolete(OldWorkflow.Message)]
    public static int? GetSmallestSide(TypeRules rules, PlannedRoom room, int otherSide)
    {
        Size smallest = GetSmallestSize(rules, room);
        return otherSide >= smallest.Height ? smallest.Width
            : otherSide >= smallest.Width ? smallest.Height
            : null;
    }

    /// <summary>The smallest size of a room, with the short side as the width.</summary>
    private static Size GetSmallestSize(TypeRules rules, PlannedRoom room) =>
        RoomPiece.GetSmallest(rules.GetRoom(room.Purpose));

    private static int GetTargetArea(Unit unit) => RoomPiece.GetArea(unit.Room.Bounds.Size)
        + (unit.InCorner is null ? 0 : RoomPiece.GetArea(unit.InCorner.Bounds.Size));
}
