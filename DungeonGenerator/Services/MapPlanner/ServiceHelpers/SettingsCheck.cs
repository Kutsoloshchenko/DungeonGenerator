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
        List<RequiredRoom> required = GetRooms(settings, rules, rule => rule is { IsSecret: false, Count.Min: > 0 });
        (FloorRange fewest, FloorRange most) = GetFloorLimits(settings, rules);
        int fewestFloors = fewest.Floors.Count();

        CheckFloors(settings, rules, required);
        CheckLength(settings, required);

        // The rest is about the normal floors. A room on an extra floor does not fill one of them, so it is one more.
        int onExtraFloors = required.Where(room => room.Rule.IsOnExtraFloor).Sum(room => room.Rule.Count.Min!.Value);
        required.RemoveAll(room => room.Rule.IsOnExtraFloor);
        CheckNumberOfRooms(settings, required, fewestFloors, onExtraFloors);

        // Required rooms can add floors outside the ranges of the type.
        FloorRange possible = new(
            Math.Min(most.Bottom, required.Select(room => room.ClosestFloor).DefaultIfEmpty().Min()),
            Math.Max(most.Top, required.Select(room => room.ClosestFloor).DefaultIfEmpty().Max()));

        // The largest floor can only be checked if it is certain that the map has it.
        int level = settings.LargestFloorLevel ?? rules.LargestFloorLevel;
        level = settings is { BottomFloor: not null, TopFloor: not null } ? Math.Clamp(level, possible.Bottom, possible.Top) : level;
        int? largestFloor = fewest.Contains(level) ? level : null;

        if (largestFloor is not null && FloorGenerators.IsAlwaysAdjacent(settings, rules, level))
        {
            CheckFloorShape(settings, rules, required, level, fewestFloors, onExtraFloors);
        }

        CheckArea(settings, required, possible, largestFloor);
    }

    /// <summary>The rooms that are needed, with the floors that the type and the caller leave for them.</summary>
    private static List<RequiredRoom> GetRooms(GenerationSettings settings, TypeRules rules, Func<RoomRules, bool> isNeeded)
    {
        return rules.Rooms.Where(isNeeded)
            .Select(rule =>
            {
                (int? lowest, int? highest) = GetLimits(rule);
                return new RequiredRoom(rule, RoomPiece.GetSmallest(rule),
                    new[] { rule.OnFloors.Min, lowest }.Max(), new[] { rule.OnFloors.Max, highest }.Min());
            })
            .ToList();

        (int? Lowest, int? Highest) GetLimits(RoomRules rule) => rule switch
        {
            { IsOnExtraFloor: false } => (settings.BottomFloor, settings.TopFloor),
            { TopFloorOnly: true } => ((settings.TopFloor ?? 0) + 1, settings.TopFloor + 1),
            _ => (settings.BottomFloor - 1, (settings.BottomFloor ?? 0) - 1)
        };
    }

    /// <summary>The fewest and the most floors that the caller and the ranges of the type allow.</summary>
    private static (FloorRange Fewest, FloorRange Most) GetFloorLimits(GenerationSettings settings, TypeRules rules)
    {
        // The range always includes a largest floor set by the caller. Floor 0 is included anyway.
        int level = settings.LargestFloorLevel ?? 0;
        int highestBottom = settings.BottomFloor ?? Math.Min(level, rules.BottomFloor.Max ?? 0);
        int lowestBottom = settings.BottomFloor ?? Math.Min(highestBottom, rules.BottomFloor.Min ?? 0);
        int lowestTop = settings.TopFloor ?? Math.Max(level, rules.TopFloor.Min ?? 0);
        int highestTop = settings.TopFloor ?? Math.Max(lowestTop, rules.TopFloor.Max ?? 0);
        return (new FloorRange(highestBottom, lowestTop), new FloorRange(lowestBottom, highestTop));
    }

    /// <summary>Whether every required room, and one kind of secret room if the caller wants some, has a floor.</summary>
    private static void CheckFloors(GenerationSettings settings, TypeRules rules, List<RequiredRoom> required)
    {
        // The caller can ask for secret rooms, but not for which ones. So it is enough that one kind has a floor.
        // If there are hidden floors, or one for the secret exit, they can be there, which is checked when they are picked.
        List<RequiredRoom> secrets = GetRooms(settings, rules,
            rule => rule.IsSecret && settings is { NumberOfSecretRooms: > 0, HiddenFloors: null or { Count: 0 }, SecretExit: false });
        RequiredRoom? withoutFloor = required.Find(HasNoFloor) ?? (secrets.TrueForAll(HasNoFloor) ? secrets.FirstOrDefault() : null);

        if (withoutFloor is not null)
        {
            throw new ArgumentException(
                $"{withoutFloor.Rule.Purpose} is required and needs floor {withoutFloor.Rule.GetClosestFloor()}, "
                + "but the map cannot have that floor for it.");
        }

        if (required.Find(room => settings.LeavesOut(room.Rule)) is { Rule: var hidden })
        {
            throw new ArgumentException(
                $"{hidden.Purpose} is required and needs the floor {(hidden.TopFloorOnly ? "above TopFloor" : "below BottomFloor")}, "
                + "so that one cannot be a hidden floor.");
        }

        static bool HasNoFloor(RequiredRoom room) => room.LowestFloor > room.HighestFloor;
    }

    private static void CheckNumberOfRooms(
        GenerationSettings settings, List<RequiredRoom> required, int fewestFloors, int onExtraFloors)
    {
        int fewestRooms = Math.Max(fewestFloors, required.Sum(room => room.Rule.Count.Min!.Value)) + onExtraFloors;

        if (settings.NumberOfRooms < fewestRooms)
        {
            throw new ArgumentException(
                $"NumberOfRooms is {settings.NumberOfRooms}, but {settings.Type} needs at least {fewestRooms} "
                + $"for its required rooms and {fewestFloors} floors.");
        }
    }

    /// <summary>Whether the largest floor can get the rooms that the floor shape set by the caller needs.</summary>
    private static void CheckFloorShape(
        GenerationSettings settings, TypeRules rules, List<RequiredRoom> required, int level, int fewestFloors, int onExtraFloors)
    {
        int needed = FloorOutline.GetRoomsNeeded(settings.FloorShape);

        if (needed == 1)
        {
            return;
        }

        List<RoomRules> possible = rules.Rooms
            .Where(rule => rule is { IsSecret: false, IsOnExtraFloor: false })
            .Where(rule => !(level < rule.OnFloors.Min || level > rule.OnFloors.Max))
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
        int fewest = needed + Math.Max(fewestFloors - 1, elsewhere) + onExtraFloors;

        if (settings.NumberOfRooms < fewest)
        {
            throw new ArgumentException(
                $"NumberOfRooms is {settings.NumberOfRooms}, but {settings.Type} needs at least {fewest} "
                + $"for {settings.FloorShape} and {fewestFloors} floors.");
        }
    }

    /// <summary>Whether no required room is longer than the map.</summary>
    private static void CheckLength(GenerationSettings settings, List<RequiredRoom> required)
    {
        // With one side set by the caller, only that one limits the rooms.
        int longest = Math.Max(settings.MapHorizontalSize ?? int.MaxValue, settings.MapVerticalSize ?? int.MaxValue);
        int shortest = Math.Min(settings.MapHorizontalSize ?? int.MaxValue, settings.MapVerticalSize ?? int.MaxValue);

        if (required.Find(room => room.Smallest.Width > shortest || room.Smallest.Height > longest) is { } tooLong)
        {
            throw new ArgumentException(
                $"{tooLong.Rule.Purpose} is required and is at least {tooLong.Smallest.Width} x "
                + $"{tooLong.Smallest.Height}, which is too long for the map size.");
        }
    }

    /// <summary>Whether the required rooms have enough space on all floors, and on the largest one.</summary>
    /// <param name="possible">All normal floors the map could have.</param>
    /// <param name="largestFloor">Null if it is not certain which floor that is.</param>
    private static void CheckArea(
        GenerationSettings settings, List<RequiredRoom> required, FloorRange possible, int? largestFloor)
    {
        if (settings.MapHorizontalSize is not { } width || settings.MapVerticalSize is not { } height)
        {
            return;
        }

        long mapArea = (long)width * height;
        int floors = possible.Floors.Count();

        if (GetArea(required) > mapArea * floors)
        {
            throw new ArgumentException(
                $"The required rooms of {settings.Type} do not fit on {floors} floors of {width} x {height}.");
        }

        List<RequiredRoom> onLargest = required
            .Where(room => Math.Max(room.LowestFloor ?? possible.Bottom, possible.Bottom) == largestFloor
                && Math.Min(room.HighestFloor ?? possible.Top, possible.Top) == largestFloor)
            .ToList();

        if (GetArea(onLargest) > mapArea)
        {
            throw new ArgumentException(
                $"The rooms {settings.Type} needs on floor {largestFloor} do not fit in {width} x {height}.");
        }

        static long GetArea(List<RequiredRoom> rooms) =>
            rooms.Sum(room => (long)room.Rule.Count.Min!.Value * room.Smallest.Width * room.Smallest.Height);
    }
}
