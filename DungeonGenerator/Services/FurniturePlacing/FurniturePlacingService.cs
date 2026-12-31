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

    /// <summary>The filled rooms in the order of the plan, and then the hallways. The lights and clutter are placed in them next.</summary>
    public List<FurnishedRoom> Rooms { get; } = [];

    public void PlaceFurniture()
    {
        foreach (PlannedRoom room in plan.Rooms)
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            FurnishedRoom place = new(
                objects, room.Squares, room.WallSquares, plan.GetStairs(room.Floor), room.Connections, room.Windows)
            {
                Id = room.Id, Name = $"{room.Name} on floor {room.Floor}"
            };
            room.Objects = Fill(place, rule.Objects, rule.Fullness);
        }

        for (int index = 0; index < plan.Hallways.Count; index++)
        {
            PlannedCorridor hallway = plan.Hallways[index];
            FurnishedRoom place = new(
                objects, hallway.Squares, hallway.WallSquares, plan.GetStairs(hallway.Floor), hallway.Connections, hallway.Windows)
            {
                // Hallways have no ID. Theirs are negative, so they are never the same as those of rooms.
                Id = -1 - index, Name = $"{hallway.Name} on floor {hallway.Floor}"
            };
            hallway.Objects = Fill(place, rules.Hallway.Objects, rules.Hallway.Fullness);
        }
    }

    /// <summary>Places what is required, and then more until the room is as full as it should be.</summary>
    private Dictionary<ObjectLayer, List<PlannedObject>> Fill(FurnishedRoom room, List<ObjectEntry> entries, IntRange fullness)
    {
        Rooms.Add(room);
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Furniture, room.Id);

        Dictionary<ObjectEntry, int> counts = [];

        // Pillars and difficult floor are not placed yet, and clutter has its own list.
        foreach (ObjectEntry entry in entries.Where(entry =>
            entry.Choices.TrueForAll(choice => objects[choice.Item].Layer is ObjectLayer.Furniture or ObjectLayer.WallItems)))
        {
            counts[entry] = PlaceRequired(room, entry, random);
        }

        AddOptional(room, counts, fullness, random);
        return room.Objects;
    }

    /// <returns>How many were placed.</returns>
    private int PlaceRequired(FurnishedRoom room, ObjectEntry entry, SeededRandom random)
    {
        int required = entry.Count.Min ?? 0;

        for (int count = 0; count < required; count++)
        {
            if (!PlaceWithChildren(room, entry, int.MaxValue, random))
            {
                Warnings.Add($"{room.Name} has {count} instead of {required} {GetNames(entry)}, "
                    + "because there is no place for more.");
                return count;
            }
        }

        return required;
    }

    /// <summary>Rolls how full the room gets, and adds objects by weight that are small enough for the squares that are left.</summary>
    /// <param name="counts">How many objects of each entry the room has.</param>
    private void AddOptional(FurnishedRoom room, Dictionary<ObjectEntry, int> counts, IntRange fullness, SeededRandom random)
    {
        int min = fullness.Min ?? 0;
        int max = fullness.Max ?? min;
        int covered = room.CoveredSquares * 100 / room.SquareCount;

        // Only required objects can take a room over its maximum.
        if (covered >= max)
        {
            return;
        }

        int limit = random.NextInt(Math.Max(min, covered), max) * room.SquareCount / 100;
        List<ObjectEntry> entries = counts.Keys.Where(entry => entry.Weight > 0).ToList();

        while (room.CoveredSquares < limit)
        {
            int left = limit - room.CoveredSquares;
            entries.RemoveAll(entry => counts[entry] >= entry.Count.Max || GetSmallEnough(entry, left).Count == 0);

            if (entries.Count == 0)
            {
                return;
            }

            ObjectEntry picked = random.PickWeighted(entries, entry => entry.Weight);

            if (PlaceWithChildren(room, picked, limit, random))
            {
                counts[picked]++;
            }
            else
            {
                entries.Remove(picked);
            }
        }
    }

    /// <summary>Places one object of an entry, and then its children beside it.</summary>
    /// <param name="limit">How many squares of the room can be covered at most.</param>
    /// <returns>Whether there was a place for the object, even if there was none for its children.</returns>
    private bool PlaceWithChildren(FurnishedRoom room, ObjectEntry entry, int limit, SeededRandom random)
    {
        if (FindPlace(room, entry, limit - room.CoveredSquares, random) is not (ObjectChoice placed, FurniturePlace parent))
        {
            return false;
        }

        room.Add(parent);

        // Kept for the required children that are not placed yet.
        int reserved = GetSquaresForChildren(placed);

        foreach (ObjectEntry child in placed.Children)
        {
            int required = child.Count.Min ?? 0;
            int wanted = random.NextInt(required, child.Count.Max ?? required);

            for (int count = 0; count < wanted; count++)
            {
                reserved -= count < required ? GetSmallestSize(child) : 0;
                int left = limit - room.CoveredSquares - reserved;

                if (GetSmallestSize(child) > left || FindPlace(room, child, left, random, parent.Squares) is not (_, FurniturePlace place))
                {
                    if (count < required)
                    {
                        Warnings.Add($"{room.Name} has a {parent.Item} with {count} instead of {required} "
                            + $"{GetNames(child)}, because there is no place for more.");
                    }

                    break;
                }

                room.Add(place);
            }
        }

        return true;
    }

    /// <summary>
    /// Finds the best place for an object of a rolled kind and size. If it does not fit, smaller sizes are tried first,
    /// and then the other kinds of the entry.
    /// </summary>
    /// <param name="maxSquares">
    /// For the object and its required children. Larger kinds and sizes are not tried. At least one kind has to be small enough.
    /// </param>
    /// <param name="parent">The squares of the parent, if the object is a child.</param>
    private (ObjectChoice Choice, FurniturePlace Place)? FindPlace(
        FurnishedRoom room, ObjectEntry entry, int maxSquares, SeededRandom random, List<Point>? parent = null)
    {
        List<ObjectChoice> choices = GetSmallEnough(entry, maxSquares);
        ObjectChoice rolled = random.PickWeighted(choices, choice => choice.Weight);
        int smallest = entry.Size.Min ?? 1;
        int size = random.NextInt(
            smallest, Math.Clamp(maxSquares - GetSquaresForChildren(rolled), smallest, entry.Size.Max ?? smallest));

        foreach (ObjectChoice choice in choices.OrderBy(choice => choice != rolled))
        {
            for (int squares = size; squares >= smallest; squares--)
            {
                // Another kind can need more squares for its children than the rolled one.
                if (GetSquares(choice, squares) <= maxSquares && room.FindPlace(choice.Item, squares, random, parent) is { } place)
                {
                    return (choice, place);
                }
            }
        }

        return null;
    }

    /// <summary>The kinds of an entry that need this many squares or fewer, together with their required children.</summary>
    private List<ObjectChoice> GetSmallEnough(ObjectEntry entry, int maxSquares) =>
        entry.Choices.Where(choice => GetSquares(choice, entry.Size.Min ?? 1) <= maxSquares).ToList();

    /// <summary>The fewest squares that the required children of one object need.</summary>
    private int GetSquaresForChildren(ObjectChoice choice) =>
        choice.Children.Sum(child => (child.Count.Min ?? 0) * GetSmallestSize(child));

    private int GetSmallestSize(ObjectEntry entry) => entry.Choices.Min(choice => GetSquares(choice, entry.Size.Min ?? 1));

    /// <summary>The squares of an object and the fewest that its required children need.</summary>
    /// <param name="size">How many squares the object has, if its size is not fixed.</param>
    private int GetSquares(ObjectChoice choice, int size) =>
        (objects[choice.Item].FixedSize is { } known ? known.Width * known.Height : size) + GetSquaresForChildren(choice);

    private static string GetNames(ObjectEntry entry) => string.Join(" or ", entry.Choices.Select(choice => choice.Item));
}
