using System.Drawing;

namespace DungeonGenerator;

/// <summary>One item of Rules/Objects.json: how it looks in an image, and where it can stand.</summary>
public sealed class ObjectRules
{
    public ObjectLayer Layer { get; set; }

    /// <summary>The color of its squares, such as "#2ECC40".</summary>
    public string Color { get; set; } = "";

    /// <summary>
    /// Width and length of an object that always has the same size. It can be turned. Null means a rectangle with as many
    /// squares as the type file says.
    /// </summary>
    public Size? FixedSize { get; set; }

    public bool BlocksMovement { get; set; }

    /// <summary>Whether the squares in front of it, away from its wall, have to stay open.</summary>
    public bool HasOpenFront { get; set; }

    /// <summary>
    /// Whether it hangs above a wall square, never in a corner or at a window. Furniture can stand below it.
    /// </summary>
    public bool HangsOnWall { get; set; }

    /// <summary>Whether it can be above anything in the room, apart from stairs and ladders.</summary>
    public bool HangsFromCeiling { get; set; }

    /// <summary>The IDs of the objects it can stand on. Empty means the floor.</summary>
    public List<string> StandsOn { get; set; } = [];

    /// <summary>Whether this is furniture that counts as a light.</summary>
    public bool GivesLight { get; set; }

    /// <summary>
    /// Whether this is a door that counts as a wall. Things that do not block movement can be on its squares.
    /// </summary>
    public bool LooksLikeWall { get; set; }

    /// <summary>For doors. Whether nothing that blocks movement can be on the wall squares next to it, so it has space to open.</summary>
    public bool KeepsSidesOpen { get; set; }

    /// <summary>How many squares every rug stays away from it, also diagonally. 0 means that a rug can be beside and under it.</summary>
    public int RugGap { get; set; }

    /// <summary>
    /// Points for each place it could have, by what is near: "wall", "touches_wall", "back_to_wall", "wall_middle", "middle", "corner",
    /// "window", "clutter" for any clutter on the floor, or the ID of another object. A negative number is a dislike.
    /// </summary>
    public Dictionary<string, int> Likes { get; set; } = [];
}
