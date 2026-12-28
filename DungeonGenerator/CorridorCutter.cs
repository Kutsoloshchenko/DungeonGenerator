using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Cuts a floor where corridors link the rooms. Every cut leaves a gap for one corridor, and each room is placed
/// against the corridor beside it.
/// </summary>
[Obsolete(OldWorkflow.Message)]
internal static class CorridorCutter
{
    // Higher than any floor. Only used in sums and comparisons.
    private const int DoesNotFit = 1_000_000;

    /// <summary>A room, or two groups of rooms with a corridor between them.</summary>
    /// <param name="Room">Null if this is two groups.</param>
    /// <param name="IsSideBySide">Whether the groups are left and right of the corridor, not above and below it.</param>
    /// <param name="TargetArea">The target sizes of all rooms in it.</param>
    /// <param name="SmallestHeights">The smallest height all rooms in it need, for every width of the space.</param>
    private sealed record Group(
        PlannedRoom? Room, Group? First, Group? Second, bool IsSideBySide, int CorridorWidth, int TargetArea,
        int[] SmallestHeights);

    /// <param name="widths">The range that the width of each corridor is rolled from.</param>
    /// <param name="isCompact">Whether to leave as much space as possible: rectangular rooms and narrow corridors.</param>
    /// <returns>Null if the rooms do not fit, so the caller can try again.</returns>
    [Obsolete(OldWorkflow.Message)]
    public static FloorLayout? Cut(
        SeededRandom random, TypeRules rules, List<PlannedRoom> rooms, Rectangle space, (int Min, int Max) widths,
        bool isCompact)
    {
        List<PlannedRoom> shuffled = rooms.OrderBy(_ => random.NextUInt64()).ToList();

        // Cutting across the longer side first keeps the pieces from getting narrow.
        bool isSideBySide = space.Width == space.Height ? random.NextInt(0, 1) == 0 : space.Width > space.Height;
        Group all = MakeGroup(shuffled, isSideBySide);
        all = Fits(all) ? all : MakeGroup(shuffled, !isSideBySide);

        if (!Fits(all))
        {
            return null;
        }

        FloorLayout layout = new([]);
        Place(all, space, Size.Empty);
        return layout;

        bool Fits(Group group) => group.SmallestHeights[space.Width] <= space.Height;

        // The direction of the cuts always switches. So each corridor ends at an earlier one, and all are connected.
        Group MakeGroup(List<PlannedRoom> members, bool sideBySide)
        {
            int[] heights = new int[space.Width + 1];
            Array.Fill(heights, DoesNotFit);

            if (members.Count == 1)
            {
                for (int width = 1; width <= space.Width; width++)
                {
                    heights[width] = SpaceCutter.GetSmallestSide(rules, members[0], width) ?? DoesNotFit;
                }

                Size target = members[0].Bounds.Size;
                return new Group(members[0], null, null, false, 0, target.Width * target.Height, heights);
            }

            int firstCount = random.NextInt(1, members.Count - 1);
            int corridor = isCompact ? widths.Min : random.NextInt(widths.Min, widths.Max);
            Group first = MakeGroup(members.Take(firstCount).ToList(), !sideBySide);
            Group second = MakeGroup(members.Skip(firstCount).ToList(), !sideBySide);

            for (int width = 1; width <= space.Width; width++)
            {
                heights[width] = sideBySide
                    ? Enumerable.Range(1, Math.Max(0, width - corridor - 1))
                        .Select(left => Math.Max(first.SmallestHeights[left], second.SmallestHeights[width - corridor - left]))
                        .DefaultIfEmpty(DoesNotFit).Min()
                    : first.SmallestHeights[width] + corridor + second.SmallestHeights[width];
            }

            return new Group(null, first, second, sideBySide, corridor, first.TargetArea + second.TargetArea, heights);
        }

        // The corridor is on this side of the piece. Empty for a room that is alone on its floor.
        void Place(Group group, Rectangle piece, Size toCorridor)
        {
            if (group.Room is not null)
            {
                layout.Rooms[group.Room] = CorridorSplitter.PlaceRoom(random, rules, group.Room, piece, toCorridor, isCompact);
                return;
            }

            (Group first, Group second, int corridor) = (group.First!, group.Second!, group.CorridorWidth);
            int length = (group.IsSideBySide ? piece.Width : piece.Height) - corridor;
            int proportional = length * first.TargetArea / group.TargetArea;

            // As close to the target sizes as both groups allow.
            int cut = Enumerable.Range(1, length - 1)
                .Where(cut => group.IsSideBySide
                    ? first.SmallestHeights[cut] <= piece.Height && second.SmallestHeights[length - cut] <= piece.Height
                    : first.SmallestHeights[piece.Width] <= cut && second.SmallestHeights[piece.Width] <= length - cut)
                .MinBy(cut => Math.Abs(cut - proportional));

            // A corridor needs a wall where it reaches the edge of the floor.
            Rectangle inside = Rectangle.Inflate(space, -1, -1);

            if (group.IsSideBySide)
            {
                AddCorridor(new Rectangle(piece.X + cut, piece.Y, corridor, piece.Height));
                Place(first, piece with { Width = cut }, new Size(1, 0));
                Place(second, piece with { X = piece.X + cut + corridor, Width = length - cut }, new Size(-1, 0));
            }
            else
            {
                AddCorridor(new Rectangle(piece.X, piece.Y + cut, piece.Width, corridor));
                Place(first, piece with { Height = cut }, new Size(0, 1));
                Place(second, piece with { Y = piece.Y + cut + corridor, Height = length - cut }, new Size(0, -1));
            }

            void AddCorridor(Rectangle floor) => layout.Corridors.Add(new PlannedCorridor
            {
                Width = corridor,
                IsHorizontal = !group.IsSideBySide,
                Squares = FloorLayout.GetSquares([Rectangle.Intersect(floor, inside)])
            });
        }
    }

