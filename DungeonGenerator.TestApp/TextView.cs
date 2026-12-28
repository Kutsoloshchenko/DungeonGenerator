using System.Drawing;
using System.Text;

namespace DungeonGenerator.TestApp;

/// <summary>Draws a floor of a map plan as text, so a layout can be checked before there are images.</summary>
internal static class TextView
{
    // Without D, O, S, U, N, u and n, which are doors, stairs and ladders.
    private const string Symbols = "ABCEFGHIJKLMPQRTVWXYZabcdefghijklmopqrstvwxyz";

    /// <summary>
    /// One character per square: # is a wall or solid wall, a letter is the floor of a room, = is a hallway or corridor, a dot is empty.
    /// D is a door, O an open doorway, S a secret door, U goes up and N goes down. A small u or n is a secret ladder.
    /// % is the floor of a secret padding. + is a window.
    /// </summary>
    public static string Draw(MapPlan plan, int floor)
    {
        List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
        char[][] squares = Enumerable.Range(0, plan.Height)
            .Select(_ => Enumerable.Repeat('.', plan.Width).ToArray())
            .ToArray();
        StringBuilder text = new();
        text.AppendLine($"Floor {floor}, {plan.Width} x {plan.Height}");

        foreach (PlannedCorridor hallway in plan.Hallways.Where(hallway => hallway.Floor == floor))
        {
            text.AppendLine($"= Hallway, {hallway.Width} wide");
        }

        foreach (PlannedCorridor corridor in plan.Corridors.Where(corridor => corridor.Floor == floor))
        {
            text.AppendLine($"= Corridor, {corridor.Width} wide");
        }

        // Together, because there is no wall where two corridors meet.
        HashSet<Point> passages =
        [
            .. plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor)
                .SelectMany(passage => passage.Squares)
        ];

        foreach (Point square in passages.SelectMany(GetSquaresAround))
        {
            squares[square.Y][square.X] = passages.Contains(square) ? '=' : '#';
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            PlannedRoom room = rooms[i];
            char symbol = Symbols[i % Symbols.Length];
            string secret = room.IsSecret ? " (secret)" : "";
            text.AppendLine($"{symbol} {room.Purpose}{secret}, {room.Bounds.Width} x {room.Bounds.Height}, {room.Shape}");

            foreach (Point square in room.Squares)
            {
                squares[square.Y][square.X] = IsWall(room, square) ? '#' : symbol;
            }
        }

        foreach (PlannedPadding padding in plan.Paddings.Where(padding => padding.Floor == floor))
        {
            text.AppendLine($"% Secret padding, {padding.Bounds.Width} x {padding.Bounds.Height}");
            Rectangle inside = Rectangle.Inflate(padding.Bounds, -1, -1);

            foreach (Point square in SquareGeometry.GetSquares([padding.Bounds]))
            {
                squares[square.Y][square.X] = inside.Contains(square) ? '%' : '#';
            }
        }

        foreach (Point square in plan.SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares))
        {
            squares[square.Y][square.X] = '#';
        }

        foreach (PlannedConnection connection in rooms.SelectMany(room => room.Connections)
            .Concat(plan.Hallways.Where(hallway => hallway.Floor == floor).SelectMany(hallway => hallway.Connections)))
        {
            connection.Squares.ForEach(square =>
                squares[square.Y][square.X] = connection.Door switch
                {
                    "open_doorway" => 'O',
                    "secret_door" => 'S',
                    _ => 'D'
                });
        }

        foreach (Point square in rooms.SelectMany(room => room.Windows)
            .Concat(plan.Hallways.Where(hallway => hallway.Floor == floor).SelectMany(hallway => hallway.Windows))
            .SelectMany(window => window.Squares))
        {
            squares[square.Y][square.X] = '+';
        }

        foreach (PlannedStairs stairs in plan.Stairs.Where(stairs => stairs.Floor == floor))
        {
            text.AppendLine($"{stairs.Item} to floor {stairs.LeadsToFloor}");
            char symbol = stairs.LeadsToFloor > floor ? 'U' : 'N';
            symbol = stairs.Item.StartsWith("secret") ? char.ToLowerInvariant(symbol) : symbol;
            stairs.Squares.ForEach(square => squares[square.Y][square.X] = symbol);
        }

        foreach (char[] row in squares)
        {
            text.AppendLine(new string(row));
        }

        return text.ToString();
    }

    /// <summary>A square is a wall if any of the eight squares around it is not part of the room.</summary>
    private static bool IsWall(PlannedRoom room, Point square) =>
        GetSquaresAround(square).Any(other => !room.Squares.Contains(other));

    /// <summary>The square itself and the eight around it.</summary>
    private static IEnumerable<Point> GetSquaresAround(Point square) =>
        from y in Enumerable.Range(square.Y - 1, 3)
        from x in Enumerable.Range(square.X - 1, 3)
        select new Point(x, y);
}
