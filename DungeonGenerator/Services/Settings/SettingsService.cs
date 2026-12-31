namespace DungeonGenerator;

/// <summary>Prepares the settings for generation.</summary>
internal static class SettingsService
{
    /// <summary>
    /// Decides the scope, loads the type and checks the settings against it.
    /// Changes the object it gets, which is a copy of the caller's: values that are not set become null, or their fixed
    /// default if they have one, and Scope and Type are filled in. So are the ends next to hidden floors.
    /// Nothing else is rolled here: each planning step rolls its own values.
    /// </summary>
    /// <returns>The rules of the type.</returns>
    public static TypeRules Resolve(long seed, GenerationSettings settings, string rulesPath)
    {
        ClearUnsetValues(settings);

        if (settings.Scope == GenerationScope.None)
        {
            settings.Scope = settings.RoomPurpose is null ? GenerationScope.Map : GenerationScope.Room;
        }

        (settings.Type, TypeRules rules) = RuleLoader.Load(seed, settings.Type, rulesPath);

        if (!rules.Scopes.Contains(settings.Scope))
        {
            throw new ArgumentException($"The type {settings.Type} does not support the scope {settings.Scope}.");
        }

        // The Room scope gets its own checks when it is built.
        if (settings.Scope == GenerationScope.Map)
        {
            FillInEnds(settings);
            CheckMapSettings(settings, rules);
        }

        return rules;
    }

    // A negative floor is a real value, so the settings for floors are only "not set" when null.
    private static void ClearUnsetValues(GenerationSettings settings)
    {
        // The spec does not say whether "None" may be written in another case. It may, as with type names.
        if (string.IsNullOrEmpty(settings.RoomPurpose)
            || settings.RoomPurpose.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            settings.RoomPurpose = null;
        }

        settings.HorizontalSize = NullIfNegative(settings.HorizontalSize);
        settings.VerticalSize = NullIfNegative(settings.VerticalSize);
        settings.NumberOfRooms = NullIfNegative(settings.NumberOfRooms);
        settings.NumberOfSecretRooms = NullIfNegative(settings.NumberOfSecretRooms);
        settings.NumberOfSecretPaddings = NullIfNegative(settings.NumberOfSecretPaddings);
        settings.NumberOfFloorSecrets = NullIfNegative(settings.NumberOfFloorSecrets);
        settings.NumberOfWallSecrets = NullIfNegative(settings.NumberOfWallSecrets);
        settings.MapHorizontalSize = NullIfNegative(settings.MapHorizontalSize);
        settings.MapVerticalSize = NullIfNegative(settings.MapVerticalSize);
        settings.MaxCorridorWidth = NullIfNegative(settings.MaxCorridorWidth);
        settings.PixelSize = NullIfNegative(settings.PixelSize) ?? GenerationSettings.DefaultPixelSize;
    }

    /// <summary>A hidden floor is next to the others, so it also says where they end if the caller did not.</summary>
    private static void FillInEnds(GenerationSettings settings)
    {
        if (settings.HiddenFloors is { } hidden)
        {
            settings.HiddenFloors = hidden.Distinct().Order().ToList();
            settings.BottomFloor ??= hidden.Where(floor => floor < 0).Max(floor => (int?)floor) + 1;
            settings.TopFloor ??= hidden.Where(floor => floor > 0).Min(floor => (int?)floor) - 1;
        }
    }

    private static void CheckMapSettings(GenerationSettings settings, TypeRules rules)
    {
        // Whether the map is large enough for its rooms is checked once the rooms are known.
        RequireAtLeast(1, settings.MapHorizontalSize, nameof(settings.MapHorizontalSize));
        RequireAtLeast(1, settings.MapVerticalSize, nameof(settings.MapVerticalSize));
        RequireAtLeast(1, settings.MaxCorridorWidth, nameof(settings.MaxCorridorWidth));
        RequireAtLeast(1, settings.PixelSize, nameof(settings.PixelSize));
        RequireAtLeast(0, settings.TopFloor, nameof(settings.TopFloor));

        if (settings.BottomFloor > 0)
        {
            throw new ArgumentException($"BottomFloor is {settings.BottomFloor}, but it must be 0 or lower.");
        }

        if (settings.LargestFloorLevel < settings.BottomFloor || settings.LargestFloorLevel > settings.TopFloor)
        {
            throw new ArgumentException(
                $"LargestFloorLevel is {settings.LargestFloorLevel}, which is outside BottomFloor and TopFloor.");
        }

        foreach (int floor in settings.HiddenFloors ?? [])
        {
            if (floor != settings.BottomFloor - 1 && floor != settings.TopFloor + 1)
            {
                throw new ArgumentException(
                    $"HiddenFloors has floor {floor}, which is not directly below BottomFloor or above TopFloor.");
            }
        }

        if (settings is { SecretExit: true, HiddenFloors: { } hidden } && !hidden.Exists(floor => floor < 0))
        {
            throw new ArgumentException("SecretExit needs a hidden floor below the others, but HiddenFloors has none.");
        }

        RequireAtLeast(settings.FewestSecretRooms, settings.NumberOfSecretRooms, nameof(settings.NumberOfSecretRooms));

        int requiredRooms = rules.GetRequiredRooms();
        RequireAtLeast(1, settings.NumberOfRooms, nameof(settings.NumberOfRooms));

        if (settings.NumberOfRooms < requiredRooms)
        {
            throw new ArgumentException(
                $"NumberOfRooms is {settings.NumberOfRooms}, but {settings.Type} needs at least {requiredRooms}.");
        }
    }

    private static void RequireAtLeast(int lowest, int? value, string name)
    {
        if (value < lowest)
        {
            throw new ArgumentException($"{name} is {value}, but it must be {lowest} or higher.");
        }
    }

    private static int? NullIfNegative(int? value) => value < 0 ? null : value;
}
