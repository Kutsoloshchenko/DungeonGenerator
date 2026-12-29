namespace DungeonGenerator;

/// <summary>An image with layers of the same size.</summary>
/// <param name="Layers">The name and pixels of each layer, from the bottom to the top.</param>
/// <param name="Merged">All layers on top of each other.</param>
internal sealed record LayeredImage(List<(string Name, PixelImage Pixels)> Layers, PixelImage Merged);
