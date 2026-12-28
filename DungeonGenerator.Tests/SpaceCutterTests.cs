using System.Drawing;

namespace DungeonGenerator.Tests;

public class SpaceCutterTests
{
    private const int Attempts = 100;

    [Theory]
    [InlineData("Village")]
    [InlineData("Default")]
    public void Rooms_fill_the_space_and_only_share_walls(string type)
    {
        int misfits = 0;

        for (long seed = 0; seed < 1000; seed++)
        {
            GenerationSettings settings = new() { Type = type, FloorShape = FloorShape.Rectangle };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);
            FloorWorkflows workflows = FloorWorkflows.Choose(seed, settings, rules);
            List<PlannedRoom> rooms = RoomListPlanner.Plan(seed, settings, rules, workflows)
                .Where(room => !room.IsSecret).ToList();
            new FloorPlanner(seed, settings, rules, workflows, rooms).Plan();
            SizePlanner.RollTargetSizes(seed, rules, rooms);
            workflows.ChooseFloorShape(rooms, settings);
            SizePlanner.ChooseMapSize(seed, settings, rules, workflows, rooms);
            rooms = rooms.Where(room => room.Floor == settings.LargestFloorLevel).ToList();
            Rectangle space = new(0, 0, settings.MapHorizontalSize!.Value, settings.MapVerticalSize!.Value);

            if (TryFill(seed, rules, rooms, space))
            {
                AssertFilled(seed, rules, rooms, space);
            }
            else
            {
                misfits++;
            }
        }

