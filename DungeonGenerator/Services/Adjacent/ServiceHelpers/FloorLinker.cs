using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts a finished floor over the one next to it, so that the stairs or ladder between them are on the same squares.
/// Planning step 12. <see cref="GetSteps"/> has everything that is tried, in order.
/// </summary>
/// <param name="floor">The floor that can still be moved and mirrored. The one next to it already has its place.</param>
internal sealed class FloorLinker(long seed, TypeRules rules, MapDraft map, FloorStack stack, int floor)
{
    /// <summary>One way to link the two floors.</summary>
    /// <param name="OnlyHalls">Whether stairs can only be in a hallway or hall, and not in other rooms.</param>
    /// <param name="InVirtualRoom">Whether it can also be in a landing in a virtual room.</param>
    /// <param name="InNewLanding">Whether both floors get a landing at their edge for it.</param>
    /// <param name="InDeadEnd">Whether it can be in a room that routes do not lead through.</param>
    /// <param name="FreeSquares">How many free squares a landing for a ladder has.</param>
    private sealed record LinkStep(
        FloorLink Kind, bool OnlyHalls = false, bool InVirtualRoom = false, bool InNewLanding = false, bool InDeadEnd = false,
        int FreeSquares = 1);

    /// <summary>The longest landing that is tried before giving up.</summary>
    private const int MostFreeSquares = 4;

    /// <summary>A place for the stairs or ladder on one floor.</summary>
    /// <param name="Layout">The floor, with its new landing if it gets one.</param>
    /// <param name="Landing">The new landing at the edge if there is one.</param>
    private sealed record LinkPlace(FloorLayout Layout, Rectangle Squares, Rectangle? Landing)
    {
        /// <summary>Whether the floor works with it. Null if it was not checked yet, because that takes long.</summary>
        public bool? Works { get; set; }
    }

    private readonly int _neighbor = map.GetNeighbor(floor);
    private readonly int _lower = Math.Min(floor, map.GetNeighbor(floor));
    private readonly SeededRandom _random = SeededRandom.ForRoom(seed, GenerationStage.LinkPlaces, floor);

    /// <summary>Uses the first step that works on both floors.</summary>
    public void Link(List<string> warnings)
    {
        bool isHidden = map.IsHidden(floor) || map.IsHidden(_neighbor);

        // A secret ladder can be in any room.
        LinkStep used = (isHidden ? [new LinkStep(FloorLink.Ladder, InDeadEnd: true)] : GetSteps()).FirstOrDefault(TryLink)
            ?? throw new InvalidOperationException($"There is no place for stairs or a ladder between floors {_lower} and {_lower + 1}.");

        if (used.InDeadEnd && !isHidden)
        {
            warnings.Add($"The ladder between floors {_lower} and {_lower + 1} is in a dead end, because it fits nowhere else.");
        }
    }

    private List<LinkStep> GetSteps()
    {
        List<LinkStep> steps =
        [
            new(FloorLink.Stairs, OnlyHalls: true),
            new(FloorLink.Stairs, OnlyHalls: true, InVirtualRoom: true),
            new(FloorLink.Stairs, InVirtualRoom: true),
            new(FloorLink.Stairs, InNewLanding: true),
            new(FloorLink.Ladder, InVirtualRoom: true),
            new(FloorLink.Ladder, InNewLanding: true),
            new(FloorLink.Ladder, InDeadEnd: true),

            // The open rooms of the two floors can be too far from each other for the smallest landing.
            .. Enumerable.Range(2, MostFreeSquares - 1)
                .Select(free => new LinkStep(FloorLink.Ladder, InNewLanding: true, FreeSquares: free))
        ];
        FloorLink rolled = rules.FloorLinks.Count == 0
            ? FloorLink.Ladder
            : SeededRandom.ForRoom(seed, GenerationStage.FloorLinks, _lower).Pick(rules.FloorLinks);
        return steps.Where(step => rolled == FloorLink.Stairs || step.Kind == FloorLink.Ladder).ToList();
    }

