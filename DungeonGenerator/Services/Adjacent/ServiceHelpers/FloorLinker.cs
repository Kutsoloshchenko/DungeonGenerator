using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts a finished floor over the one next to it, so that the stairs or ladder between them are on the same squares.
/// Planning step 12. Stairs only go in the spaces that were set aside for them. If those do not line up, there is a ladder,
/// and <see cref="LadderSteps"/> has everything that is tried for it, in order.
/// </summary>
/// <param name="floor">The floor that can still be moved and mirrored. The one next to it already has its place.</param>
internal sealed class FloorLinker(long seed, TypeRules rules, MapDraft map, FloorStack stack, int floor)
{
    /// <summary>One way to place a ladder.</summary>
    /// <param name="InVirtualRoom">Whether it can also be in a landing in a virtual room.</param>
    /// <param name="InNewLanding">Whether both floors get a landing at their edge for it.</param>
    /// <param name="InDeadEnd">Whether it can be in a room that routes do not lead through.</param>
    /// <param name="FreeSquares">How many free squares a landing has inside its walls.</param>
    private sealed record LadderStep(
        bool InVirtualRoom = false, bool InNewLanding = false, bool InDeadEnd = false, int FreeSquares = 1);

    /// <summary>The longest landing that is tried before giving up.</summary>
    private const int MostFreeSquares = 4;

    private static readonly List<LadderStep> LadderSteps =
    [
        new(InVirtualRoom: true),
        new(InNewLanding: true),
        new(InDeadEnd: true),

        // The open rooms of the two floors can be too far from each other for the smallest landing.
        .. Enumerable.Range(2, MostFreeSquares - 1).Select(free => new LadderStep(InNewLanding: true, FreeSquares: free))
    ];

    /// <summary>A place for the stairs or ladder on one floor.</summary>
    /// <param name="Layout">The floor with it. Null if that does not work. Only checked when needed, because it takes long.</param>
    /// <param name="Landing">The new landing at the edge if there is one.</param>
    private sealed record LinkPlace(PlacedLink Link, Lazy<FloorLayout?> Layout, Rectangle? Landing);

    private readonly int _neighbor = map.GetNeighbor(floor);
    private readonly int _lower = Math.Min(floor, map.GetNeighbor(floor));
    private readonly SeededRandom _random = SeededRandom.ForRoom(seed, GenerationStage.LinkPlaces, floor);

    public void Link(List<string> warnings)
    {
        if (map.StairSpaces.TryGetValue(_lower, out (FloorLinkEntry Kind, Size) stairs))
        {
            if (TryLink((layout, onFloor) => GetPlacesForStairs(stairs.Kind, layout, onFloor)))
            {
                return;
            }

            stack.Layouts[floor] = stack.Layouts[floor].RemoveStairSpace(_lower);
            stack.Layouts[_neighbor] = stack.Layouts[_neighbor].RemoveStairSpace(_lower);
        }

        // A secret ladder can be in any room.
        bool isHidden = map.IsHidden(floor) || map.IsHidden(_neighbor);
        List<LadderStep> steps = isHidden ? [new LadderStep(InDeadEnd: true)] : LadderSteps;
        LadderStep used = steps.Find(step => TryLink((layout, onFloor) => GetPlacesForLadder(step, layout, onFloor)))
            ?? throw new InvalidOperationException($"There is no place for stairs or a ladder between floors {_lower} and {_lower + 1}.");

        if (used.InDeadEnd && !isHidden)
        {
            warnings.Add($"The ladder between floors {_lower} and {_lower + 1} is in a dead end, because it fits nowhere else.");
        }
    }

    /// <summary>Tries every way to put the floors over each other. The first one that works is used.</summary>
    /// <param name="getPlaces">The places on a floor, given its number too.</param>
    private bool TryLink(Func<FloorLayout, int, IEnumerable<LinkPlace>> getPlaces)
    {
        (FloorLayout neighbor, FloorLayout moving) = (stack.Layouts[_neighbor], stack.Layouts[floor]);

        // A landing goes in a missing corner of the floor if it can.
        List<LinkPlace> neighborPlaces = Shuffle(getPlaces(neighbor, _neighbor))
            .OrderBy(place => place.Landing is { } landing && !neighbor.Bounds.Contains(landing)).ToList();
        List<LinkPlace> movingPlaces = neighborPlaces.Count == 0 ? [] : Shuffle(
            from isMirrored in new[] { false, true }
            from isUpsideDown in new[] { false, true }
            from place in getPlaces(moving.Mirror(isMirrored, isUpsideDown), floor)
            select place);

        foreach (LinkPlace neighborPlace in neighborPlaces)
        {
            foreach (LinkPlace movingPlace in movingPlaces)
            {
                Size move = new Size(neighborPlace.Link.Squares.Location) - new Size(movingPlace.Link.Squares.Location);

                if (movingPlace.Link.Move(move) == neighborPlace.Link && stack.Space.Contains(Move(moving.Bounds, move))
                    && HasSpaceForLanding(neighborPlace, movingPlace, move)
                    && neighborPlace.Layout.Value is { } neighborLayout && movingPlace.Layout.Value is { } movingLayout)
                {
                    stack.Layouts[_neighbor] = neighborLayout;
                    stack.Layouts[floor] = movingLayout.Move(move);
                    stack.Links[_lower] = neighborPlace.Link;
                    return true;
                }
            }
        }

        return false;

        List<LinkPlace> Shuffle(IEnumerable<LinkPlace> places) => places.OrderBy(_ => _random.NextUInt64()).ToList();
    }

