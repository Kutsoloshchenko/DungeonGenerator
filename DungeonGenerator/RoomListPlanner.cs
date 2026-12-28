namespace DungeonGenerator;

/// <summary>Decides how many rooms a map has and what each one is for. Planning steps 1 to 3.</summary>
[Obsolete(OldWorkflow.Message)]
internal static class RoomListPlanner
{
    /// <summary>
    /// Makes the list of rooms, secret rooms last. They have an ID and a purpose, but no floor or place yet.
    /// Counts that are not set are rolled and filled in on the settings.
    /// </summary>
    [Obsolete(OldWorkflow.Message)]
    public static List<PlannedRoom> Plan(
        long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows)
    {
        RollCounts(seed, settings, rules);

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Purposes);
        List<RoomRules> picked = PickNormalRooms(random, settings, rules, workflows);
        picked.AddRange(PickSecretRooms(random, settings, rules));

        return picked
            .Select((room, index) => new PlannedRoom
            {
                Id = index + 1,
                Purpose = room.Purpose,
                IsSecret = room.IsSecret
            })
            .ToList();
    }

    private static void RollCounts(long seed, GenerationSettings settings, TypeRules rules)
    {
        if (settings.NumberOfRooms is null)
        {
            // The spec does not say what happens if the roll is too low for the floors the map must have.
            // It is raised, so there is one more room for each floor besides the first.
            (_, int highestBottom, int lowestTop, _) = SettingsCheck.GetFloorLimits(settings, rules);
            SeededRandom roomRandom = SeededRandom.ForStage(seed, GenerationStage.RoomCount);
            settings.NumberOfRooms = Math.Max(
                RoomChooser.RollGroup(roomRandom, rules.NumberOfRooms), rules.GetRequiredRooms() + lowestTop - highestBottom);
        }

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.SecretCounts);
        settings.NumberOfSecretRooms ??= RoomChooser.RollGroup(random, rules.NumberOfSecretRooms);
        settings.NumberOfSecretPaddings ??= RoomChooser.RollGroup(random, rules.NumberOfSecretPaddings);
    }

    private static List<RoomRules> PickNormalRooms(
        SeededRandom random, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows)
    {
        int numberOfRooms = settings.NumberOfRooms!.Value;
        List<RoomRules> normalRooms = rules.Rooms.Where(room => !room.IsSecret).ToList();
        List<RoomRules> picked = [];

        // A purpose that the floors have no place for has a maximum of 0, even if the type file requires it.
        foreach (RoomRules room in normalRooms)
        {
            int required = Math.Min(room.Count.Min ?? 0, MaxCount(room, settings, rules, workflows));
            picked.AddRange(Enumerable.Repeat(room, required));
        }

        // The spec does not say what happens if there are more scaling rooms than places left.
        // They stop there, because the number of rooms is fixed.
        foreach (RoomRules room in normalRooms.Where(room => room.ScalesEvery is not null))
        {
            int wanted = Math.Min(RoomChooser.GetScaledCount(room, numberOfRooms), MaxCount(room, settings, rules, workflows));

            while (picked.Count < numberOfRooms && picked.Count(other => other == room) < wanted)
            {
                picked.Add(room);
            }
        }

        while (picked.Count < numberOfRooms)
        {
            List<RoomRules> candidates = normalRooms
                .Where(room => room is { ScalesEvery: null, Weight: > 0 })
                .Where(room => !(picked.Count(other => other == room) >= room.Count.Max))
                .ToList();

            if (!candidates.Any(HasPlace))
            {
                break;
            }

            // A pick without a place is rolled again instead of being left out of the candidates.
            // The floors rolled later are filled in on the settings, and leaving out purposes because
            // of them would give different rooms when those settings are run again.
            RoomRules pick = random.PickWeighted(candidates, room => room.Weight);

            if (HasPlace(pick))
            {
                picked.Add(pick);
            }
        }

        // The spec does not say what happens here, so it is an error like the other counts that cannot work.
        if (picked.Count != numberOfRooms)
        {
            throw new ArgumentException(
                $"The map should have {numberOfRooms} rooms, but {settings.Type} gives {picked.Count} on these floors.");
        }

        return picked;

        bool HasPlace(RoomRules room) =>
            picked.Count(other => other == room) < MaxCount(room, settings, rules, workflows);
    }

    private static List<RoomRules> PickSecretRooms(
        SeededRandom random, GenerationSettings settings, TypeRules rules)
    {
        List<RoomRules> secretRooms = rules.Rooms.Where(room => room.IsSecret).ToList();

        // The spec does not say what happens here. Padding also needs the size range of a secret room.
        if (secretRooms.Count == 0 && settings.NumberOfSecretRooms + settings.NumberOfSecretPaddings > 0)
        {
            throw new ArgumentException($"The type {settings.Type} has no secret rooms, so it cannot have paddings either.");
        }

        return Enumerable.Range(0, settings.NumberOfSecretRooms!.Value)
            .Select(_ => random.PickWeighted(secretRooms, room => room.Weight))
            .ToList();
    }

    /// <summary>How many of this room the map can have. The floors are not rolled yet, so all that are possible count.</summary>
    private static int MaxCount(
        RoomRules room, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows)
    {
        (int lowestBottom, _, int lowestTop, int highest) = SettingsCheck.GetFloorLimits(settings, rules);
        int lowest = room.TopFloorOnly ? lowestTop : lowestBottom;
        int floors = Enumerable.Range(lowest, highest - lowest + 1).Count(floor => workflows.CanBeOn(room, floor));

        if (floors == 0)
        {
            return 0;
        }

        // Only one floor is the top floor.
        int perFloorLimit = room.MaxPerFloor * (room.TopFloorOnly ? 1 : floors) ?? int.MaxValue;
        return Math.Min(room.Count.Max ?? int.MaxValue, perFloorLimit);
    }
}
