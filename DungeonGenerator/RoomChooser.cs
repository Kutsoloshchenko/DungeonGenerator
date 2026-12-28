using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Chooses the floors, the rooms and the floor of each room for the "smallest first" workflow. What the map must have
/// always goes first. Planning steps 3 to 8.
/// </summary>
internal sealed class RoomChooser(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, List<string> warnings)
{
    /// <summary>A room that a floor still needs.</summary>
    private sealed record Need(int Floor, bool IsOpenRoom);

    private readonly List<RoomRules> _normalRules = rules.Rooms.Where(rule => !rule.IsSecret).ToList();
    private readonly List<RoomRules> _secretRules = rules.Rooms.Where(rule => rule is { IsSecret: true, Weight: > 0 }).ToList();

    /// <summary>The secret rooms, without paddings.</summary>
    private readonly List<RoomRules> _secrets = [];

    /// <summary>Floors that were added for a secret room, and that no normal room can be on.</summary>
    private List<int> _hiddenFloors = [];

    // An end can only get a hidden floor if it is as low or high as rolled, and not moved because of the rooms.
    // Otherwise a rerun, which has the other end filled in, could choose this end in another way.
    private bool _canHideBelow;
    private bool _canHideAbove;

    /// <summary>The lowest floor that is not hidden.</summary>
    public int Bottom { get; private set; }

    /// <summary>The highest floor that is not hidden.</summary>
    public int Top { get; private set; }

    /// <summary>
    /// All rooms, secret rooms and paddings included. The ones the map needs most are first, and they are put on
    /// floors and placed in this order.
    /// </summary>
    public List<PlannedRoom> Rooms { get; } = [];

    /// <summary>Rolls how many rooms there are and the floor shape, and chooses floors that get enough rooms.</summary>
    /// <remarks>The counts, floor shape, floor range and largest floor are filled in on the settings if they are not set.</remarks>
    public void ChooseFloors()
    {
        var before = GetFilledIn();
        bool canAddRooms = settings.NumberOfRooms is null;
        bool canLeaveOutSecrets = settings.NumberOfSecretRooms is null;
        RollCounts();
        PickSecretRooms(canLeaveOutSecrets);

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Floors);
        int highestBottom = rules.BottomFloor.Max ?? 0;
        int lowestTop = rules.TopFloor.Min ?? 0;
        int rolledBottom = random.NextInt(Math.Min(rules.BottomFloor.Min ?? 0, highestBottom), highestBottom);
        int rolledTop = random.NextInt(lowestTop, Math.Max(rules.TopFloor.Max ?? 0, lowestTop));

        while (!TryChooseFloors(rolledBottom, rolledTop, canAddRooms))
        {
            if (!canLeaveOutSecrets || _secrets.Count == 0)
            {
                throw new ArgumentException(
                    $"{settings.Type} has no floors that work for {settings.NumberOfRooms} rooms and {_secrets.Count} secret rooms."
                    + $" The floor shape is {settings.FloorShape}.");
            }

            _secrets.RemoveAt(_secrets.Count - 1);
            LeaveOutSecretRooms(1);
        }

        bool isBelowHidden = _hiddenFloors.Contains(Bottom - 1);
        bool isAboveHidden = _hiddenFloors.Contains(Top + 1);
        _canHideBelow = settings.BottomFloor is null && !isBelowHidden && Bottom == rolledBottom && Bottom > (rules.BottomFloor.Min ?? 0);
        _canHideAbove = settings.TopFloor is null && !isAboveHidden && Top == rolledTop && Top < (rules.TopFloor.Max ?? 0);
        settings.LargestFloorLevel = GetLargestFloor(Bottom, Top);

        // The end with a hidden floor is left out of the resolved settings, so a rerun hides it again.
        settings.BottomFloor = isBelowHidden ? null : Bottom;
        settings.TopFloor = isAboveHidden ? null : Top;

        // A rerun has the other values filled in, which can lead to other floors. So the ones it would choose are used.
        if (_hiddenFloors.Count > 0 && GetFilledIn() != before)
        {
            ChooseFloors();
        }

