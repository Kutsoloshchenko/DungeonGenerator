namespace DungeonGenerator.Tests;

/// <summary>
/// The fixed values must never change: if one does, every existing seed gives a different map.
/// They were worked out by a separate implementation, not copied from the library's output.
/// </summary>
public class SeededRandomTests
{
    [Fact]
    public void Matches_the_published_SplitMix64_values()
    {
        ulong[] expected =
        [
            6457827717110365317, 3203168211198807973, 9817491932198370423,
            4593380528125082431, 16408922859458223821
        ];

        Assert.Equal(expected, Take(new SeededRandom(1234567), 5));
    }

    [Fact]
    public void Negative_seeds_work()
    {
        ulong[] expected = [16490336266968443936, 16834447057089888969, 4048727598324417001];

        Assert.Equal(expected, Take(new SeededRandom(-1), 3));
    }

    [Theory]
    [InlineData(12345, 17291591580112818811, 10596484169125778406, 6372277533806331773)]
    [InlineData(-1, 12691966230790966083, 12605491327189749588, 1418552376402169701)]
    public void Stage_seeds_are_fixed(long seed, ulong first, ulong second, ulong third)
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Layout);

        Assert.Equal([first, second, third], Take(random, 3));
    }

    [Theory]
    [InlineData(12345, 1, 18424918587316127378, 1725577555693700728, 4458936870895040151)]
    [InlineData(12345, 2, 13683634554971152659, 6183642774060195230, 9402979916706743948)]
    [InlineData(-1, 1, 11407748666221950377, 9672118139219600532, 5502298994119282572)]
    [InlineData(-1, 2, 7145056942312250564, 8276806614079912958, 11256822278863304700)]
    public void Room_seeds_are_fixed(long seed, int roomId, ulong first, ulong second, ulong third)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Layout, roomId);

        Assert.Equal([first, second, third], Take(random, 3));
    }

    [Fact]
    public void Stage_numbers_are_fixed()
    {
        (GenerationStage Stage, int Number)[] expected =
        [
            (GenerationStage.None, 0),
            (GenerationStage.TypePick, 1),
            (GenerationStage.RoomCount, 2),
            (GenerationStage.SecretCounts, 3),
            (GenerationStage.Purposes, 4),
            (GenerationStage.Floors, 5),
            (GenerationStage.Hallways, 6),
            (GenerationStage.MapSize, 7),
            (GenerationStage.RoomSizes, 8),
            (GenerationStage.Layout, 9),
            (GenerationStage.Connections, 10),
            (GenerationStage.Secrets, 11),
            (GenerationStage.ConnectionType, 12),
            (GenerationStage.UndergroundConnectionType, 13),
            (GenerationStage.FloorShape, 14),
            (GenerationStage.MovedRooms, 15),
            (GenerationStage.RoomFloors, 16),
            (GenerationStage.RoomShapes, 17),
            (GenerationStage.FloorOutline, 18),
            (GenerationStage.SmallestLayout, 19),
            (GenerationStage.Growth, 20),
            (GenerationStage.Coverage, 21),
            (GenerationStage.FloorLinks, 22),
            (GenerationStage.LinkPlaces, 23),
            (GenerationStage.PaddingPurposes, 24),
            (GenerationStage.HiddenFloors, 25),
            (GenerationStage.VirtualRooms, 26),
            (GenerationStage.Windows, 27),
            (GenerationStage.Furniture, 28),
            (GenerationStage.Lights, 29),
            (GenerationStage.Clutter, 30),
            (GenerationStage.RoomSecretCounts, 31),
            (GenerationStage.RoomSecrets, 32),
            (GenerationStage.Rugs, 33),
            (GenerationStage.UpperFloorSizes, 34)
        ];

        Assert.All(expected, item => Assert.Equal(item.Number, (int)item.Stage));
        Assert.Equal(expected.Length, Enum.GetValues<GenerationStage>().Length);
    }

    [Fact]
    public void Seeds_stages_and_rooms_do_not_share_sub_seeds()
    {
        HashSet<ulong> firstNumbers = [];
        int generators = 0;

        for (long seed = -50; seed <= 50; seed++)
        {
            foreach (GenerationStage stage in Enum.GetValues<GenerationStage>())
            {
                firstNumbers.Add(SeededRandom.ForStage(seed, stage).NextUInt64());
                generators++;

                for (int roomId = 0; roomId < 20; roomId++)
                {
                    firstNumbers.Add(SeededRandom.ForRoom(seed, stage, roomId).NextUInt64());
                    generators++;
                }
            }
        }

        Assert.Equal(generators, firstNumbers.Count);
    }

    [Theory]
    [InlineData(1, 6, new[] { 3, 4, 4, 1, 4, 5, 3, 3, 2, 2 })]
    [InlineData(-3, 3, new[] { 2, 0, 2, 1, 0, 3, -1, -1, 3, -3 })]
    public void Ranges_give_fixed_values(int min, int max, int[] expected)
    {
        SeededRandom random = new(12345);

        Assert.Equal(expected, Enumerable.Range(0, 10).Select(_ => random.NextInt(min, max)));
    }

    [Fact]
    public void Ranges_include_both_ends_and_are_even()
    {
        const int Rolls = 70_000;
        SeededRandom random = new(1);
        Dictionary<int, int> counts = [];

        for (int i = 0; i < Rolls; i++)
        {
            int value = random.NextInt(-3, 3);
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }

        Assert.Equal([-3, -2, -1, 0, 1, 2, 3], counts.Keys.Order());
        Assert.All(counts.Values, count => Assert.InRange(count, 9_500, 10_500));
    }

    [Fact]
    public void Ranges_can_hold_one_value_or_every_int()
    {
        SeededRandom random = new(1);

        Assert.Equal(5, random.NextInt(5, 5));

        int[] values = Enumerable.Range(0, 100)
            .Select(_ => random.NextInt(int.MinValue, int.MaxValue))
            .ToArray();

        Assert.Contains(values, value => value < 0);
        Assert.Contains(values, value => value > 0);
    }

    [Fact]
    public void An_empty_range_is_an_error()
    {
        SeededRandom random = new(1);

        Assert.Throws<ArgumentException>(() => random.NextInt(2, 1));
    }

    [Fact]
    public void Weighted_picks_match_their_weights()
    {
        SeededRandom random = new(1);
        (string Name, int Weight)[] items = [("Never", 0), ("Rarely", 1), ("Often", 3)];

        Dictionary<string, int> picks = Enumerable.Range(0, 10_000)
            .Select(_ => random.PickWeighted(items, item => item.Weight).Name)
            .CountBy(name => name)
            .ToDictionary();

        Assert.Equal(["Often", "Rarely"], picks.Keys.Order());
        Assert.InRange(picks["Often"], 7_300, 7_700);
    }

    private static ulong[] Take(SeededRandom random, int count) =>
        Enumerable.Range(0, count).Select(_ => random.NextUInt64()).ToArray();
}
