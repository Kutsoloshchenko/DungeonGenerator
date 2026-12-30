using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts lights in the rooms and hallways of a plan, after the furniture. Each room is divided into zones, and each zone
/// gets one light at most. How far a light shines is not calculated.
/// </summary>
/// <param name="furnished">The rooms of the plan and then its hallways, as the furniture left them.</param>
internal sealed class LightPlacingService(
    long seed, TypeRules rules, MapPlan plan, List<FurnishedRoom> furnished)
{
    /// <summary>The fewest steps between two lights.</summary>
    private const int MinDistance = 3;

    /// <summary>The rooms that should have a light but got none.</summary>
    public List<string> Warnings { get; } = [];

    public void PlaceLights()
    {
        foreach ((PlannedRoom room, FurnishedRoom place) in plan.Rooms.Zip(furnished))
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            room.Lights = AddLights(place, room.Squares, rule.Lights, rule.LightCoverage);
        }

        foreach ((PlannedCorridor hallway, FurnishedRoom place) in plan.Hallways.Zip(furnished.Skip(plan.Rooms.Count)))
        {
            hallway.Lights = AddLights(place, hallway.Squares, rules.HallwayLights, rules.HallwayLightCoverage);
        }
    }

    private List<PlannedObject> AddLights(FurnishedRoom room, HashSet<Point> squares, List<ObjectEntry> entries, IntRange coverage)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Lights, room.Id);
        int min = coverage.Min ?? 0;
        int percent = random.NextInt(min, coverage.Max ?? min);

        if (percent == 0)
        {
            return [];
        }

        // Rounded up.
        int wanted = (squares.Count * percent + 99) / 100;
        Dictionary<ObjectEntry, int> counts = entries.ToDictionary(entry => entry, _ => 0);

        // Only furniture can give a zone its light before its turn.
        HashSet<Point> lit = [.. room.LightSquares];

        foreach (HashSet<Point> zone in ZoneSplitter.Split(squares, wanted)
            .Where(zone => !zone.Overlaps(lit)).OrderBy(_ => random.NextUInt64()))
        {
            List<ObjectEntry> available = entries.Where(entry => !(counts[entry] >= entry.Count.Max)).ToList();

            if (FindPlace(room, zone, available, random) is (ObjectEntry entry, FurniturePlace place))
            {
                room.Add(place);
                counts[entry]++;
            }
        }

        if (min > 0 && !room.LightSquares.Any())
        {
            Warnings.Add($"{room.Name} has no light, because there is no place for one.");
        }

        return room.Lights;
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
                       from item in entry.AnyOf
                       let places = room.GetLightPlaces(item, zone).Where(option => IsFarEnough(option.Place)).ToList()
                       where places.Count > 0
                       select (Entry: entry, Places: places)).ToLookup(option => option.Entry, option => option.Places);

        if (options.Count == 0)
        {
            return null;
        }

        ObjectEntry picked = random.PickWeighted(options.Select(option => option.Key).ToList(), entry => entry.Weight);
        FurniturePlace best = random.Pick(options[picked].ToList())
            .OrderByDescending(option => option.Points).ThenBy(_ => random.NextUInt64()).First().Place;
        return (picked, best);

        bool IsFarEnough(FurniturePlace place) => place.Squares.TrueForAll(square =>
            lights.TrueForAll(light => SquareGeometry.GetDistance(square, light) >= MinDistance));
    }
}
