using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts lights in the rooms and hallways of a plan, after the furniture. Each room is divided into zones, and each zone
/// gets one light at most. Only a ceiling light that likes the middle can go outside the zone that rolled it, also into one
/// that already has a light. How far a light shines is not calculated.
/// </summary>
/// <param name="furnished">The rooms of the plan and then its hallways, as the furniture left them.</param>
internal sealed class LightPlacingService(long seed, TypeRules rules, List<FurnishedRoom> furnished)
{
    /// <summary>The fewest steps between two lights.</summary>
    private const int MinDistance = 3;

    /// <summary>The rooms that should have a light but got none.</summary>
    public List<string> Warnings { get; } = [];

    public void PlaceLights()
    {
        foreach (FurnishedRoom room in furnished)
        {
            RoomRules rule = rules.GetRules(room.Space);
            AddLights(room, rule.Lights, rule.LightCoverage);
        }
    }

    private void AddLights(FurnishedRoom room, List<ObjectEntry> entries, IntRange coverage)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Lights, room.Id);
        int min = coverage.Min ?? 0;
        int percent = random.NextInt(min, coverage.Max ?? min);

        if (percent == 0)
        {
            return;
        }

        // Rounded up.
        int wanted = (room.SquareCount * percent + 99) / 100;
        Dictionary<ObjectEntry, int> counts = entries.ToDictionary(entry => entry, _ => 0);

        // Furniture can give a zone its light before its turn.
        HashSet<Point> lit = [.. room.LightSquares];
        List<HashSet<Point>> zones = ZoneSplitter.Split(room.Space.Squares, wanted).Where(zone => !zone.Overlaps(lit)).ToList();
        int left = zones.Count;

        foreach (HashSet<Point> zone in zones.OrderBy(_ => random.NextUInt64()))
        {
            // If a zone rolls a ceiling light that goes to another zone, it still gets its own, as long as any are left.
            while (left > 0 && !zone.Overlaps(room.LightSquares)
                && FindPlace(room, zone, GetAvailable(), random) is (ObjectEntry entry, FurniturePlace place))
            {
                room.Add(place);
                counts[entry]++;
                left--;
            }
        }

        if (min > 0 && !room.LightSquares.Any())
        {
            Warnings.Add($"{room.Name} has no light, because there is no place for one.");
        }

        List<ObjectEntry> GetAvailable() => entries.Where(entry => entry.Weight > 0 && !(counts[entry] >= entry.Count.Max)).ToList();
    }

    /// <summary>
    /// Picks a kind of light that has a place in the zone, and then the place it likes best. Between equal places, chance
    /// decides.
    /// </summary>
    /// <returns>Null if no light has a place.</returns>
    private (ObjectEntry Entry, FurniturePlace Place)? FindPlace(
        FurnishedRoom room, HashSet<Point> zone, List<ObjectEntry> entries, SeededRandom random)
    {
        List<Point> lights = room.LightSquares.ToList();
        var options = (from entry in entries
                       from choice in entry.Choices
                       let places = room.GetLightPlaces(choice.Item, zone).Where(option => IsFarEnough(option.Place)).ToList()
                       where places.Count > 0
                       select (Entry: entry, Choice: choice, Places: places)).ToLookup(option => option.Entry);

        if (options.Count == 0)
        {
            return null;
        }

        ObjectEntry picked = random.PickWeighted(options.Select(option => option.Key).ToList(), entry => entry.Weight);
        FurniturePlace best = random.PickWeighted(options[picked].ToList(), option => option.Choice.Weight).Places
            .OrderByDescending(option => option.Points).ThenBy(_ => random.NextUInt64()).First().Place;
        return (picked, best);

        bool IsFarEnough(FurniturePlace place) => place.Squares.TrueForAll(square =>
            lights.TrueForAll(light => SquareGeometry.GetDistance(square, light) >= MinDistance));
    }
}
