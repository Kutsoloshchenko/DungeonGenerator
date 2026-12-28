using System.Drawing;

namespace DungeonGenerator;

/// <summary>Floors where rooms stand apart and corridors link them.</summary>
internal sealed class CorridorWorkflow(GenerationSettings settings, TypeRules rules) : FloorWorkflow
{
    private readonly (int Min, int Max) _widths = rules.GetCorridorWidth(settings.MaxCorridorWidth);

    public override FloorShape FloorShape => FloorShape.Rectangle;

    public override FloorSplitter Splitter { get; } =
        new CorridorSplitter(rules, rules.GetCorridorWidth(settings.MaxCorridorWidth));

    [Obsolete(OldWorkflow.Message)]
    public override int UncountedWalls => 0;

    [Obsolete(OldWorkflow.Message)]
    public override int PlanMapArea(SeededRandom random, List<PlannedRoom> rooms)
    {
        // A Min of 0 is the same as leaving it out. With only a Max, the map is sized for that coverage.
        int? highest = rules.RoomCoverage.Max;
        int? lowest = rules.RoomCoverage.Min > 0 ? rules.RoomCoverage.Min : highest;

        if (lowest is null)
        {
            return GetFloorArea(rooms);
        }

        // The rooms cannot be closer together than the narrowest corridor allows.
        int coverage = random.NextInt(lowest.Value, highest ?? 100);
        return Math.Max(
            SizePlanner.DivideRoundingUp(GetTotalArea(rooms, 0) * 100, coverage), GetTotalArea(rooms, _widths.Min));
    }

    // As close together as possible: each room with the widest corridor beside it.
    [Obsolete(OldWorkflow.Message)]
    public override int GetFloorArea(List<PlannedRoom> rooms) => GetTotalArea(rooms, _widths.Max);

    [Obsolete(OldWorkflow.Message)]
    public override int GetNarrowest(List<PlannedRoom> rooms)
    {
        List<int> shortSides = rooms
            .Select(room => rules.GetRoom(room.Purpose).ShortSide.Min!.Value)
            .OrderDescending()
            .ToList();

        // With three rooms or more, some are on both sides of a corridor that runs along the floor.
        return shortSides.Count > 2 ? shortSides[0] + _widths.Max + shortSides[1] : shortSides[0];
    }

    // Corridors already lead to every room.
    [Obsolete(OldWorkflow.Message)]
    public override FloorCuts PrepareFloor(RoomPool pool, int floor)
    {
        return new FloorCuts(MakeCut(false), [MakeCut(true), CutRow]);

        FloorCut MakeCut(bool isCompact) => (random, rooms, spaces) =>
            CorridorCutter.Cut(random, rules, rooms, spaces[0], _widths, isCompact);

        FloorLayout? CutRow(SeededRandom random, List<PlannedRoom> rooms, List<Rectangle> spaces) =>
            CorridorCutter.CutRow(random, rules, rooms, spaces[0], _widths.Min);
    }

    /// <summary>Gives every room a door to a corridor, and open rooms sometimes one to each other corridor too.</summary>
    public override void AddDoors(DoorPlanner doors)
    {
        List<Area> allCorridors = doors.Areas.Where(area => area.Kind == ConnectionTarget.Corridor).ToList();

        // A room that is alone on its floor has no corridor and needs no door.
        if (allCorridors.Count == 0)
        {
            return;
        }

        foreach (Area room in doors.Areas.Where(area => area.Room is not null))
        {
            List<Area> corridors = allCorridors.Where(corridor => DoorPlanner.AreNeighbors(room, corridor)).ToList();
            Area first = doors.Random.Pick(corridors);
            doors.Add(room, first, room.Doors);

            foreach (Area other in corridors.Where(other => other != first && room.IsOpen))
            {
                if (doors.Random.NextInt(0, 1) == 0)
                {
                    doors.Add(room, other, room.Doors);
                }
            }
        }
    }

    protected override bool CanHave(RoomShape shape) => true;
}
