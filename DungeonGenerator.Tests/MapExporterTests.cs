using System.Drawing;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>The exported files of the saved houses, read back and compared with their plans.</summary>
public class MapExporterTests
{
    /// <summary>The layers as they are in a file, where the top one is first.</summary>
    private static readonly string[] LayerNames = ["lighting", "clutter", "furniture", "wallitems", "rugs", "secrets", "stairs", "architecture"];

    private static readonly Dictionary<string, ObjectRules> Shipped = RuleLoader.LoadObjects(RulesFolder.Shipped);

    private static readonly Lazy<List<(MapPlan Plan, Dictionary<string, byte[]> Files)>> Houses = new(() =>
        TestHouse.LoadAll().Select(house => (house.Plan, new MapExporter(Shipped).Export(house.GetMap()))).ToList());

    /// <summary>Every floor of every house.</summary>
    private static IEnumerable<(MapPlan Plan, Dictionary<string, byte[]> Files, int Floor)> Floors =>
        from house in Houses.Value
        from floor in Enumerable.Range(house.Plan.BottomFloor, house.Plan.TopFloor - house.Plan.BottomFloor + 1)
        select (house.Plan, house.Files, floor);

    [Fact]
    public void Every_floor_and_room_has_its_files() => Assert.All(Houses.Value, house =>
    {
        IEnumerable<string> floors = Floors.Where(floor => floor.Plan == house.Plan).SelectMany(floor => new[]
        {
            $"floor_{floor.Floor}_full.ora", $"floor_{floor.Floor}_architecture.ora", $"floor_{floor.Floor}_preview.png"
        });
        IEnumerable<string> rooms = house.Plan.Rooms.Select(room => $"floor_{room.Floor}_{room.Name}.ora")
            .Concat(house.Plan.Hallways.Select(hallway => $"floor_{hallway.Floor}_{hallway.Name}.ora"));

        Assert.Equal(floors.Concat(rooms).Append("dictionary.json").Order(), house.Files.Keys.Order());
    });

    [Fact]
    public void The_dictionary_file_can_be_read_back_as_the_same_map() => Assert.All(TestHouse.LoadAll(), house =>
    {
        GeneratedMap map = house.GetMap();
        string json = Encoding.UTF8.GetString(new MapExporter(Shipped).Export(map)["dictionary.json"]);
        GeneratedMap read = JsonConvert.DeserializeObject<GeneratedMap>(json)!;

        Assert.Equal((map.Width, map.Height), (read.Width, read.Height));
        Assert.Equal(map.Floors.Keys, read.Floors.Keys);
        Assert.All(map.Floors, floor =>
        {
            GeneratedFloor other = read.Floors[floor.Key];
            Assert.Equal(floor.Value.Layers.Keys, other.Layers.Keys);
            Assert.All(floor.Value.Layers, layer => Assert.Equal(layer.Value.ToHashSet(), other.Layers[layer.Key].ToHashSet()));
            Assert.Equal(floor.Value.Rooms.Select(room => room.Name), other.Rooms.Select(room => room.Name));
            Assert.All(floor.Value.Rooms.Zip(other.Rooms), pair => Assert.True(pair.First.Squares.SetEquals(pair.Second.Squares)));
        });
    });

