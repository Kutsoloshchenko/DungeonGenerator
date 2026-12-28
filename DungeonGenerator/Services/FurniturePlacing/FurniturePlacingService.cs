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

        // Clutter has its own step after the furniture.
        entries = entries.Where(entry => entry.AnyOf.TrueForAll(item => objects[item].Layer == ObjectLayer.Furniture)).ToList();
        Dictionary<ObjectEntry, int> counts = entries.ToDictionary(entry => entry, _ => 0);

        foreach (ObjectEntry entry in entries)
        {
            int required = entry.Count.Min ?? 0;

            while (counts[entry] < required && TryPlace(room, entry, random))
            {
                counts[entry]++;
            }

            if (counts[entry] < required)
            {
                Warnings.Add($"{name} has {counts[entry]} instead of {required} {string.Join(" or ", entry.AnyOf)}, "
                    + "because there is no place for more.");
            }
        }

        int minFullness = fullness.Min ?? 0;
        int percent = random.NextInt(minFullness, fullness.Max ?? minFullness);
        entries.RemoveAll(entry => entry.Weight == 0);

        while (room.CoveredSquares * 100 < percent * room.FloorSquares)
        {
            entries.RemoveAll(entry => counts[entry] >= entry.Count.Max);

            if (entries.Count == 0)
            {
                break;
            }

            ObjectEntry picked = random.PickWeighted(entries, entry => entry.Weight);

            if (TryPlace(room, picked, random))
            {
                counts[picked]++;
            }
            else
            {
                entries.Remove(picked);
            }
        }

        return room.Objects;
    }

    /// <summary>
    /// Places one object of a rolled kind and size. If it does not fit, smaller sizes are tried first, and then the other
    /// kinds of the entry.
    /// </summary>
    private bool TryPlace(FurnishedRoom room, ObjectEntry entry, SeededRandom random)
    {
        string rolled = random.Pick(entry.AnyOf);
        int smallest = entry.Size.Min ?? 1;
        int size = random.NextInt(smallest, entry.Size.Max ?? smallest);

        return entry.AnyOf.OrderBy(item => item != rolled).Any(item =>
            Enumerable.Range(0, size - smallest + 1).Any(less => room.TryAdd(item, size - less, random)));
    }
}
