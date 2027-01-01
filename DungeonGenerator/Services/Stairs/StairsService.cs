using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Adds the stairs that a plan does not have yet: those between two corridor floors. It runs before the walls are split,
/// so stairs are never in a place that the layout did not check.
/// </summary>
internal sealed class StairsService(long seed, int largestFloor, TypeRules rules, MapPlan plan)
{
    /// <summary>Two floors that need stairs or a ladder.</summary>
    /// <param name="OnLower">The free squares of the lower floor.</param>
    /// <param name="OnUpper">The free squares of the upper floor.</param>
    private sealed record FloorPair(int Lower, bool NeedsLadder, HashSet<Point> OnLower, HashSet<Point> OnUpper)
    {
        /// <summary>The squares that work on both floors.</summary>
        public HashSet<Point> Places => [.. OnLower.Intersect(OnUpper)];
    }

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
            List<PlacedLink> ladders = pair.Places
                .OrderBy(square => square.Y).ThenBy(square => square.X).Select(PlacedLink.MakeLadder).Where(LeavesPlaces).ToList();

            if (ladders.Count == 0)
            {
                throw new InvalidOperationException(
                    $"There is no place for a ladder between floors {pair.Lower} and {pair.Lower + 1}.");
            }

            // Larger stairs only go between floors where rooms share walls.
            List<FloorLinkEntry> kinds = rules.GetFloorLinks(pair.Lower, largestFloor)
                .Where(kind => kind.Item == FloorLink.Ladder || kind.IsShortest).ToList();
            FloorLinkEntry? chosenKind = pair.NeedsLadder || kinds.Count == 0 ? null : random.PickWeighted(kinds, kind => kind.Weight);
            List<PlacedLink> places = chosenKind is not { Item: FloorLink.Stairs }
                ? ladders
                : PlacedLink.FindStairs(chosenKind, pair.Places)
                    .Where(link => LeavesPlaces(link) && link.GetEnd(isUpper: false).InFront.TrueForAll(pair.OnLower.Contains)
                        && link.GetEnd(isUpper: true).InFront.TrueForAll(pair.OnUpper.Contains)).ToList();
            PlacedLink chosen = random.Pick(places.Count > 0 ? places : ladders);
            plan.AddStairs(pair.Lower, chosen, IsHidden(pair.Lower), IsHidden(pair.Lower + 1));

            foreach (FloorPair other in neighbors)
            {
                other.OnLower.ExceptWith(GetTaken(chosen));
                other.OnUpper.ExceptWith(GetTaken(chosen));
            }

            // Stairs never take the last place of the stairs above or below them.
            bool LeavesPlaces(PlacedLink link) => neighbors.All(other => other.Places.Except(GetTaken(link)).Any());
        }

        // With the squares in front of both ends.
        static IEnumerable<Point> GetTaken(PlacedLink link) =>
            [.. link.Squares, .. link.GetEnd(isUpper: false).InFront, .. link.GetEnd(isUpper: true).InFront];
    }

    private bool IsHidden(int floor) => MapRooms.IsHidden(plan.Rooms.Where(room => room.Floor == floor).ToList());

    private FloorPair GetFloorPair(int lower)
    {
        // The plan lists the floor that is further from the largest one.
        int outer = lower >= largestFloor ? lower + 1 : lower;
        bool needsLadder = plan.FloorsWithLadderInAnyRoom.Contains(outer);

        // Stairs to a floor where rooms share walls are already there.
        return new FloorPair(lower, needsLadder, GetSquares(lower), GetSquares(lower + 1));

        HashSet<Point> GetSquares(int floor) =>
        [
            .. Area.FindForStairs(GetAreas(floor), needsLadder).SelectMany(area => area.Floor)
                .Except(plan.GetStairs(floor).SelectMany(stairs => stairs.Squares.Concat(stairs.InFront)))
        ];
    }

    private List<Area> GetAreas(int floor)
    {
        List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
        return
        [
            .. rooms.Select(room => new Area(room, rules.IsOpen(room, rooms, plan.HasHallway(floor)), room.FloorSquares)),
            .. plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor)
                .Select(passage => new Area(null, true, passage.Squares))
        ];
    }
}
