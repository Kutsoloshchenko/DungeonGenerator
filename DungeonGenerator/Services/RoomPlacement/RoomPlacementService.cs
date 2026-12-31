namespace DungeonGenerator;

/// <summary>
/// Places every room at its smallest size, and then lets the rooms grow while the floors shrink. The floors are not yet
/// over each other.
/// </summary>
/// <param name="warnings">Gets what did not go as asked.</param>
internal sealed class RoomPlacementService(
    long seed, GenerationSettings settings, TypeRules rules, FloorGenerators generators, List<string> warnings)
{
    /// <returns>
    /// The floors before their size is final, and at their final size. The second one is without the floors that
    /// <see cref="CorridorStacker"/> finishes.
    /// </returns>
    public (MapDraft Map, FloorStack Stack) PlaceRooms(MapRooms rooms)
    {
        MapDraft map = new(seed, rules, generators, rooms);
        DraftMaker maker = new(seed, rules, map);
        StairsPlanner stairs = new(seed, rules, map);
        PlanningStep.Run("Choose where the stairs stand", stairs.Choose);
        map.StartSize = PlanningStep.Run("Choose the start size",
            new StartSizeChooser(seed, settings, rules, map, maker).Choose);
        PlanningStep.Run("Place the rooms at their smallest",
            new SmallestPlacer(settings.Type, rules, new ShapeChooser(seed, rules, generators), map, maker, stairs, warnings).Place);
        FloorStack stack = PlanningStep.Run("Grow the rooms and shrink the floors", new FloorGrower(map).GrowAndShrink);
        return (map, stack);
    }
}
