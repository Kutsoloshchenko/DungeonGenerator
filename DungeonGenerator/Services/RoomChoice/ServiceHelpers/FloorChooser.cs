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
    /// <param name="SecretBelow">Whether there has to be a secret room on the extra floor below the normal ones.</param>
    /// <param name="SecretAbove">Whether there has to be a secret room on the extra floor above the normal ones.</param>
    private sealed record Attempt(
        int NumberOfRooms, FloorRange Rolled, List<RoomRules> Secrets, bool SecretBelow, bool SecretAbove)
    {
        /// <summary>The extra floors that have to get a secret room, if the normal floors are these.</summary>
        public List<int> GetWithSecret(FloorRange range)
        {
            List<int> below = SecretBelow ? [range.Bottom - 1] : [];
            List<int> above = SecretAbove ? [range.Top + 1] : [];
            return [.. below, .. above];
        }
    }

    public ChosenFloors Choose()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.RoomCount);
        int numberOfRooms = settings.NumberOfRooms ?? random.RollCount(rules.NumberOfRooms);

        random = SeededRandom.ForStage(seed, GenerationStage.SecretCounts);
        int secretRooms = settings.NumberOfSecretRooms
            ?? Math.Max(random.RollCount(rules.NumberOfSecretRooms), settings.FewestSecretRooms);
        int paddings = settings.NumberOfSecretPaddings ?? random.RollCount(rules.NumberOfSecretPaddings);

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
    /// Finds the floors that the list of rooms needs, and additional ones. Unless the caller wants hidden floors, a secret room
    /// only has to be on an extra floor if there is no other way.
    /// </summary>
    /// <returns>Null if no floors work.</returns>
    private ChosenFloors? TryChoose(int fewestRooms, FloorRange rolled, List<RoomRules> secrets, int paddings)
    {
        // The number of rooms is raised if it was rolled and is too low for the floors.
        FloorRange needed = GetNeededFloors(fewestRooms, secrets);
        int mostRooms = settings.NumberOfRooms ?? Math.Max(fewestRooms,
            rules.GetRequiredRooms() + needed.Top - needed.Bottom + FloorOutline.GetRoomsNeeded(settings.FloorShape));

        foreach ((bool secretBelow, bool secretAbove) in GetWaysToHide())
        {
            for (int numberOfRooms = fewestRooms; numberOfRooms <= mostRooms; numberOfRooms++)
            {
                Attempt attempt = new(numberOfRooms, rolled, secrets, secretBelow, secretAbove);

                if (FindFloors(attempt, settings.FloorShape) is { } floors)
                {
                    FloorShape shape = ChooseShape(attempt, GetLargestFloor(floors));
                    FloorRange range = FindFloors(attempt, shape)!.Value;
                    List<RoomRules> normal = purposes.PickNormal(numberOfRooms, range, GetLargestFloor(range), shape)!;
                    return new ChosenFloors
                    {
                        Range = range,
                        WithSecret = RollWithSecret(attempt, range, normal),
                        Largest = GetLargestFloor(range),
                        Shape = shape,
                        NormalRooms = normal,
                        SecretRooms = secrets,
                        NumberOfPaddings = paddings
                    };
                }
            }
        }

        return null;
    }

    /// <summary>Whether a secret room has to be on the extra floor below and above the normal ones, in the order to try.</summary>
    private List<(bool Below, bool Above)> GetWaysToHide()
    {
        List<(bool Below, bool Above)> ways = [(false, false), (true, false), (false, true), (true, true)];
        ways.RemoveAll(way => (settings.HidesBelow && !way.Below) || (settings.HidesAbove && !way.Above));
        return ways;
    }

    /// <summary>
    /// Rolls whether secret rooms get the extra floor below or above the normal ones, on top of those that the map needs. An
    /// extra floor with other rooms is always possible. A hidden one has to be allowed by the type and the caller.
    /// </summary>
    private List<int> RollWithSecret(Attempt attempt, FloorRange range, List<RoomRules> normal)
    {
        FloorRange ofType = new(rules.BottomFloor.Min ?? 0, rules.TopFloor.Max ?? 0);
        List<int> chosen = attempt.GetWithSecret(range);

        foreach (int floor in new[] { range.Bottom - 1, range.Top + 1 }.Except(chosen))
        {
            // A rerun has the hidden floors filled in, so the roll of one floor must not depend on the other.
            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.HiddenFloors, floor);
            List<int> more = [.. chosen, floor];

            // For each secret room, the extra floor is as likely as one of the others.
            if ((ChosenFloors.HasRooms(floor, range, normal) || (CanBeHidden(floor) && ofType.Contains(floor)))
                && attempt.Secrets.Exists(rule => generators.CanBeOn(rule, floor) && random.NextInt(0, range.Top - range.Bottom + 1) == 0)
                && generators.FindForExtraFloors(attempt.Secrets, more, range) is not null)
            {
                chosen = more;
            }
        }

        return chosen.Order().ToList();
    }

    /// <summary>Whether the caller allows an extra floor with nothing but a secret room.</summary>
    private bool CanBeHidden(int floor) => floor > 0
        ? settings.HidesAbove || settings is { HiddenFloors: null, TopFloor: null }
        : settings.HidesBelow || settings is { HiddenFloors: null, BottomFloor: null };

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
            where generators.FindForExtraFloors(attempt.Secrets, attempt.GetWithSecret(range), range) is not null
                && purposes.PickNormal(attempt.NumberOfRooms, range, GetLargestFloor(range), shape) is { } normal
                && attempt.GetWithSecret(range).TrueForAll(floor => ChosenFloors.HasRooms(floor, range, normal) || CanBeHidden(floor))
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

        // A new top floor moves the extra floor above it, which can then be too high for its rooms. So this starts over.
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
}
