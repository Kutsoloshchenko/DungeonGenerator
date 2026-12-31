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

        // Windows would give a secret room away.
        foreach (PlannedSpace space in plan.GetRoomsAndHallways()
            .Where(space => space.Floor >= 0 && space is not PlannedRoom { IsSecret: true }))
        {
            RoomRules rule = rules.GetRules(space);
            space.Windows = PlaceIn(GetWalls(space), rule.MaxWindows, rule.WindowSizes, plan.GetSeedId(space));
        }
    }

    /// <summary>The walls that have free squares: outside, without a door, stairs or a ladder, and not in a corner.</summary>
    private List<WindowWall> GetWalls(PlannedSpace space)
    {
        HashSet<Point> free =
        [
            .. space.OutsideWalls.Except(plan.GetStairsSquares(space.Floor))
                .Where(square => !SquareGeometry.IsCorner(space.Squares, square))
        ];

        return
        [
            .. from step in SquareGeometry.Directions
               let side = space.Squares.Where(square => !space.Squares.Contains(square + step)).ToHashSet()
               from wall in SquareGeometry.GetPieces(side)
               let freeInWall = wall.Intersect(free).ToHashSet()
               where freeInWall.Count > 0
               select new WindowWall(SquareGeometry.GetPieces(freeInWall)
                   .Select(row => row.OrderBy(square => square.X + square.Y).ToList()).ToList())
        ];
    }

    /// <param name="maxWindows">How many squares can be windows on all walls together. Null means no limit.</param>
    /// <param name="id">Gives the room or hallway its own sub-seed.</param>
    private List<PlannedObject> PlaceIn(List<WindowWall> walls, int? maxWindows, List<WindowSize> windowSizes, int id)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Windows, id);
        List<WindowSize> sizes = windowSizes.Count > 0 ? windowSizes.Where(size => size.Weight > 0).ToList() : AllSizes;
        List<PlannedObject> windows = [];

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
            windows.AddRange(wall.Place(random, size, count)
                .Select(squares => new PlannedObject { Item = random.Pick(rules.Windows), Squares = squares }));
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