    /// <summary>
    /// Puts all rooms next to each other along one side of a single corridor. This fits in spaces that are too
    /// narrow for rooms on both sides of a corridor.
    /// </summary>
    /// <returns>Null if the rooms do not fit, so the caller can try again.</returns>
    [Obsolete(OldWorkflow.Message)]
    public static FloorLayout? CutRow(
        SeededRandom random, TypeRules rules, List<PlannedRoom> rooms, Rectangle space, int corridorWidth)
    {
        // A room that is alone on its floor needs no corridor.
        if (rooms.Count == 1)
        {
            return null;
        }

        List<PlannedRoom> shuffled = rooms.OrderBy(_ => random.NextUInt64()).ToList();
        bool isCorridorFirst = random.NextInt(0, 1) == 0;

        // Along the longer side if the rooms fit that way, and along the other one if not.
        bool isTurned = space.Width == space.Height ? random.NextInt(0, 1) == 0 : space.Width < space.Height;
        return TryRow(isTurned) ?? TryRow(!isTurned);

        // The row always runs from left to right here, and is then turned into place.
        FloorLayout? TryRow(bool turned)
        {
            Rectangle area = turned ? FloorOutline.Turn(space) : space;

            // The other side of the corridor needs a wall.
            int depth = area.Height - corridorWidth - 1;

            // The spec does not say how close the rooms are. Each keeps its own walls, like all rooms on
            // corridor floors, but there does not have to be a gap between them.
            if (SpaceCutter.ShareLength(rules, shuffled, depth, area.Width, sharedWalls: 0) is not { } widths)
            {
                return null;
            }

            Rectangle corridor = new(
                area.X + 1, isCorridorFirst ? area.Y + 1 : area.Y + depth, area.Width - 2, corridorWidth);
            FloorLayout layout = new([])
            {
                Corridors =
                [
                    new PlannedCorridor
                    {
                        Width = corridorWidth, IsHorizontal = !turned, Squares = FloorLayout.GetSquares([Turn(corridor)])
                    }
                ]
            };
            Size toCorridor = new(0, isCorridorFirst ? -1 : 1);
            int x = area.X;

            foreach ((PlannedRoom room, int width) in shuffled.Zip(widths))
            {
                Rectangle piece = new(x, isCorridorFirst ? corridor.Bottom : area.Y, width, depth);
                layout.Rooms[room] = CorridorSplitter.PlaceRoom(
                    random, rules, room, Turn(piece), turned ? new Size(toCorridor.Height, 0) : toCorridor, isCompact: true);
                x += width;
            }

            return layout;

            Rectangle Turn(Rectangle rectangle) => turned ? FloorOutline.Turn(rectangle) : rectangle;
        }
    }
}
