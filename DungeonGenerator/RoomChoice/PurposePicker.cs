namespace DungeonGenerator;

/// <summary>Picks what the rooms are for. What the map must have always goes first. Planning steps 4 and 6.</summary>
/// <param name="type">The name of the type, for the errors.</param>
internal sealed class PurposePicker(long seed, string? type, TypeRules rules, FloorWorkflows workflows)
{
    private readonly List<RoomRules> _normalRules = rules.Rooms.Where(rule => !rule.IsSecret).ToList();
    private readonly List<RoomRules> _secretRules = rules.Rooms.Where(rule => rule is { IsSecret: true, Weight: > 0 }).ToList();

    /// <summary>
    /// Picks the purposes for a range of floors: minimum counts, scaling rooms, and then optional rooms by weight.
    /// </summary>
    /// <returns>Null if the number of rooms is too low, or a floor would not get the rooms it needs.</returns>
    public List<RoomRules>? PickNormal(int numberOfRooms, FloorRange range, int largestFloor, FloorShape shape)
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Purposes);
        List<RoomRules> picked = PickRequired(numberOfRooms, GetMaxCount);

        if (picked.Count > numberOfRooms || _normalRules.Exists(rule => GetMaxCount(rule) < rule.Count.Min))
        {
            return null;
        }

        while (picked.Count < numberOfRooms)
        {
            // Floors that need a room get one first.
            int missing = CountMissing(picked);
            List<RoomRules> candidates = _normalRules
                .Where(rule => rule is { ScalesEvery: null, Weight: > 0 })
                .Where(rule => picked.Count(other => other == rule) < GetMaxCount(rule))
                .Where(rule => missing == 0 || CountMissing([.. picked, rule]) < missing)
                .ToList();

            if (candidates.Count == 0)
            {
                return null;
            }

            picked.Add(random.PickWeighted(candidates, rule => rule.Weight));
        }

        return CountMissing(picked) == 0 ? picked : null;

        int GetMaxCount(RoomRules rule) =>
            Math.Min(rule.Count.Max ?? int.MaxValue, workflows.GetCapacity(rule, range));

        // How many of the rooms that the floors need are missing.
        int CountMissing(List<RoomRules> rooms)
        {
            // One room with the way into the map is kept for floor 0: the one with the least choice.
            RoomRules? entrance = rooms
                .Where(rule => rule.HasEntrance && workflows.GetAllowedFloors(rule, range).Contains(0))
                .MinBy(rule => workflows.GetAllowedFloors(rule, range).Count);
            List<RoomRules> left = [.. rooms];
            List<(RoomRules, int)> placed = entrance is null ? [] : [(entrance, 0)];
            List<FloorNeed> needs = FloorNeed.FindAll(workflows, range, largestFloor, shape, placed);

            if (entrance is not null)
            {
                left.Remove(entrance);
            }

            return needs.Count - FloorNeed.CountFilled(workflows, range, needs, left, placed);
        }
    }

    /// <summary>The minimum count of every purpose, and then the scaling rooms.</summary>
    /// <param name="getMaxCount">How many scaling rooms of a purpose there can be.</param>
    public List<RoomRules> PickRequired(int numberOfRooms, Func<RoomRules, int> getMaxCount)
    {
        List<RoomRules> picked = _normalRules.SelectMany(rule => Enumerable.Repeat(rule, rule.Count.Min ?? 0)).ToList();

        // The spec does not say what happens if there are more scaling rooms than the map has rooms left. They stop there.
        foreach (RoomRules rule in _normalRules.Where(rule => rule.ScalesEvery is not null))
        {
            int wanted = Math.Min(rule.GetScaledCount(numberOfRooms), getMaxCount(rule));

            while (picked.Count < numberOfRooms && picked.Count(other => other == rule) < wanted)
            {
                picked.Add(rule);
            }
        }

        return picked;
    }

    /// <summary>Picks the secret rooms, from those that a floor of the map can have.</summary>
    /// <param name="bottomFloor">The bottom floor if it is settled.</param>
    /// <param name="topFloor">The top floor if it is settled.</param>
    /// <param name="canLeaveOut">Whether there can be fewer if no floor can have one, because the caller did not ask for them.</param>
    public List<RoomRules> PickSecret(int count, int paddings, int? bottomFloor, int? topFloor, bool canLeaveOut)
    {
        // The spec does not say what happens here. Padding also needs the size range of a secret room.
        if (_secretRules.Count == 0 && count + paddings > 0)
        {
            throw new ArgumentException($"The type {type} has no secret rooms, so it cannot have paddings either.");
        }

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Secrets);
        List<RoomRules> possible = _secretRules.Where(HasFloor).ToList();
        List<RoomRules> picked = [];

        // One that cannot be on the map is rolled again. Leaving it out of the roll would give other rooms in a rerun,
        // which has the floors filled in.
        while (picked.Count < count && possible.Count > 0)
        {
            RoomRules rule = random.PickWeighted(_secretRules, rule => rule.Weight);

            if (possible.Contains(rule))
            {
                picked.Add(rule);
            }
        }

        if (picked.Count < count && !canLeaveOut)
        {
            throw new ArgumentException(
                $"{_secretRules[0].Purpose} needs floor {_secretRules[0].GetClosestFloor()}, but the map cannot have that floor for it.");
        }

        return picked;

        // One floor past the closest one is enough to find a floor above or below ground.
        bool HasFloor(RoomRules rule)
        {
            int bottom = bottomFloor ?? Math.Min(0, rule.GetClosestFloor()) - 1;
            int top = topFloor ?? Math.Max(0, rule.GetClosestFloor()) + 1;
            return workflows.GetAllowedFloors(rule, new FloorRange(bottom, top)).Count > 0;
        }
    }

    /// <summary>Makes the rooms for the chosen floors, secret rooms and paddings last. They do not have a floor yet.</summary>
    public List<PlannedRoom> MakeRooms(ChosenFloors floors)
    {
        List<PlannedRoom> rooms = [];
        PickNormal(floors.NumberOfRooms, floors.Range, floors.Largest, floors.Shape)!.ForEach(rule => Add(rule, false));
        floors.SecretRooms.ForEach(rule => Add(rule, false));

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.PaddingPurposes);

        for (int i = 0; i < floors.NumberOfPaddings; i++)
        {
            Add(random.PickWeighted(_secretRules, rule => rule.Weight), true);
        }

        return rooms;

        void Add(RoomRules rule, bool isPadding) => rooms.Add(new PlannedRoom
        {
            Id = rooms.Count + 1, Purpose = rule.Purpose, IsSecret = rule.IsSecret, IsPadding = isPadding
        });
    }
}
