using System.Drawing;

namespace DungeonGenerator;

/// <summary>Rolls the target size of each room and the size of each floor. Planning steps 5 and 6.</summary>
[Obsolete(OldWorkflow.Message)]
internal static class SizePlanner
{
    /// <summary>
    /// Gives every room a target size as its bounds. It is only used to share out the space,
    /// so the layout replaces it with the real position and size.
    /// </summary>
    [Obsolete(OldWorkflow.Message)]
    public static void RollTargetSizes(long seed, TypeRules rules, List<PlannedRoom> rooms) => rooms.ForEach(room =>
        RollTargetSize(SeededRandom.ForRoom(seed, GenerationStage.RoomSizes, room.Id), rules, room));

    /// <summary>The map size is filled in on the settings if it is not set.</summary>
    /// <returns>The map size. It can grow in the directions the caller did not set.</returns>
    [Obsolete(OldWorkflow.Message)]
    public static GrowingSize ChooseMapSize(
        long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, List<PlannedRoom> rooms)
    {
        int largestFloor = settings.LargestFloorLevel!.Value;
        List<PlannedRoom> onLargestFloor = rooms.Where(room => room.Floor == largestFloor).ToList();

        bool isWidthSet = settings.MapHorizontalSize is not null;
        bool isHeightSet = settings.MapVerticalSize is not null;
        RollMapSize(seed, settings, rules, workflows.Get(largestFloor), onLargestFloor);
        Size size = new(settings.MapHorizontalSize!.Value, settings.MapVerticalSize!.Value);
        return new GrowingSize(rules, size, isWidthSet, isHeightSet, null);
    }

    /// <summary>Works out the size of a floor that is not the largest one.</summary>
    /// <param name="limits">The floor has to fit in one of these.</param>
    // The spec does not say which proportions these floors have. They follow LengthToWidth like the map.
    [Obsolete(OldWorkflow.Message)]
    public static GrowingSize PlanSmallerFloor(
        long seed, TypeRules rules, FloorWorkflow workflow, List<PlannedRoom> onFloor, int floor, List<Rectangle> limits)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.MapSize, floor);
        Size? size = RollSize(random, rules, workflow, onFloor, workflow.GetFloorArea(onFloor), limits);

        // Rooms with targets that are too large for the limits get all the space there is.
        Size largest = limits.MaxBy(limit => limit.Width * limit.Height).Size;
        return new GrowingSize(rules, size ?? largest, false, false, limits);
    }

    /// <summary>Whether a floor of this size fits in one of the limits.</summary>
    [Obsolete(OldWorkflow.Message)]
    public static bool Fits(Size size, List<Rectangle>? limits) =>
        limits is null || limits.Any(limit => size.Width <= limit.Width && size.Height <= limit.Height);

    /// <summary>Rolls a size with the short side as the width. The layout decides which way the room lies.</summary>
    [Obsolete(OldWorkflow.Message)]
    public static void RollTargetSize(SeededRandom random, TypeRules rules, PlannedRoom room)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        int highestShortSide = Math.Min(rule.ShortSide.Max!.Value, rule.LongSide.Max!.Value);
        int shortSide = random.NextInt(rule.ShortSide.Min!.Value, highestShortSide);
        int longSide = random.NextInt(Math.Max(shortSide, rule.LongSide.Min!.Value), rule.LongSide.Max.Value);
        room.Bounds = new Rectangle(0, 0, shortSide, longSide);
    }

    [Obsolete(OldWorkflow.Message)]
    private static void RollMapSize(
        long seed, GenerationSettings settings, TypeRules rules, FloorWorkflow workflow, List<PlannedRoom> onLargestFloor)
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.MapSize);
        int area = workflow.PlanMapArea(random, onLargestFloor);

        if (settings.MapHorizontalSize is null && settings.MapVerticalSize is null)
        {
            Size size = RollSize(random, rules, workflow, onLargestFloor, area, null)!.Value;
            settings.MapHorizontalSize = size.Width;
            settings.MapVerticalSize = size.Height;
        }

        settings.MapHorizontalSize ??=
            GetOtherSide(rules, workflow, onLargestFloor, area, settings.MapVerticalSize!.Value);
        settings.MapVerticalSize ??=
            GetOtherSide(rules, workflow, onLargestFloor, area, settings.MapHorizontalSize.Value);
    }

    /// <summary>Rolls between the sizes with this area that are closest to LengthToWidth. Null if none is within the limits.</summary>
    [Obsolete(OldWorkflow.Message)]
    private static Size? RollSize(
        SeededRandom random, TypeRules rules, FloorWorkflow workflow, List<PlannedRoom> onFloor, int area,
        List<Rectangle>? limits)
    {
        int narrowest = workflow.GetNarrowest(onFloor);

        // Every way to shape a floor of this area, from the narrowest to a square, lying and standing.
        List<Size> sizes = Enumerable.Range(narrowest, area)
            .Select(width => new Size(width, GetOtherSide(rules, workflow, onFloor, area, width)))
            .TakeWhile(size => size.Width == narrowest || size.Width <= size.Height)
            .SelectMany(size => new[] { size, new Size(size.Height, size.Width) })
            .Where(size => Fits(size, limits))
            .ToList();

        if (sizes.Count == 0)
        {
            return null;
        }

        int closest = sizes.Min(size => rules.GetLengthMiss(size));
        return random.Pick(sizes.Where(size => rules.GetLengthMiss(size) == closest).ToList());
    }

    /// <summary>How long the other side has to be for this area, and for each single room at its smallest.</summary>
    [Obsolete(OldWorkflow.Message)]
    private static int GetOtherSide(
        TypeRules rules, FloorWorkflow workflow, List<PlannedRoom> onFloor, int area, int side)
    {
        int narrowest = workflow.GetNarrowest(onFloor);
        int shortest = Math.Max(narrowest, onFloor.Max(room => rules.GetRoom(room.Purpose).LongSide.Min!.Value));
        int wall = workflow.UncountedWalls;
        int other = DivideRoundingUp(area, Math.Max(1, side - wall)) + wall;
        return Math.Max(other, side < shortest ? shortest : narrowest);
    }

    [Obsolete(OldWorkflow.Message)]
    public static int DivideRoundingUp(int value, int divisor) => (value + divisor - 1) / divisor;
}
