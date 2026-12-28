using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Decides between stairs and a ladder for each pair of floors, and puts the floors over each other so that both ends
/// line up. Pairs where both floors use corridors are left to <see cref="ConnectionPlanner"/>.
/// </summary>
internal sealed class FloorStack
{
    /// <summary>The floors that have their place on the map.</summary>
    /// <param name="Links">The squares of the stairs or ladder between a floor and the one above it.</param>
    internal sealed record Placed(Dictionary<int, FloorLayout> Layouts, Dictionary<int, Rectangle> Links)
    {
        public Placed Copy() => new(new(Layouts), new(Links));
    }

    /// <summary>Lays a floor out in a space, and can mirror it in both directions. Null if that does not work.</summary>
    internal delegate FloorLayout? FloorPlacer(Rectangle space, bool isMirrored, bool isUpsideDown);

    private readonly TypeRules _rules;
    private readonly FloorWorkflows _workflows;
    private readonly HashSet<int> _hidden;

    /// <summary>What links a floor to the one above it.</summary>
    private readonly Dictionary<int, FloorLink> _links = [];

    /// <param name="hidden">The floors that have nothing but a secret room.</param>
    public FloorStack(long seed, TypeRules rules, FloorWorkflows workflows, List<int> floors, HashSet<int> hidden)
    {
        (_rules, _workflows, _hidden) = (rules, workflows, hidden);

        foreach (int lower in floors.Where(lower => floors.Contains(lower + 1) && (SharesWalls(lower) || SharesWalls(lower + 1))))
        {
            // A hidden floor always has a secret ladder.
            _links[lower] = rules.FloorLinks.Count == 0 || hidden.Contains(lower) || hidden.Contains(lower + 1)
                ? FloorLink.Ladder
                : SeededRandom.ForRoom(seed, GenerationStage.FloorLinks, lower).Pick(rules.FloorLinks);
        }
    }

    /// <summary>Whether a floor with these rooms is hidden: it has nothing but secret ones.</summary>
    public static bool IsHidden(List<PlannedRoom> onFloor) => onFloor.Count > 0 && onFloor.TrueForAll(room => room.IsSecret);

    public bool HasStairs => _links.ContainsValue(FloorLink.Stairs);

    public void UseLadders()
    {
        foreach (int lower in _links.Keys)
        {
            _links[lower] = FloorLink.Ladder;
        }
    }

    /// <summary>Whether this class links two floors, instead of <see cref="ConnectionPlanner"/>.</summary>
    public bool Links(int floor, int neighbor) => _links.ContainsKey(Math.Min(floor, neighbor));

    /// <summary>How many stairs stand in the landing of a floor. It has no landing if there are none.</summary>
    public int CountStairs(int floor) => HasLandings(floor)
        ? GetLinks(floor).Count(lower => _links[lower] == FloorLink.Stairs)
        : 0;

    /// <summary>Whether a floor has a place for every link that it still needs.</summary>
    public bool HasPlaceForLinks(Placed placed, int floor) =>
        CanHold(placed.Layouts[floor], floor, GetSquares(placed, floor), GetOpenLinks(placed, floor));

    /// <summary>Whether stairs or a ladder of a floor are in a space.</summary>
    public bool HasLinkIn(Placed placed, int floor, Rectangle space) => GetSquares(placed, floor).Exists(space.IntersectsWith);

    /// <summary>
    /// Puts a floor over the one next to it, so that the stairs or ladder between them are on the same squares.
    /// </summary>
    /// <param name="inside">Where the floor has to stay inside.</param>
    /// <returns>False if there is no such place.</returns>
    public bool TryAdd(
        Placed placed, int floor, int neighbor, Size size, Rectangle inside, SeededRandom random, FloorPlacer place)
    {
        int lower = Math.Min(floor, neighbor);
        FloorLayout below = placed.Layouts[neighbor];
        List<Rectangle> there = Shuffle(GetPlacesForLink(below, neighbor, lower));
        Dictionary<Rectangle, bool> worksThere = [];

        foreach ((bool isMirrored, bool isUpsideDown) in Shuffle([(false, false), (false, true), (true, false), (true, true)]))
        {
            if (place(new Rectangle(Point.Empty, size), isMirrored, isUpsideDown) is not { } layout)
            {
                continue;
            }

            List<Rectangle> here = Shuffle(GetPlacesForLink(layout, floor, lower));
            Dictionary<Rectangle, bool> worksHere = [];

            foreach (Rectangle target in there)
            {
                foreach (Rectangle link in here.Where(link => link.Size == target.Size))
                {
                    Rectangle space = new(target.Location - new Size(link.Location), size);

                    if (inside.Contains(space) && Works(worksThere, below, neighbor, target) && Works(worksHere, layout, floor, link))
                    {
                        placed.Layouts[floor] = place(space, isMirrored, isUpsideDown)!;
                        placed.Links[lower] = target;
                        return true;
                    }
                }
            }
        }

        return false;

        List<T> Shuffle<T>(List<T> items) => items.OrderBy(_ => random.NextUInt64()).ToList();

        // Each place is only checked once, because many ways to put the floors use the same one.
        bool Works(Dictionary<Rectangle, bool> known, FloorLayout layout, int on, Rectangle link)
        {
            if (!known.TryGetValue(link, out bool works))
            {
                List<int> others = GetOpenLinks(placed, on).Where(other => other != lower).ToList();
                known[link] = works = CanHold(layout, on, [.. GetSquares(placed, on), link], others);
            }

            return works;
        }
    }

