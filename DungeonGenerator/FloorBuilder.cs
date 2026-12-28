using System.Drawing;

namespace DungeonGenerator;

/// <summary>Gives every room its place, starting with the largest floor. Planning step 7.</summary>
[Obsolete(OldWorkflow.Message)]
internal sealed class FloorBuilder(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, GrowingSize mapSize,
    List<string> warnings)
{
    /// <summary>One way to try to fit the rooms of a floor.</summary>
    /// <param name="Wings">Where a smaller floor can go. Not used for the largest floor.</param>
    /// <param name="Tries">How many sub-seeds to cut with.</param>
    /// <param name="HasLadderInAnyRoom">Whether the link to the next floor is a ladder that dead ends can have too.</param>
    private sealed record Attempt(Size Size, List<Rectangle> Wings, FloorCut Cut, int Tries, bool HasLadderInAnyRoom);

    // The spec does not set these numbers. A floor that does not fit normally grows, so each size gets only
    // a few cuts. A compact floor is the last chance before a room is lost, so it gets more.
    private const int CutsPerSize = 20;
    private const int CompactCuts = 100;

    private readonly int _largestFloor = settings.LargestFloorLevel!.Value;
    private readonly Dictionary<int, HashSet<Point>> _placesForStairs = [];
    private readonly Dictionary<int, HashSet<Point>> _placesForLadders = [];

    // The largest rectangles inside the shape of the largest floor. The other floors stay in one of them.
    private List<Rectangle> _wings = [];

    /// <summary>
    /// Builds the floors and puts them in a plan. The map size on the settings is updated if the map grew.
    /// Rooms that do not fit are moved to another floor or left out of the plan.
    /// </summary>
    /// <param name="rooms">The normal rooms, with their floors and target sizes.</param>
    public MapPlan Build(List<PlannedRoom> rooms)
    {
        MapPlan plan = new() { BottomFloor = settings.BottomFloor!.Value, TopFloor = settings.TopFloor!.Value };
        RoomPool pool = new(seed, settings, rules, workflows, rooms, warnings);

        while (pool.NotBuilt.Count > 0)
        {
            int floor = pool.NotBuilt[0];
            pool.NotBuilt.RemoveAt(0);

            BuildFloor(plan, pool, floor);
        }

        plan.Rooms = pool.Rooms;
        plan.Width = mapSize.Size.Width;
        plan.Height = mapSize.Size.Height;
        settings.MapHorizontalSize = plan.Width;
        settings.MapVerticalSize = plan.Height;
        return plan;
    }

    private void BuildFloor(MapPlan plan, RoomPool pool, int floor)
    {
        (FloorLayout layout, bool hasLadderInAnyRoom) = FitRooms(pool, floor);

        foreach ((PlannedRoom room, RoomPlace place) in layout.Rooms)
        {
            place.Fill(room);
        }

        if (mapSize.IsSetByCaller && layout.GetExcess(rules) > 0)
        {
            warnings.Add($"Some rooms on floor {floor} are larger than their ranges, because the map has more space.");
        }

        if (layout.Hallway is { } hallway)
        {
            hallway.Floor = floor;
            plan.Hallways.Add(hallway);
        }

        layout.Corridors.ForEach(corridor => corridor.Floor = floor);
        plan.Corridors.AddRange(layout.Corridors);

        if (hasLadderInAnyRoom)
        {
            plan.FloorsWithLadderInAnyRoom.Add(floor);
        }

        HashSet<Point>? neighbor = GetNeighborPlaces(floor, hasLadderInAnyRoom);
        _placesForStairs[floor] = layout.GetPlacesForStairs(rules, inAnyRoom: false);
        _placesForLadders[floor] = layout.GetPlacesForStairs(rules, inAnyRoom: true);

        if (neighbor is not null)
        {
            List<Point> shared = layout.GetPlacesForStairs(rules, hasLadderInAnyRoom).Where(neighbor.Contains).ToList();

            if (shared.Count == 1)
            {
                // This is the only place for the ladder between the two floors, so the next floors cannot use it.
                foreach (int linked in new[] { floor, GetNeighborFloor(floor) })
                {
                    _placesForStairs[linked].Remove(shared[0]);
                    _placesForLadders[linked].Remove(shared[0]);
                }
            }
        }
    }

    /// <summary>Tries one way to fit the rooms after the other, and moves or drops a room if none works.</summary>
    private (FloorLayout Layout, bool HasLadderInAnyRoom) FitRooms(RoomPool pool, int floor)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.MovedRooms, floor);
        FloorWorkflow workflow = workflows.Get(floor);

        while (true)
        {
            // More space does not help if there is no way through the floor.
            if (workflow.PrepareFloor(pool, floor) is { } cuts)
            {
                List<PlannedRoom> rooms = pool.GetRooms(floor);

                foreach (Attempt attempt in GetAttempts(workflow, cuts, rooms, floor))
                {
                    if (TryCut(workflow, attempt, rooms, floor) is { } layout)
                    {
                        return (layout, attempt.HasLadderInAnyRoom);
                    }
                }
            }

            pool.MoveOrDropRoom(random, floor);
        }
    }

    /// <summary>The ways to fit the rooms, in the order they are tried: normal, growing, and then compact.</summary>
    private IEnumerable<Attempt> GetAttempts(
        FloorWorkflow workflow, FloorCuts cuts, List<PlannedRoom> rooms, int floor)
    {
        bool isLargest = floor == _largestFloor;
        List<Rectangle> wings = GetWings(floor, false);

        if (isLargest || wings.Count > 0)
        {
            GrowingSize size = isLargest
                ? mapSize
                : SizePlanner.PlanSmallerFloor(seed, rules, workflow, rooms, floor, wings);

            do
            {
                yield return new Attempt(size.Size, wings, cuts.Normal, CutsPerSize, false);
            }
            while (size.TryGrow());
        }

        if (isLargest)
        {
            foreach (FloorCut cut in cuts.Compact)
            {
                yield return new Attempt(mapSize.Size, wings, cut, CompactCuts, false);
            }

            yield break;
        }

        foreach (bool hasLadderInAnyRoom in new[] { false, true })
        {
            foreach (FloorCut cut in cuts.Compact)
            {
                foreach (Rectangle wing in GetWings(floor, hasLadderInAnyRoom))
                {
                    yield return new Attempt(wing.Size, [wing], cut, CompactCuts, hasLadderInAnyRoom);
                }
            }
        }
    }

    /// <summary>Cuts the floor with one sub-seed after the other, and keeps the cut that goes least over the ranges.</summary>
    private FloorLayout? TryCut(FloorWorkflow workflow, Attempt attempt, List<PlannedRoom> rooms, int floor)
    {
        bool hasEntrance = floor == 0 && rooms.Any(room => rules.GetRoom(room.Purpose).HasEntrance);
        HashSet<Point>? neighbor = GetNeighborPlaces(floor, attempt.HasLadderInAnyRoom);
        (FloorLayout Layout, FloorOutline Outline, int Excess)? best = null;

        // The sub-seeds start over for each attempt, so a map that grew is the same if it starts with its final size.
        for (int index = 0; index < attempt.Tries; index++)
        {
            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Layout, floor * CompactCuts + index);
            FloorOutline outline = floor == _largestFloor
                ? FloorOutline.Make(random, workflow.FloorShape, attempt.Size)
                : PlaceSmallerFloor(random, attempt.Size, attempt.Wings, neighbor);

            if (attempt.Cut(random, rooms, outline.Parts) is not { } layout
                || (neighbor is not null
                    && !layout.GetPlacesForStairs(rules, attempt.HasLadderInAnyRoom).Overlaps(neighbor))
                || (hasEntrance && !layout.HasPlaceForEntrance(rules)))
            {
                continue;
            }

            int excess = layout.GetExcess(rules);

            if (best is null || excess < best.Value.Excess)
            {
                best = (layout, outline, excess);
            }

            // It cannot get better than this.
            if (excess == 0)
            {
                break;
            }
        }

        if (floor == _largestFloor && best is not null)
        {
            _wings = best.Value.Outline.FloorSpaces;
        }

        return best?.Layout;
    }

    /// <summary>
    /// Where stairs, or a ladder in any room, can go on the floor next to this one, on the side of the largest floor.
    /// Null if that floor is not built.
    /// </summary>
    private HashSet<Point>? GetNeighborPlaces(int floor, bool forLadderInAnyRoom) => floor == _largestFloor
        ? null
        : (forLadderInAnyRoom ? _placesForLadders : _placesForStairs)
            .GetValueOrDefault(GetNeighborFloor(floor));

    /// <summary>The next floor on the side of the largest one. It is built before this one.</summary>
    private int GetNeighborFloor(int floor) => floor + Math.Sign(_largestFloor - floor);

    /// <summary>The wings a smaller floor can go in: those with a place for stairs to the floor next to it.</summary>
    private List<Rectangle> GetWings(int floor, bool forLadderInAnyRoom) =>
        GetNeighborPlaces(floor, forLadderInAnyRoom) is { } neighbor
            ? _wings.Where(wing => neighbor.Any(Rectangle.Inflate(wing, -1, -1).Contains)).ToList()
            : _wings;

    /// <summary>Puts a floor somewhere inside the largest one, over a place for stairs on its neighbor.</summary>
    private static FloorOutline PlaceSmallerFloor(
        SeededRandom random, Size size, List<Rectangle> wings, HashSet<Point>? neighbor)
    {
        Rectangle wing = random.Pick(wings.Where(wing => SizePlanner.Fits(size, [wing])).ToList());
        int left = wing.Left;
        int right = wing.Right - size.Width;
        int top = wing.Top;
        int bottom = wing.Bottom - size.Height;

        if (neighbor is not null)
        {
            // The stairs go inside the walls. Sorted, because the order of a set is not promised to stay the same.
            Point stairs = random.Pick(neighbor.Where(Rectangle.Inflate(wing, -1, -1).Contains)
                .OrderBy(square => square.Y).ThenBy(square => square.X).ToList());
            (left, right) = (Math.Max(left, stairs.X - size.Width + 2), Math.Min(right, stairs.X - 1));
            (top, bottom) = (Math.Max(top, stairs.Y - size.Height + 2), Math.Min(bottom, stairs.Y - 1));
        }

        List<Rectangle> spaces = [new(new Point(random.NextInt(left, right), random.NextInt(top, bottom)), size)];
        return new FloorOutline(spaces, spaces);
    }
}
