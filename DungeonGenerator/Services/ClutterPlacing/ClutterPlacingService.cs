namespace DungeonGenerator;

/// <summary>
/// Puts clutter in the rooms and hallways of a plan, after the lights. First on the tables, and then on the floor.
/// </summary>
/// <param name="objects">The items of Objects.json by their ID.</param>
/// <param name="furnished">The rooms of the plan and then its hallways, as the lights left them.</param>
internal sealed class ClutterPlacingService(
    long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, List<FurnishedRoom> furnished)
{
    public void PlaceClutter()
    {
        foreach (FurnishedRoom room in furnished)
        {
            RoomRules rule = rules.GetRules(room.Space);
            AddClutter(room, rule.Clutter, rule.ClutterFullness);
        }
    }

    private void AddClutter(FurnishedRoom room, List<ObjectEntry> entries, IntRange fullness)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Clutter, room.Id);
        int min = fullness.Min ?? 0;
        int percent = random.NextInt(min, fullness.Max ?? min);
        ILookup<bool, ObjectEntry> byPlace = entries.Where(entry => entry.Weight > 0)
            .ToLookup(entry => entry.Choices.TrueForAll(choice => objects[choice.Item].StandsOn.Count > 0));

        Fill(room, byPlace[true].ToList(), percent, random);
        Fill(room, byPlace[false].ToList(), percent, random);
    }

    /// <summary>Adds clutter by weight until it covers its part of the squares that it can use.</summary>
    /// <param name="entries">Only the ones for tables, or only the ones for the floor.</param>
    private static void Fill(FurnishedRoom room, List<ObjectEntry> entries, int percent, SeededRandom random)
    {
        int usable = entries.SelectMany(entry => entry.Choices).SelectMany(choice => room.GetFree(choice.Item)).Distinct().Count();

        // Rounded up.
        int left = (usable * percent + 99) / 100;

        while (left > 0 && entries.Count > 0)
        {
            ObjectEntry picked = random.PickWeighted(entries, entry => entry.Weight);
            List<ObjectChoice> choices = [.. picked.Choices];
            FurniturePlace? place = null;

            while (place is null && choices.Count > 0)
            {
                ObjectChoice rolled = random.PickWeighted(choices, choice => choice.Weight);
                place = room.FindPlace(rolled.Item, 1, random);
                choices.Remove(rolled);
            }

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
