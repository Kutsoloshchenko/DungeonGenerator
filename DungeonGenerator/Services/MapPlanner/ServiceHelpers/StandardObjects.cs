namespace DungeonGenerator;

/// <summary>
/// What a type gets if its file leaves it out. The values are the ones of Village. This is the only place in the code
/// that names a room.
/// </summary>
internal static class StandardObjects
{
    /// <summary>
    /// Makes sure that every type can have secret rooms and paddings on floors where rooms share walls, because any
    /// building can turn out to be a villain's lair.
    /// </summary>
    public static void AddSecrets(TypeRules rules, FloorGenerators generators)
    {
        (bool isAbove, bool isBelow) = (generators.Get(0).SharesWalls, generators.Get(-1).SharesWalls);

        if (!isAbove && !isBelow)
        {
            return;
        }

        if (!rules.Rooms.Exists(rule => rule.IsSecret))
        {
            rules.Rooms.Add(MakeSecretRoom(new IntRange { Min = isBelow ? null : 0, Max = isAbove ? null : -1 }));
        }

        if (rules.NumberOfSecretRooms.Count == 0)
        {
            rules.NumberOfSecretRooms = MakeChances(70, 25, 5);
        }

        if (rules.NumberOfSecretPaddings.Count == 0)
        {
            rules.NumberOfSecretPaddings = MakeChances(50, 35, 15);
        }
    }

    private static RoomRules MakeSecretRoom(IntRange floors) => new()
    {
        Purpose = "SecretRoom",
        Count = new IntRange { Min = 0 },
        OnFloors = floors,
        IsSecret = true,
        ShortSide = new IntRange { Min = 4, Max = 5 },
        LongSide = new IntRange { Min = 4, Max = 5 },
        Shapes = [RoomShape.Rectangle],
        Doors = ["secret_door"],
        Required = [new RequiredObject { AnyOf = ["storage"] }],
        Optional =
        [
            new OptionalObject { Id = "standing_surface" },
            new OptionalObject { Id = "general_clutter", Weight = 2 },
            new OptionalObject { Id = "scientific_clutter" },
            new OptionalObject { Id = "weapon_clutter" },
            new OptionalObject { Id = "evil_clutter" }
        ],
        OptionalCount = new IntRange { Min = 0, Max = 2 },
        Lights = new LightRules { AnyOf = ["wall_light", "surface_light"], Min = 0, Max = 1 }
    };

    /// <summary>The weights for none, one and two.</summary>
    private static List<RoomCountGroup> MakeChances(params int[] weights) =>
        weights.Select((weight, count) => new RoomCountGroup { Weight = weight, Min = count, Max = count }).ToList();
}
