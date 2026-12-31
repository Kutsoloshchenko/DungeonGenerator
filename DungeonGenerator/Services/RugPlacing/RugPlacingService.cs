using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Puts rugs in the rooms and hallways of a plan, after the furniture. They block nothing, so the later steps do not notice them.
/// </summary>
/// <param name="objects">The items of Objects.json by their ID.</param>
/// <param name="furnished">The rooms of the plan and then its hallways, as the furniture left them.</param>
internal sealed class RugPlacingService(
    long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, List<FurnishedRoom> furnished)
{
    public void PlaceRugs()
    {
        foreach (FurnishedRoom room in furnished)
        {
            RoomRules rule = rules.GetRules(room.Space);
            AddRugs(room, rule.Rugs, rule.NumberOfRugs);
        }
    }

    private void AddRugs(FurnishedRoom room, List<RugEntry> entries, List<RoomCountGroup> counts)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Rugs, room.Id);

        for (int left = random.RollCount(counts); left > 0; left--)
        {
            List<(RugEntry Entry, List<Rectangle> Places)> options = entries.Where(entry => entry.Weight > 0)
                .Select(entry => (Entry: entry, Places: GetPlaces(room, entry, random))).Where(option => option.Places.Count > 0).ToList();

            if (options.Count == 0)
            {
                return;
            }

            Rectangle rug = random.Pick(random.PickWeighted(options, option => option.Entry.Weight).Places);
            room.Objects[ObjectLayer.Rugs].Add(new PlannedObject { Item = "rug", Squares = [.. SquareGeometry.GetSquares([rug])] });
        }
    }

    private List<Rectangle> GetPlaces(FurnishedRoom room, RugEntry entry, SeededRandom random)
    {
        // Only a rug under furniture goes up to the wall, because the furniture can stand there.
        List<Point> free = room.GetRugSquares();
        List<Point> inside = free.Except(room.Space.WallSquares).ToList();
        IEnumerable<PlannedObject> items = room.Objects[ObjectLayer.Furniture].Where(placed => placed.Item == entry.Item);

        return entry.At switch
        {
            RugSpot.Under => items.SelectMany(item => GetUnder(item, free)).ToList(),
            RugSpot.InFrontOf => items.SelectMany(item => GetInFrontOf(room, item, entry.Size, inside, random)).ToList(),
            RugSpot.Middle => GetMiddle(entry.Gap, inside),
            RugSpot.Entrance => GetEntrances(room.Space, inside),
            _ => []
        };
    }

    /// <summary>
    /// The item and one square on each side of it, or without some of these sides where a rug cannot be. All of the item is on
    /// the rug, because pictures of furniture can be partly transparent.
    /// </summary>
    /// <returns>Empty if there is no place, like for every method below.</returns>
    private static List<Rectangle> GetUnder(PlannedObject item, List<Point> free)
    {
        Rectangle bounds = SquareGeometry.GetBounds([.. item.Squares]);
        int[] sides = [1, 0];

        return (from left in sides
                from top in sides
                from right in sides
                from bottom in sides
                let rug = Rectangle.FromLTRB(bounds.Left - left, bounds.Top - top, bounds.Right + right, bounds.Bottom + bottom)
                where SquareGeometry.GetSquares([rug]).IsSubsetOf(free)
                orderby rug.Width * rug.Height descending
                select rug).Take(1).ToList();
    }

    /// <summary>The best place in front of the item for a rug of a rolled size, or of the largest smaller size that fits.</summary>
    private List<Rectangle> GetInFrontOf(
        FurnishedRoom room, PlannedObject item, IntRange sizes, List<Point> free, SeededRandom random)
    {
        Rectangle bounds = SquareGeometry.GetBounds([.. item.Squares]);
        int gap = objects[item.Item].RugGap;
        List<Size> fronts = room.GetFrontSteps(item.Squares).ToList();
        int smallest = sizes.Min ?? 1;

        for (int size = random.NextInt(smallest, sizes.Max ?? smallest); size >= smallest; size--)
        {
            List<Rectangle> best = (from width in Enumerable.Range(2, size)
                                    where size % width == 0 && size / width >= 2
                                    from start in free
                                    let rug = new Rectangle(start, new Size(width, size / width))
                                    where SquareGeometry.GetSquares([rug]).IsSubsetOf(free)
                                    from step in fronts
                                    where IsInFront(rug, step)
                                    orderby Math.Abs(rug.Width - rug.Height), GetOffset(rug, step), random.NextUInt64()
                                    select rug).Take(1).ToList();

            if (best.Count > 0)
            {
                return best;
            }
        }

        return [];

        // Moved back over the gap, the rug is right beside the item, and one step further it is on it.
        bool IsInFront(Rectangle rug, Size step)
        {
            rug.Offset(-step.Width * gap, -step.Height * gap);
            bool isBeside = !rug.IntersectsWith(bounds);
            rug.Offset(-step.Width, -step.Height);
            return isBeside && rug.IntersectsWith(bounds);
        }

        // Twice the distance between both middles, along the front.
        int GetOffset(Rectangle rug, Size step) => step.Width == 0
            ? Math.Abs(rug.Left + rug.Right - bounds.Left - bounds.Right)
            : Math.Abs(rug.Top + rug.Bottom - bounds.Top - bounds.Bottom);
    }

    private static List<Rectangle> GetMiddle(int gap, List<Point> free)
    {
        Rectangle rug = Rectangle.Inflate(SquareGeometry.GetLargestRectangle(free), -gap, -gap);
        return rug is { Width: > 0, Height: > 0 } ? [rug] : [];
    }

    /// <summary>The squares just inside the doors that lead outside. A secret exit would not be secret with a rug.</summary>
    private List<Rectangle> GetEntrances(PlannedSpace space, List<Point> free) =>
    [
        .. from door in space.Connections
           where door.LeadsTo == ConnectionTarget.Outside && !objects[door.Door].LooksLikeWall
           from square in door.Squares
           from step in SquareGeometry.Directions
           where !space.Squares.Contains(square - step) && free.Contains(square + step)
           select new Rectangle(square + step, new Size(1, 1))
    ];
}
