namespace DungeonGenerator;

/// <summary>A step of the planning failed.</summary>
public sealed class MapPlanningException(string step, Exception cause) : Exception($"{step}: {cause.Message}", cause)
{
    public string Step { get; } = step;
}
