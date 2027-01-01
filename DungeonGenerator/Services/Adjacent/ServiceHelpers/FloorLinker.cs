using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts a finished floor over the one next to it, so that the stairs or ladder between them are on the same squares.
/// Planning step 12. Stairs have a fixed distance from a corner that both floors share, so only the floor has to be moved. A
/// ladder needs a search, and <see cref="LadderSteps"/> has everything that is tried for it, in order.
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

    /// <summary>A place for a ladder on one floor.</summary>
    /// <param name="Layout">The floor with a landing for it if it needs one. Null if that does not work. Only checked when needed, because it takes long.</param>
    /// <param name="Landing">The new landing at the edge if there is one.</param>
    private sealed record LinkPlace(Point Square, Lazy<FloorLayout?> Layout, Rectangle? Landing);

    /// <summary>A way to mirror the floor, and a place for a ladder then.</summary>
    private sealed record MirroredPlace(bool IsMirrored, bool IsUpsideDown, LinkPlace Place);

    private readonly int _neighbor = map.GetNeighbor(floor);
    private readonly int _lower = Math.Min(floor, map.GetNeighbor(floor));
    private readonly SeededRandom _random = SeededRandom.ForRoom(seed, GenerationStage.LinkPlaces, floor);

    public void Link(List<string> warnings)
    {
        if (map.Stairs.ContainsKey(_lower) && TryLinkWithStairs())
        {
            return;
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

    /// <summary>Puts the corners with the stairs over each other. If the floor is not inside the largest one then, both lose the stairs.</summary>
    private bool TryLinkWithStairs()
    {
        (FloorLayout neighbor, FloorLayout moving) = (stack.Layouts[_neighbor], stack.Layouts[floor]);
        FloorLayout moved = moving.Move(new Size(neighbor.Links[_lower].Squares[0]) - new Size(moving.Links[_lower].Squares[0]));
        bool isInside = stack.Space.Contains(moved.Bounds);
        stack.Layouts[_neighbor] = isInside ? neighbor : neighbor.RemoveLink(_lower);
        stack.Layouts[floor] = isInside ? moved : moving.RemoveLink(_lower);
        return isInside;
    }

    /// <summary>Tries every way to put the floors over each other with a ladder. The first one that works is used.</summary>
    /// <param name="getPlaces">The places on a floor, given its number too.</param>
    private bool TryLink(Func<FloorLayout, int, IEnumerable<LinkPlace>> getPlaces)
    {
        (FloorLayout neighbor, FloorLayout moving) = (stack.Layouts[_neighbor], stack.Layouts[floor]);

        // A landing goes in a missing corner of the floor if it can.
        List<LinkPlace> neighborPlaces = Shuffle(getPlaces(neighbor, _neighbor))
            .OrderBy(place => place.Landing is { } landing && !neighbor.Bounds.Contains(landing)).ToList();
        List<MirroredPlace> movingPlaces = neighborPlaces.Count == 0 ? [] : Shuffle(
            from isMirrored in new[] { false, true }
            from isUpsideDown in new[] { false, true }
            from place in getPlaces(moving.Mirror(isMirrored, isUpsideDown), floor)
            select new MirroredPlace(isMirrored, isUpsideDown, place));

        List<(LinkPlace Neighbor, MirroredPlace Moving, Size Move)> ways = (
            from neighborPlace in neighborPlaces
            from movingPlace in movingPlaces
            let move = new Size(neighborPlace.Square) - new Size(movingPlace.Place.Square)
            where stack.Space.Contains(Move(moving.Bounds, move))
            select (neighborPlace, movingPlace, move)).ToList();

        foreach ((LinkPlace neighborPlace, MirroredPlace movingPlace, Size move) in
            ways.OrderBy(way => GetSpaceOutside(Move(moving.Bounds, way.Move), neighbor.Bounds)))
        {
            if (HasSpaceForLanding(neighborPlace, movingPlace.Place, move)
                && neighborPlace.Layout.Value is { } neighborLayout && movingPlace.Place.Layout.Value is { } movingLayout)
            {
                PlacedLink ladder = PlacedLink.MakeLadder(neighborPlace.Square);
                stack.Layouts[_neighbor] = neighborLayout.AddLink(_lower, ladder);
                stack.Layouts[floor] = movingLayout.Move(move).AddLink(_lower, ladder);
                MirrorOuterFloors(movingPlace.IsMirrored, movingPlace.IsUpsideDown);
                return true;
            }
        }

        return false;

        List<T> Shuffle<T>(IEnumerable<T> places) => places.OrderBy(_ => _random.NextUInt64()).ToList();
    }

    /// <summary>How much of an upper floor would stick out over the edge of the one below it. Underground it does not matter.</summary>
    private int GetSpaceOutside(Rectangle upper, Rectangle below)
    {
        Rectangle over = Rectangle.Intersect(upper, below);
        return floor < map.LargestFloor ? 0 : (upper.Width * upper.Height) - (over.Width * over.Height);
    }

    /// <summary>Mirrors the floors behind this one too, so that they still have their stairs in the same corner.</summary>
    private void MirrorOuterFloors(bool isMirrored, bool isUpsideDown)
    {
        foreach (int outer in stack.Layouts.Keys.Where(other => Math.Sign(other - floor) == Math.Sign(floor - _neighbor)).ToList())
        {
            stack.Layouts[outer] = stack.Layouts[outer].Mirror(isMirrored, isUpsideDown);
        }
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

    private LinkPlace MakePlace(Point square, int onFloor, FloorLayout layout, Rectangle? landing = null)
    {
        PlannedStairs ladder = PlacedLink.MakeLadder(square).GetEnd(isUpper: onFloor > _lower);
        return new LinkPlace(square, new(() => stack.CanHold(onFloor, layout, ladder) ? layout : null), landing);
    }

    /// <summary>Every place on one floor that a step allows, if there were no other stairs or ladders.</summary>
    private IEnumerable<LinkPlace> GetPlacesForLadder(LadderStep step, FloorLayout layout, int onFloor)
    {
        // A floor with corridors has no virtual rooms or landings.
        if (step.InNewLanding && map.GetGenerator(onFloor).SharesWalls)
        {
            return GetPlacesInLandings(GetPlacesAtEdge(layout, step), isAtEdge: true);
        }

        IEnumerable<LinkPlace> places =
            from area in Area.FindForStairs(layout.GetAreas(rules), step.InDeadEnd)
            from square in Sort(area.Floor)
            select MakePlace(square, onFloor, layout);
        return step.InVirtualRoom
            ? places.Concat(GetPlacesInLandings(GetLandingSizes(step).SelectMany(layout.FindVirtualPlaces), isAtEdge: false))
            : places;

        // Landings that have no space are left out.
        IEnumerable<LinkPlace> GetPlacesInLandings(IEnumerable<Rectangle> landings, bool isAtEdge) =>
            from landing in landings
            let larger = layout.AddLanding(landing)
            where larger is not null
            from square in Sort(SquareGeometry.GetSquares([Rectangle.Inflate(landing, -1, -1)]))
            select MakePlace(square, onFloor, larger, isAtEdge ? landing : null);

        // The order of a set is not promised to stay the same.
        static IEnumerable<Point> Sort(HashSet<Point> squares) => squares.OrderBy(square => square.Y).ThenBy(square => square.X);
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
