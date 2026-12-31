using System.Drawing;
using System.Text;
using Newtonsoft.Json;

namespace DungeonGenerator;

/// <summary>Draws the floors and rooms of a finished map, and makes the image files. Also saves the map itself as JSON.</summary>
/// <param name="objects">The items of Objects.json, for their colors.</param>
internal sealed class MapExporter(Dictionary<string, ObjectRules> objects)
{
    /// <summary>Pixels on each side of a square in a preview.</summary>
    private const int PreviewScale = 32;

    /// <returns>The contents of every file, by name.</returns>
    public Dictionary<string, byte[]> Export(GeneratedMap map)
    {
        Dictionary<string, byte[]> files = new()
        {
            // The same object that a caller of the library gets, so its model can be seen without running any code.
            ["dictionary.json"] = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(map, Formatting.Indented))
        };
        Rectangle area = new(0, 0, map.Width, map.Height);

        foreach ((int number, GeneratedFloor floor) in map.Floors)
        {
            LayeredImage full = Draw(floor, area, (_, _) => true);
            LayeredImage architecture = Draw(
                floor, area, (layer, _) => layer is ObjectLayer.Architecture or ObjectLayer.Stairs or ObjectLayer.WallItems);

            files[$"floor_{number}_full.ora"] = OraWriter.Write(full);
            files[$"floor_{number}_architecture.ora"] = OraWriter.Write(architecture);
            files[$"floor_{number}_preview.png"] =
                PngWriter.Write(full.Merged.Resize(map.Width * PreviewScale, map.Height * PreviewScale));

            foreach (GeneratedRoom room in floor.Rooms)
            {
                LayeredImage image = Draw(floor, GetBounds(room), (_, square) => room.Squares.Contains(square));
                files[$"floor_{number}_{room.Name}.ora"] = OraWriter.Write(image);
            }
        }

        return files;
    }

    /// <summary>Draws every layer, from the bottom to the top. A layer without items stays empty.</summary>
    /// <param name="area">The part of the map that the image shows. All items that are drawn are inside it.</param>
    /// <param name="isDrawn">Whether the item on this square of this layer is drawn.</param>
    private LayeredImage Draw(GeneratedFloor floor, Rectangle area, Func<ObjectLayer, Point, bool> isDrawn)
    {
        LayeredImage image = new([], new PixelImage(area.Width, area.Height));

        foreach (ObjectLayer layer in floor.Layers.Keys.Order())
        {
            PixelImage pixels = new(area.Width, area.Height);

            foreach ((Point square, string item) in floor.Layers[layer].Where(item => isDrawn(layer, item.Key)))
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

    /// <summary>The smallest rectangle around a room.</summary>
    private static Rectangle GetBounds(GeneratedRoom room) => Rectangle.FromLTRB(
        room.Squares.Min(square => square.X), room.Squares.Min(square => square.Y),
        room.Squares.Max(square => square.X) + 1, room.Squares.Max(square => square.Y) + 1);
}