        (int?, FloorShape, int?, int?, int?) GetFilledIn() => (settings.NumberOfRooms, settings.FloorShape,
            settings.BottomFloor, settings.TopFloor, settings.LargestFloorLevel);
    }

    /// <summary>Makes the rooms for the chosen floors, secret rooms and paddings last.</summary>
    public void MakeRooms()
    {
        ChooseRooms(Bottom, Top, settings.FloorShape)!.ForEach(rule => Add(rule, false));
        _secrets.ForEach(rule => Add(rule, false));

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.PaddingPurposes);

        for (int i = 0; i < settings.NumberOfSecretPaddings; i++)
        {
            Add(random.PickWeighted(_secretRules, rule => rule.Weight), true);
        }

        void Add(RoomRules rule, bool isPadding) => Rooms.Add(new PlannedRoom
        {
            Id = Rooms.Count + 1, Purpose = rule.Purpose, IsSecret = rule.IsSecret, IsPadding = isPadding
        });
    }

    /// <summary>Puts every room on a floor. No floor stays empty.</summary>
    public void PutOnFloors()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.RoomFloors);
        List<PlannedRoom> normal = Rooms.Where(room => !room.IsSecret).ToList();
        List<PlannedRoom> optional = GetOptional(normal);
        List<PlannedRoom> placed = [];

        PutRoomsWithoutChoice(normal.Except(optional), placed);
        PutEntrance(normal, placed);
        FillNeeds(random, normal, optional, placed);

        foreach (PlannedRoom room in normal.Except(placed).OrderBy(optional.Contains).ToList())
        {
            Put(room, PickFloor(random, room, placed), placed);
        }

        List<PlannedRoom> secrets = Rooms.Where(room => room is { IsSecret: true, IsPadding: false }).ToList();

        foreach (int floor in _hiddenFloors)
        {
            List<PlannedRoom> left = secrets.Except(placed).ToList();
            RoomRules rule = FindWithoutPlace(left.Select(GetRule).ToList(), floor, Bottom, Top)!;
            Put(left.Find(room => GetRule(room) == rule)!, floor, placed);
        }

        foreach (PlannedRoom room in secrets.Except(placed).ToList())
        {
            PutSecretRoom(room, placed);
        }

        PutPaddings(random, placed);

        // From here on, the order says which rooms go first.
        List<PlannedRoom> ordered = [.. placed.Except(optional).Where(room => !room.IsSecret), .. optional,
            .. Rooms.Where(room => room.IsSecret)];
        Rooms.Clear();
        Rooms.AddRange(ordered);
    }

    private void Put(PlannedRoom room, int floor, List<PlannedRoom> placed)
    {
        workflows.PutOnFloor(room, floor);
        placed.Add(room);
    }

    private void PutRoomsWithoutChoice(IEnumerable<PlannedRoom> required, List<PlannedRoom> placed)
    {
        foreach (PlannedRoom room in required.Where(room => GetAllowedFloors(room).Count == 1).ToList())
        {
            Put(room, GetAllowedFloors(room)[0], placed);
        }
    }

    /// <summary>Keeps a room for the way into the map, which is on floor 0. The one with the least choice is used.</summary>
    private void PutEntrance(List<PlannedRoom> normal, List<PlannedRoom> placed)
    {
        PlannedRoom? entrance = normal.Except(placed)
            .Where(room => HasEntrance(room) && GetAllowedFloors(room).Contains(0))
            .MinBy(room => GetAllowedFloors(room).Count);

        if (entrance is not null && !placed.Exists(room => room.Floor == 0 && HasEntrance(room)))
        {
            Put(entrance, 0, placed);
        }
    }

    /// <summary>Gives the largest floor the rooms for its shape, and then one to each empty floor.</summary>
    private void FillNeeds(
        SeededRandom random, List<PlannedRoom> normal, List<PlannedRoom> optional, List<PlannedRoom> placed)
    {
        while (GetNeeds(Bottom, Top, settings.FloorShape, placed.Select(room => (GetRule(room), room.Floor))) is [var need, .. var others])
        {
            // A room that another floor cannot do without is left for that one.
            List<PlannedRoom> left = normal.Except(placed).ToList();
            List<PlannedRoom> candidates = left
                .Where(room => GetAllowedFloors(room).Contains(need.Floor))
                .Where(room => GetRule(room).PassThrough || !need.IsOpenRoom)
                .Where(room => HasPlace(room, need.Floor, placed))
                .Where(room => CountFilled(
                    left.Where(other => other != room).Select(GetRule), others, Bottom, Top) == others.Count)
                .ToList();
            List<PlannedRoom> required = candidates.Except(optional).ToList();

            if (candidates.Count == 0)
            {
                throw new ArgumentException($"{settings.Type} has too few rooms that can be on floor {need.Floor}.");
            }

            Put(random.Pick(required.Count > 0 ? required : candidates), need.Floor, placed);
        }
    }

    private void PutPaddings(SeededRandom random, List<PlannedRoom> placed)
    {
        foreach (PlannedRoom padding in Rooms.Where(room => room.IsPadding).ToList())
        {
            if (GetAllowedFloors(padding).Exists(floor => HasPlace(padding, floor, placed)))
            {
                Put(padding, PickFloor(random, padding, placed), placed);
                continue;
            }

            Rooms.Remove(padding);
            warnings.Add("A secret padding was left out, because no floor can have one.");
        }
    }

    /// <summary>Turns optional rooms into halls on floors that need a way through and do not get a hallway.</summary>
    public void AddHalls()
    {
        if (rules.PreferHallways && rules.HallwayWidth is not { Min: null, Max: null })
        {
            return;
        }

        foreach (int floor in GetFloors())
        {
            List<PlannedRoom> normal = Rooms.Where(room => !room.IsSecret).ToList();
            List<RoomRules> halls = _normalRules
                .Where(rule => rule.IsHall && workflows.GetAllowedFloors(rule, Bottom, Top).Contains(floor))
                .Where(rule => !(normal.Count(room => room.Purpose == rule.Purpose) >= rule.Count.Max))
                .ToList();
            List<PlannedRoom> optional = GetOptional(normal).Where(CanSpare).ToList();
            List<PlannedRoom> onFloor = optional.Where(room => room.Floor == floor).ToList();
            optional = onFloor.Count > 0 ? onFloor : optional;

            if (halls.Count == 0 || optional.Count == 0
                || !workflows.Get(floor).Splitter.NeedsWayThrough(normal.Where(room => room.Floor == floor).ToList()))
            {
                continue;
            }

            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Hallways, floor);
            PlannedRoom hall = random.Pick(optional);
            hall.Purpose = random.Pick(halls).Purpose;
            workflows.PutOnFloor(hall, floor);

            // Another floor must keep the rooms it needs, and floor 0 its way into the map.
            bool CanSpare(PlannedRoom room)
            {
                List<PlannedRoom> others = normal.Where(other => other != room && other.Floor == room.Floor).ToList();
                return (room.Floor == floor
                        || GetNeeds(room.Floor, room.Floor, settings.FloorShape, others.Select(other => (GetRule(other), other.Floor))).Count == 0)
                    && !(room.Floor == 0 && HasEntrance(room) && !others.Exists(HasEntrance));
            }
        }
    }

    public void ChooseShapes() => Rooms.ForEach(ChooseShape);

    /// <summary>Puts a room on another floor, and chooses its shape again.</summary>
    public void Move(PlannedRoom room, int floor)
    {
        workflows.PutOnFloor(room, floor);
        ChooseShape(room);
    }

    /// <summary>The floors a room can be on. Hidden floors are not one of them.</summary>
    public List<int> GetAllowedFloors(PlannedRoom room) =>
        workflows.GetAllowedFloors(rules.GetRoom(room.Purpose), Bottom, Top)
            .Where(floor => !room.IsPadding || workflows.Get(floor).Splitter.CanHavePaddings)
            .ToList();

    /// <summary>Picks a group by weight, and then a count inside it. Without any groups, the count is 0.</summary>
    public static int RollGroup(SeededRandom random, List<RoomCountGroup> groups)
    {
        if (groups.Count == 0)
        {
            return 0;
        }

        RoomCountGroup group = random.PickWeighted(groups, group => group.Weight);
        return random.NextInt(group.Min, group.Max);
    }

    /// <summary>The number of rooms divided by ScalesEvery, with halves rounded up, within Count.</summary>
    public static int GetScaledCount(RoomRules rule, int numberOfRooms)
    {
        int every = rule.ScalesEvery!.Value;
        int rounded = (2 * numberOfRooms + every) / (2 * every);
        return Math.Clamp(rounded, rule.Count.Min ?? 0, rule.Count.Max ?? int.MaxValue);
    }

    private void ChooseShape(PlannedRoom room)
    {
        // A curved room needs a rectangle of 7x7, so it is not chosen if the range of the room does not allow that.
        Size largest = RoomPiece.GetLargest(rules.GetRoom(room.Purpose));
        List<RoomShape> shapes = room.Shapes
            .Where(shape => largest.Width >= RoomPlace.SmallestCurvedSide || shape is not (RoomShape.Round or RoomShape.Cave))
            .DefaultIfEmpty(RoomShape.Rectangle)
            .ToList();

        room.Shape = SeededRandom.ForRoom(seed, GenerationStage.RoomShapes, room.Id).Pick(shapes);
        room.Shapes = [room.Shape];
    }

    /// <summary>
    /// Finds the floors that the list of rooms needs, and additional ones. Hidden floors are only used if there is no
    /// other way.
    /// </summary>
    /// <param name="canAddRooms">Whether the number of rooms is raised if it is too low for the floors.</param>
    /// <returns>False if no floors work.</returns>
    private bool TryChooseFloors(int rolledBottom, int rolledTop, bool canAddRooms)
    {
        int rooms = settings.NumberOfRooms!.Value;
        (int neededBottom, int neededTop) = GetNeededFloors(_secrets);
        int highest = canAddRooms
            ? Math.Max(rooms, rules.GetRequiredRooms() + neededTop - neededBottom + FloorOutline.GetRoomsNeeded(settings.FloorShape))
            : rooms;

        foreach ((bool isBelowHidden, bool isAboveHidden) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            for (settings.NumberOfRooms = rooms; settings.NumberOfRooms <= highest; settings.NumberOfRooms++)
            {
                if (Find(settings.FloorShape) is not { } floors)
                {
                    continue;
                }

                RollFloorShape(GetLargestFloor(floors.Bottom, floors.Top), shape => Find(shape) is not null);
                (Bottom, Top) = Find(settings.FloorShape)!.Value;
                _hiddenFloors = [.. isBelowHidden ? [Bottom - 1] : Array.Empty<int>(), .. isAboveHidden ? [Top + 1] : Array.Empty<int>()];
                return true;
            }

            (int Bottom, int Top)? Find(FloorShape shape) =>
                FindFloors(rolledBottom, rolledTop, isBelowHidden, isAboveHidden, shape);
        }

        settings.NumberOfRooms = rooms;
        return false;
    }

    /// <summary>
    /// The lowest and highest floor with normal rooms. If the rooms do not fit on the rolled floors, more are added
    /// within the ranges of the type.
    /// </summary>
    /// <returns>Null if the rooms cannot fill any floors that have a place for everything.</returns>
    private (int Bottom, int Top)? FindFloors(
        int rolledBottom, int rolledTop, bool isBelowHidden, bool isAboveHidden, FloorShape shape)
    {
        if ((isBelowHidden && settings.BottomFloor is not null) || (isAboveHidden && settings.TopFloor is not null))
        {
            return null;
        }

        (int neededBottom, int neededTop) = GetNeededFloors([]);
        (int secretBottom, int secretTop) = GetNeededFloors(_secrets);
        int lowest = settings.BottomFloor ?? Math.Min(rolledBottom, secretBottom);
        int highest = settings.TopFloor ?? Math.Max(rolledTop, secretTop);
        int lowestPossible = settings.BottomFloor ?? Math.Min(lowest, rules.BottomFloor.Min ?? 0);
        int highestPossible = settings.TopFloor ?? Math.Max(highest, rules.TopFloor.Max ?? 0);

        // The spec does not say which additional floor is left out if there are not enough rooms for all of them.
        // The upper ones are, until the lower ones have rooms.
        IEnumerable<(int, int)?> ranges =
            from bottom in Enumerable.Range(lowestPossible, neededBottom - lowestPossible + 1)
            from top in Enumerable.Range(neededTop, highestPossible - neededTop + 1)
            orderby Math.Max(0, lowest - bottom) + Math.Max(0, top - highest), bottom, top descending
            where HaveSecretsPlace(bottom, top) && ChooseRooms(bottom, top, shape) is not null
            select ((int, int)?)(bottom, top);
        return ranges.FirstOrDefault();

        bool HaveSecretsPlace(int bottom, int top)
        {
            List<RoomRules> left = [.. _secrets];

            // A hidden floor has one secret room, which can only be there.
            return (!isBelowHidden || (FindWithoutPlace(left, bottom - 1, bottom, top) is { } below && left.Remove(below)))
                && (!isAboveHidden || (FindWithoutPlace(left, top + 1, bottom, top) is { } above && left.Remove(above)))
                && left.TrueForAll(rule => left.Count(other => other == rule) <= GetPlaces(rule, bottom, top));
        }
    }

    /// <summary>
    /// The floors the map cannot do without: floor 0, what the caller set, and one for every required and scaling room.
    /// </summary>
    /// <param name="secrets">The secret rooms that need a floor too.</param>
    private (int Bottom, int Top) GetNeededFloors(List<RoomRules> secrets)
    {
        int bottom = settings.BottomFloor ?? Math.Min(0, settings.LargestFloorLevel ?? 0);
        int top = settings.TopFloor ?? Math.Max(0, settings.LargestFloorLevel ?? 0);
        List<RoomRules> list = [.. PickRequired(_ => int.MaxValue), .. secrets];

        // A new top floor can take away the place of a room that is only on the top floor, so this starts over.
        while (list.Find(rule => GetPlaces(rule, bottom, top) < list.Count(other => other == rule)) is { } rule)
        {
            int places = GetPlaces(rule, bottom, top);
            int furthest = Math.Max(Math.Abs(rule.OnFloors.Min ?? 0), Math.Abs(rule.OnFloors.Max ?? 0))
                + top - bottom + 1;
            List<(int Bottom, int Top)> larger = Enumerable.Range(1, furthest)
                .SelectMany(distance => new[] { (bottom, Math.Max(top, distance)), (Math.Min(bottom, -distance), top) }
                    .OrderBy(range => range.Item2 > (rules.TopFloor.Max ?? 0)))
                .Where(range => (settings.BottomFloor is null || range.Item1 == bottom)
                    && (settings.TopFloor is null || range.Item2 == top))
                .Where(range => GetPlaces(rule, range.Item1, range.Item2) > places)
                .ToList();

            if (larger.Count > 0)
            {
                (bottom, top) = larger[0];
                continue;
            }

            if (!rule.IsSecret && places < rule.Count.Min)
            {
                throw new ArgumentException(
                    $"{rule.Purpose} is required, but floors {bottom} to {top} have no place for it. It needs floor {rule.GetClosestFloor()}.");
            }

            // A scaling room above its minimum, or a secret room, which can also get a hidden floor or be left out.
            list.Remove(rule);
        }

        return (bottom, top);
    }

    /// <summary>The largest floor if the map has the floors from bottom to top.</summary>
    // The type file may name a floor this map does not have. The closest one is used then.
    private int GetLargestFloor(int bottom, int top) =>
        settings.LargestFloorLevel ?? Math.Clamp(rules.LargestFloorLevel, bottom, top);

    private void RollCounts()
    {
        settings.NumberOfRooms ??= RollGroup(SeededRandom.ForStage(seed, GenerationStage.RoomCount), rules.NumberOfRooms);

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.SecretCounts);
        settings.NumberOfSecretRooms ??= RollGroup(random, rules.NumberOfSecretRooms);
        settings.NumberOfSecretPaddings ??= RollGroup(random, rules.NumberOfSecretPaddings);
    }

    /// <summary>Picks the purposes of the secret rooms, from those that a floor of the map can have.</summary>
    /// <param name="canLeaveOut">Whether they are left out if there are none, because the caller did not ask for them.</param>
    private void PickSecretRooms(bool canLeaveOut)
    {
        // The spec does not say what happens here. Padding also needs the size range of a secret room.
        if (_secretRules.Count == 0 && settings.NumberOfSecretRooms + settings.NumberOfSecretPaddings > 0)
        {
            throw new ArgumentException($"The type {settings.Type} has no secret rooms, so it cannot have paddings either.");
        }

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Secrets);
        List<RoomRules> possible = _secretRules.Where(HasFloor).ToList();
        _secrets.Clear();

        // One that cannot be on the map is rolled again. Leaving it out of the roll would give other rooms in a rerun,
        // which has the floors filled in.
        while (_secrets.Count < settings.NumberOfSecretRooms && possible.Count > 0)
        {
            RoomRules rule = random.PickWeighted(_secretRules, rule => rule.Weight);

            if (possible.Contains(rule))
            {
                _secrets.Add(rule);
            }
        }

        int missing = settings.NumberOfSecretRooms!.Value - _secrets.Count;

        if (missing > 0 && !canLeaveOut)
        {
            throw new ArgumentException(
                $"{_secretRules[0].Purpose} needs floor {_secretRules[0].GetClosestFloor()}, but the map cannot have that floor for it.");
        }

        LeaveOutSecretRooms(missing);

        // One floor past the closest one is enough to find a floor above or below ground.
        bool HasFloor(RoomRules rule)
        {
            int bottom = settings.BottomFloor ?? Math.Min(0, rule.GetClosestFloor()) - 1;
            int top = settings.TopFloor ?? Math.Max(0, rule.GetClosestFloor()) + 1;
            return workflows.GetAllowedFloors(rule, bottom, top).Count > 0;
        }
    }

    private void LeaveOutSecretRooms(int count)
    {
        settings.NumberOfSecretRooms -= count;
        warnings.AddRange(Enumerable.Repeat("A secret room was left out, because no floor can have it.", count));
    }

    /// <summary>Rolls a shape that the largest floor gets enough rooms for, if it can have one and none is set.</summary>
    private void RollFloorShape(int largestFloor, Func<FloorShape, bool> works)
    {
        List<FloorShape> possible = workflows.Get(largestFloor).GetFloorShapes();

        if (settings.FloorShape != FloorShape.None || possible.Count == 0)
        {
            return;
        }

        List<FloorShape> shapes = possible.Where(works).ToList();
        settings.FloorShape = shapes.Count > 0
            ? SeededRandom.ForStage(seed, GenerationStage.FloorShape).Pick(shapes)
            : FloorShape.Rectangle;
    }

    /// <summary>
    /// Picks the purposes for a range of floors: minimum counts, scaling rooms, and then optional rooms by weight.
    /// </summary>
    /// <returns>Null if the number of rooms is too low, or a floor would not get the rooms it needs.</returns>
    private List<RoomRules>? ChooseRooms(int bottom, int top, FloorShape shape)
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Purposes);
        int numberOfRooms = settings.NumberOfRooms!.Value;
        List<RoomRules> picked = PickRequired(rule => GetMaxCount(rule, bottom, top));

        if (picked.Count > numberOfRooms
            || _normalRules.Exists(rule => GetMaxCount(rule, bottom, top) < rule.Count.Min))
        {
            return null;
        }

        while (picked.Count < numberOfRooms)
        {
            // Floors that need a room get one first.
            int missing = CountMissing(picked);
            List<RoomRules> candidates = _normalRules
                .Where(rule => rule is { ScalesEvery: null, Weight: > 0 })
                .Where(rule => picked.Count(other => other == rule) < GetMaxCount(rule, bottom, top))
                .Where(rule => missing == 0 || CountMissing([.. picked, rule]) < missing)
                .ToList();

            if (candidates.Count == 0)
            {
                return null;
            }

            picked.Add(random.PickWeighted(candidates, rule => rule.Weight));
        }

        return CountMissing(picked) == 0 ? picked : null;

        // How many of the rooms that the floors need are missing.
        int CountMissing(List<RoomRules> rooms)
        {
            // One room with the way into the map is kept for floor 0: the one with the least choice.
            RoomRules? entrance = rooms
                .Where(rule => rule.HasEntrance && workflows.GetAllowedFloors(rule, bottom, top).Contains(0))
                .MinBy(rule => workflows.GetAllowedFloors(rule, bottom, top).Count);
            List<RoomRules> left = [.. rooms];
            List<Need> needs = GetNeeds(bottom, top, shape, entrance is null ? [] : [(entrance, 0)]);

            if (entrance is not null)
            {
                left.Remove(entrance);
            }

            return needs.Count - CountFilled(left, needs, bottom, top);
        }
    }

    /// <summary>The minimum count of every purpose, and then the scaling rooms.</summary>
    /// <param name="getMax">How many scaling rooms of a purpose there can be.</param>
    private List<RoomRules> PickRequired(Func<RoomRules, int> getMax)
    {
        int numberOfRooms = settings.NumberOfRooms!.Value;
        List<RoomRules> picked = _normalRules.SelectMany(rule => Enumerable.Repeat(rule, rule.Count.Min ?? 0)).ToList();

        // The spec does not say what happens if there are more scaling rooms than places left. They stop there.
        foreach (RoomRules rule in _normalRules.Where(rule => rule.ScalesEvery is not null))
        {
            int wanted = Math.Min(GetScaledCount(rule, numberOfRooms), getMax(rule));

            while (picked.Count < numberOfRooms && picked.Count(other => other == rule) < wanted)
            {
                picked.Add(rule);
            }
        }

        return picked;
    }

    /// <summary>What floors from bottom to top still need: a room each, and more on the largest one for its shape.</summary>
    private List<Need> GetNeeds(int bottom, int top, FloorShape shape, IEnumerable<(RoomRules Rule, int Floor)> placed)
    {
        List<(RoomRules Rule, int Floor)> rooms = placed.ToList();
        int largest = GetLargestFloor(bottom, top);
        List<Need> needs = [];

        // The shape goes first. One of its rooms has to be open, for the middle part.
        if (largest >= bottom && largest <= top && workflows.Get(largest).GetFloorShapes().Count > 0
            && FloorOutline.GetRoomsNeeded(shape) is > 1 and var fewest)
        {
            bool needsOpen = !rooms.Exists(room => room.Floor == largest && room.Rule.PassThrough);
            int count = Math.Max(needsOpen ? 1 : 0, fewest - rooms.Count(room => room.Floor == largest));
            needs.AddRange(Enumerable.Range(0, count).Select(index => new Need(largest, needsOpen && index == 0)));
        }

        needs.AddRange(Enumerable.Range(bottom, top - bottom + 1)
            .Where(floor => !rooms.Exists(room => room.Floor == floor) && !needs.Exists(need => need.Floor == floor))
            .Select(floor => new Need(floor, false)));
        return needs;
    }

    /// <summary>How many of this room there can be on floors from bottom to top.</summary>
    private int GetMaxCount(RoomRules rule, int bottom, int top) =>
        Math.Min(rule.Count.Max ?? int.MaxValue, GetPlaces(rule, bottom, top));

    /// <summary>How many of this room the floors have a place for.</summary>
    private int GetPlaces(RoomRules rule, int bottom, int top)
    {
        int floors = workflows.GetAllowedFloors(rule, bottom, top).Count;
        return floors == 0 ? 0 : floors * rule.MaxPerFloor ?? int.MaxValue;
    }

    /// <summary>A secret room that can be on a hidden floor, and that the floors from bottom to top have no place for.</summary>
    private RoomRules? FindWithoutPlace(List<RoomRules> secrets, int hiddenFloor, int bottom, int top) =>
        secrets.Find(rule => workflows.CanBeOn(rule, hiddenFloor)
            && secrets.Count(other => other == rule) > GetPlaces(rule, bottom, top));

    /// <summary>How many of the needs can get a room of their own.</summary>
    private int CountFilled(IEnumerable<RoomRules> rooms, List<Need> needs, int bottom, int top)
    {
        List<(RoomRules Rule, List<int> Floors)> left = rooms
            .Select(rule => (rule, workflows.GetAllowedFloors(rule, bottom, top)))
            .ToList();
        int[] roomOf = Enumerable.Repeat(-1, needs.Count).ToArray();
        return Enumerable.Range(0, needs.Count).Count(need => TryFill(need, []));

        // Takes a room from another need if that one can get a different room.
        bool TryFill(int need, HashSet<int> tried)
        {
            for (int room = 0; room < left.Count; room++)
            {
                int other = Array.IndexOf(roomOf, room);

                if (left[room].Floors.Contains(needs[need].Floor)
                    && (left[room].Rule.PassThrough || !needs[need].IsOpenRoom)
                    && tried.Add(room)
                    && (other < 0 || TryFill(other, tried)))
                {
                    roomOf[need] = room;
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Whether a floor can have one more of this room.</summary>
    private bool HasPlace(PlannedRoom room, int floor, List<PlannedRoom> placed) =>
        !(placed.Count(other => other.Floor == floor && other.Purpose == room.Purpose) >= GetRule(room).MaxPerFloor);

    /// <summary>Picks a floor with a place for one more of this room.</summary>
    private int PickFloor(SeededRandom random, PlannedRoom room, List<PlannedRoom> placed)
    {
        List<int> floors = GetAllowedFloors(room).Where(floor => HasPlace(room, floor, placed)).ToList();

        // Other floors only get more rooms than the largest floor if there is no other place.
        int largest = settings.LargestFloorLevel!.Value;
        int onLargest = placed.Count(other => other.Floor == largest);
        List<int> preferred = floors
            .Where(floor => floor == largest || placed.Count(other => other.Floor == floor) < onLargest)
            .ToList();
        return random.Pick(preferred.Count > 0 ? preferred : floors);
    }

    /// <summary>Puts a secret room on a floor with other rooms, or on a hidden floor of its own.</summary>
    private void PutSecretRoom(PlannedRoom room, List<PlannedRoom> placed)
    {
        RoomRules rule = GetRule(room);
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Secrets, room.Id);

        // Each hidden floor is as likely as one of the others. Both are always rolled, so a rerun gives the same.
        bool isBelow = random.NextInt(0, Top - Bottom + 1) == 0;
        bool isAbove = random.NextInt(0, Top - Bottom + 1) == 0;

        if (isBelow && _canHideBelow && workflows.CanBeOn(rule, Bottom - 1))
        {
            // Left out of the resolved settings, so a rerun hides this floor again.
            (_canHideBelow, settings.BottomFloor) = (false, null);
            workflows.PutOnFloor(room, Bottom - 1);
        }
        else if (isAbove && _canHideAbove && workflows.CanBeOn(rule, Top + 1))
        {
            (_canHideAbove, settings.TopFloor) = (false, null);
            workflows.PutOnFloor(room, Top + 1);
        }
        else
        {
            workflows.PutOnFloor(room, PickFloor(random, room, placed));
        }

        placed.Add(room);
    }

    private IEnumerable<int> GetFloors() => Enumerable.Range(Bottom, Top - Bottom + 1);

    /// <summary>The rooms that are not needed for a minimum or scaling count.</summary>
    private List<PlannedRoom> GetOptional(List<PlannedRoom> normal) => normal
        .GroupBy(room => room.Purpose)
        .SelectMany(group =>
        {
            RoomRules rule = rules.GetRoom(group.Key);
            int needed = rule.ScalesEvery is null
                ? rule.Count.Min ?? 0
                : GetScaledCount(rule, normal.Count);
            return group.Skip(needed);
        })
        .ToList();

    private RoomRules GetRule(PlannedRoom room) => rules.GetRoom(room.Purpose);

    private bool HasEntrance(PlannedRoom room) => GetRule(room).HasEntrance;
}
