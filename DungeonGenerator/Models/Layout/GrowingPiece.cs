using System.Drawing;

namespace DungeonGenerator;

/// <summary>A piece that can grow by a row or a column.</summary>
/// <param name="canBe">Whether it can have a size.</param>
internal abstract class GrowingPiece(Size size, Predicate<Size> canBe) : FloorPiece
{
    private Size _size = size;

    public override Size Size => _size;

    public override IEnumerable<GrowingPiece> Growing => [this];

    /// <summary>Goes back to an earlier size.</summary>
    public void Restore(Size size) => _size = size;

    /// <summary>Makes it one square wider or higher.</summary>
    /// <param name="fits">Whether the floor still fits in its space.</param>
    public bool TryGrow(SeededRandom random, Func<bool> fits)
    {
        Size before = _size;
        Size[] steps = random.NextInt(0, 1) == 0 ? [new(1, 0), new(0, 1)] : [new(0, 1), new(1, 0)];

        foreach (Size step in steps.Where(step => canBe(before + step)))
        {
            _size = before + step;

            if (fits())
            {
                return true;
            }
        }

        _size = before;
        return false;
    }
}
