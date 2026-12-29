using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts furniture in the rooms and hallways of a finished plan, after the windows. It is the same for every kind of
/// floor, and does not change anything else in the plan.
/// </summary>
/// <param name="objects">The items of Objects.json by their ID.</param>
internal sealed class FurniturePlacingService(
    long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, MapPlan plan)
{
    /// <summary>The required objects that did not fit.</summary>
    public List<string> Warnings { get; } = [];

    public void PlaceFurniture()
    {
        foreach (PlannedRoom room in plan.Rooms)
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            FurnishedRoom place = new(
                objects, SquareGeometry.GetFloor(room.Squares), plan.GetStairs(room.Floor), room.Connections, room.Windows);
            room.Objects = Fill(place, rule.Objects, rule.Fullness, room.Id, $"{room.Purpose} {room.Id}");
        }

        for (int index = 0; index < plan.Hallways.Count; index++)
        {
            PlannedCorridor hallway = plan.Hallways[index];
            FurnishedRoom place = new(
                objects, hallway.Squares, plan.GetStairs(hallway.Floor), hallway.Connections, hallway.Windows);

            // Hallways have no ID. Theirs are negative, so they are never the same as those of rooms.
            hallway.Objects = Fill(
                place, rules.HallwayObjects, rules.HallwayFullness, -1 - index, $"A hallway on floor {hallway.Floor}");
        }
    }

    /// <summary>Places what is required, and then more until the room is as full as it should be.</summary>
    /// <param name="id">Gives the room or hallway its own sub-seed.</param>
    /// <param name="name">What a warning calls the room.</param>
    private List<PlannedObject> Fill(FurnishedRoom room, List<ObjectEntry> entries, IntRange fullness, int id, string name)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Furniture, id);

        Dictionary<ObjectEntry, int> counts = [];

        // Clutter has its own step after the furniture.
        foreach (ObjectEntry entry in entries.Where(entry =>
            entry.AnyOf.TrueForAll(item => objects[item].Layer == ObjectLayer.Furniture)))
        {
            counts[entry] = PlaceRequired(room, entry, random, name);
        }

        AddOptional(room, counts, fullness, random);
        return room.Objects;
    }

    /// <returns>How many were placed.</returns>
    private int PlaceRequired(FurnishedRoom room, ObjectEntry entry, SeededRandom random, string name)
    {
        int required = entry.Count.Min ?? 0;

        for (int count = 0; count < required; count++)
        {
            if (FindPlace(room, entry, random) is not { } place)
            {
                Warnings.Add($"{name} has {count} instead of {required} {string.Join(" or ", entry.AnyOf)}, "
                    + "because there is no place for more.");
                return count;
            }

            room.Add(place);
        }

        return required;
    }

    /// <summary>Rolls how full the room gets, and adds objects by weight until the next one would be too much.</summary>
    /// <param name="counts">How many objects of each entry the room has.</param>
    private void AddOptional(FurnishedRoom room, Dictionary<ObjectEntry, int> counts, IntRange fullness, SeededRandom random)
    {
        int min = fullness.Min ?? 0;
        int max = fullness.Max ?? min;
        int covered = room.CoveredSquares * 100 / room.FloorSquares;

        // Only required objects can take a room over its maximum.
        if (covered >= max)
        {
            return;
        }

        int maxSquares = random.NextInt(Math.Max(min, covered), max) * room.FloorSquares / 100;
        List<ObjectEntry> entries = counts.Keys.Where(entry => entry.Weight > 0).ToList();

        while (room.CoveredSquares < maxSquares)
        {
            entries.RemoveAll(entry => counts[entry] >= entry.Count.Max);

            if (entries.Count == 0)
            {
                return;
            }

            ObjectEntry picked = random.PickWeighted(entries, entry => entry.Weight);

            if (FindPlace(room, picked, random) is not { } place)
            {
                entries.Remove(picked);
                continue;
            }

            if (room.CoveredSquares + place.Squares.Count > maxSquares)
            {
                return;
            }

            room.Add(place);
            counts[picked]++;
        }
    }

    /// <summary>
    /// Finds the best place for an object of a rolled kind and size. If it does not fit, smaller sizes are tried first,
    /// and then the other kinds of the entry.
    /// </summary>
    private static FurniturePlace? FindPlace(FurnishedRoom room, ObjectEntry entry, SeededRandom random)
    {
        string rolled = random.Pick(entry.AnyOf);
        int smallest = entry.Size.Min ?? 1;
        int size = random.NextInt(smallest, entry.Size.Max ?? smallest);

        return (from item in entry.AnyOf.OrderBy(item => item != rolled)
                from less in Enumerable.Range(0, size - smallest + 1)
                select room.FindPlace(item, size - less, random)).FirstOrDefault(place => place is not null);
    }
}
