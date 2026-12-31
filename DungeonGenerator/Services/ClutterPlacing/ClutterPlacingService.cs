namespace DungeonGenerator;

/// <summary>
/// Puts clutter in the rooms and hallways of a plan, after the lights. First on the tables, and then on the floor.
/// </summary>
/// <param name="objects">The items of Objects.json by their ID.</param>
/// <param name="furnished">The rooms of the plan and then its hallways, as the lights left them.</param>
internal sealed class ClutterPlacingService(
    long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, MapPlan plan, List<FurnishedRoom> furnished)
{
    public void PlaceClutter()
    {
        foreach ((PlannedRoom room, FurnishedRoom place) in plan.Rooms.Zip(furnished))
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            room.Clutter = AddClutter(place, rule.Clutter, rule.ClutterFullness);
        }

        foreach ((PlannedCorridor hallway, FurnishedRoom place) in plan.Hallways.Zip(furnished.Skip(plan.Rooms.Count)))
        {
            hallway.Clutter = AddClutter(place, rules.HallwayClutter, rules.HallwayClutterFullness);
        }
    }

    private List<PlannedObject> AddClutter(FurnishedRoom room, List<ObjectEntry> entries, IntRange fullness)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Clutter, room.Id);
        int min = fullness.Min ?? 0;
        int percent = random.NextInt(min, fullness.Max ?? min);
        ILookup<bool, ObjectEntry> byPlace = entries.Where(entry => entry.Weight > 0)
            .ToLookup(entry => entry.AnyOf.TrueForAll(item => objects[item].StandsOn.Count > 0));

        Fill(room, byPlace[true].ToList(), percent, random);
        Fill(room, byPlace[false].ToList(), percent, random);
        return room.Clutter;
    }

    /// <summary>Adds clutter by weight until it covers its part of the squares that it can use.</summary>
    /// <param name="entries">Only the ones for tables, or only the ones for the floor.</param>
    private static void Fill(FurnishedRoom room, List<ObjectEntry> entries, int percent, SeededRandom random)
    {
        // Rounded up.
        int left = (entries.SelectMany(entry => entry.AnyOf).SelectMany(room.GetFree).Distinct().Count() * percent + 99) / 100;

        while (left > 0 && entries.Count > 0)
        {
            ObjectEntry picked = random.PickWeighted(entries, entry => entry.Weight);
            FurniturePlace? place = picked.AnyOf.OrderBy(_ => random.NextUInt64())
                .Select(item => room.FindPlace(item, 1, random)).FirstOrDefault(place => place is not null);

            if (place is null)
            {
                entries.Remove(picked);
                continue;
            }

            room.Add(place);
            left--;
        }
    }
}
