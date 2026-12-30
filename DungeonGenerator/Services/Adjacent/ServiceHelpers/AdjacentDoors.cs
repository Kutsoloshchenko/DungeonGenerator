namespace DungeonGenerator;

/// <summary>Links the rooms and the hallways of one floor with doors in the walls between them. Planning step 14.</summary>
internal sealed class AdjacentDoors(TypeRules rules, DoorPlanner doors)
{
    /// <summary>Neighbors without a door between them.</summary>
    private readonly List<(DoorArea First, DoorArea Second)> _neighbors =
    [
        .. from first in doors.Areas
           from second in doors.Areas.Skip(doors.Areas.IndexOf(first) + 1)
           where doors.AreNeighbors(first, second)
           select (first, second)
    ];

    public void Add()
    {
        LinkOpenAreas();
        LinkDeadEnds();
        AddExtraDoors();
    }

    /// <summary>Connects the open rooms one by one, each to one that is already connected.</summary>
    private void LinkOpenAreas()
    {
        List<DoorArea> open = doors.Areas.Where(area => area.IsOpen).ToList();
        List<DoorArea> connected = [.. open.Take(1)];

        while (connected.Count < open.Count)
        {
            (DoorArea first, DoorArea second) = AddDoorToOne(_neighbors.Where(pair =>
                pair.First.IsOpen && pair.Second.IsOpen
                && connected.Contains(pair.First) != connected.Contains(pair.Second)));
            connected.Add(connected.Contains(first) ? second : first);
        }
    }

    /// <summary>Gives each dead end one door. One that is alone on its floor needs none.</summary>
    private void LinkDeadEnds()
    {
        foreach (DoorArea deadEnd in doors.Areas.Where(area => !area.IsOpen && doors.Areas.Count > 1))
        {
            AddDoorToOne(_neighbors.Where(pair =>
                (pair.First == deadEnd && pair.Second.LeadsTo(deadEnd)) || (pair.Second == deadEnd && pair.First.LeadsTo(deadEnd))));
        }
    }

    /// <summary>Gives open rooms next to each other another door half of the time, so there can be loops.</summary>
    private void AddExtraDoors()
    {
        foreach ((DoorArea first, DoorArea second) in _neighbors)
        {
            if (first is { IsOpen: true, Room: not null } && second is { IsOpen: true, Room: not null }
                && doors.HasFreePlace(first, second) && doors.Random.NextInt(0, 1) == 0)
            {
                doors.Add(first, second, GetKinds(first, second));
            }
        }
    }

    private (DoorArea First, DoorArea Second) AddDoorToOne(IEnumerable<(DoorArea First, DoorArea Second)> options)
    {
        List<(DoorArea First, DoorArea Second)> pairs = options.ToList();

        // Doors are not beside each other as long as any pair has another place.
        List<(DoorArea First, DoorArea Second)> free = pairs.Where(pair => doors.HasFreePlace(pair.First, pair.Second)).ToList();
        (DoorArea First, DoorArea Second) pair = doors.Random.Pick(free.Count > 0 ? free : pairs);
        doors.Add(pair.First, pair.Second, GetKinds(pair.First, pair.Second));
        _neighbors.Remove(pair);
        return pair;
    }

    /// <summary>A secret room or a dead end decides about its door. Two open rooms use what both allow.</summary>
    private List<string> GetKinds(DoorArea first, DoorArea second)
    {
        if (first.IsSecret || second.IsSecret)
        {
            return first.IsSecret ? first.Doors : second.Doors;
        }

        if (first.IsOpen != second.IsOpen)
        {
            return first.IsOpen ? second.Doors : first.Doors;
        }

        List<string> shared = first.Doors.Intersect(second.Doors).ToList();
        return shared.Count > 0 ? shared : rules.Doors;
    }
}
