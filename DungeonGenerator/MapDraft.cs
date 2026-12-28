using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Every floor of a map before its size is final, and what the planning steps share: how a floor is laid out, and
/// whether all floors still work together.
/// </summary>
internal sealed class MapDraft
{
    // The spec does not set this number. The first try nearly always works.
    private const int StackTries = 4;

    private readonly long _seed;
    private readonly GenerationSettings _settings;
    private readonly TypeRules _rules;
    private readonly FloorWorkflows _workflows;
    private readonly RoomChooser _chooser;

    public MapDraft(
        long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, RoomChooser chooser)
    {
        (_seed, _settings, _rules, _workflows, _chooser) = (seed, settings, rules, workflows, chooser);
        LargestFloor = settings.LargestFloorLevel!.Value;
        Shape = workflows.Get(LargestFloor).FloorShape;
        Coverage = GetSplitter(LargestFloor).RollCoverage(SeededRandom.ForStage(seed, GenerationStage.Coverage));
        Floors = chooser.Rooms.Select(room => room.Floor).Distinct()
            .OrderBy(floor => Math.Abs(floor - LargestFloor)).ThenBy(floor => floor)
            .ToList();

        // Stairs or a ladder are rolled here, because the floors need space for the landings.
        Stack = new FloorStack(seed, rules, workflows, Floors, Floors.Where(IsHidden).ToHashSet());
    }

    public int LargestFloor { get; }

    /// <summary>The shape of the largest floor. All others are rectangles.</summary>
    public FloorShape Shape { get; }

    /// <summary>The largest floor stops shrinking once its rooms cover this much of it, in percent. Null if it does not.</summary>
    public int? Coverage { get; }

    /// <summary>The number of every floor, hidden ones included. The largest one is first, then the ones closest to it.</summary>
    public List<int> Floors { get; }

    public FloorStack Stack { get; }

    /// <summary>The floors that are placed at their smallest, by floor number.</summary>
    public Dictionary<int, FloorDraft> Drafts { get; } = [];

    public FloorDraft Largest => Drafts[LargestFloor];

    public Size StartSize => new(_settings.MapHorizontalSize!.Value, _settings.MapVerticalSize!.Value);

    public FloorSplitter GetSplitter(int floor) => _workflows.Get(floor).Splitter;

    /// <summary>The floor next to it, on the side of the largest one.</summary>
    public int GetNeighbor(int floor) => floor + Math.Sign(LargestFloor - floor);

    /// <summary>Whether the rules of a room allow it on a floor. A hidden floor does not count.</summary>
    public bool CanBeOn(RoomRules rule, int floor) =>
        _workflows.GetAllowedFloors(rule, _chooser.Bottom, _chooser.Top).Contains(floor);

    public bool IsHidden(int floor) => FloorStack.IsHidden(GetRooms(floor));

    public List<PlannedRoom> GetRooms(int floor) => _chooser.Rooms.Where(room => room.Floor == floor).ToList();

    /// <summary>Lays a floor out. Null if a room cannot be reached, or there is no place for the way into the map.</summary>
    public FloorLayout? LayOut(
        FloorDraft draft, int floor, Rectangle space, bool isMirrored = false, bool isUpsideDown = false)
    {
        // Always the same sub-seed, so a layout that was tried is the one that is used.
        SeededRandom random = SeededRandom.ForRoom(_seed, GenerationStage.Layout, floor);
        FloorLayout? layout = draft.LayOut(random, GetSplitter(floor), space, isMirrored, isUpsideDown);
        return layout is not null && (floor != 0 || layout.HasPlaceForEntrance(_rules)) ? layout : null;
    }

    /// <summary>Whether all floors work together at a size of the largest one, if this draft is used.</summary>
    /// <param name="spaceIndex">Which space inside the largest floor the others go in.</param>
    // A floor that cannot hold its own stairs and ladders is found first, because lining all floors up takes long.
    public bool CanStack(FloorDraft draft, int floor, Size size, int spaceIndex) =>
        (floor == LargestFloor || !GetSplitter(floor).SharesWalls || CanHoldLinks(draft, floor))
        && StackAll(new Dictionary<int, FloorDraft>(Drafts) { [floor] = draft }, size, spaceIndex) is not null;

    /// <summary>Whether a floor on its own at its smallest has a place for all of its stairs and ladders.</summary>
    private bool CanHoldLinks(FloorDraft draft, int floor) =>
        LayOut(draft, floor, new Rectangle(Point.Empty, draft.GetNeededSize())) is { } layout
        && Stack.HasPlaceForLinks(new FloorStack.Placed(new() { [floor] = layout }, []), floor);

    /// <summary>
    /// Lays the largest floor out, and puts all others over it at their smallest. So it can only get a size where the
    /// stairs and ladders of all floors still line up.
    /// </summary>
    /// <returns>Null if there is no way.</returns>
    public FloorStack.Placed? StackAll(Dictionary<int, FloorDraft> drafts, Size size, int spaceIndex)
    {
        FloorDraft largest = drafts[LargestFloor];

        if (LayOut(largest, LargestFloor, new Rectangle(Point.Empty, size)) is not { } layout)
        {
            return null;
        }

        FloorStack.Placed placed = new(new() { [LargestFloor] = layout }, []);
        return Stack.HasPlaceForLinks(placed, LargestFloor)
            ? StackRest(drafts, placed, largest.GetOutline(size).FloorSpaces[spaceIndex], null, Size.Empty)
            : null;
    }

