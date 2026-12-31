namespace DungeonGenerator;

/// <summary>
/// Adds doors and the way in to a plan that has its rooms in place, shortens the corridors, and marks outside walls.
/// Every room has its own walls by now, and the stairs are in the plan.
/// </summary>
internal sealed class ConnectionService(long seed, TypeRules rules, FloorGenerators generators, MapPlan plan)
{
    private readonly Dictionary<int, DoorPlanner> _floors = Enumerable
        .Range(plan.BottomFloor, plan.TopFloor - plan.BottomFloor + 1)
        .ToDictionary(floor => floor, floor => new DoorPlanner(
            plan, floor, rules, SeededRandom.ForRoom(seed, GenerationStage.Connections, floor)));

    /// <summary>What did not go as asked, such as another room that got the way in.</summary>
    public List<string> Warnings { get; } = [];

    public void AddDoors() => ForEachFloor((floor, doors) => generators.Get(floor).AddDoors(doors));

    public void ShortenCorridors() => ForEachFloor((floor, doors) => CorridorShortener.Shorten(doors.Random, plan, floor));

    public void FinishOutside() => ForEachFloor((floor, doors) =>
    {
        if (floor == 0)
        {
            doors.AddWayIn(Warnings);
            doors.AddExtraWaysIn(Warnings);
        }

        doors.MarkOutsideWalls();
    });

    public void AddSecretExit() => _floors[plan.BottomFloor].AddSecretExit();

    private void ForEachFloor(Action<int, DoorPlanner> action)
    {
        foreach ((int floor, DoorPlanner doors) in _floors)
        {
            action(floor, doors);
        }
    }
}
