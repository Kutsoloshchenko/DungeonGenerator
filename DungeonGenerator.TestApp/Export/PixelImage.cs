namespace DungeonGenerator;

/// <summary>An image in memory. Every pixel is transparent until it gets a color.</summary>
internal sealed class PixelImage(int width, int height)
{
    public const int BytesPerPixel = 4;

    public int Width { get; } = width;

    public int Height { get; } = height;

    /// <summary>Red, green, blue and alpha of each pixel, row by row.</summary>
    public byte[] Bytes { get; } = new byte[width * height * BytesPerPixel];

    /// <param name="color">Red, green and blue.</param>
    public void SetPixel(int x, int y, byte[] color)
    {
        Span<byte> pixel = GetPixel(x, y);
        color.CopyTo(pixel);
        pixel[3] = 255;
    }

    /// <summary>The same image in another size. Colors are never mixed.</summary>
    public PixelImage Resize(int newWidth, int newHeight)
    {
        PixelImage resized = new(newWidth, newHeight);

        for (int y = 0; y < newHeight; y++)
        {
            for (int x = 0; x < newWidth; x++)
            {
                GetPixel(x * Width / newWidth, y * Height / newHeight).CopyTo(resized.GetPixel(x, y));
            }
        }

        return resized;
    }

    private Span<byte> GetPixel(int x, int y) => Bytes.AsSpan((y * Width + x) * BytesPerPixel, BytesPerPixel);
}