    /// <summary>Adds the stairs and ladders of all floors to a plan.</summary>
    public void AddStairs(MapPlan plan, Placed placed)
    {
        foreach ((int lower, Rectangle squares) in placed.Links.OrderBy(link => link.Key))
        {
            plan.AddStairs(lower, _links[lower], [.. FloorLayout.GetSquares([squares])],
                _hidden.Contains(lower), _hidden.Contains(lower + 1));
        }
    }

    private bool SharesWalls(int floor) => _workflows.Get(floor).Splitter.SharesWalls;

    private bool HasLandings(int floor) => _workflows.Get(floor).Splitter.HasLandings;

    /// <summary>The links of a floor, each named by the lower of its two floors.</summary>
    private IEnumerable<int> GetLinks(int floor) => new[] { floor - 1, floor }.Where(_links.ContainsKey);

    private List<int> GetOpenLinks(Placed placed, int floor) =>
        GetLinks(floor).Where(lower => !placed.Links.ContainsKey(lower)).ToList();

    private List<Rectangle> GetSquares(Placed placed, int floor) =>
        GetLinks(floor).Where(placed.Links.ContainsKey).Select(lower => placed.Links[lower]).ToList();

    /// <summary>Whether a floor works with these stairs and ladders, and has a place for more links.</summary>
    private bool CanHold(FloorLayout layout, int floor, List<Rectangle> squares, List<int> more)
    {
        bool overlaps = squares.Exists(square => squares.Exists(other => other != square && other.IntersectsWith(square)))
            || squares.Distinct().Count() < squares.Count;

        return !overlaps
            && (!SharesWalls(floor) || (HasSpaceToStand(layout, squares) && layout.CanHold(_rules, squares, needsEntrance: floor == 0)))
            && (more.Count == 0
                || GetPlacesForLink(layout, floor, more[0]).Exists(next => CanHold(layout, floor, [.. squares, next], more[1..])));
    }

    /// <summary>Whether a landing keeps as many free squares as its stairs have. A ladder can take some of them.</summary>
    private static bool HasSpaceToStand(FloorLayout layout, List<Rectangle> squares)
    {
        int stairs = squares.Sum(link => link.Width * link.Height > 1 ? link.Width * link.Height : 0);
        return stairs == 0 || layout.Hallway!.Squares.Except(FloorLayout.GetSquares(squares)).Count() >= stairs;
    }

    /// <summary>Every place on a floor where a link could be, if there were no other one.</summary>
    /// <param name="lower">The lower of the two linked floors.</param>
    private List<Rectangle> GetPlacesForLink(FloorLayout layout, int floor, int lower)
    {
        // A secret ladder can start in any room, but not in another secret one.
        bool isStairs = _links[lower] == FloorLink.Stairs;
        bool inAnyRoom = _hidden.Contains(floor == lower ? lower + 1 : lower);
        HashSet<Point> squares = isStairs && HasLandings(floor)
            ? layout.Hallway!.Squares
            : layout.GetPlacesForStairs(_rules, inAnyRoom);
        Size[] sizes = isStairs ? [new Size(2, 1), new Size(1, 2)] : [new Size(1, 1)];

        // Sorted, because the order of a set is not promised to stay the same.
        return
        [
            .. from square in squares.OrderBy(square => square.Y).ThenBy(square => square.X)
               from size in sizes
               where squares.Contains(square + size - new Size(1, 1))
               select new Rectangle(square, size)
        ];
    }
}