    /// <summary>
    /// Puts one floor over the ones that are done, and every floor after it at its smallest. Two floors with corridors
    /// are not put over each other here.
    /// </summary>
    /// <param name="space">Where the floors have to stay inside.</param>
    /// <param name="next">The floor that gets this size. Null if all have their smallest.</param>
    /// <returns>Null if there is no way.</returns>
    public FloorStack.Placed? StackRest(
        Dictionary<int, FloorDraft> drafts, FloorStack.Placed done, Rectangle space, int? next, Size size)
    {
        List<int> linked = Floors
            .Where(floor => !done.Layouts.ContainsKey(floor) && drafts.ContainsKey(floor) && Stack.Links(floor, GetNeighbor(floor)))
            .ToList();

        // Always the same sub-seeds, so a floor that worked at its smallest here still does when it is finished.
        for (int i = 0; i < StackTries; i++)
        {
            FloorStack.Placed placed = done.Copy();

            if (linked.TrueForAll(floor => Stack.TryAdd(
                    placed, floor, GetNeighbor(floor), floor == next ? size : drafts[floor].GetNeededSize(), space,
                    SeededRandom.ForRoom(_seed, GenerationStage.LinkPlaces, floor * StackTries + i),
                    (place, isMirrored, isUpsideDown) => LayOut(drafts[floor], floor, place, isMirrored, isUpsideDown)))
                && placed.Layouts.Keys.All(floor => Stack.HasPlaceForLinks(placed, floor)))
            {
                return placed;
            }
        }

        return null;
    }

    /// <summary>Lets half of the rooms and passages of a floor grow, or all of them until none can.</summary>
    /// <param name="space">What the floor has to fit in.</param>
    public void GrowRooms(SeededRandom random, FloorDraft draft, int floor, Size space, bool isUntilFull)
    {
        // Where rooms share walls, a room that grows can make others longer too, but not longer than their ranges.
        int excess = GetExcess(draft, floor);
        draft.Grow(random, isUntilFull, () => draft.FitsIn(space) && GetExcess(draft, floor) <= excess);
    }

    /// <summary>Halves the space that the rooms of a floor do not use.</summary>
    public Size HalveSpare(FloorDraft draft, int floor, Size space)
    {
        Size used = draft.GetNeededSize();
        return KeepProportions(floor, used + (space - used) / 2, space);
    }

    /// <summary>Keeps a floor at the proportions of the type where there is space for it.</summary>
    public Size KeepProportions(int floor, Size size, Size largest)
    {
        // They are meant for the map. A smaller floor where rooms share walls would only stretch its rooms.
        if (floor != LargestFloor && GetSplitter(floor).SharesWalls)
        {
            return size;
        }

        while (true)
        {
            Size better = new[] { size + new Size(1, 0), size + new Size(0, 1) }
                .Where(next => next.Width <= largest.Width && next.Height <= largest.Height)
                .Where(next => _rules.GetLengthMiss(next) < _rules.GetLengthMiss(size))
                .FirstOrDefault();

            if (better.IsEmpty)
            {
                return size;
            }

            size = better;
        }
    }

    /// <summary>
    /// How many squares the rooms of a floor are over their ranges at its smallest size. Only rooms that share walls
    /// can be.
    /// </summary>
    /// <param name="more">Something that has to fit too.</param>
    public int GetExcess(FloorDraft draft, int floor, params SpaceNeed[] more) => GetSplitter(floor).SharesWalls
        ? draft.GetExcess(_rules, GetSmallestSize(draft, floor, more))
        : 0;

    public Size GetSmallestSize(FloorDraft draft, int floor, params SpaceNeed[] more) =>
        KeepProportions(floor, draft.GetNeededSize(more), StartSize);

    /// <summary>Puts all finished floors and the stairs between them in a plan.</summary>
    public void AddTo(MapPlan plan, FloorStack.Placed placed)
    {
        foreach (int floor in Floors)
        {
            FloorLayout layout = placed.Layouts[floor];

            foreach ((PlannedRoom room, RoomPlace place) in layout.Rooms)
            {
                place.Fill(room);
            }

            if (layout.Hallway is { } hallway)
            {
                hallway.Floor = floor;
                plan.Hallways.Add(hallway);
            }

            plan.Paddings.AddRange(layout.Paddings.Select(bounds => new PlannedPadding { Floor = floor, Bounds = bounds }));
            layout.Corridors.ForEach(corridor => corridor.Floor = floor);
            plan.Corridors.AddRange(layout.Corridors);
        }

        Stack.AddStairs(plan, placed);
        plan.Rooms = _chooser.Rooms.Where(room => !room.IsPadding).OrderBy(room => room.Id).ToList();
        plan.Paddings.AddRange(_chooser.Rooms.Where(room => room.IsPadding)
            .Select(room => new PlannedPadding { Floor = room.Floor, Bounds = room.Bounds }));
    }
}
