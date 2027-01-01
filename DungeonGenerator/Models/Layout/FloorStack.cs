using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// All floors at their final size, and the stairs and ladders between them. The largest floor starts at 0,0. A landing
/// can stand outside of it, so everything is moved once more when it goes in the plan.
/// </summary>
/// <param name="size">The size of the largest floor, without its landings.</param>
internal sealed class FloorStack(MapDraft map, Size size)
{
    public Dictionary<int, FloorLayout> Layouts { get; } = [];

    /// <summary>The space inside the largest floor that all others stay in, apart from their landings.</summary>
    public Rectangle Space { get; } = map.Largest.GetOutline(size).FloorSpaces[map.Largest.SpaceIndex];

    /// <summary>The largest floor with its landings.</summary>
    // Corridors do not have to reach the edges of the floor. Where rooms share walls, a part can be cut off.
    private Rectangle Area
    {
        get
        {
            Rectangle used = Layouts[map.LargestFloor].Bounds;
            return map.GetGenerator(map.LargestFloor).SharesWalls
                ? used
                : Rectangle.Union(new Rectangle(Point.Empty, size), used);
        }
    }

    /// <summary>
    /// Whether a landing can be somewhere. One on the largest floor can make the map larger, up to the start size. The
    /// others have to be over the largest floor or its landings.
    /// </summary>
    public bool HasSpaceForLanding(Rectangle landing, bool isOnLargest) => isOnLargest
        ? FloorDraft.Fits(Rectangle.Union(Area, landing).Size, new Rectangle(Point.Empty, map.StartSize))
        : Space.Contains(landing) || SquareGeometry.GetSquares([landing]).IsSubsetOf(Layouts[map.LargestFloor].Used);

    /// <summary>All stairs and ladders on a floor.</summary>
    public List<PlannedStairs> GetLinks(int floor) => Layouts[floor].GetLinkEnds(floor);

    /// <summary>Whether a floor works with its stairs and ladders.</summary>
    /// <param name="more">Other stairs or ladders it should get.</param>
    public bool CanHold(int floor, FloorLayout layout, params PlannedStairs[] more)
    {
        List<PlannedStairs> links = [.. layout.GetLinkEnds(floor), .. more];
        return map.GetGenerator(floor).SharesWalls
            ? FloorChecks.CanHold(layout, map.Rules, links, needsEntrance: floor == 0)
            : !FloorChecks.Overlap(links);
    }

    /// <summary>Makes stairs 2 wide that should be, if both floors still work then.</summary>
    public void WidenStairs()
    {
        foreach (int lower in map.Floors.Order())
        {
            if (Layouts[lower].Links.GetValueOrDefault(lower)?.Wide is { } wide)
            {
                List<(int Floor, FloorLayout Layout)> wider = new[] { lower, lower + 1 }
                    .Select(floor => (floor, Layouts[floor].AddLink(lower, wide))).ToList();

                if (wider.TrueForAll(pair => CanHold(pair.Floor, pair.Layout)))
                {
                    wider.ForEach(pair => Layouts[pair.Floor] = pair.Layout);
                }
            }
        }
    }

    /// <summary>
    /// Makes stair rooms and stairwells virtual rooms if their stairs became a ladder somewhere else. One that is the only way to
    /// a room stays.
    /// </summary>
    public void RemoveEmptyStairRooms()
    {
        foreach (int floor in map.Floors)
        {
            HashSet<Point> links = [.. GetLinks(floor).SelectMany(link => link.Squares)];

            foreach (PlannedCorridor empty in Layouts[floor].Hallways
                .Where(hallway => hallway.IsLanding && !WallSplitter.SplitFloor(hallway.Squares).Overlaps(links)).ToList())
            {
                FloorLayout without = Layouts[floor] with { Hallways = Layouts[floor].Hallways.Where(hallway => hallway != empty).ToList() };
                Layouts[floor] = CanHold(floor, without) ? without : Layouts[floor];
            }
        }
    }

    /// <summary>Puts the floors and the stairs between them in a plan.</summary>
    public void AddTo(MapPlan plan)
    {
        // A landing of another floor can stand over a part of the largest one that was cut off.
        Rectangle area = Layouts.Values.Select(layout => layout.Bounds).Aggregate(Area, Rectangle.Union);
        Size toStart = Size.Empty - new Size(area.Location);
        (plan.Width, plan.Height) = (area.Width, area.Height);
        (plan.BottomFloor, plan.TopFloor) = (map.Floors.Min(), map.Floors.Max());

        foreach (int floor in map.Floors)
        {
            FloorLayout layout = Layouts[floor].Move(toStart);

            foreach ((PlannedRoom room, RoomPlace place) in layout.Rooms)
            {
                place.Fill(room);
            }

            layout.Hallways.Concat(layout.Corridors).ToList().ForEach(passage => passage.Floor = floor);
            plan.Hallways.AddRange(layout.Hallways);
            plan.Corridors.AddRange(layout.Corridors);
            plan.Paddings.AddRange(layout.Paddings.Select(bounds => new PlannedPadding { Floor = floor, Bounds = bounds }));

            if (layout.Solid.Count > 0)
            {
                plan.SolidWalls.Add(new PlannedWall { Floor = floor, Squares = layout.Solid });
            }
        }

        foreach (int lower in map.Floors.Order())
        {
            if (Layouts[lower].Links.TryGetValue(lower, out PlacedLink? link))
            {
                plan.AddStairs(lower, link.Move(part => part with { Location = part.Location + toStart }),
                    map.IsHidden(lower), map.IsHidden(lower + 1));
            }
        }

        plan.Rooms = map.Rooms.All.Where(room => !room.IsPadding).OrderBy(room => room.Id).ToList();
        plan.Paddings.AddRange(map.Rooms.All.Where(room => room.IsPadding)
            .Select(room => new PlannedPadding { Floor = room.Floor, Bounds = room.Bounds }));
    }
}
