namespace DungeonGenerator;

/// <summary>
/// Rolls how many rooms there are and the floor shape, and chooses floors that get enough rooms. Planning steps 3 to 5.
/// </summary>
internal sealed class FloorChooser(
    long seed, GenerationSettings settings, TypeRules rules, FloorGenerators generators, PurposePicker purposes,
    List<string> warnings)
{
    /// <summary>One way to choose the floors.</summary>
    /// <param name="Rolled">The floors from the ranges of the type.</param>
    /// <param name="HidesBelow">Whether there has to be a hidden floor below the others.</param>
    /// <param name="HidesAbove">Whether there has to be a hidden floor above the others.</param>
    private sealed record Attempt(
        int NumberOfRooms, FloorRange Rolled, List<RoomRules> Secrets, bool HidesBelow, bool HidesAbove)
    {
        /// <summary>The floors that have to be hidden, if the others are these.</summary>
        public List<int> GetHidden(FloorRange range)
        {
            List<int> below = HidesBelow ? [range.Bottom - 1] : [];
            List<int> above = HidesAbove ? [range.Top + 1] : [];
            return [.. below, .. above];
        }
    }

    public ChosenFloors Choose()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.RoomCount);
        int numberOfRooms = settings.NumberOfRooms ?? RollCount(random, rules.NumberOfRooms);

        // Every hidden floor that the caller set needs a secret room.
        random = SeededRandom.ForStage(seed, GenerationStage.SecretCounts);
        int secretRooms = settings.NumberOfSecretRooms
            ?? Math.Max(RollCount(random, rules.NumberOfSecretRooms), settings.HiddenFloors?.Count ?? 0);
        int paddings = settings.NumberOfSecretPaddings ?? RollCount(random, rules.NumberOfSecretPaddings);

        List<RoomRules> secrets = purposes.PickSecret(secretRooms, paddings);
        WarnAboutLeftOut(secretRooms - secrets.Count);

        random = SeededRandom.ForStage(seed, GenerationStage.Floors);
        int highestBottom = rules.BottomFloor.Max ?? 0;
        int lowestTop = rules.TopFloor.Min ?? 0;
        int rolledBottom = random.NextInt(Math.Min(rules.BottomFloor.Min ?? 0, highestBottom), highestBottom);
        int rolledTop = random.NextInt(lowestTop, Math.Max(rules.TopFloor.Max ?? 0, lowestTop));

        while (true)
        {
            if (TryChoose(numberOfRooms, new FloorRange(rolledBottom, rolledTop), secrets, paddings) is { } chosen)
            {
                return chosen;
            }

            if (settings.NumberOfSecretRooms is not null || secrets.Count == 0)
            {
                throw new ArgumentException(
                    $"{settings.Type} has no floors that work for {numberOfRooms} rooms and {secrets.Count} secret rooms."
                    + $" The floor shape is {settings.FloorShape}.");
            }

            secrets.RemoveAt(secrets.Count - 1);
            WarnAboutLeftOut(1);
        }
    }

    private void WarnAboutLeftOut(int secretRooms) =>
        warnings.AddRange(Enumerable.Repeat("A secret room was left out, because no floor can have it.", secretRooms));

    /// <summary>
    /// Finds the floors that the list of rooms needs, and additional ones. Unless the caller set the hidden floors, they
    /// are only used here if there is no other way.
    /// </summary>
    /// <returns>Null if no floors work.</returns>
    private ChosenFloors? TryChoose(int fewestRooms, FloorRange rolled, List<RoomRules> secrets, int paddings)
    {
        // The number of rooms is raised if it was rolled and is too low for the floors.
        FloorRange needed = GetNeededFloors(fewestRooms, secrets);
        int mostRooms = settings.NumberOfRooms ?? Math.Max(fewestRooms,
            rules.GetRequiredRooms() + needed.Top - needed.Bottom + FloorOutline.GetRoomsNeeded(settings.FloorShape));

        foreach ((bool hidesBelow, bool hidesAbove) in GetWaysToHide())
        {
            for (int numberOfRooms = fewestRooms; numberOfRooms <= mostRooms; numberOfRooms++)
            {
                Attempt attempt = new(numberOfRooms, rolled, secrets, hidesBelow, hidesAbove);

                if (FindFloors(attempt, settings.FloorShape) is { } floors)
                {
                    FloorShape shape = ChooseShape(attempt, GetLargestFloor(floors));
                    FloorRange range = FindFloors(attempt, shape)!.Value;
                    return new ChosenFloors
                    {
                        Range = range,
                        Hidden = settings.HiddenFloors ?? RollHidden(attempt, range),
                        Largest = GetLargestFloor(range),
                        Shape = shape,
                        NumberOfRooms = numberOfRooms,
                        SecretRooms = secrets,
                        NumberOfPaddings = paddings
                    };
                }
            }
        }

        return null;
    }

    /// <summary>Whether there is a hidden floor below and above the others, in the order to try.</summary>
    private List<(bool Below, bool Above)> GetWaysToHide()
    {
        if (settings.HiddenFloors is { } hidden)
        {
            return [(hidden.Exists(floor => floor < 0), hidden.Exists(floor => floor > 0))];
        }

        List<(bool Below, bool Above)> ways = [(false, false), (true, false), (false, true), (true, true)];
        ways.RemoveAll(way => (way.Below && settings.BottomFloor is not null) || (way.Above && settings.TopFloor is not null));
        return ways;
    }

    /// <summary>
    /// Rolls whether secret rooms get the floor just below or above the others, on top of the hidden floors that the map
    /// needs. The type has to allow that floor, and the caller must not have set that end.
    /// </summary>
    private List<int> RollHidden(Attempt attempt, FloorRange range)
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.HiddenFloors);
        List<int> hidden = attempt.GetHidden(range);
        List<int> possible = [];

        if (settings.BottomFloor is null && range.Bottom > (rules.BottomFloor.Min ?? 0))
        {
            possible.Add(range.Bottom - 1);
        }

        if (settings.TopFloor is null && range.Top < (rules.TopFloor.Max ?? 0))
        {
            possible.Add(range.Top + 1);
        }

        foreach (int floor in possible.Except(hidden))
        {
            // For each secret room, the hidden floor is as likely as one of the others.
            List<int> more = [.. hidden, floor];

            if (attempt.Secrets.Exists(rule => generators.CanBeOn(rule, floor) && random.NextInt(0, range.Top - range.Bottom + 1) == 0)
                && generators.FindForHiddenFloors(attempt.Secrets, more, range) is not null)
            {
                hidden = more;
            }
        }

        return hidden.Order().ToList();
    }

    /// <summary>
    /// The floors with normal rooms. If the rooms do not fit on the rolled floors, more are added within the ranges of
    /// the type.
    /// </summary>
    /// <returns>Null if the rooms cannot fill any floors that work for all of them.</returns>
    private FloorRange? FindFloors(Attempt attempt, FloorShape shape)
    {
        FloorRange needed = GetNeededFloors(attempt.NumberOfRooms, []);
        FloorRange withSecrets = GetNeededFloors(attempt.NumberOfRooms, attempt.Secrets);
        int lowest = settings.BottomFloor ?? Math.Min(attempt.Rolled.Bottom, withSecrets.Bottom);
        int highest = settings.TopFloor ?? Math.Max(attempt.Rolled.Top, withSecrets.Top);
        int lowestPossible = settings.BottomFloor ?? Math.Min(lowest, rules.BottomFloor.Min ?? 0);
        int highestPossible = settings.TopFloor ?? Math.Max(highest, rules.TopFloor.Max ?? 0);

        // The spec does not say which additional floor is left out if there are not enough rooms for all of them.
        // The upper ones are, until the lower ones have rooms.
        IEnumerable<FloorRange?> ranges =
            from bottom in Enumerable.Range(lowestPossible, needed.Bottom - lowestPossible + 1)
            from top in Enumerable.Range(needed.Top, highestPossible - needed.Top + 1)
            orderby Math.Max(0, lowest - bottom) + Math.Max(0, top - highest), bottom, top descending
            let range = new FloorRange(bottom, top)
            where generators.FindForHiddenFloors(attempt.Secrets, attempt.GetHidden(range), range) is not null
                && purposes.PickNormal(attempt.NumberOfRooms, range, GetLargestFloor(range), shape) is not null
            select (FloorRange?)range;
        return ranges.FirstOrDefault();
    }

    /// <summary>
    /// The floors the map cannot do without: the smallest range of the type, what the caller set, and one for every
    /// required and scaling room.
    /// </summary>
    /// <param name="secrets">The secret rooms that need a floor too.</param>
    private FloorRange GetNeededFloors(int numberOfRooms, List<RoomRules> secrets)
    {
        int largest = settings.LargestFloorLevel ?? 0;
        FloorRange range = new(
            settings.BottomFloor ?? Math.Min(largest, rules.BottomFloor.Max ?? 0),
            settings.TopFloor ?? Math.Max(largest, rules.TopFloor.Min ?? 0));
        List<RoomRules> list = [.. purposes.PickRequired(numberOfRooms, _ => int.MaxValue), .. secrets];

        // A new top floor can take the only floor of a room that has to be on the top floor, so this starts over.
        while (list.Find(rule => generators.GetCapacity(rule, range) < list.Count(other => other == rule)) is { } rule)
        {
            if (FindLargerRange(range, rule) is { } larger)
            {
                range = larger;
                continue;
            }

            if (!rule.IsSecret && generators.GetCapacity(rule, range) < rule.Count.Min)
            {
                throw new ArgumentException(
                    $"{rule.Purpose} is required, but floors {range.Bottom} to {range.Top} have no place for it. It needs floor {rule.GetClosestFloor()}.");
            }

            // A scaling room above its minimum, or a secret room, which can also get a hidden floor or be left out.
            list.Remove(rule);
        }

        return range;
    }

    /// <summary>Adds the closest floors that can hold more of a room. Null if there are none.</summary>
    private FloorRange? FindLargerRange(FloorRange range, RoomRules rule)
    {
        int capacity = generators.GetCapacity(rule, range);
        int furthest = Math.Max(Math.Abs(rule.OnFloors.Min ?? 0), Math.Abs(rule.OnFloors.Max ?? 0))
            + range.Top - range.Bottom + 1;

        return Enumerable.Range(1, furthest)
            .SelectMany(distance => new[]
                {
                    range with { Top = Math.Max(range.Top, distance) }, range with { Bottom = Math.Min(range.Bottom, -distance) }
                }
                .OrderBy(larger => larger.Top > (rules.TopFloor.Max ?? 0)))
            .Where(larger => (settings.BottomFloor is null || larger.Bottom == range.Bottom)
                && (settings.TopFloor is null || larger.Top == range.Top))
            .Where(larger => generators.GetCapacity(rule, larger) > capacity)
            .Cast<FloorRange?>()
            .FirstOrDefault();
    }

    /// <summary>The largest floor if the map has these floors.</summary>
    // The type file may name a floor this map does not have. The closest one is used then.
    private int GetLargestFloor(FloorRange range) =>
        settings.LargestFloorLevel ?? Math.Clamp(rules.LargestFloorLevel, range.Bottom, range.Top);

    /// <summary>Rolls a shape that the largest floor gets enough rooms for, if it can have one and the caller set none.</summary>
    private FloorShape ChooseShape(Attempt attempt, int largestFloor)
    {
        List<FloorShape> possible = generators.Get(largestFloor).GetFloorShapes();

        if (settings.FloorShape != FloorShape.None || possible.Count == 0)
        {
            return settings.FloorShape;
        }

        List<FloorShape> shapes = possible.Where(shape => FindFloors(attempt, shape) is not null).ToList();
        return shapes.Count > 0
            ? SeededRandom.ForStage(seed, GenerationStage.FloorShape).Pick(shapes)
            : FloorShape.Rectangle;
    }

    /// <summary>Picks a group by weight, and then a count inside it. Without any groups, the count is 0.</summary>
    private static int RollCount(SeededRandom random, List<RoomCountGroup> groups)
    {
        if (groups.Count == 0)
        {
            return 0;
        }

        RoomCountGroup group = random.PickWeighted(groups, group => group.Weight);
        return random.NextInt(group.Min, group.Max);
    }
}
