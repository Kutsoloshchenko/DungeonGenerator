using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Adds windows to the outside walls of a finished plan. It is the same for every kind of floor, and does not change
/// anything else in the plan.
/// </summary>
internal sealed class WindowPlacingService(long seed, TypeRules rules, MapPlan plan)
{
    /// <summary>For a room without its own list.</summary>
    private static readonly List<WindowSize> AllSizes =
        Enumerable.Range(1, 4).Select(size => new WindowSize { Size = size }).ToList();

    public void PlaceWindows()
    {
        if (rules.Windows.Count == 0)
        {
            return;
        }

        foreach (PlannedRoom room in plan.Rooms.Where(room => room.Floor >= 0 && !room.IsSecret))
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            List<WindowWall> walls = GetWalls(room.Floor, SquareGeometry.GetFloor(room.Squares), room.OutsideWalls);
            room.Windows = PlaceIn(walls, rule.MaxWindows, rule.WindowSizes, room.Id);
        }

        for (int index = 0; index < plan.Hallways.Count; index++)
        {
            PlannedCorridor hallway = plan.Hallways[index];

            if (hallway.Floor >= 0)
            {
                // Hallways have no ID. Theirs are negative, so they are never the same as those of rooms.
                List<WindowWall> walls = GetWalls(hallway.Floor, hallway.Squares, hallway.OutsideWalls);
                hallway.Windows = PlaceIn(walls, rules.HallwayMaxWindows, rules.HallwayWindowSizes, -1 - index);
            }
        }
    }

    /// <summary>The walls that have free squares: outside, without a door, and without stairs or a ladder directly inside.</summary>
    /// <param name="inside">The squares inside the walls.</param>
    private List<WindowWall> GetWalls(int floor, HashSet<Point> inside, List<Point> outsideWalls)
    {
        HashSet<Point> stairs =
            [.. plan.Stairs.Where(stairs => stairs.Floor == floor).SelectMany(stairs => stairs.Squares)];

        return
        [
            .. from step in SquareGeometry.Directions
               let side = inside.Select(square => square + step).Except(inside).ToHashSet()
               from wall in SquareGeometry.GetPieces(side)
               let free = wall.Intersect(outsideWalls).Where(square => !stairs.Contains(square - step)).ToHashSet()
               where free.Count > 0
               select new WindowWall(SquareGeometry.GetPieces(free)
                   .Select(row => row.OrderBy(square => square.X + square.Y).ToList()).ToList())
        ];
    }

    /// <param name="maxWindows">How many squares can be windows on all walls together. Null means no limit.</param>
    /// <param name="id">Gives the room or hallway its own sub-seed.</param>
    private List<PlannedWindow> PlaceIn(List<WindowWall> walls, int? maxWindows, List<WindowSize> windowSizes, int id)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Windows, id);
        List<WindowSize> sizes = windowSizes.Count > 0 ? windowSizes : AllSizes;
        List<PlannedWindow> windows = [];

        // Shuffled, so that it is not always the same side that wins between equal walls.
        walls = walls.OrderBy(_ => random.NextUInt64()).ToList();
        ShareMaximum(walls, maxWindows, sizes);

        foreach (WindowWall wall in walls)
        {
            if (wall.GetUsableSizes(sizes) is not { Count: > 0 } usable)
            {
                continue;
            }

            int size = random.PickWeighted(usable, size => size.Weight).Size;

            // Up to one for every 4 free squares, rounded up.
            int count = random.NextInt(1, Math.Min(wall.CountFitting(size), (wall.FreeSquares + 3) / 4));
            windows.AddRange(wall.Place(size, count)
                .Select(squares => new PlannedWindow { Item = random.Pick(rules.Windows), Squares = squares }));
        }

        return windows;
    }

    /// <summary>Divides the maximum over the walls by their free squares.</summary>
    private static void ShareMaximum(List<WindowWall> walls, int? maxWindows, List<WindowSize> sizes)
    {
        int free = walls.Sum(wall => wall.FreeSquares);
        int max = Math.Min(maxWindows ?? free, free);
        walls.ForEach(wall => wall.Share = max * wall.FreeSquares / free);

        // The squares that are left over from rounding down go to the walls that lost the most.
        int left = max - walls.Sum(wall => wall.Share);

        foreach (WindowWall wall in walls.OrderByDescending(wall => max * wall.FreeSquares % free).Take(left))
        {
            wall.Share++;
        }

        // Without this, a room with several walls and a low maximum could get no windows at all.
        if (walls.TrueForAll(wall => wall.GetUsableSizes(sizes).Count == 0)
            && walls.Where(wall => sizes.Exists(wall.HasSpaceFor)).MaxBy(wall => wall.FreeSquares) is { } largest)
        {
            largest.Share = max;
        }
    }
}
