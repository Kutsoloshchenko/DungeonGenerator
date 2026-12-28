using System.Drawing;

namespace DungeonGenerator;

/// <summary>Finds settings that can never work, before anything is rolled.</summary>
// Only area and length are checked. Rooms can pass and still not fit side by side, which shows when they are placed.
internal static class SettingsCheck
{
    /// <summary>A required room, and the floors it could be on at most.</summary>
    private sealed record RequiredRoom(RoomRules Rule, Size Smallest, int? LowestFloor, int? HighestFloor)
    {
        /// <summary>The floor closest to 0 that it can be on.</summary>
        public int ClosestFloor => Math.Clamp(0, LowestFloor ?? int.MinValue, HighestFloor ?? int.MaxValue);
    }

    public static void Check(GenerationSettings settings, TypeRules rules)
    {
        List<RequiredRoom> required = GetRooms(rule => rule is { IsSecret: false, Count.Min: > 0 });

        // The caller can ask for secret rooms, but not for which ones. So it is enough that one kind has a floor.
        List<RequiredRoom> secrets = GetRooms(rule => rule.IsSecret && settings.NumberOfSecretRooms > 0);
        RequiredRoom? withoutFloor = required.Find(HasNoFloor) ?? (secrets.TrueForAll(HasNoFloor) ? secrets.FirstOrDefault() : null);

        if (withoutFloor is not null)
        {
            throw new ArgumentException(
                $"{withoutFloor.Rule.Purpose} is required and needs floor {withoutFloor.Rule.GetClosestFloor()}, "
                + "but the map cannot have that floor for it.");
        }

        (int lowestBottom, int highestBottom, int lowestTop, int highestTop) = GetFloorLimits(settings, rules);
        int fewestFloors = lowestTop - highestBottom + 1;
        int fewestRooms = Math.Max(fewestFloors, required.Sum(room => room.Rule.Count.Min!.Value));

        if (settings.NumberOfRooms < fewestRooms)
        {
            throw new ArgumentException(
                $"NumberOfRooms is {settings.NumberOfRooms}, but {settings.Type} needs at least {fewestRooms} "
                + $"for its required rooms and {fewestFloors} floors.");
        }

        // The largest floor can only be checked if it is certain that the map has it.
        int bottom = Math.Min(lowestBottom, required.Select(room => room.ClosestFloor).DefaultIfEmpty().Min());
        int top = Math.Max(highestTop, required.Select(room => room.ClosestFloor).DefaultIfEmpty().Max());
        int level = settings.LargestFloorLevel ?? rules.LargestFloorLevel;
        level = settings is { BottomFloor: not null, TopFloor: not null } ? Math.Clamp(level, bottom, top) : level;
        bool hasLevel = level >= highestBottom && level <= lowestTop;

        if (hasLevel && FloorWorkflows.IsAlwaysAdjacent(settings, rules, level))
        {
            CheckFloorShape(settings, rules, required, level, fewestFloors);
        }

        // With one side set by the caller, only that one limits the rooms.
        int longest = Math.Max(settings.MapHorizontalSize ?? int.MaxValue, settings.MapVerticalSize ?? int.MaxValue);
        int shortest = Math.Min(settings.MapHorizontalSize ?? int.MaxValue, settings.MapVerticalSize ?? int.MaxValue);

        if (required.Find(room => room.Smallest.Width > shortest || room.Smallest.Height > longest) is { } tooLong)
        {
            throw new ArgumentException(
                $"{tooLong.Rule.Purpose} is required and is at least {tooLong.Smallest.Width} x "
                + $"{tooLong.Smallest.Height}, which is too long for the map size.");
        }

        if (settings.MapHorizontalSize is not { } width || settings.MapVerticalSize is not { } height)
        {
            return;
        }

        // Counted with shared walls, because that is the least space rooms can take.
        int mapArea = RoomPiece.GetArea(new Size(width, height));
        int floors = top - bottom + 1;

        if (GetArea(required) > (long)mapArea * floors)
        {
            throw new ArgumentException(
                $"The required rooms of {settings.Type} do not fit on {floors} floors of {width} x {height}.");
        }

        List<RequiredRoom> onLargest = required
            .Where(room => Math.Max(room.LowestFloor ?? bottom, bottom) == level
                && Math.Min(room.HighestFloor ?? top, top) == level)
            .ToList();

        if (hasLevel && GetArea(onLargest) > mapArea)
        {
            throw new ArgumentException(
                $"The rooms {settings.Type} needs on floor {level} do not fit in {width} x {height}.");
        }

        List<RequiredRoom> GetRooms(Func<RoomRules, bool> isNeeded) => rules.Rooms.Where(isNeeded)
            .Select(rule => new RequiredRoom(
                rule,
                RoomPiece.GetSmallest(rule),
                new[] { rule.OnFloors.Min, rule.TopFloorOnly ? settings.TopFloor ?? 0 : settings.BottomFloor }.Max(),
                new[] { rule.OnFloors.Max, settings.TopFloor }.Min()))
            .ToList();

        static bool HasNoFloor(RequiredRoom room) => room.LowestFloor > room.HighestFloor;

        static long GetArea(List<RequiredRoom> rooms) =>
            rooms.Sum(room => (long)room.Rule.Count.Min!.Value * RoomPiece.GetArea(room.Smallest));
    }

