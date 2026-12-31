using System.Drawing;
using System.Text;

namespace DungeonGenerator.TestApp;

/// <summary>Draws a floor of a map plan as text, so a layout can be checked without opening an image.</summary>
internal static class TextView
{
    // Without D, O, S, X, U, N, u and n, which are doors, stairs and ladders. The rest of the stairs is a colon.
    private const string Symbols = "ABCEFGHIJKLMPQRTVWYZabcdefghijklmopqrstvwxyz";

    /// <summary>
    /// One character per square: # is a square at a wall or solid wall, a letter is the rest of a room, = is a hallway or corridor, a dot is empty.
    /// D is a door, O an open doorway, S a secret door, X a secret exit, U goes up and N goes down. A small u or n is a secret ladder. Stairs have
    /// U or N on their first step, and a colon on the others.
    /// % is the floor of a secret padding. + is a window.
    /// Below it is the same floor with its furniture. There, a letter is an object, a digit is a light, any other sign
    /// in the list is clutter, and empty floor away from the walls is blank. Furniture and clutter hide the wall or window
    /// they stand at. A light, clutter or a wall decoration also hides what is below it. An x or y is a secret niche, on top of
    /// everything else. An underscore is a rug, where nothing stands on it.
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

        foreach (PlannedCorridor passage in plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor))
        {
            foreach (Point square in passage.Squares)
            {
                squares[square.Y][square.X] = passage.WallSquares.Contains(square) ? '#' : '=';
            }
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
            .Concat(plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor)
                .SelectMany(passage => passage.Connections)))
        {
            connection.Squares.ForEach(square =>
                squares[square.Y][square.X] = connection.Door switch
                {
                    "open_doorway" => 'O',
                    "secret_door" => 'S',
                    "secret_exit" => 'X',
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
            stairs.Squares.ForEach(square =>
                squares[square.Y][square.X] = stairs.Entrance.Count == 0 || stairs.Entrance.Contains(square) ? symbol : ':');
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
            .Concat(plan.Hallways.Where(hallway => hallway.Floor == floor)
                .SelectMany(hallway => hallway.Squares.Except(hallway.WallSquares)))
            .Except(plan.GetStairsSquares(floor)))
        {
            squares[square.Y][square.X] = ' ';
        }

        text.AppendLine();
        AddObjects(text, plan, floor, squares, "_", ObjectLayer.Rugs);
        AddObjects(text, plan, floor, squares, Symbols, ObjectLayer.Furniture, ObjectLayer.WallItems);
        AddObjects(text, plan, floor, squares, "!$&*?@~^", ObjectLayer.Clutter);
        AddObjects(text, plan, floor, squares, "123456789", ObjectLayer.Lighting);
        AddObjects(text, plan, floor, squares, "xy", ObjectLayer.Secrets);
        AddRows(text, squares);
    }

    /// <summary>Lists the kinds of objects in some layers of a floor, and draws them.</summary>
    /// <param name="symbols">One for each kind, the same on every floor.</param>
    private static void AddObjects(
        StringBuilder text, MapPlan plan, int floor, char[][] squares, string symbols, params ObjectLayer[] layers)
    {
        List<(int Floor, PlannedObject Object)> placed = plan.Rooms.Select(room => (room.Floor, room.Objects))
            .Concat(plan.Hallways.Select(hallway => (hallway.Floor, hallway.Objects)))
            .SelectMany(room => layers.SelectMany(layer => room.Objects.GetValueOrDefault(layer, [])), (room, item) => (room.Floor, item))
            .ToList();
        List<string> items = placed.Select(item => item.Object.Item).Distinct().Order().ToList();

        foreach (IGrouping<string, PlannedObject> kind in placed.Where(item => item.Floor == floor).Select(item => item.Object)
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
}
