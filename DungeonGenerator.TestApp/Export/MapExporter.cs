using System.Drawing;

namespace DungeonGenerator;

/// <summary>Draws the floors and rooms of a finished map, and makes the image files.</summary>
/// <param name="objects">The items of Objects.json, for their colors.</param>
internal sealed class MapExporter(Dictionary<string, ObjectRules> objects)
{
    /// <summary>Pixels on each side of a square in a preview.</summary>
    private const int PreviewScale = 32;

    /// <returns>The contents of every file, by name.</returns>
    public Dictionary<string, byte[]> Export(MapPlan plan)
    {
        Dictionary<string, byte[]> files = [];
        Rectangle map = new(0, 0, plan.Width, plan.Height);

        for (int floor = plan.BottomFloor; floor <= plan.TopFloor; floor++)
        {
            Dictionary<ObjectLayer, Dictionary<Point, string>> items = PlanItems.Get(plan, floor);
            LayeredImage full = Draw(items, map);
            LayeredImage architecture = Draw(
                new() { [ObjectLayer.Architecture] = items[ObjectLayer.Architecture] }, map);

            files[$"floor_{floor}_full.ora"] = OraWriter.Write(full);
            files[$"floor_{floor}_architecture.ora"] = OraWriter.Write(architecture);
            files[$"floor_{floor}_preview.png"] =
                PngWriter.Write(full.Merged.Resize(map.Width * PreviewScale, map.Height * PreviewScale));

            foreach (PlannedRoom room in plan.Rooms.Where(room => room.Floor == floor))
            {
                files[$"floor_{floor}_{room.Name}.ora"] = OraWriter.Write(Draw(Cut(items, room.Squares), room.Bounds));
            }
        }

        return files;
    }

    /// <summary>Draws every layer, from the bottom to the top. A layer without items stays empty.</summary>
    /// <param name="area">The part of the map that the image shows. All items are inside it.</param>
    private LayeredImage Draw(Dictionary<ObjectLayer, Dictionary<Point, string>> items, Rectangle area)
    {
        LayeredImage image = new([], new PixelImage(area.Width, area.Height));

        foreach (ObjectLayer layer in Enum.GetValues<ObjectLayer>().Where(layer => layer != ObjectLayer.None))
        {
            PixelImage pixels = new(area.Width, area.Height);

            foreach ((Point square, string item) in items.GetValueOrDefault(layer, []))
            {
                // Without the # in front.
                byte[] color = Convert.FromHexString(objects[item].Color[1..]);
                pixels.SetPixel(square.X - area.X, square.Y - area.Y, color);
                image.Merged.SetPixel(square.X - area.X, square.Y - area.Y, color);
            }

            image.Layers.Add((layer.ToString().ToLowerInvariant(), pixels));
        }

        return image;
    }

    /// <summary>Only the items on these squares.</summary>
    private static Dictionary<ObjectLayer, Dictionary<Point, string>> Cut(
        Dictionary<ObjectLayer, Dictionary<Point, string>> items, HashSet<Point> squares) =>
        items.ToDictionary(
            layer => layer.Key,
            layer => layer.Value.Where(item => squares.Contains(item.Key)).ToDictionary());
}
