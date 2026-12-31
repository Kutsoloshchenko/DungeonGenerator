using System.Drawing;

namespace DungeonGenerator;

/// <summary>One way to cut a floor. The rooms are not changed until it is used.</summary>
internal sealed record FloorLayout(Dictionary<PlannedRoom, RoomPlace> Rooms)
{
    // Found once, because every place for stairs and ladders is checked against them.
    private List<Area>? _areas;
    private List<DoorPlace>? _doorPlaces;
    private HashSet<Point>? _space;
    private HashSet<Point>? _built;
    private HashSet<Point>? _virtual;
    private HashSet<Point>? _used;
    private Rectangle? _bounds;
    private HashSet<Point>? _outside;

    // Used by "with". What was found is not copied, because it can be different for the new floor.
    private FloorLayout(FloorLayout other) =>
        (Rooms, Hallways, Corridors, Paddings, StairSpaces, Space, Solid) =
            (other.Rooms, other.Hallways, other.Corridors, other.Paddings, other.StairSpaces, other.Space, other.Solid);

    /// <summary>The hallway if the floor has one, and the stairwells and landings.</summary>
    public List<PlannedCorridor> Hallways { get; init; } = [];

    /// <summary>The corridors in the order they were cut, so each one ends at an earlier one.</summary>
    public List<PlannedCorridor> Corridors { get; init; } = [];

    /// <summary>The extra paddings in virtual rooms. The others are still rooms here.</summary>
    public List<Rectangle> Paddings { get; init; } = [];

    /// <summary>
    /// The spaces for stairs that are not placed yet, walls included. The key is the lower one of the two floors.
    /// </summary>
    public Dictionary<int, Rectangle> StairSpaces { get; init; } = [];

    /// <summary>
    /// The parts of the floor shape, where virtual rooms can be. Empty for a floor with corridors, and once the virtual
    /// rooms are gone.
    /// </summary>
    public List<Rectangle> Space { get; init; } = [];

    /// <summary>What was left of the virtual rooms and could not be cut off.</summary>
    public HashSet<Point> Solid { get; init; } = [];

    /// <summary>Every square of the rooms, paddings, passages and spaces for stairs, walls included.</summary>
    public HashSet<Point> Built => _built ??= SquareGeometry.GetUsed(Rooms.Values.SelectMany(place => place.Squares),
        [.. Paddings, .. StairSpaces.Values], Hallways.Concat(Corridors).SelectMany(passage => passage.Squares));

    /// <summary>The squares of all virtual rooms. The walls around them belong to their neighbors.</summary>
    public HashSet<Point> Virtual => _virtual ??= [.. SpaceSquares.Except(Built)];

    /// <summary>Every square of the floor, walls and virtual rooms included.</summary>
    public HashSet<Point> Used => _used ??= [.. Built, .. SpaceSquares, .. Solid];

    /// <summary>The smallest rectangle around the floor.</summary>
    public Rectangle Bounds => _bounds ??= SquareGeometry.GetBounds(Used);

    /// <summary>
    /// The empty squares around the floor. A virtual room counts as outside, so whatever goes in it must leave a place for
    /// the way in.
    /// </summary>
    public HashSet<Point> Outside => _outside ??= SquareGeometry.GetOutside([.. Built, .. Solid]);

    private HashSet<Point> SpaceSquares => _space ??= SquareGeometry.GetSquares(Space);

    /// <summary>Every place for something in a virtual room. Its walls can be those of its neighbors.</summary>
    /// <param name="size">With its walls.</param>
    public IEnumerable<Rectangle> FindVirtualPlaces(Size size) =>
        // Sorted, because the order of a set is not promised to stay the same.
        from square in Virtual.OrderBy(square => square.Y).ThenBy(square => square.X)
        let place = new Rectangle(square - new Size(1, 1), size)
        where SquareGeometry.GetSquares([Rectangle.Inflate(place, -1, -1)]).All(Virtual.Contains)
            && SquareGeometry.GetSquares([place]).All(SpaceSquares.Contains)
        select place;

    /// <summary>
    /// The same floor with a landing at its edge. A landing that is already there becomes larger if the new one
    /// continues it.
    /// </summary>
    /// <param name="landing">With its walls.</param>
    /// <returns>Null if something else is there.</returns>
    public FloorLayout? AddLanding(Rectangle landing)
    {
        // Beside each other, both would keep the wall between them.
        return AddHallway(landing, Hallways.Find(hallway => hallway.IsLanding && Continues(landing, hallway)
            && Rectangle.Intersect(landing, GetWithWalls(hallway)) is { Width: > 1, Height: > 1 }));
    }

    /// <summary>
    /// The ways to use a space for stairs: as a part of the hallway or a room beside it, or else as a stairwell of its own.
    /// </summary>
    /// <param name="lower">The lower one of the two floors that the stairs link.</param>
    public IEnumerable<FloorLayout> UseStairSpace(int lower, TypeRules rules)
    {
        Rectangle space = StairSpaces[lower];
        FloorLayout rest = RemoveStairSpace(lower);

        return Hallways.Where(hallway => Continues(space, hallway)).Select(hallway => rest.AddHallway(space, hallway))
            .Concat(
                from pair in Rooms
                let rule = rules.GetRoom(pair.Key.Purpose)
                where rule is { PassThrough: true, AllowStairs: true }
                let larger = pair.Value.Add(space, rule)
                where larger is not null
                select rest with { Rooms = new(Rooms) { [pair.Key] = larger } })
            .Append(rest.AddHallway(space, null))
            .OfType<FloorLayout>();
    }

