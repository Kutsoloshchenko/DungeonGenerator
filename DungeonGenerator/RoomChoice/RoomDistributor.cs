namespace DungeonGenerator;

/// <summary>Puts every room on a floor its rules allow. No floor stays empty. Planning step 7.</summary>
internal sealed class RoomDistributor(long seed, string? type, FloorWorkflows workflows, MapRooms rooms, List<string> warnings)
{
    private readonly SeededRandom _random = SeededRandom.ForStage(seed, GenerationStage.RoomFloors);
    private readonly ChosenFloors _floors = rooms.Floors;
    private readonly List<PlannedRoom> _normal = rooms.GetNormal();
    private readonly List<PlannedRoom> _optional = rooms.GetOptional();

    /// <summary>The rooms that already have a floor.</summary>
    private readonly List<PlannedRoom> _placed = [];

    public void Distribute()
    {
        PutRoomsWithoutChoice();
        PutEntrance();
        FillNeeds();

        foreach (PlannedRoom room in _normal.Except(_placed).OrderBy(_optional.Contains).ToList())
        {
            Put(room, PickFloor(_random, room));
        }

        PutSecretRooms();
        PutPaddings();

        // From here on, the order says which rooms go first.
        List<PlannedRoom> ordered = [.. _placed.Except(_optional).Where(room => !room.IsSecret), .. _optional,
            .. rooms.All.Where(room => room.IsSecret)];
        rooms.All.Clear();
        rooms.All.AddRange(ordered);
    }

    private void Put(PlannedRoom room, int floor)
    {
        room.Floor = floor;
        _placed.Add(room);
    }

    /// <summary>Puts the required rooms that can only be on one floor.</summary>
    private void PutRoomsWithoutChoice()
    {
        foreach (PlannedRoom room in _normal.Except(_optional).ToList())
        {
            if (rooms.GetAllowedFloors(room) is [var only])
            {
                Put(room, only);
            }
        }
    }

    /// <summary>Keeps a room for the way into the map, which is on floor 0. The one with the least choice is used.</summary>
    private void PutEntrance()
    {
        PlannedRoom? entrance = _normal.Except(_placed)
            .Where(room => rooms.GetRule(room).HasEntrance && rooms.GetAllowedFloors(room).Contains(0))
            .MinBy(room => rooms.GetAllowedFloors(room).Count);

        if (entrance is not null && !_placed.Exists(room => room.Floor == 0 && rooms.GetRule(room).HasEntrance))
        {
            Put(entrance, 0);
        }
    }

    /// <summary>Gives the largest floor the rooms for its shape, and then one to each empty floor.</summary>
    private void FillNeeds()
    {
        while (rooms.FindNeeds(_floors.Range, _placed) is [var need, .. var otherNeeds])
        {
            // A room that another floor cannot do without is left for that one.
            List<PlannedRoom> left = _normal.Except(_placed).ToList();
            List<PlannedRoom> candidates = left
                .Where(room => rooms.GetAllowedFloors(room).Contains(need.Floor))
                .Where(room => rooms.GetRule(room).PassThrough || !need.IsOpenRoom)
                .Where(room => CanTakeOneMore(need.Floor, room))
                .Where(room => FloorNeed.CountFilled(workflows, _floors.Range, otherNeeds,
                    left.Where(other => other != room).Select(rooms.GetRule),
                    [.. _placed.Select(other => (rooms.GetRule(other), other.Floor)), (rooms.GetRule(room), need.Floor)])
                    == otherNeeds.Count)
                .ToList();
            List<PlannedRoom> required = candidates.Except(_optional).ToList();

            if (candidates.Count == 0)
            {
                throw new ArgumentException($"{type} has too few rooms that can be on floor {need.Floor}.");
            }

            Put(_random.Pick(required.Count > 0 ? required : candidates), need.Floor);
        }
    }

    /// <summary>Fills the hidden floors that the map needs, and then puts the other secret rooms anywhere.</summary>
    private void PutSecretRooms()
    {
        List<PlannedRoom> secrets = rooms.All.Where(room => room is { IsSecret: true, IsPadding: false }).ToList();

        foreach (int floor in _floors.Hidden)
        {
            List<PlannedRoom> left = secrets.Except(_placed).ToList();
            RoomRules rule = workflows.FindForHiddenFloor(left.Select(rooms.GetRule).ToList(), floor, _floors.Range)!;
            Put(left.Find(room => rooms.GetRule(room) == rule)!, floor);
        }

        // Each end can hide one more floor.
        (bool canHideBelow, bool canHideAbove) = (_floors.CanHideBelow, _floors.CanHideAbove);

        foreach (PlannedRoom room in secrets.Except(_placed).ToList())
        {
            (int below, int above) = (_floors.Range.Bottom - 1, _floors.Range.Top + 1);
            RoomRules rule = rooms.GetRule(room);
            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Secrets, room.Id);

            // Each hidden floor is as likely as one of the others. Both are always rolled, so a rerun gives the same.
            bool isBelow = random.NextInt(0, above - below - 1) == 0;
            bool isAbove = random.NextInt(0, above - below - 1) == 0;

            if (isBelow && canHideBelow && workflows.CanBeOn(rule, below))
            {
                canHideBelow = false;
                Put(room, below);
            }
            else if (isAbove && canHideAbove && workflows.CanBeOn(rule, above))
            {
                canHideAbove = false;
                Put(room, above);
            }
            else
            {
                Put(room, PickFloor(random, room));
            }
        }
    }

    private void PutPaddings()
    {
        foreach (PlannedRoom padding in rooms.All.Where(room => room.IsPadding).ToList())
        {
            if (rooms.GetAllowedFloors(padding).Exists(floor => CanTakeOneMore(floor, padding)))
            {
                Put(padding, PickFloor(_random, padding));
                continue;
            }

            rooms.All.Remove(padding);
            warnings.Add("A secret padding was left out, because no floor can have one.");
        }
    }

    /// <summary>Whether MaxPerFloor allows one more room like this on a floor.</summary>
    private bool CanTakeOneMore(int floor, PlannedRoom room) =>
        !(_placed.Count(other => other.Floor == floor && other.Purpose == room.Purpose) >= rooms.GetRule(room).MaxPerFloor);

    /// <summary>Picks a floor that can take one more of this room.</summary>
    private int PickFloor(SeededRandom random, PlannedRoom room)
    {
        List<int> possible = rooms.GetAllowedFloors(room).Where(floor => CanTakeOneMore(floor, room)).ToList();

        // Other floors only get more rooms than the largest floor if there is no other way.
        int onLargest = _placed.Count(other => other.Floor == _floors.Largest);
        List<int> preferred = possible
            .Where(floor => floor == _floors.Largest || _placed.Count(other => other.Floor == floor) < onLargest)
            .ToList();
        return random.Pick(preferred.Count > 0 ? preferred : possible);
    }
}
