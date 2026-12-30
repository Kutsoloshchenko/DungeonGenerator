using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Adds the stairs that a plan does not have yet: those between two corridor floors. It runs before the walls are split,
/// so stairs are never in a place that the layout did not check.
/// </summary>
internal sealed class StairsService(long seed, int largestFloor, TypeRules rules, MapPlan plan)
{
    /// <summary>Two floors that need stairs or a ladder.</summary>
    /// <param name="Places">The squares that work on both floors.</param>
    private sealed record FloorPair(int Lower, bool NeedsLadder, HashSet<Point> Places);

    /// <summary>Links each floor to the one above it, unless it already is.</summary>
    public void AddStairs()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Connections);
        List<FloorPair> pairs = Enumerable.Range(plan.BottomFloor, plan.TopFloor - plan.BottomFloor)
            .Where(floor => !plan.Stairs.Exists(stairs => stairs.Floor == floor && stairs.LeadsToFloor == floor + 1))
            .Select(GetFloorPair)
            .ToList();

        while (pairs.Count > 0)
        {
            // The pair with the fewest places goes first, before other stairs can take them.
            FloorPair pair = pairs.MinBy(pair => pair.Places.Count)!;
            pairs.Remove(pair);
            List<FloorPair> neighbors = pairs.Where(other => Math.Abs(other.Lower - pair.Lower) == 1).ToList();

            // Sorted, because the order of a set is not promised to stay the same.
            List<Point> places = pair.Places.OrderBy(square => square.Y).ThenBy(square => square.X).ToList();
            List<List<Point>> ladders = places.Select(square => new List<Point> { square }).Where(LeavesPlaces).ToList();
            List<List<Point>> stairs =
            [
                .. from square in places
                   from step in SquareGeometry.Directions[..2]
                   where pair.Places.Contains(square + step)
                   let squares = new List<Point> { square, square + step }
                   where LeavesPlaces(squares)
                   select squares
            ];

            if (ladders.Count == 0)
            {
                throw new InvalidOperationException(
                    $"There is no place for a ladder between floors {pair.Lower} and {pair.Lower + 1}.");
            }

            FloorLink link = pair.NeedsLadder || stairs.Count == 0 || rules.FloorLinks.Count == 0
                ? FloorLink.Ladder
                : random.Pick(rules.FloorLinks);
            List<Point> chosen = random.Pick(link == FloorLink.Stairs ? stairs : ladders);
            plan.AddStairs(pair.Lower, link, chosen, IsHidden(pair.Lower), IsHidden(pair.Lower + 1));
            neighbors.ForEach(other => other.Places.ExceptWith(chosen));

            // Stairs never take the last place of the stairs above or below them.
            bool LeavesPlaces(List<Point> squares) => neighbors.All(other => other.Places.Except(squares).Any());
        }
    }

    private bool IsHidden(int floor) => MapRooms.IsHidden(plan.Rooms.Where(room => room.Floor == floor).ToList());

    private FloorPair GetFloorPair(int lower)
    {
        // The plan lists the floor that is further from the largest one.
        int outer = lower >= largestFloor ? lower + 1 : lower;
        bool needsLadder = plan.FloorsWithLadderInAnyRoom.Contains(outer);

        // Stairs to a floor where rooms share walls are already there.
        IEnumerable<Point> taken = plan.Stairs.Where(stairs => stairs.Floor == lower || stairs.Floor == lower + 1)
            .SelectMany(stairs => stairs.Squares);
        return new FloorPair(lower, needsLadder, [.. GetSquares(lower).Intersect(GetSquares(lower + 1)).Except(taken)]);

        IEnumerable<Point> GetSquares(int floor) =>
            Area.FindForStairs(GetAreas(floor), needsLadder).SelectMany(area => area.Floor);
    }

    private List<Area> GetAreas(int floor)
    {
        List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
        return
        [
            .. rooms.Select(room => new Area(room, rules.IsOpen(room, rooms), room.FloorSquares)),
            .. plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor)
                .Select(passage => new Area(null, true, passage.Squares))
        ];
    }
}