        // The map size only follows the area of the rooms, so now and then no layout fits,
        // such as three rooms of 5 x 5 on a map of 7 x 12.
        Assert.InRange(misfits, 0, 5);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(20)]
    public void Any_number_of_rooms_can_be_cut_out_of_a_space_that_does_not_start_at_0(int count)
    {
        TypeRules rules = MadeUpRules(RoomShape.Rectangle, RoomShape.LShape);
        int side = (int)Math.Ceiling(Math.Sqrt(count * 60));
        Rectangle space = new(3, 5, side, side + 4);

        for (long seed = 0; seed < 300; seed++)
        {
            List<PlannedRoom> rooms = MakeRooms(Enumerable.Repeat(7, count));

            Assert.True(TryFill(seed, rules, rooms, space), $"Seed {seed} cannot be cut.");
            AssertFilled(seed, rules, rooms, space);
        }
    }

    [Fact]
    public void Only_rooms_that_allow_it_are_L_shapes()
    {
        Assert.Equal([RoomShape.Rectangle], ShapesOf(RoomShape.Rectangle));
        Assert.Equal([RoomShape.Rectangle, RoomShape.LShape], ShapesOf(RoomShape.Rectangle, RoomShape.LShape));

        static IEnumerable<RoomShape> ShapesOf(params RoomShape[] allowed)
        {
            HashSet<RoomShape> found = [];

            for (long seed = 0; seed < 100; seed++)
            {
                List<PlannedRoom> rooms = MakeRooms([7, 7, 7, 7]);
                Assert.True(TryFill(seed, MadeUpRules(allowed), rooms, new Rectangle(0, 0, 17, 17)));
                found.UnionWith(rooms.Select(room => room.Shape));
            }

            return found.Order();
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Arms_of_L_shapes_are_wide_enough(int minArmWidth)
    {
        TypeRules rules = MadeUpRules(RoomShape.Rectangle, RoomShape.LShape);
        rules.Rooms[0].MinArmWidth = minArmWidth;
        HashSet<int> narrowest = [];

        for (long seed = 0; seed < 300; seed++)
        {
            List<PlannedRoom> rooms = MakeRooms([7, 7, 7, 7]);
            Assert.True(TryFill(seed, rules, rooms, new Rectangle(0, 0, 19, 19)));

            foreach (PlannedRoom room in rooms.Where(room => room.Shape == RoomShape.LShape))
            {
                // The arms are the shortest rows and columns of floor.
                List<Point> inside = room.Squares.Where(square => IsInside(room, square)).ToList();
                narrowest.Add(Math.Min(
                    inside.CountBy(square => square.X).Min(column => column.Value),
                    inside.CountBy(square => square.Y).Min(row => row.Value)));
            }
        }

        Assert.Equal(minArmWidth, narrowest.Min());
    }

    [Fact]
    public void Rooms_with_a_larger_target_get_more_space()
    {
        for (long seed = 0; seed < 100; seed++)
        {
            List<PlannedRoom> rooms = MakeRooms([13, 7]);
            Assert.True(TryFill(seed, MadeUpRules(RoomShape.Rectangle), rooms, new Rectangle(0, 0, 31, 11)));

            // The targets cover 144 and 36 squares, so the first room gets four fifths of the 30 columns.
            Assert.Equal((25, 7), (rooms[0].Bounds.Width, rooms[1].Bounds.Width));
        }
    }

    [Fact]
    public void A_space_that_is_too_small_is_not_cut()
    {
        TypeRules rules = MadeUpRules(RoomShape.Rectangle);

        for (long seed = 0; seed < 100; seed++)
        {
            Assert.False(TryFill(seed, rules, MakeRooms([7]), new Rectangle(0, 0, 4, 20)));
            Assert.False(TryFill(seed, rules, MakeRooms([7, 7]), new Rectangle(0, 0, 8, 8)));

            // The smallest sizes just fit: two rooms of 5 that share a wall.
            Assert.True(TryFill(seed, rules, MakeRooms([7, 7]), new Rectangle(0, 0, 9, 5)));
        }
    }

    [Fact]
    public void The_same_sub_seed_gives_the_same_pieces()
    {
        TypeRules rules = MadeUpRules(RoomShape.Rectangle, RoomShape.LShape);
        List<PlannedRoom> rooms = MakeRooms([7, 7, 7, 7, 7]);
        rooms.ForEach(room => room.Shapes = rules.Rooms[0].Shapes);
        HashSet<string> layouts = [];

        for (long seed = 0; seed < 50; seed++)
        {
            Assert.Equal(Describe(seed), Describe(seed));
            layouts.Add(Describe(seed));
        }

        Assert.True(layouts.Count > 40);

        string Describe(long seed)
        {
            Dictionary<PlannedRoom, List<Rectangle>>? pieces =
                SpaceCutter.Cut(new SeededRandom(seed), rules, rooms, new Rectangle(0, 0, 25, 20));
            return pieces is null ? $"none {seed}" : string.Join(" ",
                pieces.OrderBy(pair => pair.Key.Id).Select(pair => $"{pair.Key.Id}: {string.Join(",", pair.Value)}"));
        }
    }

    /// <summary>Cuts again with the next sub-seed until the rooms fit.</summary>
    private static bool TryFill(long seed, TypeRules rules, List<PlannedRoom> rooms, Rectangle space)
    {
        rooms.ForEach(room => room.Shapes = rules.GetRoom(room.Purpose).Shapes);

        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Layout, attempt);

            if (SpaceCutter.Cut(random, rules, rooms, space) is { } pieces)
            {
                Assert.Equal(rooms.Count, pieces.Count);

                foreach ((PlannedRoom room, List<Rectangle> roomPieces) in pieces)
                {
                    RoomPlace.FromPieces(roomPieces).Fill(room);
                }

                return true;
            }
        }

        return false;
    }

    private static void AssertFilled(long seed, TypeRules rules, List<PlannedRoom> rooms, Rectangle space)
    {
        HashSet<Point> floors = [];
        HashSet<Point> all = [];

        foreach (PlannedRoom room in rooms)
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            Assert.True(Math.Min(room.Bounds.Width, room.Bounds.Height) >= rule.ShortSide.Min, $"Seed {seed}");
            Assert.True(Math.Max(room.Bounds.Width, room.Bounds.Height) >= rule.LongSide.Min, $"Seed {seed}");
            Assert.True(space.Contains(room.Bounds));
            Assert.Contains(room.Shape, rule.Shapes.Append(RoomShape.Rectangle));
            Assert.Equal(room.Shape == RoomShape.LShape, room.Squares.Count < room.Bounds.Width * room.Bounds.Height);

            // Squares inside the walls belong to one room only, and are all linked.
            List<Point> inside = room.Squares.Where(square => IsInside(room, square)).ToList();
            Assert.All(inside, square => Assert.True(floors.Add(square), $"Seed {seed}: rooms overlap at {square}."));
            Assert.Equal(inside.Count, CountLinked(inside));
            all.UnionWith(room.Squares);
        }

        Assert.Equal(space.Width * space.Height, all.Count);

        // No other room has a wall on the floor of a room.
        Assert.All(rooms, room => Assert.DoesNotContain(
            room.Squares, square => !IsInside(room, square) && floors.Contains(square)));
    }

    private static bool IsInside(PlannedRoom room, Point square) =>
        Enumerable.Range(-1, 3).All(y => Enumerable.Range(-1, 3)
            .All(x => room.Squares.Contains(new Point(square.X + x, square.Y + y))));

    private static int CountLinked(List<Point> squares)
    {
        HashSet<Point> left = [.. squares];
        Queue<Point> next = new([squares[0]]);
        left.Remove(squares[0]);
        int count = 0;

        while (next.TryDequeue(out Point square))
        {
            count++;

            foreach (Size step in new Size[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
            {
                if (left.Remove(square + step))
                {
                    next.Enqueue(square + step);
                }
            }
        }

        return count;
    }

    /// <summary>One room per number, with that number as both sides of its target size.</summary>
    private static List<PlannedRoom> MakeRooms(IEnumerable<int> sides) => sides
        .Select((side, id) => new PlannedRoom { Id = id, Purpose = "Chamber", Bounds = new Rectangle(0, 0, side, side) })
        .ToList();

    private static TypeRules MadeUpRules(params RoomShape[] shapes) => new()
    {
        Rooms =
        [
            new RoomRules
            {
                Purpose = "Chamber",
                Shapes = [.. shapes],
                ShortSide = new IntRange { Min = 5, Max = 13 },
                LongSide = new IntRange { Min = 5, Max = 13 }
            }
        ]
    };
}
