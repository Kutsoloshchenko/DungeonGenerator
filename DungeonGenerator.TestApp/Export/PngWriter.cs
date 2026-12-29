using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace DungeonGenerator;

/// <summary>Writes an image as a PNG file with 8 bits each for red, green, blue and alpha.</summary>
internal static class PngWriter
{
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', (byte)'\r', (byte)'\n', 0x1A, (byte)'\n'];

    public static byte[] Write(PixelImage image)
    {
        // The bytes left at 0 are the only compression and filter methods there are, and no interlacing.
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), image.Height);
        header[8] = 8; // Bits per color.
        header[9] = 6; // Red, green, blue and alpha.

        using MemoryStream file = new();
        file.Write(Signature);
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", Compress(image));
        WriteChunk(file, "IEND", []);
        return file.ToArray();
    }

    private static byte[] Compress(PixelImage image)
    {
        using MemoryStream compressed = new();

        using (ZLibStream zlib = new(compressed, CompressionLevel.Optimal))
        {
            int rowLength = image.Width * PixelImage.BytesPerPixel;

            for (int y = 0; y < image.Height; y++)
            {
                // Each row starts with its filter. 0 means none.
                zlib.WriteByte(0);
                zlib.Write(image.Bytes, y * rowLength, rowLength);
            }
        }

        return compressed.ToArray();
    }

    /// <summary>A chunk is the length of its data, its type, the data and a checksum of the type and data.</summary>
    private static void WriteChunk(MemoryStream file, string type, byte[] data)
    {
        byte[] content = [.. Encoding.ASCII.GetBytes(type), .. data];
        byte[] number = new byte[4];

        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(content);
        BinaryPrimitives.WriteUInt32BigEndian(number, GetChecksum(content));
        file.Write(number);
    }

    /// <summary>The CRC-32 that PNG uses. .NET only has it in a separate package.</summary>
    private static uint GetChecksum(byte[] content)
    {
        uint checksum = uint.MaxValue;

        foreach (byte value in content)
        {
            checksum ^= value;

            for (int bit = 0; bit < 8; bit++)
            {
                checksum = (checksum & 1) == 0 ? checksum >> 1 : (checksum >> 1) ^ 0xEDB88320;
            }
        }

        return ~checksum;
    }
}
