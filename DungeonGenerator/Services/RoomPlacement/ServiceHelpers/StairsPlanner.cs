namespace DungeonGenerator;

/// <summary>
/// Chooses where stairs stand before the rooms are placed. Both floors get them at the same distance from the same corner, so
/// they line up without a search. Planning step 8. If the rooms do not fit in step 10, it moves the stairs or makes them a ladder.
/// </summary>
internal sealed class StairsPlanner(long seed, TypeRules rules, MapDraft map)
{
    /// <summary>How many places are tried when stairs move on a floor whose neighbor is already placed.</summary>
    private const int MoveTries = 10;

    // By the lower one of the two floors.
    private readonly Dictionary<int, SeededRandom> _randoms = [];

    /// <summary>
    /// Rolls whether stairs or a ladder link each floor to its neighbor, and where the stairs stand. A hidden floor always has
    /// a ladder, and so does a pair of floors where only one has corridors.
    /// </summary>
    public void Choose()
    {
        foreach (int floor in map.Floors.Skip(1).Where(CanHaveStairs))
        {
            int lower = map.GetLower(floor);
            List<FloorLinkEntry> kinds = rules.GetFloorLinks(lower, map.LargestFloor);

            if (kinds.Count > 0)
            {
                _randoms[lower] = SeededRandom.ForRoom(seed, GenerationStage.FloorLinks, lower);
                FloorLinkEntry kind = _randoms[lower].PickWeighted(kinds, kind => kind.Weight);

                if (kind.Item == FloorLink.Stairs)
                {
                    map.Stairs[lower] = RollSpot(floor, kind);
                }
            }
        }
    }

    /// <summary>Gives the stairs of a floor another place. A neighbor that is already placed must still work with it.</summary>
    /// <param name="placeAgain">Places a floor again with the stairs it has now. False if its rooms do not fit then.</param>
    /// <returns>False if the floor has no stairs.</returns>
    public bool Move(int floor, Func<int, bool> placeAgain)
    {
        // The stairs to its neighbor first, because the other ones stay out of their way.
        List<int> outer = GetFloorsWithStairs(floor);

        foreach (int other in outer)
        {
            int lower = map.GetLower(other);
            StairsSpot before = map.Stairs[lower];
            int tries = other == floor && !rules.StairRooms ? MoveTries : 1;

            for (int i = 0; i < tries; i++)
            {
                map.Stairs[lower] = RollSpot(other, before.Kind);

                if (other != floor || Works(map.GetNeighbor(floor), placeAgain))
                {
                    break;
                }

                map.Stairs[lower] = before;
            }
        }

        return outer.Count > 0;
    }

    /// <summary>Makes some stairs of a floor a ladder. Those that lead away from the largest floor go first.</summary>
    /// <param name="placeAgain">Places a floor again with the stairs it has now.</param>
    /// <returns>False if the floor has no stairs.</returns>
    public bool DropOne(int floor, Func<int, bool> placeAgain)
    {
        List<int> outer = GetFloorsWithStairs(floor);

        if (outer.Count == 0)
        {
            return false;
        }

        map.Stairs.Remove(map.GetLower(outer[^1]));

        // The stair room on the neighbor is not needed any more.
        if (rules.StairRooms && outer[^1] == floor)
        {
            placeAgain(map.GetNeighbor(floor));
        }

        return true;
    }

    private bool CanHaveStairs(int floor)
    {
        int neighbor = map.GetNeighbor(floor);
        return map.GetGenerator(floor).SharesWalls && map.GetGenerator(neighbor).SharesWalls
            && !map.IsHidden(floor) && !map.IsHidden(neighbor)
            && map.Rooms.GetRooms(floor).Exists(room => !room.IsSecret && !rules.GetRoom(room.Purpose).PrefersLadder);
    }

    /// <summary>
    /// The outer floor of each stairs on a floor: the floor itself for those to its neighbor, and then the floors next to it that
    /// are further from the largest one.
    /// </summary>
    private List<int> GetFloorsWithStairs(int floor) => map.Floors.Skip(1)
        .Where(other => (other == floor || map.GetNeighbor(other) == floor) && map.Stairs.ContainsKey(map.GetLower(other))).ToList();

    // A stair room is one of the pieces that a floor is cut into, so the floor has to be cut again for it.
    private bool Works(int floor, Func<int, bool> placeAgain) => rules.StairRooms
        ? placeAgain(floor)
        : map.LayOut(map.Drafts[floor], floor, map.GetSmallestSize(map.Drafts[floor], floor)) is not null;

    /// <summary>
    /// A corner, a wall and a distance along it. Second stairs on a floor are mostly at the other end of the same wall, or else
    /// at the other wall of the same corner.
    /// </summary>
    /// <param name="floor">The one of the two floors that is further from the largest one.</param>
    private StairsSpot RollSpot(int floor, FloorLinkEntry kind)
    {
        if (rules.StairRooms)
        {
            return RollStairRoom(floor, kind);
        }

        int lower = map.GetLower(floor);
        int neighbor = map.GetNeighbor(floor);
        SeededRandom random = _randoms[lower];
        int longest = Math.Min(GetLongest(floor), GetLongest(neighbor));
        int distance = kind.CanMove ? random.NextInt(0, Math.Max(0, longest - kind.Length)) : 0;
        bool isReversed = random.NextInt(0, 1) == 0;

        // The other stairs on the neighbor, if it has any.
        if (map.Stairs.GetValueOrDefault(lower == neighbor ? neighbor - 1 : neighbor)
            is not { Corner: var corner, IsTurned: var isTurned })
        {
            HouseCorner any = new(random.NextInt(0, 1) == 0, random.NextInt(0, 1) == 0);
            return new StairsSpot(kind, any, random.NextInt(0, 1) == 0, distance, isReversed);
        }

        return random.NextInt(0, 3) == 0
            ? new StairsSpot(kind, corner, !isTurned, distance, isReversed)
            : new StairsSpot(kind, isTurned ? corner with { IsBottom = !corner.IsBottom } : corner with { IsRight = !corner.IsRight },
                isTurned, distance, isReversed);
    }

    /// <summary>
    /// A corner for a stair room. It is opposite the other stairs of the neighbor, so that everybody has to cross that floor. Stairs
    /// that move can go to every corner that no other stairs on the two floors have.
    /// </summary>
    private StairsSpot RollStairRoom(int floor, FloorLinkEntry kind)
    {
        int lower = map.GetLower(floor);
        SeededRandom random = _randoms[lower];
        List<HouseCorner> taken = map.Stairs.Where(pair => Math.Abs(pair.Key - lower) == 1).Select(pair => pair.Value.Corner).ToList();
        HouseCorner corner = taken.Count == 1 && !map.Stairs.ContainsKey(lower)
            ? taken[0].Opposite
            : random.Pick(HouseCorner.All.Except(taken).ToList());
        return new StairsSpot(kind, corner, random.NextInt(0, 1) == 0, Distance: 0, random.NextInt(0, 1) == 0);
    }

    /// <summary>The length of wall that is there even if the room at the corner has its smallest size.</summary>
    private int GetLongest(int floor)
    {
        List<RoomRules> onFloor = map.Rooms.GetRooms(floor).Select(room => rules.GetRoom(room.Purpose)).ToList();
        List<RoomRules> withStairs = onFloor.Where(rule => rule.CanHoldStairs).ToList();

        // Without the wall that is shared.
        return (withStairs.Count > 0 ? withStairs : onFloor).Min(rule => RoomPiece.GetSmallest(rule).Width) - 1;
    }
}
