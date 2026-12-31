using System.Drawing;

namespace DungeonGenerator;

/// <summary>One kind of stairs or ladder between two floors, and how often it is picked.</summary>
public sealed class FloorLinkEntry
{
    public const char LowerEntrance = 'U';
    public const char UpperEntrance = 'E';
    public const char OpenSquare = '.';

    private static readonly List<string> ShortestStairs = [".UE."];

    public FloorLink Item { get; set; }

    /// <summary>How often this kind is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>
    /// What stairs look like from above, one character for each square: U is the entrance on the lower floor, E the entrance
    /// on the upper floor, m the middle, and a dot stays open. The first line is at the wall, and its start is at the corner of
    /// the house. Only stairs that start with a dot can also stand further from the corner. Empty means ".UE.".
    /// </summary>
    public List<string> Drawing { get; set; } = [];

    /// <summary>
    /// 2 makes stairs with a single line one row wider where there is space for it. Not used by other stairs or a ladder.
    /// </summary>
    public int Width { get; set; } = 1;

    private List<string> Lines => Drawing.Count > 0 ? Drawing : ShortestStairs;

    /// <summary>How many squares of the wall the stairs need, with the open ones.</summary>
    internal int Length => Lines.Max(line => line.Length);

    /// <summary>How many squares the stairs need away from the wall, with a way past them.</summary>
    internal int Depth => Math.Max(Lines.Count, (IsWide ? 2 : 1) + 1);

    /// <summary>Whether the stairs should be 2 wide.</summary>
    internal bool IsWide => Width > 1 && Lines.Count == 1;

    /// <summary>Whether the stairs can stand further from the corner.</summary>
    internal bool CanMove => Lines[0][0] == OpenSquare;

    /// <summary>Whether these are the only stairs that floors with corridors can have.</summary>
    internal bool IsShortest => CanMove && !IsWide && Lines.Count == 1 && Lines[0].Count(square => square != OpenSquare) == 2;

    /// <summary>Every square of the drawing. X goes along the wall, and Y away from it.</summary>
    /// <param name="isWide">Whether the only line is there twice.</param>
    internal IEnumerable<(char Kind, Point Square)> GetSquares(bool isWide)
    {
        List<string> lines = isWide ? [Lines[0], Lines[0]] : Lines;
        return from y in Enumerable.Range(0, lines.Count)
               from x in Enumerable.Range(0, lines[y].Length)
               where lines[y][x] != ' '
               select (lines[y][x], new Point(x, y));
    }
}
