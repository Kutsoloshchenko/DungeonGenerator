namespace DungeonGenerator;

/// <summary>Runs one step of the planning. If it fails, the error says which one.</summary>
internal static class PlanningStep
{
    public static void Run(string name, Action action) => Run(name, () =>
    {
        action();
        return true;
    });

    public static T Run<T>(string name, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception)
        {
            throw new MapPlanningException(name, exception);
        }
    }
}

/// <summary>A step of the planning failed.</summary>
public sealed class MapPlanningException(string step, Exception cause) : Exception($"{step}: {cause.Message}", cause)
{
    public string Step { get; } = step;
}
