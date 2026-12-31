using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Finds a use for the virtual rooms of one floor: the space that no room may take. Planning step 13, once all floors
/// have their stairs. <see cref="Fill"/> runs on every floor before <see cref="CutOffRest"/> does.
/// </summary>
internal sealed class VirtualRooms(long seed, TypeRules rules, MapDraft map, FloorStack stack, int floor)
{
    /// <summary>How many decoys a floor can get on top of the rolled ones.</summary>
    private const int MostDecoys = 2;

    private readonly SeededRandom _random = SeededRandom.ForRoom(seed, GenerationStage.VirtualRooms, floor);

    /// <summary>Adds decoys with the size of a secret room. Nothing on the floor is moved for them.</summary>
    public void Fill()
    {
        List<RoomRules> secrets = rules.Rooms.Where(rule => rule.IsSecret && map.Rooms.CanBeOn(rule, floor)).ToList();

        for (int i = 0; i < MostDecoys; i++)
        {
            TryAdd(secrets, _ => true, (layout, _, place) => layout with { Paddings = [.. layout.Paddings, place] });
        }
    }

    /// <summary>
    /// Cuts off what is left. What cannot be cut off becomes solid wall: the parts with another floor over or under them,
    /// and those with rooms or solid wall all around them.
    /// </summary>
    public void CutOffRest(List<string> warnings)
    {
        FloorLayout layout = stack.Layouts[floor];
        HashSet<Point> covered = [.. stack.Layouts.Where(other => other.Key != floor).SelectMany(other => GetCovered(other.Value))];

        // The space that is left can reach further than the rooms, so the whole floor is searched.
        Rectangle space = SquareGeometry.GetBounds([.. layout.Built, .. layout.Virtual]);
        HashSet<Point> outside = SquareGeometry.GetOutside([.. layout.Built, .. layout.Virtual.Where(covered.Contains)], space);
        HashSet<Point> solid = [.. layout.Virtual.Where(square => !outside.Contains(square))];

        if (solid.Count < layout.Virtual.Count)
        {
            warnings.Add($"A part of floor {floor} was cut off, so its shape can be irregular.");
        }

        stack.Layouts[floor] = layout with { Space = [], Solid = solid };
    }

    /// <summary>Every square that a floor covers, closed gaps between its rooms included.</summary>
    private static IEnumerable<Point> GetCovered(FloorLayout layout) =>
        SquareGeometry.GetSquares([SquareGeometry.GetBounds(layout.Built)]).Except(SquareGeometry.GetOutside(layout.Built));

    /// <summary>At most one hall in each virtual room, with space for a door to an open room or hallway.</summary>
    // We do not use this right now, because only about 1 of 9,500 maps got a hall from it, but we do not want to delete it
    // yet. To use it again, call it in Fill before the decoys are added.
    [Obsolete("Not used right now. Only about 1 of 9,500 maps got a hall from it.")]
    private void AddHalls()
    {
        List<Area> open = stack.Layouts[floor].GetAreas(rules).Where(area => area.IsOpen).ToList();
        HashSet<Point> links = [.. stack.GetLinks(floor).SelectMany(link => link.Squares)];

        // A dead end only counts as open while it is alone on its floor. With a hall, its ladder would be in a dead end.
        if (open.Exists(area => area.Room is { } room && !rules.GetRoom(room.Purpose).PassThrough && area.Floor.Overlaps(links)))
        {
            return;
        }

        HashSet<Point> besideDoors = [.. open.SelectMany(area => area.Floor).Except(links)];

        foreach (HashSet<Point> virtualRoom in SquareGeometry.GetPieces(stack.Layouts[floor].Virtual))
        {
            List<RoomRules> halls = rules.Rooms
                .Where(rule => rule is { IsHall: true, IsSecret: false } && CanAdd(rule)).ToList();

            PlannedRoom room = new() { Id = map.Rooms.All.Max(other => other.Id) + 1, Floor = floor };

            if (TryAdd(halls, place => virtualRoom.Contains(place.Location + new Size(1, 1)) && HasDoor(place), AddHall))
            {
                map.Rooms.All.Add(room);
            }

            FloorLayout AddHall(FloorLayout layout, RoomRules hall, Rectangle place)
            {
                room.Purpose = hall.Purpose;
                return layout with { Rooms = new(layout.Rooms) { [room] = RoomPlace.FromPieces([place]) } };
            }
        }

        bool CanAdd(RoomRules rule) => map.Rooms.CanBeOn(rule, floor)
            && !(map.Rooms.GetRooms(floor).Count(room => room.Purpose == rule.Purpose) >= rule.MaxPerFloor);

        bool HasDoor(Rectangle place) => SquareGeometry.GetPlacesForDoors(
            SquareGeometry.GetSquares([Rectangle.Inflate(place, -1, -1)]), besideDoors.Contains).Any();
    }

    /// <summary>
    /// Adds one of the rooms that fit in a virtual room, each equally likely. It is as large as possible, and shares as
    /// many walls as possible, so it does not split what is left more than needed.
    /// </summary>
    /// <param name="canBeAt">Whether a place can be used.</param>
    /// <param name="add">The floor with a room in a place.</param>
    private bool TryAdd(
        List<RoomRules> options, Func<Rectangle, bool> canBeAt, Func<FloorLayout, RoomRules, Rectangle, FloorLayout> add)
    {
        FloorLayout layout = stack.Layouts[floor];

        foreach (RoomRules rule in options.OrderBy(_ => _random.NextUInt64()).ToList())
        {
            foreach (Size size in RoomPiece.GetSizesInRange(rule).OrderByDescending(RoomPiece.GetArea).ThenBy(_ => _random.NextUInt64()))
            {
                // The way into the map must keep its place.
                FloorLayout? next = layout.FindVirtualPlaces(size).Where(canBeAt)
                    .OrderByDescending(CountSharedWalls).ThenBy(_ => _random.NextUInt64())
                    .Select(place => add(layout, rule, place)).FirstOrDefault(added => stack.CanHold(floor, added));

                if (next is not null)
                {
                    stack.Layouts[floor] = next;
                    return true;
                }
            }
        }

        return false;

        int CountSharedWalls(Rectangle place) => SquareGeometry.GetSquares([place]).Count(layout.Built.Contains);
    }
}
