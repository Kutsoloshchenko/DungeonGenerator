namespace DungeonGenerator;

/// <summary>
/// Rolls how many rooms there are and the floor shape, and chooses floors that get enough rooms. Planning steps 3 to 5.
/// </summary>
internal sealed class FloorChooser(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, PurposePicker purposes,
    List<string> warnings)
{
    /// <summary>What is settled before the floors are chosen, by the caller or by an earlier choice.</summary>
    /// <param name="CanAddRooms">Whether the number of rooms is raised if it is too low for the floors.</param>
    /// <param name="Shape">None if there is a choice.</param>
    /// <param name="Bottom">Null if there is a choice. The same goes for the other floors.</param>
    private sealed record Settled(
        int NumberOfRooms, bool CanAddRooms, FloorShape Shape, int? Bottom, int? Top, int? Largest);

    /// <summary>One way to choose the floors.</summary>
    /// <param name="Rolled">The floors from the ranges of the type.</param>
    /// <param name="HidesBelow">Whether there is a hidden floor below the others.</param>
    /// <param name="HidesAbove">Whether there is a hidden floor above the others.</param>
    private sealed record Attempt(
        int NumberOfRooms, Settled Settled, FloorRange Rolled, List<RoomRules> Secrets, bool HidesBelow, bool HidesAbove);

    public ChosenFloors Choose()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.RoomCount);
        Settled settled = new(
            settings.NumberOfRooms ?? RollCount(random, rules.NumberOfRooms), settings.NumberOfRooms is null,
            settings.FloorShape, settings.BottomFloor, settings.TopFloor, settings.LargestFloorLevel);

        random = SeededRandom.ForStage(seed, GenerationStage.SecretCounts);
        int secretRooms = settings.NumberOfSecretRooms ?? RollCount(random, rules.NumberOfSecretRooms);
        int paddings = settings.NumberOfSecretPaddings ?? RollCount(random, rules.NumberOfSecretPaddings);

        ChosenFloors chosen = Choose(settled, secretRooms, paddings, canLeaveOutSecrets: settings.NumberOfSecretRooms is null);

        // A rerun has the other values filled in, which can lead to other floors. So the ones it would choose are used.
        while (chosen.Hidden.Count > 0 && Settle(chosen) is var next && next != settled)
        {
            settled = next;
            chosen = Choose(settled, chosen.SecretRooms.Count, paddings, canLeaveOutSecrets: false);
        }

        return chosen;

        // The end with a hidden floor is left out of the resolved settings, so a rerun hides it again.
        static Settled Settle(ChosenFloors chosen) => new(
            chosen.NumberOfRooms, false, chosen.Shape,
            chosen.Hidden.Contains(chosen.Range.Bottom - 1) ? null : chosen.Range.Bottom,
            chosen.Hidden.Contains(chosen.Range.Top + 1) ? null : chosen.Range.Top,
            chosen.Largest);
    }

    private ChosenFloors Choose(Settled settled, int numberOfSecretRooms, int paddings, bool canLeaveOutSecrets)
    {
        List<RoomRules> secrets = purposes.PickSecret(
            numberOfSecretRooms, paddings, settled.Bottom, settled.Top, canLeaveOutSecrets);
        WarnAboutLeftOut(numberOfSecretRooms - secrets.Count);

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Floors);
        int highestBottom = rules.BottomFloor.Max ?? 0;
        int lowestTop = rules.TopFloor.Min ?? 0;
        int rolledBottom = random.NextInt(Math.Min(rules.BottomFloor.Min ?? 0, highestBottom), highestBottom);
        int rolledTop = random.NextInt(lowestTop, Math.Max(rules.TopFloor.Max ?? 0, lowestTop));

        while (true)
        {
            if (TryChoose(settled, new FloorRange(rolledBottom, rolledTop), secrets, paddings) is { } chosen)
            {
                return chosen;
            }

            if (!canLeaveOutSecrets || secrets.Count == 0)
            {
                throw new ArgumentException(
                    $"{settings.Type} has no floors that work for {settled.NumberOfRooms} rooms and {secrets.Count} secret rooms."
                    + $" The floor shape is {settled.Shape}.");
            }

            secrets.RemoveAt(secrets.Count - 1);
            WarnAboutLeftOut(1);
        }
    }

    private void WarnAboutLeftOut(int secretRooms) =>
        warnings.AddRange(Enumerable.Repeat("A secret room was left out, because no floor can have it.", secretRooms));

    /// <summary>
    /// Finds the floors that the list of rooms needs, and additional ones. Hidden floors are only used if there is no
    /// other way.
    /// </summary>
    /// <returns>Null if no floors work.</returns>
    private ChosenFloors? TryChoose(Settled settled, FloorRange rolled, List<RoomRules> secrets, int paddings)
    {
        FloorRange needed = GetNeededFloors(settled, settled.NumberOfRooms, secrets);
        int mostRooms = settled.CanAddRooms
            ? Math.Max(settled.NumberOfRooms,
                rules.GetRequiredRooms() + needed.Top - needed.Bottom + FloorOutline.GetRoomsNeeded(settled.Shape))
            : settled.NumberOfRooms;

        foreach ((bool hidesBelow, bool hidesAbove) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            for (int numberOfRooms = settled.NumberOfRooms; numberOfRooms <= mostRooms; numberOfRooms++)
            {
                Attempt attempt = new(numberOfRooms, settled, rolled, secrets, hidesBelow, hidesAbove);

                if (FindFloors(attempt, settled.Shape) is { } floors)
                {
                    FloorShape shape = ChooseShape(attempt, GetLargestFloor(settled, floors));
                    return Finish(attempt, FindFloors(attempt, shape)!.Value, shape, paddings);
                }
            }
        }

        return null;
    }

    private ChosenFloors Finish(Attempt attempt, FloorRange range, FloorShape shape, int paddings) => new()
    {
        Range = range,
        Hidden = [.. attempt.HidesBelow ? [range.Bottom - 1] : Array.Empty<int>(), .. attempt.HidesAbove ? [range.Top + 1] : Array.Empty<int>()],

        // An end can only get a hidden floor if it is as low or high as rolled, and not moved because of the rooms.
        // Otherwise a rerun, which has the other end filled in, could choose this end in another way.
        CanHideBelow = attempt.Settled.Bottom is null && !attempt.HidesBelow
            && range.Bottom == attempt.Rolled.Bottom && range.Bottom > (rules.BottomFloor.Min ?? 0),
        CanHideAbove = attempt.Settled.Top is null && !attempt.HidesAbove
            && range.Top == attempt.Rolled.Top && range.Top < (rules.TopFloor.Max ?? 0),
        Largest = GetLargestFloor(attempt.Settled, range),
        Shape = shape,
        NumberOfRooms = attempt.NumberOfRooms,
        SecretRooms = attempt.Secrets,
        NumberOfPaddings = paddings
    };

    /// <summary>
    /// The floors with normal rooms. If the rooms do not fit on the rolled floors, more are added within the ranges of
    /// the type.
    /// </summary>
    /// <returns>Null if the rooms cannot fill any floors that work for all of them.</returns>
    private FloorRange? FindFloors(Attempt attempt, FloorShape shape)
    {
        (int numberOfRooms, Settled settled, FloorRange rolled, List<RoomRules> secrets, bool hidesBelow, bool hidesAbove) = attempt;

        if ((hidesBelow && settled.Bottom is not null) || (hidesAbove && settled.Top is not null))
        {
            return null;
        }

        FloorRange needed = GetNeededFloors(settled, numberOfRooms, []);
        FloorRange withSecrets = GetNeededFloors(settled, numberOfRooms, secrets);
        int lowest = settled.Bottom ?? Math.Min(rolled.Bottom, withSecrets.Bottom);
        int highest = settled.Top ?? Math.Max(rolled.Top, withSecrets.Top);
        int lowestPossible = settled.Bottom ?? Math.Min(lowest, rules.BottomFloor.Min ?? 0);
        int highestPossible = settled.Top ?? Math.Max(highest, rules.TopFloor.Max ?? 0);

        // The spec does not say which additional floor is left out if there are not enough rooms for all of them.
        // The upper ones are, until the lower ones have rooms.
        IEnumerable<FloorRange?> ranges =
            from bottom in Enumerable.Range(lowestPossible, needed.Bottom - lowestPossible + 1)
            from top in Enumerable.Range(needed.Top, highestPossible - needed.Top + 1)
            orderby Math.Max(0, lowest - bottom) + Math.Max(0, top - highest), bottom, top descending
            let range = new FloorRange(bottom, top)
            where HaveSecretsAFloor(range)
                && purposes.PickNormal(numberOfRooms, range, GetLargestFloor(settled, range), shape) is not null
            select (FloorRange?)range;
        return ranges.FirstOrDefault();

        bool HaveSecretsAFloor(FloorRange range)
        {
            List<RoomRules> left = [.. secrets];

            // A hidden floor has one secret room, which can only be there.
            return (!hidesBelow || (workflows.FindForHiddenFloor(left, range.Bottom - 1, range) is { } below && left.Remove(below)))
                && (!hidesAbove || (workflows.FindForHiddenFloor(left, range.Top + 1, range) is { } above && left.Remove(above)))
                && left.TrueForAll(rule => left.Count(other => other == rule) <= workflows.GetCapacity(rule, range));
        }
    }

    /// <summary>
    /// The floors the map cannot do without: the smallest range of the type, what the caller set, and one for every
    /// required and scaling room.
    /// </summary>
    /// <param name="secrets">The secret rooms that need a floor too.</param>
    private FloorRange GetNeededFloors(Settled settled, int numberOfRooms, List<RoomRules> secrets)
    {
        int largest = settled.Largest ?? 0;
        FloorRange range = new(
            settled.Bottom ?? Math.Min(largest, rules.BottomFloor.Max ?? 0),
            settled.Top ?? Math.Max(largest, rules.TopFloor.Min ?? 0));
        List<RoomRules> list = [.. purposes.PickRequired(numberOfRooms, _ => int.MaxValue), .. secrets];

        // A new top floor can take the only floor of a room that has to be on the top floor, so this starts over.
        while (list.Find(rule => workflows.GetCapacity(rule, range) < list.Count(other => other == rule)) is { } rule)
        {
            if (FindLargerRange(settled, range, rule) is { } larger)
            {
                range = larger;
                continue;
            }

            if (!rule.IsSecret && workflows.GetCapacity(rule, range) < rule.Count.Min)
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
    private FloorRange? FindLargerRange(Settled settled, FloorRange range, RoomRules rule)
    {
        int capacity = workflows.GetCapacity(rule, range);
        int furthest = Math.Max(Math.Abs(rule.OnFloors.Min ?? 0), Math.Abs(rule.OnFloors.Max ?? 0))
            + range.Top - range.Bottom + 1;

        return Enumerable.Range(1, furthest)
            .SelectMany(distance => new[]
                {
                    range with { Top = Math.Max(range.Top, distance) }, range with { Bottom = Math.Min(range.Bottom, -distance) }
                }
                .OrderBy(larger => larger.Top > (rules.TopFloor.Max ?? 0)))
            .Where(larger => (settled.Bottom is null || larger.Bottom == range.Bottom)
                && (settled.Top is null || larger.Top == range.Top))
            .Where(larger => workflows.GetCapacity(rule, larger) > capacity)
            .Cast<FloorRange?>()
            .FirstOrDefault();
    }

    /// <summary>The largest floor if the map has these floors.</summary>
    // The type file may name a floor this map does not have. The closest one is used then.
    private int GetLargestFloor(Settled settled, FloorRange range) =>
        settled.Largest ?? Math.Clamp(rules.LargestFloorLevel, range.Bottom, range.Top);

    /// <summary>Rolls a shape that the largest floor gets enough rooms for, if it can have one and none is settled.</summary>
    private FloorShape ChooseShape(Attempt attempt, int largestFloor)
    {
        List<FloorShape> possible = workflows.Get(largestFloor).GetFloorShapes();

        if (attempt.Settled.Shape != FloorShape.None || possible.Count == 0)
        {
            return attempt.Settled.Shape;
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
