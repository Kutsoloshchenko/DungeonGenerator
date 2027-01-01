namespace DungeonGenerator;

/// <summary>
/// Sorts the normal floors by the space that their rooms need, because real houses get smaller further up. The floor that needs
/// the most is the closest to the largest one. Planning step 7.
/// </summary>
internal sealed class FloorSorter(TypeRules rules, MapRooms rooms)
{
    public void Sort()
    {
        int largest = rooms.Floors.Largest;

        // The largest floor stays, and so does floor 0, because its rooms were chosen for the way into the map.
        List<int> floors = rooms.Floors.Range.Floors.Where(floor => floor != largest && floor != 0)
            .OrderBy(floor => Math.Abs(floor - largest)).ToList();

        // Every trade brings more space closer to the largest floor, so this ends.
        while (FindTrade() is var (closer, further))
        {
            List<PlannedRoom> onCloser = rooms.GetRooms(closer);
            rooms.GetRooms(further).ForEach(room => room.Floor = closer);
            onCloser.ForEach(room => room.Floor = further);
        }

        (int Closer, int Further)? FindTrade() => (
            from closer in floors
            from further in floors
            where closer < largest == further < largest && Math.Abs(closer - largest) < Math.Abs(further - largest)
                && GetSpace(further) > GetSpace(closer) && CanMove(closer, further) && CanMove(further, closer)
            select ((int, int)?)(closer, further)).FirstOrDefault();
    }

    /// <summary>The smallest sizes of all rooms on a floor together.</summary>
    private int GetSpace(int floor) =>
        rooms.GetRooms(floor).Sum(room => RoomPiece.GetArea(RoomPiece.GetSmallest(rules.GetRoom(room.Purpose))));

    private bool CanMove(int from, int to) =>
        rooms.GetRooms(from).TrueForAll(room => rooms.GetAllowedFloors(room).Contains(to));
}
