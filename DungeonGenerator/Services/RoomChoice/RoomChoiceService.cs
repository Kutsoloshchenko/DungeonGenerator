namespace DungeonGenerator;

/// <summary>Chooses the floors, the rooms, and the floor and shape of each room. Nothing has a place yet.</summary>
/// <param name="warnings">Gets what did not go as asked.</param>
internal sealed class RoomChoiceService(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, List<string> warnings)
{
    public MapRooms ChooseRooms()
    {
        PurposePicker purposes = new(seed, settings, rules, workflows);
        ChosenFloors floors = PlanningStep.Run("Choose the floors and the floor shape",
            new FloorChooser(seed, settings, rules, workflows, purposes, warnings).Choose);
        MapRooms rooms = PlanningStep.Run("Choose the rooms",
            () => new MapRooms(rules, workflows, floors, purposes.MakeRooms(floors)));
        PlanningStep.Run("Put the rooms on floors",
            () => new RoomDistributor(seed, settings.Type, workflows, rooms, warnings).Distribute());
        PlanningStep.Run("Add halls", () => floors.Range.Floors.ToList().ForEach(floor => workflows.Get(floor).AddHall(rooms, floor)));
        PlanningStep.Run("Choose the shape of the rooms", () => rooms.All.ForEach(new ShapeChooser(seed, rules, workflows).Choose));
        return rooms;
    }
}
