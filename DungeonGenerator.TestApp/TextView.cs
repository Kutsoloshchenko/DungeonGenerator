using System.Drawing;
using System.Text;

namespace DungeonGenerator.TestApp;

/// <summary>Draws a floor of a map plan as text, so a layout can be checked without opening an image.</summary>
internal static class TextView
{
    // Without D, O, S, U, N, u and n, which are doors, stairs and ladders.
    private const string Symbols = "ABCEFGHIJKLMPQRTVWXYZabcdefghijklmopqrstvwxyz";

    /// <summary>
    /// One character per square: # is a wall or solid wall, a letter is the floor of a room, = is a hallway or corridor, a dot is empty.
    /// D is a door, O an open doorway, S a secret door, U goes up and N goes down. A small u or n is a secret ladder.
    /// % is the floor of a secret padding. + is a window.
    /// Below it is the same floor with its furniture. There, a letter is an object, a digit is a light, and empty
    /// floor is blank. A light hides what is below it.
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
            text.AppendLine($"= {hallway.Name}, {hallway.Width} wide");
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
            text.AppendLine($"{symbol} {room.Name}{secret}, {room.Bounds.Width} x {room.Bounds.Height}, {room.Shape}");

            foreach (Point square in room.WallSquares)
            {
                squares[square.Y][square.X] = '#';
            }

            foreach (Point square in room.FloorSquares)
            {
                squares[square.Y][square.X] = symbol;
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

        AddRows(text, squares);
        AddFurniture(text, plan, floor, squares);
        return text.ToString();
    }

    /// <param name="squares">The drawing of the rooms. Their letters are replaced.</param>
    private static void AddFurniture(StringBuilder text, MapPlan plan, int floor, char[][] squares)
    {
        foreach (Point square in plan.Rooms.Where(room => room.Floor == floor)
            .SelectMany(room => room.FloorSquares)
            .Concat(plan.Hallways.Where(hallway => hallway.Floor == floor).SelectMany(hallway => hallway.Squares))
            .Except(plan.GetStairsSquares(floor)))
        {
            squares[square.Y][square.X] = ' ';
        }

        text.AppendLine();
        AddObjects(text, squares, floor, Symbols,
            [.. plan.Rooms.Select(room => (room.Floor, room.Objects)), .. plan.Hallways.Select(hallway => (hallway.Floor, hallway.Objects))]);
        AddObjects(text, squares, floor, "123456789",
            [.. plan.Rooms.Select(room => (room.Floor, room.Lights)), .. plan.Hallways.Select(hallway => (hallway.Floor, hallway.Lights))]);
        AddRows(text, squares);
    }

    /// <summary>Lists the kinds of objects on a floor, and draws them.</summary>
    /// <param name="symbols">One for each kind, the same on every floor.</param>
    /// <param name="placed">The objects of each room and hallway on the map, with its floor.</param>
    private static void AddObjects(
        StringBuilder text, char[][] squares, int floor, string symbols, List<(int Floor, List<PlannedObject> Objects)> placed)
    {
        List<string> items = placed.SelectMany(room => room.Objects).Select(item => item.Item).Distinct().Order().ToList();

        foreach (IGrouping<string, PlannedObject> kind in placed.Where(room => room.Floor == floor).SelectMany(room => room.Objects)
            .GroupBy(item => item.Item).OrderBy(kind => kind.Key))
        {
            char symbol = symbols[items.IndexOf(kind.Key) % symbols.Length];
            text.AppendLine($"{symbol} {kind.Key}, {kind.Count()}");

            foreach (Point square in kind.SelectMany(item => item.Squares))
            {
                squares[square.Y][square.X] = symbol;
            }
        }
    }

    private static void AddRows(StringBuilder text, char[][] squares)
    {
        foreach (char[] row in squares)
        {
            text.AppendLine(new string(row));
        }
    }

    /// <summary>The square itself and the eight around it.</summary>
    private static IEnumerable<Point> GetSquaresAround(Point square) =>
        from y in Enumerable.Range(square.Y - 1, 3)
        from x in Enumerable.Range(square.X - 1, 3)
        select new Point(x, y);
}