    /// <summary>Tries every way to put the floors over each other. The first one that works is used.</summary>
    private bool TryLink(LinkStep step)
    {
        (FloorLayout neighbor, FloorLayout moving) = (stack.Layouts[_neighbor], stack.Layouts[floor]);
        Rectangle neighborBounds = SquareGeometry.GetBounds(neighbor.Used);
        Rectangle movingBounds = SquareGeometry.GetBounds(moving.Used);

        // A landing goes in a missing corner of the floor if it can.
        List<LinkPlace> neighborPlaces = Shuffle(GetPlaces(step, neighbor, _neighbor))
            .OrderBy(place => place.Landing is { } landing && !neighborBounds.Contains(landing)).ToList();
        List<LinkPlace> movingPlaces = neighborPlaces.Count == 0 ? [] : Shuffle(
            from isMirrored in new[] { false, true }
            from isUpsideDown in new[] { false, true }
            from place in GetPlaces(step, moving.Mirror(isMirrored, isUpsideDown), floor)
            select place);

        foreach (LinkPlace neighborPlace in neighborPlaces)
        {
            foreach (LinkPlace movingPlace in movingPlaces)
            {
                Size move = new Size(neighborPlace.Squares.Location) - new Size(movingPlace.Squares.Location);

                if (movingPlace.Squares.Size == neighborPlace.Squares.Size && stack.Space.Contains(Move(movingBounds, move))
                    && HasSpaceForLanding(neighborPlace, movingPlace, move)
                    && Works(neighborPlace, _neighbor) && Works(movingPlace, floor))
                {
                    stack.Layouts[_neighbor] = neighborPlace.Layout;
                    stack.Layouts[floor] = movingPlace.Layout.Move(move);
                    stack.Links[_lower] = (step.Kind, neighborPlace.Squares);
                    return true;
                }
            }
        }

        return false;

        List<LinkPlace> Shuffle(IEnumerable<LinkPlace> places) => places.OrderBy(_ => _random.NextUInt64()).ToList();

        bool Works(LinkPlace place, int on) => place.Works ??= stack.CanHold(on, place.Layout, place.Squares);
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

    /// <summary>Every place on one floor that a step allows, if there were no other stairs or ladders.</summary>
    private IEnumerable<LinkPlace> GetPlaces(LinkStep step, FloorLayout layout, int on)
    {
        bool sharesWalls = map.GetGenerator(on).SharesWalls;

        if (step.InNewLanding && sharesWalls)
        {
            return GetPlacesInLandings(step.Kind, layout, GetPlacesAtEdge(layout, step), isAtEdge: true);
        }

        IEnumerable<LinkPlace> places =
            from area in Area.FindForStairs(layout.GetAreas(rules), step.InDeadEnd)
            where !sharesWalls || step.Kind == FloorLink.Ladder || AllowsStairs(area, step.OnlyHalls)
            from squares in GetSquares(step.Kind, area.Floor)
            select new LinkPlace(layout, squares, null);

        // A floor with corridors has no virtual rooms.
        return step.InVirtualRoom
            ? places.Concat(GetPlacesInLandings(
                step.Kind, layout, GetLandingSizes(step).SelectMany(layout.FindVirtualPlaces), isAtEdge: false))
            : places;
    }

    private bool AllowsStairs(Area area, bool onlyHalls)
    {
        if (area.Room is null)
        {
            Rectangle hallway = SquareGeometry.GetBounds(area.Floor);
            return Math.Min(hallway.Width, hallway.Height) >= 2;
        }

        RoomRules rule = rules.GetRoom(area.Room.Purpose);
        return rule is { PassThrough: true, AllowStairs: true } && (rule.IsHall || !onlyHalls);
    }

    /// <summary>The sizes of a landing, with its walls.</summary>
    private static Size[] GetLandingSizes(LinkStep step) => step.Kind == FloorLink.Stairs
        ? [new(4, 4)]
        : [new(3, 3 + step.FreeSquares), new(3 + step.FreeSquares, 3)];

    /// <summary>Everywhere a landing could be on a floor or around it.</summary>
    private static IEnumerable<Rectangle> GetPlacesAtEdge(FloorLayout layout, LinkStep step)
    {
        Rectangle bounds = SquareGeometry.GetBounds(layout.Used);
        return from size in GetLandingSizes(step)
               from y in Enumerable.Range(bounds.Top - size.Height + 1, bounds.Height + size.Height - 1)
               from x in Enumerable.Range(bounds.Left - size.Width + 1, bounds.Width + size.Width - 1)
               select new Rectangle(new Point(x, y), size);
    }

    /// <summary>Every place in these landings. Those that have no space are left out.</summary>
    private static IEnumerable<LinkPlace> GetPlacesInLandings(
        FloorLink kind, FloorLayout layout, IEnumerable<Rectangle> landings, bool isAtEdge) =>
        from landing in landings
        let larger = layout.AddLanding(landing)
        where larger is not null
        from squares in GetSquares(kind, SquareGeometry.GetSquares([Rectangle.Inflate(landing, -1, -1)]))
        select new LinkPlace(larger, squares, isAtEdge ? landing : null);

    /// <summary>Every place for stairs, lying or standing, or for a ladder.</summary>
    private static IEnumerable<Rectangle> GetSquares(FloorLink kind, HashSet<Point> inside)
    {
        Size[] sizes = kind == FloorLink.Stairs ? [new(2, 1), new(1, 2)] : [new(1, 1)];

        // Sorted, because the order of a set is not promised to stay the same.
        return from square in inside.OrderBy(square => square.Y).ThenBy(square => square.X)
               from size in sizes
               where inside.Contains(square + size - new Size(1, 1))
               select new Rectangle(square, size);
    }
}