    [Fact]
    public void Every_pixel_of_a_floor_matches_the_plan()
    {
        // Otherwise empty layers would be enough.
        Assert.Contains(Houses.Value, house => house.Plan.Rooms.Exists(room => new[] { ObjectLayer.Furniture, ObjectLayer.Lighting, ObjectLayer.Clutter }
            .All(layer => room.Objects.GetValueOrDefault(layer, []).Count > 0)));

        Assert.All(Floors, floor =>
        {
            Func<Point, string?>[] expected =
            [
                square => FindObject(floor.Plan, floor.Floor, square, ObjectLayer.Lighting),
                square => FindObject(floor.Plan, floor.Floor, square, ObjectLayer.Clutter),
                square => FindObject(floor.Plan, floor.Floor, square, ObjectLayer.Furniture),
                square => FindObject(floor.Plan, floor.Floor, square, ObjectLayer.WallItems),
                square => FindObject(floor.Plan, floor.Floor, square, ObjectLayer.Rugs),
                square => FindObject(floor.Plan, floor.Floor, square, ObjectLayer.Secrets),
                square => FindStairs(floor.Plan, floor.Floor, square),
                square => FindArchitecture(floor.Plan, floor.Floor, square)
            ];
            byte[] full = floor.Files[$"floor_{floor.Floor}_full.ora"];
            Size size = new(floor.Plan.Width, floor.Plan.Height);
            var layers = ImageReader.ReadLayers(full);
            var architecture = ImageReader.ReadLayers(floor.Files[$"floor_{floor.Floor}_architecture.ora"]);

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Equal(Draw(size, expected[i]), layers[i].Pixels);
                Assert.Equal(Draw(size, i is 3 or > 5 ? expected[i] : _ => null), architecture[i].Pixels);
            }

            string?[,] merged = Draw(size, square => expected.Select(find => find(square)).FirstOrDefault(item => item is not null));
            Assert.Equal(merged, ImageReader.ReadPng(ImageReader.ReadEntry(full, "mergedimage.png")));
        });
    }

    [Fact]
    public void A_preview_shows_each_square_as_32_by_32_pixels() => Assert.All(Floors.Take(3), floor =>
    {
        byte[] full = floor.Files[$"floor_{floor.Floor}_full.ora"];
        string?[,] merged = ImageReader.ReadPng(ImageReader.ReadEntry(full, "mergedimage.png"));
        string?[,] preview = ImageReader.ReadPng(floor.Files[$"floor_{floor.Floor}_preview.png"]);

        Assert.Equal((floor.Plan.Width * 32, floor.Plan.Height * 32), (preview.GetLength(0), preview.GetLength(1)));

        for (int y = 0; y < preview.GetLength(1); y++)
        {
            for (int x = 0; x < preview.GetLength(0); x++)
            {
                Assert.Equal(merged[x / 32, y / 32], preview[x, y]);
            }
        }
    });

    [Fact]
    public void A_room_file_is_a_cut_out_of_its_floor() => Assert.All(Floors, floor =>
    {
        var full = ImageReader.ReadLayers(floor.Files[$"floor_{floor.Floor}_full.ora"]);

        IEnumerable<(string Name, HashSet<Point> Squares)> rooms =
        [
            .. floor.Plan.Rooms.Where(room => room.Floor == floor.Floor).Select(room => (room.Name, room.Squares)),
            .. floor.Plan.Hallways.Where(hallway => hallway.Floor == floor.Floor).Select(hallway => (hallway.Name, hallway.Squares))
        ];

        Assert.All(rooms, room =>
        {
            Rectangle bounds = SquareGeometry.GetBounds(room.Squares);
            var layers = ImageReader.ReadLayers(floor.Files[$"floor_{floor.Floor}_{room.Name}.ora"]);

            foreach ((var layer, var whole) in layers.Zip(full))
            {
                Assert.Equal(
                    Draw(bounds.Size, square => room.Squares.Contains(square + (Size)bounds.Location)
                        ? whole.Pixels[square.X + bounds.X, square.Y + bounds.Y]
                        : null),
                    layer.Pixels);
            }
        });
    });

    [Fact]
    public void Every_ora_file_has_the_parts_of_the_specification() => Assert.All(
        Houses.Value.SelectMany(house => house.Files).Where(file => file.Key.EndsWith(".ora")), file =>
        {
            using ZipArchive zip = new(new MemoryStream(file.Value));
            Assert.Equal(
                [
                    "mimetype", "stack.xml", "data/architecture.png", "data/stairs.png", "data/secrets.png", "data/rugs.png",
                    "data/wallitems.png", "data/furniture.png", "data/clutter.png", "data/lighting.png", "mergedimage.png", "Thumbnails/thumbnail.png"
                ],
                zip.Entries.Select(entry => entry.FullName));

            // The first entry starts with 30 bytes about it, and then has its name and its contents.
            Assert.Equal("mimetypeimage/openraster", Encoding.ASCII.GetString(file.Value, 30, 24));
            Assert.Equal(LayerNames, ImageReader.ReadLayers(file.Value).Select(layer => layer.Name));
        });

    [Fact]
    public void A_thumbnail_is_never_larger_than_256_pixels()
    {
        byte[] ora = OraWriter.Write(new LayeredImage([], new PixelImage(512, 100)));
        string?[,] thumbnail = ImageReader.ReadPng(ImageReader.ReadEntry(ora, "Thumbnails/thumbnail.png"));

        Assert.Equal((256, 50), (thumbnail.GetLength(0), thumbnail.GetLength(1)));
    }

    [Fact]
    public void The_same_seed_gives_the_same_files()
    {
        Dictionary<string, byte[]> first = Export();
        Dictionary<string, byte[]> second = Export();

        Assert.Equal(first.Keys, second.Keys);
        Assert.All(first, file => Assert.True(file.Value.AsSpan().SequenceEqual(second[file.Key]), file.Key));

        static Dictionary<string, byte[]> Export() => new MapExporter(Shipped).Export(
            RoomGenerator.Generate(21, new GenerationSettings { Type = "Village" }, RulesFolder.Shipped).Map);
    }

    private static string?[,] Draw(Size size, Func<Point, string?> findItem)
    {
        string?[,] pixels = new string?[size.Width, size.Height];

        for (int y = 0; y < size.Height; y++)
        {
            for (int x = 0; x < size.Width; x++)
            {
                pixels[x, y] = findItem(new Point(x, y));
            }
        }

        return pixels;
    }

    /// <summary>The color of the window, furniture, clutter or light on a square. There is never more than one in a layer.</summary>
    private static string? FindObject(MapPlan plan, int floor, Point square, ObjectLayer layer)
    {
        List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
        List<PlannedCorridor> hallways = plan.Hallways.Where(hallway => hallway.Floor == floor).ToList();
        IEnumerable<PlannedObject> objects = rooms.Select(room => room.Objects).Concat(hallways.Select(hallway => hallway.Objects))
            .SelectMany(layers => layers.Values).SelectMany(placed => placed);
        IEnumerable<PlannedObject> windows = rooms.SelectMany(room => room.Windows)
            .Concat(hallways.SelectMany(hallway => hallway.Windows));

        string? item = objects.Select(placed => (placed.Item, placed.Squares))
            .Concat(windows.Select(window => (window.Item, window.Squares)))
            .SingleOrDefault(placed => Shipped[placed.Item].Layer == layer && placed.Squares.Contains(square)).Item;
        return item is null ? null : Shipped[item].Color;
    }

    /// <summary>The color of the stairs or ladder on a square.</summary>
    private static string? FindStairs(MapPlan plan, int floor, Point square)
    {
        string? item = plan.GetStairs(floor).Where(stairs => stairs.Squares.Contains(square)).Select(stairs =>
                stairs.Entrance.Count == 0 ? stairs.Item : stairs.Item + (stairs.Entrance.Contains(square) ? "_entrance" : "_middle"))
                .SingleOrDefault();
        return item is null ? null : Shipped[item].Color;
    }

    /// <summary>The color of the architecture on a square. What replaces something else is looked up first.</summary>
    private static string? FindArchitecture(MapPlan plan, int floor, Point square)
    {
        List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
        List<PlannedCorridor> passages = plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor).ToList();
        List<Rectangle> paddings = plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList();

        string? item = rooms.SelectMany(room => room.Connections).Concat(passages.SelectMany(passage => passage.Connections))
            .FirstOrDefault(door => door.Squares.Contains(square))?.Door;

        if (item is null && (rooms.Exists(room => room.FloorSquares.Contains(square))
            || passages.Exists(passage => passage.Squares.Contains(square) && !passage.WallSquares.Contains(square))
            || paddings.Exists(padding => Rectangle.Inflate(padding, -1, -1).Contains(square))))
        {
            item = "solid_floor";
        }

        HashSet<Point> used = plan.GetUsedSquares(floor);

        if (item is null && used.Contains(square))
        {
            HashSet<Point> outside = SquareGeometry.GetOutside(used);
            item = SquareGeometry.Directions.Any(step => outside.Contains(square + step)) ? "outside_wall" : "inside_wall";
        }

        return item is null ? null : Shipped[item].Color;
    }
}