    /// <summary>The same floor with a virtual room instead of a space for stairs.</summary>
    public FloorLayout RemoveStairSpace(int lower) =>
        this with { StairSpaces = StairSpaces.Where(space => space.Key != lower).ToDictionary() };

    /// <param name="space">With its walls.</param>
    /// <param name="old">A hallway that becomes larger, instead of adding one.</param>
    /// <returns>Null if something else is there.</returns>
    private FloorLayout? AddHallway(Rectangle space, PlannedCorridor? old)
    {
        FloorLayout rest = old is null ? this : this with { Hallways = Hallways.Where(hallway => hallway != old).ToList() };
        Rectangle inside = Rectangle.Inflate(old is null ? space : Rectangle.Union(space, GetWithWalls(old)), -1, -1);
        HashSet<Point> squares = SquareGeometry.GetSquares([inside]);

        return squares.Overlaps(rest.Built) ? null : rest with
        {
            Hallways =
            [
                .. rest.Hallways,
                new PlannedCorridor
                {
                    IsLanding = old?.IsLanding ?? true, Width = Math.Min(inside.Width, inside.Height), Squares = squares
                }
            ]
        };
    }

    /// <summary>Whether a space and a hallway touch, and are a rectangle together.</summary>
    private static bool Continues(Rectangle space, PlannedCorridor hallway) =>
        GetWithWalls(hallway) is var other && space.IntersectsWith(other)
        && ((space.Top == other.Top && space.Bottom == other.Bottom)
            || (space.Left == other.Left && space.Right == other.Right));

    private static Rectangle GetWithWalls(PlannedCorridor hallway) =>
        Rectangle.Inflate(SquareGeometry.GetBounds(hallway.Squares), 1, 1);

    public FloorLayout Move(Size by) => Move(part => part with { Location = part.Location + by });

    /// <summary>The same floor mirrored inside the space it takes up.</summary>
    public FloorLayout Mirror(bool isMirrored, bool isUpsideDown)
    {
        return Move(part => part with
        {
            X = isMirrored ? Bounds.Left + Bounds.Right - part.Right : part.X,
            Y = isUpsideDown ? Bounds.Top + Bounds.Bottom - part.Bottom : part.Y
        });
    }

    /// <param name="move">Where a rectangle of the floor goes.</param>
    private FloorLayout Move(Func<Rectangle, Rectangle> move)
    {
        return new FloorLayout(Rooms.ToDictionary(pair => pair.Key, pair => pair.Value.Move(move)))
        {
            Hallways = Hallways.Select(MovePassage).ToList(),
            Corridors = Corridors.Select(MovePassage).ToList(),
            Paddings = Paddings.Select(move).ToList(),
            StairSpaces = StairSpaces.ToDictionary(space => space.Key, space => move(space.Value)),
            Space = Space.Select(move).ToList(),
            Solid = SquareGeometry.MoveSquares(Solid, move)
        };

        PlannedCorridor MovePassage(PlannedCorridor passage) => new()
        {
            IsLanding = passage.IsLanding, IsHorizontal = passage.IsHorizontal, Width = passage.Width,
            Squares = SquareGeometry.MoveSquares(passage.Squares, move)
        };
    }

    /// <summary>The rooms, hallways and corridors. A space for stairs is a dead end until they are placed.</summary>
    public List<Area> GetAreas(TypeRules rules) => _areas ??=
    [
        .. Rooms.Select(pair => new Area(pair.Key, rules.IsOpen(pair.Key, Rooms.Keys), pair.Value.Floor)),
        .. Hallways.Concat(Corridors).Select(passage => new Area(null, true, passage.Squares)),
        .. StairSpaces.Values.Select(space => new Area(null, false, SquareGeometry.GetSquares([Rectangle.Inflate(space, -1, -1)])))
    ];

    /// <summary>Every place for a door between two areas, listed once.</summary>
    public List<DoorPlace> GetDoorPlaces(TypeRules rules)
    {
        if (_doorPlaces is not null)
        {
            return _doorPlaces;
        }

        List<Area> areas = GetAreas(rules);
        Dictionary<Point, int> areaOf = [];

        for (int index = 0; index < areas.Count; index++)
        {
            foreach (Point square in areas[index].Floor)
            {
                areaOf[square] = index;
            }
        }

        return _doorPlaces =
        [
            .. from first in Enumerable.Range(0, areas.Count)
               from place in SquareGeometry.GetPlacesForDoors(areas[first].Floor, far => areaOf.GetValueOrDefault(far) > first)
               let near = WallSplitter.GetDoorSquare(place.Near, place.Step)
               select new DoorPlace(first, areaOf[place.Far], near, near + place.Step)
        ];
    }
}
