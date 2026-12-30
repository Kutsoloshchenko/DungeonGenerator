using System.Drawing;

namespace DungeonGenerator;

/// <summary>Floors where rooms stand apart and corridors link them.</summary>
internal sealed class CorridorGeneratorService(long seed, GenerationSettings settings, TypeRules rules) : FloorGeneratorService
{
    public override bool SharesWalls => false;

    public override FloorSplitter Splitter { get; } =
        new CorridorSplitter(rules, rules.GetCorridorWidth(settings.MaxCorridorWidth));

    protected override bool CanHave(RoomShape shape) => true;

    public override int? RollCoverage(SeededRandom random)
    {
        // A Min of 0 is the same as leaving it out. With only a Max, that coverage is used.
        int? highest = rules.RoomCoverage.Max;
        int? lowest = rules.RoomCoverage.Min > 0 ? rules.RoomCoverage.Min : highest;
        return lowest is null ? null : random.NextInt(lowest.Value, highest ?? 100);
    }

    public override (FloorLayout Layout, Size Size)? Grow(
        MapDraft map, FloorDraft draft, int floor, Size start, Func<Size, FloorLayout?> layOut) =>
        new CorridorGrower(seed, map, draft, floor, layOut).Grow(start);

    /// <summary>Gives every room a door to a corridor, and open rooms sometimes one to each other corridor too.</summary>
    public override void AddDoors(DoorPlanner doors)
    {
        List<DoorArea> allCorridors = doors.Areas.Where(area => area.Kind == ConnectionTarget.Corridor).ToList();

        // A room that is alone on its floor has no corridor and needs no door.
        if (allCorridors.Count == 0)
        {
            return;
        }

        foreach (DoorArea room in doors.Areas.Where(area => area.Room is not null))
        {
            List<DoorArea> corridors = allCorridors.Where(corridor => doors.AreNeighbors(room, corridor)).ToList();
            List<DoorArea> free = corridors.Where(corridor => doors.HasFreePlace(room, corridor)).ToList();
            DoorArea first = doors.Random.Pick(free.Count > 0 ? free : corridors);
            doors.Add(room, first, room.Doors);

            foreach (DoorArea other in corridors.Where(other => other != first && room.IsOpen))
            {
                if (doors.HasFreePlace(room, other) && doors.Random.NextInt(0, 1) == 0)
                {
                    doors.Add(room, other, room.Doors);
                }
            }
        }
    }
}
