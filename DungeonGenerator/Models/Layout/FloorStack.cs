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

    /// <summary>The stairs or ladder between a floor and the one above it, by the number of the lower one.</summary>
    public Dictionary<int, (FloorLink Kind, Rectangle Squares)> Links { get; } = [];

    /// <summary>The space inside the largest floor that all others stay in, apart from their landings.</summary>
    public Rectangle Space { get; } = map.Largest.GetOutline(size).FloorSpaces[map.Largest.SpaceIndex];

    /// <summary>The largest floor with its landings.</summary>
    // Corridors do not have to reach the edges of the floor. Where rooms share walls, a part can be cut off.
    private Rectangle Area
    {
        get
        {
            Rectangle used = SquareGeometry.GetBounds(Layouts[map.LargestFloor].Used);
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

    /// <summary>The squares of all stairs and ladders on a floor.</summary>
    public List<Rectangle> GetLinks(int floor) =>
        Links.Where(link => link.Key == floor || link.Key == floor - 1).Select(link => link.Value.Squares).ToList();

    /// <summary>Whether a floor works with its stairs and ladders.</summary>
    /// <param name="more">Other stairs or ladders it should get.</param>
    public bool CanHold(int floor, FloorLayout layout, params Rectangle[] more)
    {
        List<Rectangle> links = [.. GetLinks(floor), .. more];
        return SquareGeometry.GetSquares(links).Count == links.Sum(link => link.Width * link.Height)
            && (!map.GetGenerator(floor).SharesWalls || FloorChecks.CanHold(layout, map.Rules, links, needsEntrance: floor == 0));
    }

    /// <summary>Puts the floors and the stairs between them in a plan.</summary>
    public void AddTo(MapPlan plan)
    {
        // A landing of another floor can stand over a part of the largest one that was cut off.
        Rectangle area = Layouts.Values.Select(layout => SquareGeometry.GetBounds(layout.Used)).Aggregate(Area, Rectangle.Union);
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
            layout.Hallways.ForEach(hallway => hallway.WallSquares = SquareGeometry.GetWalls(hallway.Squares));
            plan.Hallways.AddRange(layout.Hallways);
            plan.Corridors.AddRange(layout.Corridors);
            plan.Paddings.AddRange(layout.Paddings.Select(bounds => new PlannedPadding { Floor = floor, Bounds = bounds }));

            if (layout.Solid.Count > 0)
            {
                plan.SolidWalls.Add(new PlannedWall { Floor = floor, Squares = layout.Solid });
            }
        }

        foreach ((int lower, (FloorLink kind, Rectangle squares)) in Links.OrderBy(link => link.Key))
        {
            plan.AddStairs(lower, kind, SquareGeometry.GetSquares([squares]).Select(square => square + toStart).ToList(),
                map.IsHidden(lower), map.IsHidden(lower + 1));
        }

        plan.Rooms = map.Rooms.All.Where(room => !room.IsPadding).OrderBy(room => room.Id).ToList();
        plan.Paddings.AddRange(map.Rooms.All.Where(room => room.IsPadding)
            .Select(room => new PlannedPadding { Floor = room.Floor, Bounds = room.Bounds }));
    }
}