    /// <summary>The lowest and highest that the bottom floor and the top floor can be.</summary>
    public static (int LowestBottom, int HighestBottom, int LowestTop, int HighestTop) GetFloorLimits(
        GenerationSettings settings, TypeRules rules)
    {
        // The range always includes a largest floor set by the caller. Floor 0 is included anyway.
        int level = settings.LargestFloorLevel ?? 0;
        int highestBottom = settings.BottomFloor ?? Math.Min(level, rules.BottomFloor.Max ?? 0);
        int lowestBottom = settings.BottomFloor ?? Math.Min(highestBottom, rules.BottomFloor.Min ?? 0);
        int lowestTop = settings.TopFloor ?? Math.Max(level, rules.TopFloor.Min ?? 0);
        int highestTop = settings.TopFloor ?? Math.Max(lowestTop, rules.TopFloor.Max ?? 0);
        return (lowestBottom, highestBottom, lowestTop, highestTop);
    }

    /// <summary>Whether the largest floor can get the rooms that the floor shape set by the caller needs.</summary>
    private static void CheckFloorShape(
        GenerationSettings settings, TypeRules rules, List<RequiredRoom> required, int level, int fewestFloors)
    {
        int needed = FloorOutline.GetRoomsNeeded(settings.FloorShape);

        if (needed == 1)
        {
            return;
        }

        List<RoomRules> possible = rules.Rooms
            .Where(rule => !rule.IsSecret && !(level < rule.OnFloors.Min || level > rule.OnFloors.Max))
            .ToList();

        if (possible.Sum(rule => (long)(rule.Count.Max ?? needed)) < needed
            || !possible.Exists(rule => rule.PassThrough && !(rule.Count.Max < 1)))
        {
            throw new ArgumentException(
                $"{settings.FloorShape} needs {needed} rooms on floor {level}, one of them with PassThrough. "
                + $"{settings.Type} does not have enough rooms for that floor.");
        }

        // Every other floor needs a room too, and so does every required room that cannot be on the largest floor.
        int elsewhere = required.Where(room => level < room.LowestFloor || level > room.HighestFloor)
            .Sum(room => room.Rule.Count.Min!.Value);
        int fewest = needed + Math.Max(fewestFloors - 1, elsewhere);

        if (settings.NumberOfRooms < fewest)
        {
            throw new ArgumentException(
                $"NumberOfRooms is {settings.NumberOfRooms}, but {settings.Type} needs at least {fewest} "
                + $"for {settings.FloorShape} and {fewestFloors} floors.");
        }
    }
}
