namespace DungeonGenerator;

/// <summary>Puts every room on a floor its rules allow. No normal floor stays empty. Planning step 7.</summary>
internal sealed class RoomDistributor(
    long seed, string? type, TypeRules rules, FloorGenerators generators, MapRooms rooms, List<string> warnings)
{
    private readonly SeededRandom _random = SeededRandom.ForStage(seed, GenerationStage.RoomFloors);
    private readonly ChosenFloors _floors = rooms.Floors;
    private readonly List<PlannedRoom> _normal = rooms.GetNormal();
    private readonly List<PlannedRoom> _optional = rooms.GetOptional();

    /// <summary>The rooms that already have a floor.</summary>
    private readonly List<PlannedRoom> _placed = [];

    /// <summary>The size each floor should have, compared to the others. Only for the floors that share rooms by space.</summary>
    private readonly Dictionary<int, double> _shares = [];

    public void Distribute()
    {
        RollShares();
        PutRoomsWithoutChoice();
        PutEntrance();
        FillNeeds();

        foreach (PlannedRoom room in _normal.Except(_placed)
            .OrderBy(room => rooms.GetRule(room).IsOnExtraFloor).ThenBy(_optional.Contains)
            .ThenByDescending(room => rooms.GetSpace([room])).ToList())
        {
            // Floors below ground get their rooms by chance, and the others by how much space they still need.
            int floor = PickFloor(room);
            Put(room, _shares.ContainsKey(floor) ? PickBySpace(room) : floor);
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

    /// <summary>Each upper floor is some percent of the one below it, with a roll of its own.</summary>
    private void RollShares()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.UpperFloorSizes);
        IntRange size = rules.UpperFloorSize;
        int smallest = size.Min ?? size.Max ?? 60;
        int largest = Math.Max(smallest, size.Max ?? size.Min ?? 90);
        double share = 100;

        for (int floor = Math.Max(0, _floors.Largest); floor <= _floors.Range.Top; floor++)
        {
            _shares[floor] = share;
            share *= random.NextInt(smallest, largest) / 100.0;
        }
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
                .Where(room => FloorNeed.CountFilled(generators, _floors.Range, otherNeeds,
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

    /// <summary>Gives the extra floors their secret rooms, and then puts the others on any normal floor.</summary>
    private void PutSecretRooms()
    {
        List<PlannedRoom> left = rooms.All.Where(room => room is { IsSecret: true, IsPadding: false }).ToList();
        List<RoomRules> onExtra = generators.FindForExtraFloors(
            left.Select(rooms.GetRule).ToList(), _floors.WithSecret, _floors.Range)!;

        foreach ((int floor, RoomRules rule) in _floors.WithSecret.Zip(onExtra))
        {
            PlannedRoom room = left.Find(room => rooms.GetRule(room) == rule)!;
            left.Remove(room);
            Put(room, floor);
        }

        left.ForEach(room => Put(room, PickFloor(room)));
    }

    private void PutPaddings()
    {
        foreach (PlannedRoom padding in rooms.All.Where(room => room.IsPadding).ToList())
        {
            if (rooms.GetAllowedFloors(padding).Exists(floor => CanTakeOneMore(floor, padding)))
            {
                Put(padding, PickFloor(padding));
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
    private int PickFloor(PlannedRoom room)
    {
        List<int> possible = rooms.GetAllowedFloors(room).Where(floor => CanTakeOneMore(floor, room)).ToList();

        // Other floors only get more rooms than the largest floor if there is no other way. Upper floors go by space instead.
        int onLargest = _placed.Count(other => other.Floor == _floors.Largest);
        List<int> preferred = possible
            .Where(floor => floor == _floors.Largest || _placed.Count(other => other.Floor == floor) < onLargest)
            .ToList();
        return _random.Pick(preferred.Count > 0 ? preferred : possible);
    }

    /// <summary>Picks the floor that is the least full for its share, with this room on it.</summary>
    private int PickBySpace(PlannedRoom room)
    {
        List<int> possible = _shares.Keys
            .Where(floor => rooms.GetAllowedFloors(room).Contains(floor) && CanTakeOneMore(floor, room)).ToList();

        // An upper floor only gets more space than the one below it if there is no other way.
        List<int> preferred = possible
            .Where(floor => !_shares.ContainsKey(floor - 1) || GetSpaceWith(floor) <= rooms.GetSpace(GetPlaced(floor - 1)))
            .ToList();
        return (preferred.Count > 0 ? preferred : possible).MinBy(floor => GetSpaceWith(floor) / _shares[floor]);

        int GetSpaceWith(int floor) => rooms.GetSpace([.. GetPlaced(floor), room]);

        IEnumerable<PlannedRoom> GetPlaced(int floor) => _placed.Where(other => other.Floor == floor);
    }
}
