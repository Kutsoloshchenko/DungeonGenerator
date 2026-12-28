using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts off the parts of the corridors that lead to no door, stairs or other corridor.</summary>
internal static class CorridorShortener
{
    public static void Shorten(SeededRandom random, MapPlan plan, int floor)
    {
        List<PlannedCorridor> corridors = plan.Corridors.Where(corridor => corridor.Floor == floor).ToList();
        HashSet<Point> used =
        [
            .. plan.Stairs.Where(stairs => stairs.Floor == floor).SelectMany(stairs => stairs.Squares),
            .. plan.Rooms.Where(room => room.Floor == floor).SelectMany(room => room.Connections)
                .SelectMany(door => door.Squares)
                .SelectMany(square => SquareGeometry.Directions.Select(step => square + step))
        ];
        List<(PlannedCorridor First, PlannedCorridor Second)> links = [];

        // One link to an earlier corridor is enough to connect it. A second one, at its other end, makes a loop.
        foreach (PlannedCorridor corridor in corridors)
        {
            List<PlannedCorridor> reached = corridors.TakeWhile(other => other != corridor)
                .Where(other => GetEnd(corridor, other).Any())
                .OrderBy(_ => random.NextUInt64())
                .ToList();
            links.AddRange(reached.Where((_, index) => index == 0 || random.NextInt(0, 1) == 0)
                .Select(other => (corridor, other)));
        }

        // A corridor without doors and stairs is only needed between two others.
        while (corridors.Find(corridor => !corridor.Squares.Overlaps(used)
            && links.Count(link => link.First == corridor || link.Second == corridor) < 2) is { } unused)
        {
            corridors.Remove(unused);
            plan.Corridors.Remove(unused);
            links.RemoveAll(link => link.First == unused || link.Second == unused);
        }

        // All ends are found before any corridor gets shorter.
        List<(PlannedCorridor Corridor, List<int> Needed)> lengths = corridors.Select(corridor => (corridor, corridor.Squares
            .Where(used.Contains)
            .Concat(links.Where(link => link.First == corridor).SelectMany(link => GetEnd(corridor, link.Second)))
            .Concat(links.Where(link => link.Second == corridor).SelectMany(link => GetEnd(corridor, link.First)))
            .Select(square => GetPosition(corridor, square))
            .ToList())).ToList();

        foreach ((PlannedCorridor corridor, List<int> needed) in lengths)
        {
            corridor.Squares.RemoveWhere(square =>
                GetPosition(corridor, square) < needed.Min() || GetPosition(corridor, square) > needed.Max());
        }

        // The squares of a corridor that touch another one.
        static IEnumerable<Point> GetEnd(PlannedCorridor corridor, PlannedCorridor other) =>
            corridor.Squares.Where(square =>
                SquareGeometry.Directions.Any(step => other.Squares.Contains(square + step)));

        static int GetPosition(PlannedCorridor corridor, Point square) => corridor.IsHorizontal ? square.X : square.Y;
    }
}