    /// <summary>Whether the new landings are in the same spot on both floors. A floor with corridors has none.</summary>
    private bool HasSpaceForLanding(LinkPlace neighbor, LinkPlace moving, Size move)
    {
        Rectangle? landing = moving.Landing is { } own ? Move(own, move) : neighbor.Landing;
        return landing is null
            || ((neighbor.Landing is null || neighbor.Landing == landing)
                && stack.HasSpaceForLanding(landing.Value, neighbor.Landing is not null && _neighbor == map.LargestFloor));
    }

    private static Rectangle Move(Rectangle rectangle, Size by) => rectangle with { Location = rectangle.Location + by };

    /// <param name="layouts">The ways the floor can be with it. The first one that works is used.</param>
    private LinkPlace MakePlace(PlacedLink link, int onFloor, IEnumerable<FloorLayout> layouts, Rectangle? landing = null)
    {
        PlannedStairs end = link.GetEnd(isUpper: onFloor > _lower);
        return new LinkPlace(link, new(() => layouts.FirstOrDefault(layout => stack.CanHold(onFloor, layout, end))), landing);
    }

    /// <summary>
    /// Every place in the space that was set aside, with an open square in front. A floor with corridors has no such space, so
    /// there it is every open room or corridor.
    /// </summary>
    private IEnumerable<LinkPlace> GetPlacesForStairs(FloorLinkEntry kind, FloorLayout layout, int onFloor)
    {
        bool hasSpace = layout.StairSpaces.TryGetValue(_lower, out Rectangle space);
        List<HashSet<Point>> areas = hasSpace
            ? [WallSplitter.Split(SquareGeometry.GetSquares([space]))]
            : Area.FindForStairs(layout.GetAreas(rules), inAnyRoom: false).Select(area => area.Floor).ToList();

        return from area in areas
               from link in PlacedLink.FindAll(kind, area)
               where link.GetEnd(isUpper: onFloor > _lower).InFront.TrueForAll(area.Contains)
               select MakePlace(link, onFloor, hasSpace ? layout.UseStairSpace(_lower, rules) : [layout]);
    }

    /// <summary>Every place on one floor that a step allows, if there were no other stairs or ladders.</summary>
    private IEnumerable<LinkPlace> GetPlacesForLadder(LadderStep step, FloorLayout layout, int onFloor)
    {
        // A floor with corridors has no virtual rooms or landings.
        if (step.InNewLanding && map.GetGenerator(onFloor).SharesWalls)
        {
            return GetPlacesInLandings(GetPlacesAtEdge(layout, step), isAtEdge: true);
        }

        // Not in the space for other stairs, which is not open and no room.
        IEnumerable<LinkPlace> places =
            from area in Area.FindForStairs(layout.GetAreas(rules), step.InDeadEnd)
            where area.IsOpen || area.Room is not null
            from link in FindLadders(area.Floor)
            select MakePlace(link, onFloor, [layout]);
        return step.InVirtualRoom
            ? places.Concat(GetPlacesInLandings(GetLandingSizes(step).SelectMany(layout.FindVirtualPlaces), isAtEdge: false))
            : places;

        // Landings that have no space are left out.
        IEnumerable<LinkPlace> GetPlacesInLandings(IEnumerable<Rectangle> landings, bool isAtEdge) =>
            from landing in landings
            let larger = layout.AddLanding(landing)
            where larger is not null
            from link in FindLadders(SquareGeometry.GetSquares([Rectangle.Inflate(landing, -1, -1)]))
            select MakePlace(link, onFloor, [larger], isAtEdge ? landing : null);

        static IEnumerable<PlacedLink> FindLadders(HashSet<Point> inside) =>
            PlacedLink.FindAll(new FloorLinkEntry { Item = FloorLink.Ladder }, inside);
    }

    /// <summary>The sizes of a landing, with its walls.</summary>
    private static Size[] GetLandingSizes(LadderStep step) => [new(3, 3 + step.FreeSquares), new(3 + step.FreeSquares, 3)];

    /// <summary>Everywhere a landing could be on a floor or around it.</summary>
    private static IEnumerable<Rectangle> GetPlacesAtEdge(FloorLayout layout, LadderStep step)
    {
        Rectangle bounds = layout.Bounds;
        return from size in GetLandingSizes(step)
               from y in Enumerable.Range(bounds.Top - size.Height + 1, bounds.Height + size.Height - 1)
               from x in Enumerable.Range(bounds.Left - size.Width + 1, bounds.Width + size.Width - 1)
               select new Rectangle(new Point(x, y), size);
    }
}
