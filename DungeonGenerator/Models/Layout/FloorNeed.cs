namespace DungeonGenerator;

/// <summary>A room that a floor still needs.</summary>
/// <param name="IsOpenRoom">Whether it has to be a room with PassThrough.</param>
internal sealed record FloorNeed(int Floor, bool IsOpenRoom)
{
    /// <summary>What the floors of a range still need: a room each, and more on the largest one for its shape.</summary>
    /// <param name="largestFloor">It can be outside the range.</param>
    /// <param name="placed">The rooms that already have a floor.</param>
    public static List<FloorNeed> FindAll(
        FloorGenerators generators, FloorRange range, int largestFloor, FloorShape shape,
        IEnumerable<(RoomRules Rule, int Floor)> placed)
    {
        List<(RoomRules Rule, int Floor)> rooms = placed.ToList();
        List<FloorNeed> needs = [];

        // The shape goes first. One of its rooms has to be open, for the middle part.
        if (range.Contains(largestFloor) && generators.Get(largestFloor).GetFloorShapes().Count > 0
            && FloorOutline.GetRoomsNeeded(shape) is > 1 and var fewest)
        {
            bool needsOpen = !rooms.Exists(room => room.Floor == largestFloor && room.Rule.PassThrough);
            int count = Math.Max(needsOpen ? 1 : 0, fewest - rooms.Count(room => room.Floor == largestFloor));
            needs.AddRange(Enumerable.Range(0, count).Select(index => new FloorNeed(largestFloor, needsOpen && index == 0)));
        }

        needs.AddRange(range.Floors
            .Where(floor => !rooms.Exists(room => room.Floor == floor) && !needs.Exists(need => need.Floor == floor))
            .Select(floor => new FloorNeed(floor, false)));
        return needs;
    }

    /// <summary>How many of the needs can get a room of their own.</summary>
    /// <param name="rooms">The rooms that do not have a floor yet.</param>
    /// <param name="placed">The rooms that already have a floor. They count for MaxPerFloor.</param>
    public static int CountFilled(
        FloorGenerators generators, FloorRange range, List<FloorNeed> needs, IEnumerable<RoomRules> rooms,
        List<(RoomRules Rule, int Floor)> placed)
    {
        List<(RoomRules Rule, List<int> Floors)> left = rooms
            .GroupBy(rule => rule)
            .SelectMany(group => group.Select((rule, index) => (rule, GetFloors(rule, index))))
            .ToList();
        int[] roomOf = Enumerable.Repeat(-1, needs.Count).ToArray();
        return Enumerable.Range(0, needs.Count).Count(need => TryFill(need, []));

        // Only the largest floor can need several rooms. If it cannot take that many with the same purpose, only the
        // first of them can go there. Which ones does not matter, because they are all the same.
        List<int> GetFloors(RoomRules rule, int index) => generators.GetAllowedFloors(rule, range)
            .Where(floor =>
            {
                int free = (rule.MaxPerFloor ?? int.MaxValue) - placed.Count(room => room == (rule, floor));
                return index < free || needs.Count(need => need.Floor == floor) <= free;
            })
            .ToList();

        // Takes a room from another need if that one can get a different room.
        bool TryFill(int need, HashSet<int> tried)
        {
            for (int room = 0; room < left.Count; room++)
            {
                int other = Array.IndexOf(roomOf, room);

                if (left[room].Floors.Contains(needs[need].Floor)
                    && (left[room].Rule.PassThrough || !needs[need].IsOpenRoom)
                    && tried.Add(room)
                    && (other < 0 || TryFill(other, tried)))
                {
                    roomOf[need] = room;
                    return true;
                }
            }

            return false;
        }
    }
}
