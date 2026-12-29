using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace DungeonGenerator.Tests;

/// <summary>Reads exported images back. An image is a color such as "#3C3C3C" for each x and y, or null if it is transparent.</summary>
internal static class ImageReader
{
    /// <returns>The name and pixels of each layer in the order of stack.xml, so the top one is first.</returns>
    public static List<(string Name, string?[,] Pixels)> ReadLayers(byte[] ora)
    {
        XElement image = XElement.Parse(Encoding.UTF8.GetString(ReadEntry(ora, "stack.xml")));

        return image.Element("stack")!.Elements("layer").Select(layer =>
        {
            string?[,] pixels = ReadPng(ReadEntry(ora, (string)layer.Attribute("src")!));
            Assert.Equal(((int)image.Attribute("w")!, (int)image.Attribute("h")!), (pixels.GetLength(0), pixels.GetLength(1)));
            return ((string)layer.Attribute("name")!, pixels);
        }).ToList();
    }

    public static byte[] ReadEntry(byte[] ora, string name)
    {
        using ZipArchive zip = new(new MemoryStream(ora));
        using Stream entry = zip.GetEntry(name)!.Open();
        using MemoryStream contents = new();
        entry.CopyTo(contents);
        return contents.ToArray();
    }

    /// <summary>Only reads what the exporter writes: 8-bit RGBA, without filters.</summary>
    public static string?[,] ReadPng(byte[] png)
    {
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        Dictionary<string, byte[]> chunks = [];

        for (int start = 8; start < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(start));
            chunks.Add(Encoding.ASCII.GetString(png, start + 4, 4), png[(start + 8)..(start + 8 + length)]);
            start += length + 12;
        }

        // The last chunk is always empty, so its checksum is known.
        Assert.Equal([0xAE, 0x42, 0x60, 0x82], png[^4..]);
        Assert.Equal(["IHDR", "IDAT", "IEND"], chunks.Keys);

        byte[] header = chunks["IHDR"];
        Assert.Equal([8, 6, 0, 0, 0], header[8..]);
        string?[,] pixels = new string?[BinaryPrimitives.ReadInt32BigEndian(header), BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4))];

        using ZLibStream data = new(new MemoryStream(chunks["IDAT"]), CompressionMode.Decompress);
        byte[] pixel = new byte[4];

        for (int y = 0; y < pixels.GetLength(1); y++)
        {
            Assert.Equal(0, data.ReadByte());

            for (int x = 0; x < pixels.GetLength(0); x++)
            {
                data.ReadExactly(pixel);
                pixels[x, y] = pixel is [0, 0, 0, 0] ? null : $"#{Convert.ToHexString(pixel, 0, 3)}";
                Assert.True(pixel[3] is 0 or 255 && (pixel[3] == 255 || pixels[x, y] is null));
            }
        }

        Assert.Equal(-1, data.ReadByte());
        return pixels;
    }
}
