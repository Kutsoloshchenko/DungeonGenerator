using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Adds doors and the way in to a plan that has its rooms in place, shortens the corridors, and marks outside walls.
/// Also adds the stairs that the plan does not have yet: those between two corridor floors.
/// </summary>
internal sealed class ConnectionPlanner(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, MapPlan plan)
{
    /// <summary>Two floors that need stairs or a ladder.</summary>
    /// <param name="Places">The squares that work on both floors.</param>
    private sealed record FloorPair(int Lower, bool NeedsLadder, HashSet<Point> Places);

    private readonly Dictionary<int, DoorPlanner> _floors = Enumerable
        .Range(plan.BottomFloor, plan.TopFloor - plan.BottomFloor + 1)
        .ToDictionary(floor => floor, floor => new DoorPlanner(
            plan, floor, rules, SeededRandom.ForRoom(seed, GenerationStage.Connections, floor),
            workflows.Get(floor).Splitter.SharesWalls));

    /// <summary>What did not go as asked, such as another room that got the way in.</summary>
    public List<string> Warnings { get; } = [];

    public void AddDoors() => ForEachFloor((floor, doors) => workflows.Get(floor).AddDoors(doors));

    public void ShortenCorridors() => ForEachFloor((floor, doors) => CorridorShortener.Shorten(doors.Random, plan, floor));

    public void FinishOutside() => ForEachFloor((floor, doors) =>
    {
        if (floor == 0)
        {
            doors.AddWayIn(Warnings);
        }

        doors.MarkOutsideWalls();
    });

    private void ForEachFloor(Action<int, DoorPlanner> action)
    {
        foreach ((int floor, DoorPlanner doors) in _floors)
        {
            action(floor, doors);
        }
    }

    /// <summary>Links each floor to the one above it, unless it already is.</summary>
    public void AddStairs()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Connections);
        List<FloorPair> pairs = _floors.Keys
            .Where(floor => _floors.ContainsKey(floor + 1)
                && !plan.Stairs.Exists(stairs => stairs.Floor == floor && stairs.LeadsToFloor == floor + 1))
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
                   from step in FloorLayout.Directions[..2]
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

    private bool IsHidden(int floor) => FloorStack.IsHidden(plan.Rooms.Where(room => room.Floor == floor).ToList());

    private FloorPair GetFloorPair(int lower)
    {
        // The plan lists the floor that is further from the largest one.
        int outer = lower >= settings.LargestFloorLevel ? lower + 1 : lower;
        bool needsLadder = plan.FloorsWithLadderInAnyRoom.Contains(outer);
        
        // Stairs to a floor where rooms share walls are already there.
        IEnumerable<Point> taken = plan.Stairs.Where(stairs => stairs.Floor == lower || stairs.Floor == lower + 1)
            .SelectMany(stairs => stairs.Squares);
        return new FloorPair(lower, needsLadder, [.. GetSquaresForStairs(lower).Intersect(GetSquaresForStairs(lower + 1)).Except(taken)]);

        // Open rooms, hallways and corridors, or any room if there are none.
        IEnumerable<Point> GetSquaresForStairs(int floor)
        {
            // Secret rooms never have stairs, unless there is nothing else on the floor.
            List<Area> areas = _floors[floor].Areas.Where(area => !area.IsSecret || IsHidden(floor)).ToList();
            bool inAnyRoom = needsLadder || !areas.Any(area => area.IsOpen);
            return areas.Where(area => inAnyRoom || area.IsOpen).SelectMany(area => area.Floor);
        }
    }
}
