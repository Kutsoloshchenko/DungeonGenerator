using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace DungeonGenerator;

/// <summary>Writes an image with layers as an OpenRaster file, which is a zip file with a PNG for each layer.</summary>
internal static class OraWriter
{
    /// <summary>The version of the OpenRaster specification that the files follow.</summary>
    private const string Version = "0.0.6";

    /// <summary>The longest side of a thumbnail that the specification allows.</summary>
    private const int MaxThumbnailSize = 256;

    // Always the same, so the same image gives the same bytes. A zip file cannot have an earlier date.
    private static readonly DateTimeOffset Date = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static byte[] Write(LayeredImage image)
    {
        using MemoryStream file = new();

        using (ZipArchive zip = new(file, ZipArchiveMode.Create))
        {
            // Has to be the first one, and not compressed.
            AddEntry(zip, "mimetype", Encoding.ASCII.GetBytes("image/openraster"), CompressionLevel.NoCompression);
            AddEntry(zip, "stack.xml", Encoding.UTF8.GetBytes(GetStack(image)));

            foreach ((string name, PixelImage pixels) in image.Layers)
            {
                AddEntry(zip, GetPath(name), PngWriter.Write(pixels));
            }

            AddEntry(zip, "mergedimage.png", PngWriter.Write(image.Merged));
            AddEntry(zip, "Thumbnails/thumbnail.png", PngWriter.Write(GetThumbnail(image.Merged)));
        }

        // The end of a zip file is written when it is closed.
        return file.ToArray();
    }

    /// <summary>The list of layers. There, the top layer comes first.</summary>
    private static string GetStack(LayeredImage image)
    {
        XElement stack = new("image",
            new XAttribute("version", Version),
            new XAttribute("w", image.Merged.Width),
            new XAttribute("h", image.Merged.Height),
            new XElement("stack", image.Layers.AsEnumerable().Reverse().Select(layer => new XElement("layer",
                new XAttribute("name", layer.Name),
                new XAttribute("src", GetPath(layer.Name)),
                new XAttribute("x", 0),
                new XAttribute("y", 0)))));

        return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>{stack.ToString(SaveOptions.DisableFormatting)}";
    }

    private static string GetPath(string layer) => $"data/{layer}.png";

    /// <summary>The image itself, or a smaller one if it is too large. The specification does not allow enlarging it.</summary>
    private static PixelImage GetThumbnail(PixelImage image)
    {
        int longest = Math.Max(image.Width, image.Height);

        return longest <= MaxThumbnailSize
            ? image
            : image.Resize(
                Math.Max(1, image.Width * MaxThumbnailSize / longest),
                Math.Max(1, image.Height * MaxThumbnailSize / longest));
    }

    private static void AddEntry(ZipArchive zip, string name, byte[] contents, CompressionLevel level = CompressionLevel.Optimal)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, level);
        entry.LastWriteTime = Date;

        using Stream stream = entry.Open();
        stream.Write(contents);
    }
}
