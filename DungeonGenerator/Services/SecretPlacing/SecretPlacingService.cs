using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Hides secret niches in the rooms and hallways of a plan, after everything else. What is in them is up to the consumer.
/// </summary>
/// <param name="settings">The counts that are not set are filled in.</param>
/// <param name="furnished">The rooms of the plan and then its hallways, as the clutter left them.</param>
internal sealed class SecretPlacingService(
    long seed, GenerationSettings settings, TypeRules rules, List<FurnishedRoom> furnished)
{
    private readonly SeededRandom _random = SeededRandom.ForStage(seed, GenerationStage.RoomSecrets);

    /// <summary>The kinds of secrets that there was not enough place for.</summary>
    public List<string> Warnings { get; } = [];

    public void PlaceSecrets()
    {
        SeededRandom counts = SeededRandom.ForStage(seed, GenerationStage.RoomSecretCounts);
        settings.NumberOfFloorSecrets ??= counts.RollCount(rules.NumberOfFloorSecrets);
        settings.NumberOfWallSecrets ??= counts.RollCount(rules.NumberOfWallSecrets);

        Place("floor_secret", settings.NumberOfFloorSecrets.Value, room => room.GetFloorSecretPlaces());
        Place("wall_secret", settings.NumberOfWallSecrets.Value, room => room.GetWallSecretPlaces());
    }

    /// <summary>Puts each secret in a random room that has a place for it.</summary>
    private void Place(string item, int count, Func<FurnishedRoom, List<Point>> getPlaces)
    {
        for (int placed = 0; placed < count; placed++)
        {
            List<FurnishedRoom> possible = furnished.Where(room => getPlaces(room).Count > 0).ToList();

            if (possible.Count == 0)
            {
                Warnings.Add($"The map has {placed} instead of {count} of {item}, because there is no place for more.");
                return;
            }

            FurnishedRoom picked = _random.Pick(possible);
            Point square = _random.Pick(getPlaces(picked));
            picked.Objects[ObjectLayer.Secrets].Add(new PlannedObject { Item = item, Squares = [square] });
        }
    }
}
