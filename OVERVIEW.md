# Dungeon Generator: overview for the game team

> **Work in progress.** The library plans whole maps, with rooms, doors, stairs, windows, furniture, lights and clutter, and returns them as simple objects. The test app saves them as images. Single rooms and more types are still missing. Names, numbers and settings in this document can still change. [What works today](#what-works-today) shows the current state.

A .NET 10 class library that turns a seed and a small JSON file into maps of houses, dungeons and single rooms. It has no Godot dependency, and its only package is Newtonsoft.Json.

The short version:

- **You send** a seed, and JSON settings that say what you want.
- **You add** your own place types as JSON files, without rebuilding the library.
- **You get back** the item on every square, layer by layer, which can also be saved as plain, color-coded pictures. It says what each square is for, and your game decides what it looks like.

**Changed since version 0.11:**

Your own `Objects.json` still works with your own type files, but without these changes. Our new `Village.json` needs `dining_surface` in `Objects.json`. Without it, no map can be made.

- **New ID `dining_surface` with the color `#9ACD32`,** for the table that people eat at. In `Village` it is the main table of the living room and the one in the dining room. Before, these were a `standing_surface`, which all other tables still are. To use it, copy its entry from our `Objects.json`, and add it wherever `standing_surface` is listed there, such as in the `StandsOn` of table lights and the `Likes` of chairs. Then use it in your type files.
- **New like `middle`:** 1 in the middle of the room, and less towards its walls. `dining_surface`, `centerpiece` and `ceiling_light` have it. A `ceiling_light` that likes `middle` hangs there, or the room gets another light. In a room with an even size there are two middle squares, so it can be half a square off. To keep the old behavior, leave `middle` out. A negative `middle` is ignored: to keep something away from the middle, let it like `wall`.
- **New field `StairRooms` for type files:** with `true`, stairs on `Adjacent` floors stand in a small closed room of their own, in a corner of the house. The next stairs are in the opposite corner if possible, so players have to cross the floor. In the result, such a room is a hallway. `NobleHouse` uses it, `Village` does not. Left out means `false`, and nothing changes.
- **New field `PrefersLadder` for rooms:** if all rooms of a floor have it, secret rooms not counted, that floor gets a ladder instead of stairs. Left out means `false`.
- **Rooms with `TopFloorOnly` now have an extra floor,** right above `TopFloor`. With `TopFloor` 2, an attic is on floor 3. Before, it was on floor 2, together with other rooms. So a map can have one more floor than you asked for, also if you set `TopFloor` yourself. Take the floors from the result, and not from your settings.
- **New field `BottomFloorOnly` for rooms:** the same at the bottom, right below `BottomFloor`. Left out means `false`.
- **Larger floors are closer to the largest floor,** because real houses get smaller further up. Floors only trade their rooms if all of them are allowed there.
- **Back doors are no longer in stair rooms,** and use a place where one of the `Doors` of the type fits if there is one. So a noble house rarely has a small back door now.
- **New field `UpperFloorSize` for type files:** how large an upper floor should be, in percent of the floor below it, such as `{ "Min": 60, "Max": 90 }`. Each floor has a roll of its own, and rooms go to the floors so that they come close to it. Before, they went to any floor at random, so upper floors were often tiny. Left out means 60 to 90, so the maps of your own type files change too. If only one end is set, the other one is the same. `NobleHouse` uses 60 to 100, and `Village` 40 to 80.
- **Upper floors stand on the floor below them,** and rarely stick out over its edge. Before, they only had to stay inside the largest floor.
- **A busy floor gets a hallway even if it has a hall.** This is for types with `PreferHallways`, on floors with at least `MinRoomsForHallway` rooms. Before, the hall took the place of the hallway.
- **More doors:** open rooms can get an extra door to a hallway too, so there is more often a second way around. Before, this was only between two rooms. Dead ends still have one door.
- **Other likes changed:** passable decorations and standing lights stay away from beds, standing lights also from single seats, couches from the dining table, and seats stand at a wall more often. In `Village`, a bedroom has at most one passable decoration.

**Changed since version 0.10:**

If you have your own type files or `Objects.json`, go through the whole list. It is easiest to start again from our `Objects.json` and put your own changes back in.

- Every room has its own walls, so there are two wall squares between two rooms, and furniture can stand on them. [Walls](#walls) shows how to draw them.
- `wall` is now `outside_wall` or `inside_wall`. The outside wall keeps the old color. **If you have your own `Objects.json`, copy both entries from ours. Without them, no map can be made.**
- Windows and wall decorations moved to the new layer `WallItems`. **If you have your own `Objects.json`, copy `window`, `broken_window`, `battlement` and `wall_decoration` from ours.** With the old layers there is no error, but windows replace the wall on their squares, and wall decorations and furniture on the same square replace each other.
- Hallways are now in the list of rooms, and have their own files.
- In your own type files, raise `HallwayWidth` and `MinArmWidth` by 1. Leave the other sizes as they are: the rooms get more usable space.
- A map size you set yourself should be a bit larger than before, because rooms no longer overlap at their walls.
- Objects can have `Children`, such as the chairs of a table. They always stand right beside it. Your own type files work without it.
- New ID `bedside_surface` with the color `#9C5FFF`, for the small table beside a bed. Before, this was a `standing_surface` of one square.
- If you have your own `Objects.json`, add `bedside_surface` to it, and make `StandsOn` a list: `["standing_surface", "bedside_surface"]`.
- **You have to change your own type files:** write `"Item": "storage"` instead of `"AnyOf": ["storage"]`. The old form no longer loads. To choose between several items, `AnyOf` is now a list of items that each have their own `Weight` and `Children`, as the beds in [Village.json](#full-example-villagejson).
- **`FloorLinks` is written differently, so change it in your own type files too.** It was a list of names, such as `["stairs", "ladder"]`. Now each kind of stairs is an entry with a drawing and a `Weight`, and there is a second list, `LargestFloorLinks`. The old form no longer loads. See [Stairs](#stairs).
- **Stairs have four IDs instead of two:** `stairs_up_entrance`, `stairs_up_middle`, `stairs_down_entrance` and `stairs_down_middle`. They replace `stairs_up` and `stairs_down`. If you have your own `Objects.json`, copy all entries for stairs and ladders from ours.
- **Stairs and ladders are on a new layer, `Stairs`,** and no longer on `Architecture`. The wall or floor below them stays on `Architecture`. The `.ora` files have this layer too.
- Stairs stand against an outside wall, and can be longer, 2 wide, or turn in a corner.
- **`work_spot` and `hearth` can be larger than 1 x 1.** Set their `Size` in the type file, such as 4 for an oven of 2 x 2, or 3 for a hearth of 1 x 3. Without a `Size` they stay 1 x 1. In `Village`, a work spot has 2 to 4 squares and a hearth 2 or 3. All squares of one color that touch are one object, as for tables. A work spot of 4 squares can also be 1 x 4 where 2 x 2 does not fit. If you have your own `Objects.json`, copy both entries from ours.
- **A house can have a back door, so there can be more than one door that leads outside.** Set how many extra ones there can be with `ExtraEntrances` in the type file, and mark the rooms that can have one with `CanHaveExtraEntrance`. In `Village`, about half of the houses roll one, and the front door is the one in the living room. A back door has no color of its own. Your own type files work without the new fields, and then have one way in as before.
- **Doors have space to open.** In both rooms, nothing that blocks the way stands on the squares to the left and right of a door. This does not count for open doorways, secret doors and secret exits. If you have your own `Objects.json`, add `"KeepsSidesOpen": true` to `door`, `double_door` and `gate`. Without it, furniture can stand there as before.
- **A map can have a secret exit to the next location.** Turn it on with `"SecretExit": true` in the settings. It is a new ID, `secret_exit`, with the color `#B000FF` on the `Architecture` layer. If you have your own `Objects.json`, copy its entry from ours.
- **Secret rooms and decoys are smaller:** 3 to 4 squares per side instead of 4 to 5. If you have your own type file, change `ShortSide` and `LongSide` of its secret room there.
- **A map can have secret niches,** for loot or a switch. They are two new IDs on a new layer, `Secrets`: `floor_secret` with the color `#00FF00`, and `wall_secret` with `#3D00B8`. The `.ora` files have this layer too. If you have your own files, copy both entries from our `Objects.json`, and `NumberOfFloorSecrets` and `NumberOfWallSecrets` from our `Village.json` into your type files. A type file without them has no niches.
- **Rugs are a new item, `rug`, with the color `#C0FFC0` on a new layer, `Rugs`.** They can lie under beds and tables, in front of a hearth, along a hallway or inside the front door. `passable_decoration` stays for other things, such as buckets, and is less frequent now. If you have your own files, copy `rug` from our `Objects.json` and add `"RugGap": 1` to `hearth` there, and copy `NumberOfRugs` and `Rugs` from our `Village.json` into the rooms of your type files. A room without them has no rugs. See [Rugs](#rugs).
- Double beds have one or two nightstands, and stand away from corners so that there is space on both sides. If you have your own `Objects.json`, change `corner` in the `Likes` of `double_sleeping_spot` from 2 to -2.
- **The rules for hallways moved into one entry, `Hallway`.** Its fields have the names that rooms use, so `HallwayObjects` is now `Objects` inside `Hallway`. The same goes for `HallwayDoors`, `HallwayMaxWindows`, `HallwayWindowSizes`, `HallwayFullness`, `HallwayLights` and `HallwayLightCoverage`. The old names are ignored without a message, and the hallways then stay empty. `HallwayWidth` and `PreferHallways` stay where they are.
- Rooms and hallways have clutter, from the new list `Clutter`. Remove clutter from `Objects`, where it is skipped.
- New IDs for clutter on tables: `surface_scientific_clutter` with the color `#197693`, and `surface_food_clutter` with `#EF8D86`. If you have your own `Objects.json`, copy all clutter entries from ours.

## What you send

**1. A seed:** a 64-bit integer (`long`). The library never makes up its own. The same seed, settings, type files and library version always give the same map.

**2. Settings:** JSON, or a `GenerationSettings` object. Anything you leave out is rolled from the seed, within the limits of the type file. Anything you set wins over the type file.

The smallest useful example, one village house:

```json
{ "Scope": "Map", "Type": "Village" }
```

A larger L-shaped house with a cellar and an upper floor:

```json
{
  "Scope": "Map",
  "Type": "Village",
  "NumberOfRooms": 8,
  "BottomFloor": -1,
  "TopFloor": 1,
  "FloorShape": "LShape"
}
```

A map with rooms joined by corridors, at most 2 squares wide:

```json
{
  "Scope": "Map",
  "Type": "Village",
  "ConnectionType": "Corridor",
  "MaxCorridorWidth": 2
}
```

A single room (planned, does not work yet):

```json
{
  "Scope": "Room",
  "Type": "Village",
  "RoomPurpose": "LivingRoom",
  "HorizontalSize": 7,
  "VerticalSize": 9
}
```

All settings, with their "not set" values:

```json
{
  "Scope": "Map",
  "Type": "Village",
  "RoomPurpose": null,
  "Shape": "None",
  "HorizontalSize": null,
  "VerticalSize": null,
  "NumberOfRooms": null,
  "NumberOfSecretRooms": null,
  "NumberOfSecretPaddings": null,
  "NumberOfFloorSecrets": null,
  "NumberOfWallSecrets": null,
  "MapHorizontalSize": null,
  "MapVerticalSize": null,
  "ConnectionType": "None",
  "MaxCorridorWidth": null,
  "FloorShape": "None",
  "BottomFloor": null,
  "TopFloor": null,
  "HiddenFloors": null,
  "SecretExit": false,
  "LargestFloorLevel": null,
  "PixelSize": 70
}
```

- One square is 5×5 ft, and all sizes are in squares, **without walls**. A wall is a line with no width of its own, so a 7×9 room has 7×9 usable squares. This is true for rooms, hallways, corridors and the whole map (see [Walls](#walls)).
- `NumberOfRooms` is for all floors together. Floor 0 is the ground floor, and negative floors are underground.
- `BottomFloor` and `TopFloor` only count normal floors. A map can have one extra floor above `TopFloor`, such as an attic, and one below `BottomFloor`, also if you set them yourself. To get no attic, leave it out of your type file.
- `HiddenFloors` lists floors that only hold a secret room, such as a secret cellar. They are the floor just below `BottomFloor`, the one just above `TopFloor`, or both. An empty list means none.
- `SecretExit` adds a hidden floor below all others, with one secret room. In its wall is a `secret_exit`, which leads to no room. It marks where the next location starts, such as a cave below a witch's house. There is always exactly one, on the lowest floor.
- `NumberOfFloorSecrets` and `NumberOfWallSecrets` are the secret niches of the whole map (see [Secret niches](#secret-niches)).
- If no type file has the name in `Type`, one of the existing types is rolled instead. There is no warning, so check the spelling.
- `PixelSize` does not change the maps. It is only passed on to your game.

The [spec](SPEC.md) explains every setting in section 3.

## Add your own types

A type describes one kind of place, such as a village house, a crypt or a tavern. We ship `Village.json`, `NobleHouse.json` and `Default.json`, and **we expect you to add your own**. The code never checks for a type or room name, so a new type is only a new file:

```
Rules/
  Objects.json      every ID, shared by all types
  Types/
    Default.json
    NobleHouse.json
    Village.json
    Tavern.json     <- yours
```

1. Put a file in `Rules/Types`. Its name, without `.json`, is what you use as `Type`.
2. List the rooms it can have. You choose the purpose names.
3. Run it. Files are read again on every run.

A small type that works with today's version:

```json
{
  "Generator": "Rooms",
  "Scopes": ["Map", "Room"],
  "NumberOfRooms": [{ "Weight": 1, "Min": 4, "Max": 7 }],
  "HallwayWidth": { "Min": 2, "Max": 2 },
  "PreferHallways": true,
  "BottomFloor": { "Min": 0, "Max": 0 },
  "TopFloor": { "Min": 0, "Max": 1 },
  "LengthToWidth": { "Max": 2 },
  "ConnectionTypes": ["Adjacent"],
  "FloorLinks": [{ "Item": "stairs", "Drawing": [".UE."] }],
  "Doors": ["double_door", "door"],
  "Windows": ["window"],
  "Rooms": [
    {
      "Purpose": "Taproom",
      "Count": { "Min": 1, "Max": 1 },
      "OnFloors": { "Min": 0, "Max": 0 },
      "HasEntrance": true,
      "PassThrough": true,
      "AllowStairs": true,
      "ShortSide": { "Min": 8, "Max": 10 },
      "LongSide": { "Min": 9, "Max": 14 },
      "Shapes": ["Rectangle"],
      "Objects": [
        { "Item": "standing_surface", "Count": { "Min": 2, "Max": 4 }, "Weight": 1, "Size": { "Min": 2, "Max": 4 },
          "Children": [ { "Item": "single_sitting_spot", "Count": { "Min": 2, "Max": 4 } } ] },
        { "Item": "hearth", "Count": { "Max": 1 }, "Weight": 2, "Size": { "Min": 2, "Max": 3 } },
        { "Item": "wall_decoration", "Weight": 1 }
      ],
      "Fullness": { "Min": 25, "Max": 35 },
      "Lights": [
        { "Item": "wall_light", "Weight": 3 },
        { "Item": "surface_light", "Weight": 2 },
        { "Item": "ceiling_light", "Count": { "Max": 1 }, "Weight": 1 }
      ],
      "LightCoverage": { "Min": 4, "Max": 8 }
    },
    {
      "Purpose": "GuestRoom",
      "Weight": 1,
      "PassThrough": false,
      "ShortSide": { "Min": 5, "Max": 6 },
      "LongSide": { "Min": 5, "Max": 7 },
      "Shapes": ["Rectangle"],
      "Doors": ["door"],
      "Objects": [
        { "Item": "single_sleeping_spot", "Count": { "Min": 1, "Max": 2 }, "Weight": 1 },
        { "Item": "storage", "Count": { "Max": 2 }, "Weight": 1 }
      ],
      "Fullness": { "Min": 20, "Max": 40 },
      "Lights": [
        { "Item": "standing_light", "Weight": 2 },
        { "Item": "wall_light", "Weight": 1 }
      ],
      "LightCoverage": { "Min": 3, "Max": 6 }
    }
  ]
}
```

**What the main fields do**

| Field | Meaning |
|---|---|
| `NumberOfRooms` | Groups of room counts. A group is picked by weight, then a number inside it |
| `ConnectionTypes` | `Adjacent`, `Corridor` or both (see [How a map is made](#how-a-map-is-made)) |
| `HallwayWidth`, `PreferHallways` | How wide hallways are, at least 2. One with stairs is made wide enough for them. And whether a floor that needs a way through gets a hallway (`true`), even if it has a hall, or a hall (`false`) |
| `FloorLinks`, `LargestFloorLinks` | The kinds of stairs and ladders between floors (see [Stairs](#stairs)). `LargestFloorLinks` is for the way up from the largest floor, and can be left out |
| `UpperFloorSize` | How large an upper floor should be, in percent of the floor below it. Each one has a roll of its own. It is measured by the smallest sizes of its rooms, and is not exact. A missing end means the same as the other one. Left out means 60 to 90 |
| `StairRooms` | `true` puts stairs in small closed rooms of their own, in the corners of the house. This suits large houses, where stairs in the hallway often do not fit. Left out means `false` |
| `Windows` | The kinds of windows this type uses. Empty means none |
| `Hallway` | The rules for every hallway. It takes these fields of a room, with the same meaning: `Doors`, `CanHaveExtraEntrance`, `MaxWindows`, `WindowSizes`, `Objects`, `Fullness`, `NumberOfRugs`, `Rugs`, `Lights`, `LightCoverage`, `Clutter` and `ClutterFullness`. If left out, hallways stay empty, but can have windows |
| `Count` | How many of this room a map has. No `Max` means no limit |
| `Weight` | How often this room is picked when there are places left over |
| `OnFloors` | The floors it can be on |
| `ExtraEntrances` | How many more ways into the map there are, such as a back door. Every map has one anyway. Left out means none |
| `HasEntrance` | The way into the map can be here |
| `CanHaveExtraEntrance` | One of the `ExtraEntrances` can be here. Left out means `false`. It also works in `Hallway` |
| `PassThrough` | `false` makes the room a dead end, such as a bedroom. No route leads through it |
| `AllowStairs` | Stairs can stand in this room. It only counts together with `PassThrough`. Ladders do not need it, and with `StairRooms` it is not used |
| `PrefersLadder` | A ladder suits this room better than stairs, such as a cellar. Only a floor where all rooms have it gets a ladder for this reason. Left out means `false` |
| `IsHall` | A large room with no special use. A floor that needs a way through can get one |
| `MaxPerFloor` | How many of this room one floor can have |
| `TopFloorOnly`, `BottomFloorOnly` | The room is always at the very top or bottom, such as an attic. All such rooms share one extra floor, right above `TopFloor` or right below `BottomFloor`. Left out means `false` |
| `IsSecret` | The secret room of this type. Its size is also used for decoys |
| `ShortSide`, `LongSide` | The size range, without walls |
| `MinArmWidth` | How wide each arm of an L-shaped room is at least, without walls |
| `MaxWindows` | How many wall squares of the room can be windows. 0 means none, left out means no limit |
| `WindowSizes` | How often windows of 1, 2, 3 or 4 squares are picked. If left out, all are equally likely |
| `Objects` | The furniture of the room. Each entry has one `Item`, or `AnyOf`: a list of items, of which one is rolled for each object. Each of those has its own `Weight`, at least 1, and its own `Children`. `Count.Min` is what the room always has, and `Count.Max` the most it can have. The `Weight` of the entry is how often it is picked to fill the room up, and `Size` is how many squares it has, for objects without a fixed size |
| `Children` | Part of an entry in `Objects`, or of an item in its `AnyOf`: furniture that belongs to it, such as the chairs of a table. It is placed right after its table, and every square of it touches the side of the table. `Count` is for each table, not for the room. Without a `Max`, it is the same as the `Min`. `Weight` is not used, and children cannot have children |
| `Fullness` | How many of the squares of the room are covered, in percent. Wall squares count too. What a room always has is placed first, together with its children, and the rest is rolled up to `Max` |
| `Lights` | The kinds of lights, how often each is picked, and the most a room can have of it (`Count.Max`) |
| `LightCoverage` | How many lights a room gets, in percent of its squares and rounded up. With 5%, a room with 30 squares gets 2 |
| `Clutter` | The kinds of clutter and how often each is picked. The `surface_` kinds go on tables, all others on the floor. Do not mix the two in one `AnyOf` |
| `ClutterFullness` | How much clutter a room gets, in percent of the squares where it can be, rounded up. The same percentage is used for the free squares of tables and for the free floor. How much furniture the room has makes no difference |

### Stairs

Stairs are small drawings in the type file, seen from above. Each has a `Weight`, which is how often it is picked. You can leave any of them out, change the weights, or add your own:

```json
"FloorLinks": [
  { "Item": "stairs", "Drawing": [".UE."], "Weight": 30 },
  { "Item": "stairs", "Drawing": [".UmE."], "Weight": 15 },
  { "Item": "stairs", "Drawing": [".UE."], "Width": 2, "Weight": 20 },
  { "Item": "stairs", "Drawing": ["mE.", "U", "."], "Weight": 30 },
  { "Item": "ladder", "Weight": 5 }
]
```

These are stairs of 1 x 2, 1 x 3 and 2 x 2, stairs that turn in a corner, and a ladder.

- **Letters:** `U` is the entrance on the lower floor, `E` the entrance on the upper floor, `m` the middle, and `.` a square that stays open in front of an entrance.
- **Position:** the first text is the row at the wall, and it starts at a corner of the house. If it starts with a dot, the stairs can also stand further along the wall. If not, they are always right in the corner.
- **`Width`:** 2 adds a second row to straight stairs, away from the wall, if there is space.
- **Ladders** are also used where no stairs fit, even if they are not in the list.
- Only these drawings have been tried so far. Others are not checked for mistakes.

In the map, stairs have an entrance and a middle: `stairs_up_entrance`, `stairs_up_middle`, `stairs_down_entrance` and `stairs_down_middle`. The entrance is where you step on, on that floor. Both floors have the stairs on the same squares, with the entrances at different ends.

Stairs and ladders have their own layer, `Stairs`. The wall or floor they stand on is still on `Architecture` below them, so draw the wall there as everywhere else.

### Easy to miss

- Every type can have secret rooms and decoys on `Adjacent` floors, even if its file does not mention them. It then gets a standard secret room and standard chances. For none, set `NumberOfSecretRooms` and `NumberOfSecretPaddings` in the type file to `[{ "Weight": 1, "Min": 0, "Max": 0 }]`. Leftover space can still become a decoy.
- Type files are not checked, and missing fields are not filled in. Always give `ShortSide` and `LongSide` a `Min` and a `Max`.
- Give at least one room `HasEntrance`, with a `Count.Min` of 1 and floor 0 in its `OnFloors`. If no such room is on floor 0, another room gets the way in, with a warning.
- Clutter in `Objects` is skipped. It has its own list, `Clutter`. `pillar` and `difficult_floor` in `Objects` are skipped for now, but you can already list them.
- Clutter for tables is counted over all tables of a room together. So a room with two free bedside tables often has clutter on only one of them.
- If you give an object a `Size`, give it a `Min` and a `Max`. Without a `Size`, it has 1 square.
- If a room has no place for something it must have, the room stays, and you get a warning. The same goes for the `Min` of its children. This mostly happens with chairs in narrow dining rooms.
- A table light needs a table or a bedside table in the room, so also list another kind of light. Very small rooms can have no place for any light.
- The smallest room is 3×3. If a type allows less, the room is made larger, with a warning.
- Give at least one room a `Weight` and no `Count.Max`. Otherwise larger maps run out of rooms to pick, which is an error.
- Adding a file can change which type a seed rolls if `Type` is not set.
- Types with `Adjacent` floors work better with hallways, so give them a `HallwayWidth`. Without one, a floor can get more dead ends than its open rooms can connect, and the map fails. In an older test, this happened to 167 of 1,000 maps of `Village` without its hallway.

**`Objects.json`** has the color of every ID, and says how furniture is placed: its size, whether it blocks the way, whether its front stays free, and what it likes to stand near. A chair, for example:

```json
"single_sitting_spot": {
  "Layer": "Furniture", "Color": "#FF69B4", "FixedSize": "1, 1", "BlocksMovement": true,
  "Likes": { "dining_surface": 4, "standing_surface": 4, "hearth": 2, "wall": 1, "single_sitting_spot": -2 }
}
```

It goes to tables first, then to a hearth, and keeps a little away from other chairs. As a child, it uses the same numbers to pick the best square beside its parent. You can change these numbers, or add your own furniture with a new ID and color. Your game then has to know the new color too. Every ID in a type file must be in `Objects.json`.

All fields are in section 9 of the [spec](SPEC.md). The complete `Village.json` is [at the end](#full-example-villagejson).

## What you get back

There are two ways to use a map: directly in code, or as image files. Both have the same content.

### In code

The result has a `Map` with every floor, and each floor has its layers and its rooms. A layer says which item is on which square:

```csharp
GenerationResult result = RoomGenerator.Generate(seed, settingsJson, rulesPath);
GeneratedFloor floor = result.Map.Floors[0];

foreach ((Point square, string item) in floor.Layers[ObjectLayer.Furniture])
{
    // for example (3, 2) and "standing_surface"
}

foreach (GeneratedRoom room in floor.Rooms)
{
    // room.Name, for example "Bedroom1", and room.Squares
}
```

- **Layers:** `Architecture`, `Stairs`, `Secrets`, `Rugs`, `WallItems`, `Furniture`, `Clutter` and `Lighting`. Every floor has all eight. A square has at most one item in each layer.
- **Positions:** 0,0 is the top left square of the map, on every floor. `Point` is `System.Drawing.Point`, which is part of .NET and works on every system.
- **Rooms:** every room and hallway with all its squares, wall squares too. No square is in two rooms. Secret rooms are listed too. Decoys are only in the layers.
- **Large objects** are one entry per square. A table of 2 x 3 squares is 6 entries with the same item. Squares of one item that touch are one object, but only inside the same room: hearths of two rooms can stand back to back, with the wall between them. `Rooms` tells you which room a square is in.

### Walls

Every room and hallway has its own walls. Its outermost squares are its **wall squares**, and the wall is a thin line on their outer edge:

```
 room A   room B
. . # # | # # . .      # wall square    . floor
. . # # | # # . .      | the wall
```

- **Where to draw a wall:** on every edge between a wall square and a square that is not in the same room. Between two rooms that is one line, in the middle of the two wall squares. `Rooms` tells you which room a square belongs to.
- **Wall squares are normal space.** A bed, a wardrobe or stairs can stand on them, and nothing has to be shifted.
- **Two kinds:** `outside_wall` borders the empty space around the house, and `inside_wall` is every other wall. If a square borders both, it is an `outside_wall`.
- **Doors** have squares on both sides of the wall, one or more in each room. The door itself is on the line between them. Only doors that lead outside and a `secret_exit` have squares on one side, so do not take a `secret_exit` for an entrance. Nothing stands on the squares of a door, except things that hide a secret door or a secret exit. On the wall squares next to a door, in both rooms, there is nothing that blocks the way, so you can let it open to either side. Clutter, rugs and things on the wall can be there. In rare cases, stairs or a ladder are next to a door.
- **Windows and wall decorations** are on the layer `WallItems`, on a wall square. The wall is still on `Architecture` below them, and furniture can stand on the same square.
- **Wall squares that belong to no room** are decoys or solid wall. Fill them in, because nobody can stand there.

### Secret niches

A niche is one square on the layer `Secrets`. It only marks a place: your game decides whether it holds loot, a switch or nothing.

- **`floor_secret`** is under the floor of a room or hallway. Furniture can stand on it, such as a bed or a table.
- **`wall_secret`** is in a wall, on a wall square. It is behind a wall decoration if the room has one, like a safe behind a painting.

The rest of the map is the same with or without them. The layer is below the furniture, so in the merged image and the preview a niche can be covered. Look at the layer itself to see all of them.

### Rugs

A rug is a rectangle on the layer `Rugs`. Furniture can stand on it, so draw it first. The layer has all squares of a rug, also the ones below furniture, so you can see it between the legs of a chair. Two rugs in one room never touch, so all `rug` squares that touch are one rug, but only inside the same room, as for large objects. It never lies on the squares of a door, on stairs or on a ladder.

In a type file, each room and the `Hallway` can have rugs. `NumberOfRugs` says how many there are, by weight, and `Rugs` lists the kinds:

```json
"NumberOfRugs": [
  { "Weight": 40, "Min": 0, "Max": 0 },
  { "Weight": 60, "Min": 1, "Max": 1 }
],
"Rugs": [
  { "At": "Under", "Item": "double_sleeping_spot", "Weight": 5 },
  { "At": "InFrontOf", "Item": "hearth", "Size": { "Min": 4, "Max": 6 }, "Weight": 3 },
  { "At": "Middle", "Gap": 1, "Weight": 1 },
  { "At": "Entrance", "Weight": 1 }
]
```

- **`Under`:** under the whole item, and one square larger on each side. It can go up to the wall, so all of a bed is on its rug. It is smaller where a wall, a door, stairs, a hearth or another rug is in the way.
- **`InFrontOf`:** in front of that item, with `Size` squares. `Size` needs a `Min` of 4 or more.
- **`Middle`:** as large as the room allows, with `Gap` free squares around it. In a hallway 3 wide, it is a runner 1 wide along the whole length.
- **`Entrance`:** one square, just inside a door that leads outside.

To keep rugs away from furniture or a wall decoration, give it a `RugGap` in `Objects.json`. The hearth has 1, so there is always a free square between it and any rug in the same room.

### The model

These are all the classes of the map. They are in the namespace `DungeonGenerator`:

```csharp
public sealed record GeneratedMap(int Width, int Height, IReadOnlyDictionary<int, GeneratedFloor> Floors);

public sealed record GeneratedFloor(
    IReadOnlyDictionary<ObjectLayer, IReadOnlyDictionary<Point, string>> Layers, IReadOnlyList<GeneratedRoom> Rooms);

public sealed record GeneratedRoom(string Name, HashSet<Point> Squares);

public enum ObjectLayer { None, Architecture, Stairs, Secrets, Rugs, WallItems, Furniture, Clutter, Lighting }
```

**`dictionary.json`** is this same object, saved by the test app next to the images of each map. Shortened, it looks like this:

```json
{
  "Width": 17,
  "Height": 13,
  "Floors": {
    "0": {
      "Layers": {
        "Architecture": { "0, 0": "outside_wall", "1, 0": "door", "2, 3": "inside_wall", "1, 1": "solid_floor" },
        "Stairs": { "5, 0": "stairs_up_entrance", "6, 0": "stairs_up_middle" },
        "Secrets": { "3, 2": "floor_secret" },
        "Rugs": { "3, 2": "rug", "3, 3": "rug" },
        "WallItems": { "0, 2": "window" },
        "Furniture": { "3, 2": "standing_surface" },
        "Clutter": { "4, 3": "general_clutter" },
        "Lighting": { "3, 5": "wall_light" }
      },
      "Rooms": [ { "Name": "LivingRoom1", "Squares": [ "0, 0", "1, 0" ] } ]
    }
  }
}
```

A position is `"x, y"`. So you can already write code for the model, without the library: copy the classes above, and load the file with Newtonsoft.Json.

```csharp
GeneratedMap map = JsonConvert.DeserializeObject<GeneratedMap>(File.ReadAllText("dictionary.json"))!;
```

Later, `result.Map` gives you the same object directly. If another model suits your game better, tell us now, while it is easy to change.

### As files

For now, the library only returns the two settings files, and the test app makes the images from the `Map`. Whether the library will make them too depends on what suits your game better. All files are in memory, and your game decides whether to save them.

| File | Content |
|---|---|
| `floor_0_full.ora` | A whole floor with everything in it |
| `floor_0_architecture.ora` | The same floor with only walls, floors, doors and stairs, and what is on the walls |
| `floor_0_Bedroom1.ora`, ... | One file for each room and hallway, with its wall squares. Decoys are only on the floor images |
| `floor_0_preview.png` | The whole floor, enlarged, only for people to look at |
| `dictionary.json` | The map as JSON, exactly the object you get in code. Only the test app writes it |
| `manifest.json` (not built yet) | What pixels cannot show: room purposes, positions, what doors and stairs lead to |
| `GenerationSettings.input.json` | Your settings, exactly as you passed them in |
| `GenerationSettings.resolved.json` | Your settings with every rolled value filled in. With the same seed, they give the same map again |

`.ora` (OpenRaster) is an open layered image format that Krita and GIMP can open. Each file has eight layers: `architecture`, `stairs`, `secrets`, `rugs`, `wallitems`, `furniture`, `clutter` and `lighting`. One pixel is one square, so the images are tiny. Zoom in a lot, or look at the preview.

- **Floors:** all floors of a map have the same image size, so they lie exactly on top of each other. A smaller floor has transparent space around it. The first floor below the ground is `floor_-1`.
- **Room files:** they are only as large as the room. Each has its own walls, and its own side of the doors.
- **Reading a file:** use the separate layers, because in the merged image and the preview a light hides its table, clutter on a table hides the table, and furniture hides the wall and the window behind it. Stairs hide the wall or floor below them too.

### The pictures are ambiguous on purpose

A pixel says what something is **for**, not what it **is**. There are no styles, materials, shading or directions. Your game fills those in, so the same map can become a cozy house or a ruin.

| Color | ID | In a house | In a crypt |
|---|---|---|---|
| `#2ECC40` | `single_sleeping_spot` | bed | sleeping bag |
| `#FFC107` | `storage` | wardrobe | old chest |
| `#E040FB` | `centerpiece` | statue | altar |
| `#FF69B4` | `single_sitting_spot` | chair | stone stool |
| `#A8A8A8` | `solid_floor` | planks | stone tiles |
| `#FF8C00` | `door` | wooden door | iron door |

To prepare, your game needs:

- **An asset for each ID,** for each kind of place you support. The full list of 55 IDs and colors is in section 5 of the [spec](SPEC.md).
- **A reader for the layers,** if you use the images. Colors are flat and unique, so match the exact RGB value.
- **Tolerance for unknown layers.** `traps`, `enemies` and `loot` are planned for later.

**Which way furniture faces** is not in the picture, but your game can work it out for `storage`, `work_spot` and `hearth`. Their back is the longest side that lies fully on the edge of the room, and the front is the side opposite. The library keeps the squares in front of them free of anything that blocks the way. A square object in a corner has two possible backs. Use the one whose front is free, and if both are, either is fine. Without a wall behind it, use a side that is free. For other furniture, your game decides.

**Lights are only places.** A pixel does not say how bright a light is, so a candle and a table lamp look the same. Your game decides that, and which lights are on. A `surface_light` is drawn above its table, and a `ceiling_light` can be above anything, both on the `lighting` layer. A `hearth` counts as a light too.

Artists can also draw maps by hand with the same colors, and your game can read them the same way.

## How a map is made

The library goes from the big decisions to the small ones:

1. **Rooms:** decide how many there are, and list the rooms the map must have, secret rooms included.
2. **Floors:** add the floors those rooms need, then maybe more. Fill up with optional rooms, and put each room on a floor its rules allow.
3. **Layout:** choose where the stairs stand, then place every room around them at its smallest size. The map starts at the size you set, or one worked out from the rooms.
4. **Size:** let the rooms grow and the floors shrink until they match. So a map can come out smaller than the size you set, but never larger.
5. **Stairs and ladders:** put the floors over each other so that the stairs line up, and find places for the ladders.
6. **Leftover space:** turn it into decoys, cut it off, or make it solid wall.
7. **Connections:** add doors and the way in.
8. **Windows:** add them to the outside walls, from floor 0 up. All windows in one wall of a room have the same size and are spread evenly. Secret rooms and decoys never have any.
9. **Furniture:** place what each room and hallway must have, then more until it is as full as wanted. Each object goes to the place it likes best, such as beds at a wall and chairs at a table. Everything can be reached, and the squares of doors stay empty.
10. **Rugs:** roll how many each room gets, and put them under beds and tables, along hallways and so on. They do not change where anything else is.
11. **Lights:** divide each room into as many zones as it should have lights, and give each zone one, in a place that suits it. A table light goes on a table, and a torch in the middle of a free wall.
12. **Clutter:** put small things on the tables, then on the floor. Pieces on the floor are spread out, mostly along walls, and food and books are often near tables. A table light never shares its square.

Last, a few secret niches are hidden in floors and walls.

There are two kinds of layout. One map can use both, such as a house with caves under it:

| | `Adjacent` | `Corridor` |
|---|---|---|
| Good for | places that were built, such as houses, cellars and crypts | caves and other wild places |
| Rooms | stand wall to wall and fill the floor | stand apart, joined by corridors |
| Dead ends | sit along the edge, so they never block the way | each has its own door to a corridor |
| Room shapes | rectangles and L-shapes | also round rooms and caves |

`Corridor` will be replaced by a new layout for wild places, with a new name. Please do not build on its details yet.

**If the rooms do not fit,** you get an error, so a small map size you set yourself can fail. Rooms are never dropped quietly. Only an optional room with `TopFloorOnly` or `BottomFloorOnly` can be left out, and then you get a warning. In a test with maps of at most 14 x 12 squares, 185 of 600 villages failed with an error. Without a set size, none did. Leave the size out if you do not need a certain one.

On `Adjacent` floors:

- **Room sizes:** a normal room can come out up to 2 squares larger on a side than its type allows, so that no gaps are left between neighbors.
- **Stairs** always stand against an outside wall. They are in a room with `AllowStairs` if the floor has one, such as a living room, and otherwise in a hallway. A floor with neither gets a narrow hallway along one side for them. With `StairRooms` in the type file, they are in a small closed room in a corner instead, which makes the floor a bit larger.
- **Ladders** are used if stairs do not fit, and some are rolled. If there is no place for one, the floor gets a landing, a small extra hallway at its edge, which can stick out of the house. If the only place left is a dead end, you get a warning.
- **Irregular shapes:** if a part of a floor is cut off, you get a warning, because the outline of that floor can be irregular.

### Example floor

Proof of concept: real output of the current version, drawn as text by our test app. This is the ground floor of a village house with seed 9. The same seed may give a different map in later versions.

```
Floor 0, 22 x 11
A LivingRoom1, 9 x 7, Rectangle
B Kitchen1, 5 x 6, Rectangle
C DiningRoom1, 8 x 6, Rectangle
E Storage1, 6 x 4, Rectangle
% Secret padding, 3 x 4
stairs_up to floor 1
#++#####++####++D++#::
#BBB##CCCCCC##AAAAAAAU
+BBBDDCCCCCC##AAAAAAA+
+BBB##CCCCCC##AAAAAAA+
#BBB##CCCCCCOOAAAAAAA+
#++####+++####AAAAAAA+
.............###D#####
.............###D#####
.............#EEEE##%#
.............#EEEE##%#
.............#########
```

`#` wall square, `D` door, `O` open doorway, `+` window, `U` entrance of the stairs up, `:` middle of the stairs, `%` secret padding, `.` outside. The other letters are the rooms listed above the map.

The house is L-shaped, with the storage and the secret padding in its smaller part. The way in is at the top, in the living room (A). The walls between two rooms are two squares thick, one for each room, and so are the doors. The stairs turn in the top right corner, which is also a corner of the floor above. The secret padding is a sealed decoy, so that a gap on a map does not always mean a secret room.

The same floor with its furniture, rugs, lights, clutter and secret niches. Here each letter is a kind of object and each digit a kind of light, and the list says how many there are. A light hides the letter of what is below it, and so does a wall decoration. Furniture on a wall square hides the `#`. The signs such as `!` and `$` are clutter. A `_` is a rug where nothing stands on it, here under a table in the living room. The niches are drawn on top here, so that you can see them: `x` is under a table in the kitchen, and `y` behind a wall decoration in the living room:

```
_ rug, 1
B blocking_decoration, 1
E hearth, 2
F passable_decoration, 5
G single_sitting_spot, 6
I standing_surface, 4
J storage, 6
K wall_decoration, 4
L work_spot, 1
! food_clutter, 8
$ general_clutter, 8
& rubble_clutter, 1
* scientific_clutter, 3
? surface_food_clutter, 3
1 standing_light, 2
2 surface_light, 1
3 wall_light, 4
x floor_secret, 1
y wall_secret, 1
#!+3##K#++##EE+*D++#::
I?G $#F  !  EKFF FF  U
L x!DDF2?III!KFF*_G1 +
L I #KF!G !G##!G?II* +
# ! 3K  FFF OO _G1__ +
#++#J##+$+#3#$FFFF   +
.............##$D##y$B
.............J&#D#J###
.............3 J  J#%#
.............$  J J#%#
.............JJJ$#####
```

## What works today

| Part | State |
|---|---|
| Settings and type files | Works |
| Choosing rooms, floors and sizes | Works |
| `Adjacent` layout | Complete, with a few [known issues](KNOWN_ISSUES.md). [OddCases-0.11.txt](OddCases-0.11.txt) counts what can look odd in 2,000 houses. Please look at it and tell us what to change |
| `Corridor` layout | Works for now, will be replaced |
| Doors, stairs and the way in | Works |
| Windows | Works, but not symmetrical yet |
| Round rooms and caves | Works |
| Secret rooms, decoys and niches | Works |
| Furniture in rooms and hallways | Works, the numbers will still be tuned |
| Rugs in rooms and hallways | Works, the numbers will still be tuned |
| Lights in rooms and hallways | Works, the numbers will still be tuned |
| Clutter in rooms and hallways | Works, the numbers will still be tuned |
| The map as objects in code | Works |
| Images (`.ora` and previews) | Work in the test app, not in the library yet |
| Manifest | Not started. Tell us what you need that the images do not show |
| Single rooms | Not started |
| More types, such as a crypt | Later |

The library has two entry points, one for JSON and one for an object:

```csharp
RoomGenerator.Generate(long seed, string settingsJson, string rulesPath);
RoomGenerator.Generate(long seed, GenerationSettings settings, string rulesPath);
```

- **`rulesPath`** is the `Rules` folder with your type files, and you always have to pass it. If it does not exist, you get an error and nothing is generated.
- **The result** is a `GenerationResult` with the `Map`, `Files` (names and bytes) and `Warnings`. For now, the files are only the two settings files.
- **Your settings object** is never changed, so you can use it again for the next seed.
- **Errors:** wrong settings give an `ArgumentException`. A missing `Objects.json` gives a `FileNotFoundException`. A map that cannot be planned gives a `MapPlanningException`, which names the step that failed. The library does not try again on its own, so call it again with a new seed. In an older test with 1,000 villages for each number of rooms, none with up to 12 rooms failed, and 15 with 15 rooms did. The [known issues](KNOWN_ISSUES.md) list what makes a map more likely to fail. A single room gives a `NotSupportedException`, because it is not built yet.

**To try it,** run the test app from the main folder of the project. It saves the images in `Output`, in a folder named after the seed, next to the built app (`DungeonGenerator.TestApp/bin/Debug/net10.0`). It also draws every floor as text, first the rooms and then the furniture with its lights and clutter, and lists the warnings. The number is the seed, and without it a random one is used. The settings are in `DungeonGenerator.TestApp/MapSettings.json`.

```
dotnet run --project DungeonGenerator.TestApp -- MapSettings.json 9
```

To try your own type, put its file in `DungeonGenerator/Rules/Types` and write its name in `MapSettings.json`.

**If you run our tests,** about 40 of them fail in a fresh clone. They need saved test houses, which are not in the repository.

**You can start now with** your own type files, and assets for the IDs in the spec. You can also try to read the `Map` or the images. Both can still change after your feedback, so please do not build too much on them yet.

## Full example: Village.json

A copy from the current version. The file in `DungeonGenerator/Rules/Types` is always the latest.

<details>
<summary>Show the whole file</summary>

```json
{
  // All sizes are in squares, without walls.
  // Children are placed beside each object of their entry, such as the chairs of a table. Their Count is for each of them.
  // An entry has one Item, or AnyOf: one of its items is rolled by weight for each object, and each has its own Children.
  "Generator": "Rooms",
  "Scopes": ["Map", "Room"],
  "NumberOfRooms": [
    { "Weight": 70, "Min": 3, "Max": 5 },
    { "Weight": 25, "Min": 6, "Max": 9 },
    { "Weight": 5, "Min": 10, "Max": 15 }
  ],
  "NumberOfSecretRooms": [
    { "Weight": 70, "Min": 0, "Max": 0 },
    { "Weight": 25, "Min": 1, "Max": 1 },
    { "Weight": 5, "Min": 2, "Max": 2 }
  ],
  "NumberOfSecretPaddings": [
    { "Weight": 50, "Min": 0, "Max": 0 },
    { "Weight": 35, "Min": 1, "Max": 1 },
    { "Weight": 15, "Min": 2, "Max": 2 }
  ],
  "NumberOfFloorSecrets": [
    { "Weight": 50, "Min": 0, "Max": 0 },
    { "Weight": 35, "Min": 1, "Max": 1 },
    { "Weight": 15, "Min": 2, "Max": 2 }
  ],
  "NumberOfWallSecrets": [
    { "Weight": 50, "Min": 0, "Max": 0 },
    { "Weight": 35, "Min": 1, "Max": 1 },
    { "Weight": 15, "Min": 2, "Max": 2 }
  ],
  "CorridorWidth": { "Min": 1, "Max": 3 },
  "HallwayWidth": { "Min": 3, "Max": 3 },
  "PreferHallways": true,
  "MinRoomsForHallway": 5,
  "BottomFloor": { "Min": -1, "Max": 0 },
  "TopFloor": { "Min": 0, "Max": 2 },
  "LargestFloorLevel": 0,
  "LengthToWidth": { "Max": 2 },
  "RoomCoverage": { "Min": 40, "Max": 70 },
  "FloorShapes": ["Rectangle", "LShape"],
  "ConnectionTypes": ["Adjacent"],
  "UndergroundConnectionTypes": ["Adjacent"],
  "LargestFloorLinks": [
    { "Item": "stairs", "Drawing": [".UE."], "Weight": 30 },
    { "Item": "stairs", "Drawing": [".UmE."], "Weight": 15 },
    { "Item": "stairs", "Drawing": [".UE."], "Width": 2, "Weight": 20 },
    { "Item": "stairs", "Drawing": ["mE.", "U", "."], "Weight": 30 },
    { "Item": "ladder", "Weight": 5 }
  ],
  "FloorLinks": [
    { "Item": "stairs", "Drawing": [".UE."], "Weight": 25 },
    { "Item": "stairs", "Drawing": [".UmE."], "Weight": 5 },
    { "Item": "stairs", "Drawing": ["mE.", "U", "."], "Weight": 15 },
    { "Item": "ladder", "Weight": 55 }
  ],
  "Doors": ["door"],
  "ExtraEntrances": { "Min": 0, "Max": 1 },
  "Windows": ["window"],
  "Hallway": {
    "Doors": ["open_doorway"],
    "CanHaveExtraEntrance": true,
    "MaxWindows": 12,
    "WindowSizes": [
      { "Size": 1, "Weight": 40 },
      { "Size": 2, "Weight": 40 },
      { "Size": 3, "Weight": 20 }
    ],
    "Objects": [
      { "Item": "double_sitting_spot", "Count": { "Max": 2 }, "Weight": 2 },
      { "Item": "single_sitting_spot", "Count": { "Max": 2 }, "Weight": 2 },
      { "Item": "storage", "Count": { "Max": 2 }, "Weight": 2, "Size": { "Min": 1, "Max": 2 } },
      { "Item": "wall_decoration", "Weight": 3, "Size": { "Min": 1, "Max": 2 } },
      { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 4 } },
      { "Item": "blocking_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
    ],
    "Fullness": { "Min": 0, "Max": 30 },
    "NumberOfRugs": [
      { "Weight": 40, "Min": 0, "Max": 0 },
      { "Weight": 45, "Min": 1, "Max": 1 },
      { "Weight": 15, "Min": 2, "Max": 2 }
    ],
    "Rugs": [
      { "At": "Middle", "Weight": 4 },
      { "At": "Entrance", "Weight": 1 }
    ],
    "Lights": [
      { "Item": "standing_light", "Weight": 1 },
      { "Item": "wall_light", "Weight": 9 }
    ],
    "LightCoverage": { "Min": 4, "Max": 10 },
    "Clutter": [
      { "Item": "general_clutter", "Weight": 2 },
      { "Item": "rubble_clutter", "Weight": 1 }
    ],
    "ClutterFullness": { "Min": 5, "Max": 15 }
  },
  "Rooms": [
    {
      "Purpose": "LivingRoom",
      "Count": { "Min": 1, "Max": 1 },
      "OnFloors": { "Min": 0, "Max": 0 },
      "HasEntrance": true,
      "PassThrough": true,
      "AllowStairs": true,
      "ShortSide": { "Min": 6, "Max": 8 },
      "LongSide": { "Min": 6, "Max": 10 },
      "Shapes": ["Rectangle", "LShape"],
      "MinArmWidth": 3,
      "Doors": ["open_doorway"],
      "MaxWindows": 8,
      "WindowSizes": [
        { "Size": 1, "Weight": 10 },
        { "Size": 2, "Weight": 40 },
        { "Size": 3, "Weight": 30 },
        { "Size": 4, "Weight": 20 }
      ],
      "Objects": [
        { "Item": "dining_surface", "Count": { "Min": 1, "Max": 1 }, "Size": { "Min": 2, "Max": 4 },
          "Children": [ { "Item": "single_sitting_spot", "Count": { "Min": 1, "Max": 4 } } ] },
        { "Item": "hearth", "Count": { "Max": 1 }, "Weight": 3, "Size": { "Min": 2, "Max": 3 } },
        { "Item": "double_sitting_spot", "Count": { "Max": 2 }, "Weight": 2 },
        { "Item": "storage", "Count": { "Max": 3 }, "Weight": 3, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "standing_surface", "Count": { "Max": 1 }, "Weight": 1 },
        { "Item": "wall_decoration", "Weight": 2, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 4 } },
        { "Item": "blocking_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
      ],
      "Fullness": { "Min": 25, "Max": 40 },
      "NumberOfRugs": [
        { "Weight": 20, "Min": 0, "Max": 0 },
        { "Weight": 45, "Min": 1, "Max": 1 },
        { "Weight": 35, "Min": 2, "Max": 2 }
      ],
      "Rugs": [
        { "At": "Under", "Item": "dining_surface", "Weight": 5 },
        { "At": "Under", "Item": "standing_surface", "Weight": 2 },
        { "At": "Under", "Item": "double_sitting_spot", "Weight": 3 },
        { "At": "InFrontOf", "Item": "hearth", "Size": { "Min": 4, "Max": 6 }, "Weight": 3 },
        { "At": "Entrance", "Weight": 2 }
      ],
      "Lights": [
        { "Item": "surface_light", "Weight": 3 },
        { "Item": "standing_light", "Weight": 3 },
        { "Item": "wall_light", "Weight": 2 },
        { "Item": "ceiling_light", "Count": { "Max": 1 }, "Weight": 1 }
      ],
      "LightCoverage": { "Min": 4, "Max": 8 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 4 },
        { "Item": "scientific_clutter", "Weight": 2 },
        { "Item": "surface_scientific_clutter", "Weight": 2 },
        { "Item": "surface_food_clutter", "Weight": 2 },
        { "Item": "food_clutter", "Weight": 1 }
      ],
      "ClutterFullness": { "Min": 15, "Max": 30 }
    },
    {
      "Purpose": "Kitchen",
      "Count": { "Min": 1, "Max": 1 },
      "OnFloors": { "Min": 0, "Max": 0 },
      "PassThrough": true,
      "CanHaveExtraEntrance": true,
      "ShortSide": { "Min": 5, "Max": 7 },
      "LongSide": { "Min": 5, "Max": 8 },
      "Shapes": ["Rectangle"],
      "Doors": ["door", "open_doorway"],
      "MaxWindows": 6,
      "WindowSizes": [
        { "Size": 1, "Weight": 40 },
        { "Size": 2, "Weight": 50 },
        { "Size": 3, "Weight": 10 }
      ],
      "Objects": [
        { "Item": "work_spot", "Count": { "Min": 1, "Max": 2 }, "Weight": 2, "Size": { "Min": 2, "Max": 4 } },
        { "Item": "standing_surface", "Count": { "Min": 1, "Max": 2 }, "Weight": 2, "Size": { "Min": 2, "Max": 3 },
          "Children": [ { "Item": "single_sitting_spot", "Count": { "Min": 0, "Max": 2 } } ] },
        { "Item": "storage", "Count": { "Max": 4 }, "Weight": 4, "Size": { "Min": 1, "Max": 3 } },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
      ],
      "Fullness": { "Min": 25, "Max": 45 },
      "Lights": [
        { "Item": "surface_light", "Weight": 3 },
        { "Item": "wall_light", "Weight": 4 }
      ],
      "LightCoverage": { "Min": 4, "Max": 8 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 1 },
        { "Item": "surface_food_clutter", "Weight": 4 },
        { "Item": "food_clutter", "Weight": 3 }
      ],
      "ClutterFullness": { "Min": 15, "Max": 30 }
    },
    {
      "Purpose": "Bedroom",
      "Count": { "Min": 1, "Max": 4 },
      "ScalesEvery": 4,
      "OnFloors": { "Min": 0 },
      "PassThrough": false,
      "CanHaveExtraEntrance": true,
      "ShortSide": { "Min": 5, "Max": 7 },
      "LongSide": { "Min": 5, "Max": 8 },
      "Shapes": ["Rectangle"],
      "Doors": ["door"],
      "MaxWindows": 6,
      "WindowSizes": [
        { "Size": 1, "Weight": 25 },
        { "Size": 2, "Weight": 60 },
        { "Size": 3, "Weight": 15 }
      ],
      "Objects": [
        { "AnyOf": [
            { "Item": "single_sleeping_spot", "Weight": 1,
              "Children": [ { "Item": "bedside_surface", "Count": { "Min": 0, "Max": 1 } } ] },
            { "Item": "double_sleeping_spot", "Weight": 1,
              "Children": [ { "Item": "bedside_surface", "Count": { "Min": 1, "Max": 2 } } ] }
          ],
          "Count": { "Min": 1, "Max": 2 }, "Weight": 1 },
        { "Item": "storage", "Count": { "Max": 2 }, "Weight": 4, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "passable_decoration", "Count": { "Max": 1 }, "Weight": 1, "Size": { "Min": 1, "Max": 4 } }
      ],
      "Fullness": { "Min": 25, "Max": 45 },
      "NumberOfRugs": [
        { "Weight": 40, "Min": 0, "Max": 0 },
        { "Weight": 45, "Min": 1, "Max": 1 },
        { "Weight": 15, "Min": 2, "Max": 2 }
      ],
      "Rugs": [
        { "At": "Under", "Item": "double_sleeping_spot", "Weight": 5 },
        { "At": "Under", "Item": "single_sleeping_spot", "Weight": 4 },
        { "At": "Entrance", "Weight": 1 }
      ],
      "Lights": [
        { "Item": "surface_light", "Weight": 5 },
        { "Item": "standing_light", "Weight": 4 },
        { "Item": "wall_light", "Weight": 1 }
      ],
      "LightCoverage": { "Min": 3, "Max": 6 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 3 },
        { "Item": "surface_scientific_clutter", "Weight": 1 },
        { "Item": "scientific_clutter", "Weight": 1 }
      ],
      "ClutterFullness": { "Min": 10, "Max": 25 }
    },
    {
      "Purpose": "DiningRoom",
      "Count": { "Min": 0, "Max": 1 },
      "OnFloors": { "Min": 0, "Max": 0 },
      "Weight": 3,
      "PassThrough": true,
      "CanHaveExtraEntrance": true,
      "ShortSide": { "Min": 5, "Max": 7 },
      "LongSide": { "Min": 6, "Max": 9 },
      "Shapes": ["Rectangle"],
      "Doors": ["door", "open_doorway"],
      "MaxWindows": 6,
      "WindowSizes": [
        { "Size": 1, "Weight": 10 },
        { "Size": 2, "Weight": 40 },
        { "Size": 3, "Weight": 30 },
        { "Size": 4, "Weight": 20 }
      ],
      "Objects": [
        { "Item": "dining_surface", "Count": { "Min": 1, "Max": 1 }, "Size": { "Min": 3, "Max": 6 },
          "Children": [ { "Item": "single_sitting_spot", "Count": { "Min": 2, "Max": 6 } } ] },
        { "Item": "hearth", "Count": { "Max": 1 }, "Weight": 2, "Size": { "Min": 2, "Max": 3 } },
        { "Item": "storage", "Count": { "Max": 2 }, "Weight": 2, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "wall_decoration", "Weight": 2, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 4 } }
      ],
      "Fullness": { "Min": 30, "Max": 45 },
      "NumberOfRugs": [
        { "Weight": 40, "Min": 0, "Max": 0 },
        { "Weight": 60, "Min": 1, "Max": 1 }
      ],
      "Rugs": [
        { "At": "Under", "Item": "dining_surface", "Weight": 1 }
      ],
      "Lights": [
        { "Item": "surface_light", "Weight": 4 },
        { "Item": "standing_light", "Weight": 1 },
        { "Item": "wall_light", "Weight": 2 },
        { "Item": "ceiling_light", "Count": { "Max": 1 }, "Weight": 1 }
      ],
      "LightCoverage": { "Min": 4, "Max": 8 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 1 },
        { "Item": "surface_food_clutter", "Weight": 3 },
        { "Item": "food_clutter", "Weight": 2 }
      ],
      "ClutterFullness": { "Min": 10, "Max": 25 }
    },
    {
      "Purpose": "Cellar",
      "Count": { "Min": 0, "Max": 4 },
      "OnFloors": { "Max": -1 },
      "Weight": 2,
      "PassThrough": false,
      "ShortSide": { "Min": 4, "Max": 7 },
      "LongSide": { "Min": 4, "Max": 8 },
      "Shapes": ["Rectangle"],
      "Doors": ["door"],
      "MaxWindows": 0,
      "Objects": [
        { "Item": "storage", "Count": { "Min": 1, "Max": 6 }, "Weight": 5, "Size": { "Min": 1, "Max": 3 } },
        { "Item": "standing_surface", "Count": { "Max": 1 }, "Weight": 1, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "blocking_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
      ],
      "Fullness": { "Min": 25, "Max": 45 },
      "Lights": [
        { "Item": "standing_light", "Weight": 1 },
        { "Item": "wall_light", "Weight": 4 }
      ],
      "LightCoverage": { "Min": 0, "Max": 4 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 3 },
        { "Item": "scientific_clutter", "Weight": 1 },
        { "Item": "weapon_clutter", "Weight": 1 },
        { "Item": "rubble_clutter", "Weight": 2 }
      ],
      "ClutterFullness": { "Min": 20, "Max": 35 }
    },
    {
      "Purpose": "Attic",
      "Count": { "Min": 0, "Max": 1 },
      "OnFloors": { "Min": 1 },
      "TopFloorOnly": true,
      "PrefersLadder": true,
      "Weight": 2,
      "PassThrough": false,
      "ShortSide": { "Min": 5, "Max": 8 },
      "LongSide": { "Min": 5, "Max": 10 },
      "Shapes": ["Rectangle"],
      "Doors": ["door"],
      "MaxWindows": 2,
      "WindowSizes": [
        { "Size": 1, "Weight": 75 },
        { "Size": 2, "Weight": 25 }
      ],
      "Objects": [
        { "Item": "storage", "Count": { "Max": 4 }, "Weight": 5, "Size": { "Min": 1, "Max": 3 } },
        { "Item": "single_sleeping_spot", "Count": { "Max": 1 }, "Weight": 1 },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 4 } },
        { "Item": "blocking_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
      ],
      "Fullness": { "Min": 15, "Max": 35 },
      "Lights": [
        { "Item": "standing_light", "Weight": 3 }
      ],
      "LightCoverage": { "Min": 0, "Max": 4 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 3 },
        { "Item": "scientific_clutter", "Weight": 1 },
        { "Item": "weapon_clutter", "Weight": 1 },
        { "Item": "rubble_clutter", "Weight": 2 }
      ],
      "ClutterFullness": { "Min": 20, "Max": 35 }
    },
    {
      "Purpose": "Storage",
      "Count": { "Min": 0 },
      "OnFloors": { "Min": 0 },
      "Weight": 2,
      "PassThrough": false,
      "CanHaveExtraEntrance": true,
      "ShortSide": { "Min": 4, "Max": 6 },
      "LongSide": { "Min": 4, "Max": 7 },
      "Shapes": ["Rectangle"],
      "Doors": ["door"],
      "MaxWindows": 0,
      "Objects": [
        { "Item": "storage", "Count": { "Min": 1, "Max": 6 }, "Weight": 6, "Size": { "Min": 1, "Max": 3 } },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "blocking_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
      ],
      "Fullness": { "Min": 30, "Max": 50 },
      "Lights": [
        { "Item": "standing_light", "Weight": 1 },
        { "Item": "wall_light", "Weight": 4 }
      ],
      "LightCoverage": { "Min": 0, "Max": 4 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 3 },
        { "Item": "scientific_clutter", "Weight": 1 },
        { "Item": "weapon_clutter", "Weight": 1 },
        { "Item": "rubble_clutter", "Weight": 2 }
      ],
      "ClutterFullness": { "Min": 20, "Max": 35 }
    },
    {
      "Purpose": "Hall",
      "Count": { "Min": 0, "Max": 1 },
      "OnFloors": { "Min": 0 },
      "Weight": 1,
      "IsHall": true,
      "PassThrough": true,
      "CanHaveExtraEntrance": true,
      "AllowStairs": true,
      "ShortSide": { "Min": 6, "Max": 8 },
      "LongSide": { "Min": 6, "Max": 10 },
      "Shapes": ["Rectangle"],
      "Doors": ["open_doorway"],
      "MaxWindows": 6,
      "WindowSizes": [
        { "Size": 1, "Weight": 10 },
        { "Size": 2, "Weight": 40 },
        { "Size": 3, "Weight": 30 },
        { "Size": 4, "Weight": 20 }
      ],
      "Objects": [
        { "Item": "standing_surface", "Count": { "Max": 2 }, "Weight": 1 },
        { "Item": "single_sitting_spot", "Count": { "Max": 4 }, "Weight": 3 },
        { "Item": "double_sitting_spot", "Count": { "Max": 3 }, "Weight": 2 },
        { "Item": "hearth", "Count": { "Max": 1 }, "Weight": 2, "Size": { "Min": 2, "Max": 3 } },
        { "Item": "storage", "Count": { "Max": 3 }, "Weight": 2, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "wall_decoration", "Weight": 3, "Size": { "Min": 1, "Max": 2 } },
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 4 } },
        { "Item": "blocking_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 2 } }
      ],
      "Fullness": { "Min": 25, "Max": 40 },
      "NumberOfRugs": [
        { "Weight": 20, "Min": 0, "Max": 0 },
        { "Weight": 45, "Min": 1, "Max": 1 },
        { "Weight": 35, "Min": 2, "Max": 2 }
      ],
      "Rugs": [
        { "At": "Under", "Item": "standing_surface", "Weight": 5 },
        { "At": "Under", "Item": "double_sitting_spot", "Weight": 3 },
        { "At": "InFrontOf", "Item": "hearth", "Size": { "Min": 4, "Max": 6 }, "Weight": 3 },
        { "At": "Entrance", "Weight": 2 }
      ],
      "Lights": [
        { "Item": "surface_light", "Weight": 1 },
        { "Item": "standing_light", "Weight": 2 },
        { "Item": "wall_light", "Weight": 4 },
        { "Item": "ceiling_light", "Count": { "Max": 1 }, "Weight": 1 }
      ],
      "LightCoverage": { "Min": 4, "Max": 8 },
      "Clutter": [
        { "Item": "general_clutter", "Weight": 3 },
        { "Item": "surface_scientific_clutter", "Weight": 2 },
        { "Item": "surface_food_clutter", "Weight": 2 },
        { "Item": "scientific_clutter", "Weight": 1 },
        { "Item": "food_clutter", "Weight": 1 }
      ],
      "ClutterFullness": { "Min": 10, "Max": 25 }
    },
    {
      "Purpose": "SecretRoom",
      "Count": { "Min": 0 },
      "OnFloors": {},
      "IsSecret": true,
      "PassThrough": false,
      "ShortSide": { "Min": 3, "Max": 4 },
      "LongSide": { "Min": 3, "Max": 4 },
      "Shapes": ["Rectangle"],
      "Doors": ["secret_door"],
      "MaxWindows": 0,
      "Objects": [
        { "Item": "storage", "Count": { "Min": 1, "Max": 2 }, "Weight": 1 },
        { "Item": "standing_surface", "Count": { "Max": 1 }, "Weight": 1 }
      ],
      "Fullness": { "Min": 15, "Max": 35 },
      "Lights": [
        { "Item": "surface_light", "Weight": 2 },
        { "Item": "wall_light", "Weight": 3 }
      ],
      "LightCoverage": { "Min": 0, "Max": 6 },
      "Clutter": [
        { "Item": "scientific_clutter", "Weight": 1 },
        { "Item": "weapon_clutter", "Weight": 1 },
        { "Item": "evil_clutter", "Weight": 1 }
      ],
      "ClutterFullness": { "Min": 20, "Max": 35 }
    }
  ]
}
```

</details>
