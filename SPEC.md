# Room Generator: Phase 0 Spec

A .NET 10 class library that turns a seed and JSON settings into OpenRaster (`.ora`) maps of rooms, dungeons and houses for a DnD-style game. A console app is used for testing.

Items marked **(proposed)** have not been discussed yet and are open to change.

## 1. Core rules

- One pixel is one 5×5 ft grid square.
- **All sizes are without walls.** A size only counts usable squares, and a wall is a line with no width of its own. This is true for rooms, hallways, corridors and the whole map. A 7×9 room has 7×9 usable squares and is a 7×9 image, and two rooms that are 6 wide fit side by side in a map that is 12 wide.
- **Every room and hallway has its own walls.** Its outermost squares are its wall squares. The wall itself is only a thin line on their outer edge, so these squares are usable and count in the size. Two rooms side by side have two wall squares between them, and the wall is the line where these meet.
- Doors are in the wall squares too. A door between two rooms takes one square in each of them.
- One item has one flat color. There is no shading, blending or facing information.
- The image must be readable on its own, because artists may draw the same files by hand. The manifest (section 7) is an optional extra.
- The same seed, settings, rule files and library version always give identical pixels.
- The code never checks for a type or room name such as `Village` or `Bedroom`. Anything that differs between types is a setting in the type file.
- The library has no Godot dependency. Its only package is Newtonsoft.Json.

## 2. Entry points

| Entry point | Takes | Does |
|---|---|---|
| 1 | Seed, JSON string | Deserializes the JSON into `GenerationSettings` and calls entry point 2 |
| 2 | Seed, `GenerationSettings` object | Generates and returns the result |

Both also need the path to the rules folder (section 9). If the folder is not there, that is an error and nothing is generated. The library never looks for the folder itself.

The library works on a copy of the settings. It never changes the caller's object, so the same object can be used for the next seed.

The seed is a 64-bit integer (`long`). The library never creates one; the caller supplies it. The console app generates a random one for testing.

The result is held in memory. It contains:

- the map: its width and height, and its floors by number (section 6, "Layers of a floor")
- the settings as they were passed in
- the resolved settings, with every rolled value filled in
- warnings, such as required objects that did not fit

The console app makes the `.ora` files from this result and the colors in `Objects.json`, and writes everything to disk. A consumer that stays in code uses the map directly.

## 3. GenerationSettings

The main JSON, which says what to generate. How each type looks and what it contains is defined in the type files (section 9).

If a value is present, it is used. If it is not set, it takes the fixed default below, or is rolled from the seed if there is no fixed default.

"Not set" means:

- **Enums:** missing, `null` or `None`. Every enum has a `None` value.
- **`Type` and `RoomPurpose`:** missing, `null`, empty or `"None"`. These are strings, because their values come from the type files.
- **Numbers:** missing, `null` or negative.
- **`BottomFloor`, `TopFloor` and `LargestFloorLevel`:** missing or `null` only, because a negative floor number is a real value.
- **`HiddenFloors`:** missing or `null` only, because an empty list means that there are none.

| Field | Values | If not set | Used by |
|---|---|---|---|
| `Scope` | Map, Room | Room if `RoomPurpose` is set, otherwise Map | all |
| `Type` | name of a type file, such as `"Village"` | rolled from all type files; the same happens if no file has that name | all |
| `RoomPurpose` | a purpose defined in the type file | rolled | Room |
| `Shape` | Rectangle, LShape, Round, Cave | rolled | Room |
| `HorizontalSize` | 3 or more | rolled by purpose | Room |
| `VerticalSize` | 3 or more | rolled by purpose | Room |
| `NumberOfRooms` | 1 or more, for all floors together | rolled by type | Map |
| `NumberOfSecretRooms` | 0 or more, on top of `NumberOfRooms` | rolled by type | Map |
| `NumberOfSecretPaddings` | 0 or more. The map can get extra ones (section 10) | rolled by type | Map |
| `NumberOfFloorSecrets`, `NumberOfWallSecrets` | 0 or more, for the whole map (section 10, "Placing secrets") | rolled by type | Map |
| `MapHorizontalSize` | the most the map may be wide, without walls; it can come out smaller | worked out from the rooms (section 10) | Map |
| `MapVerticalSize` | the most the map may be high, without walls; it can come out smaller | worked out the same way | Map |
| `ConnectionType` | Corridor, Adjacent | rolled from the types the type file lists | Map |
| `MaxCorridorWidth` | 1 or more; takes the place of the `Max` of `CorridorWidth`, and lowers its `Min` if needed | taken from the type file | Map, on floors with Corridor |
| `FloorShape` | Rectangle, LShape, TShape, UShape | rolled | Map, on floors with Adjacent |
| `BottomFloor` | the lowest normal floor: 0 or negative. An extra floor can be below it | rolled by type | Map |
| `TopFloor` | the highest normal floor: 0 or positive. An extra floor can be above it, such as an attic | rolled by type | Map |
| `HiddenFloors` | list of floor numbers: the one just below `BottomFloor`, the one just above `TopFloor`, or both. An empty list means none | rolled with the secret rooms (section 10) | Map |
| `SecretExit` | true or false. If true, the map has a hidden floor below the others, with a secret exit (section 10) | false | Map |
| `LargestFloorLevel` | any floor number | taken from the type file | Map |
| `PixelSize` | 1 or more | 70 | passed to the manifest only |

Fields that the scope does not use are ignored.

`Scope` is looked at first. There is no separate scope for houses and dungeons, because `ConnectionType` decides how a map is built.

**Floors:** floor 0 is the ground floor, negative floors are underground, and the number of normal floors is `|BottomFloor| + TopFloor + 1`. A map can have one extra floor right above and one right below them, also if the caller set both fields (section 10, "Extra floors").

| BottomFloor | TopFloor | Normal floors | Total |
|---|---|---|---|
| 0 | 0 | 0 | 1 |
| 0 | 2 | 0, 1, 2 | 3 |
| -2 | 0 | -2, -1, 0 | 3 |
| -1 | 1 | -1, 0, 1 | 3 |

Values set here always win over the type file. For example, Village only rolls `Adjacent`, but it uses `Corridor` if the settings ask for it. Example:

```json
{
  "Scope": "Room",
  "Type": "Village",
  "RoomPurpose": "LivingRoom",
  "HorizontalSize": 7,
  "VerticalSize": 9
}
```

**Errors and warnings**

Settings that can be checked right away give an `ArgumentException`. If a map cannot be planned, the error is a `MapPlanningException`. It names the step that failed, and holds the original error. The library does not try again on its own: the caller decides, and passes a new seed.

- Error: a rules folder that does not exist.
- Error: a type that does not support the scope.
- Error: a size of zero, or one too small for the required furniture or the requested shape.
- Error: a map size that can never fit the rooms (section 10, "Checking the settings").
- Error: a floor range set by the caller that leaves out a floor a required room needs. The error names the room and the floor. This includes secret rooms, if the caller set their number.
- Error: fewer rooms than floors.
- Error: rooms that do not fit on any floor, even at their smallest.
- Error: a `NumberOfRooms` lower than the rooms the type file requires.
- Error: a positive `BottomFloor` or a negative `TopFloor`.
- Error: a `SecretExit` with a `NumberOfSecretRooms` of 0, or with `HiddenFloors` that has no floor below the others.
- Error: a `LargestFloorLevel` outside the `BottomFloor` and `TopFloor` set by the caller.
- Warning: a secret padding that did not fit is left out.
- Warning: a rolled secret room is left out, because the caller set floors where it cannot go.
- Warning: a room in the type file can be smaller than the smallest room (section 10, "Smallest room"). The warning names the room and the size used instead.
- Warning: no room on floor 0 has `HasEntrance`, so another room got the way in.
- Warning: floor 0 has fewer extra ways in than the `Min` of `ExtraEntrances`.
- Warning: a ladder is in a dead end, because there was no other place for it.
- Warning: a part of a floor was cut off, so the shape of that floor can be irregular.
- Warning: a required object that did not fit is left out. Optional objects are skipped without a warning.
- Warning: the map has fewer floor or wall secrets than wanted, because there is no place for more.
- Warning: a `RoomPurpose` that the type does not define is rolled instead.
- If the size is given but the purpose is not, only purposes that fit that size are rolled.

## 4. Layers

Bottom to top. All eight exist in every file, even when empty.

| Layer | Contains |
|---|---|
| `architecture` | Floors, walls, doors and terrain. Each square is exactly one of these |
| `stairs` | Stairs and ladders. The wall or floor they stand on is on the layer below |
| `secrets` | Secret niches in the floor and in walls. Furniture and wall decorations can cover them |
| `rugs` | Rugs on the floor. Furniture can stand on them |
| `wallitems` | What is on a wall: windows and wall decorations. The wall is on the layer below, and furniture can stand on the same square |
| `furniture` | Everything placed in a room, including decorations |
| `clutter` | Small items on a surface or on the floor |
| `lighting` | Light sources |

`traps`, `enemies` and `loot` are reserved names for later. Readers should ignore layers they do not know.

A pixel that is transparent on every layer is empty space outside the map.

There is no wall or floor pixel under a door, because the architecture layer holds one thing per square. Stairs have their own layer, because they stand on wall squares, and the consumer needs to know that there is a wall.

## 5. Items and colors

A pixel says what a thing is for, not what it is. The consumer picks an asset that suits the type of place, so a sleeping spot can be a bed in a house, straw in a barn or a sleeping bag in a crypt. Materials such as wood and stone are also left to the consumer.

Colors are unique across all layers. Readers must match exact RGB values. The examples are suggestions, not rules.

| Layer | ID | Color | Examples |
|---|---|---|---|
| architecture | outside_wall | `#3C3C3C` | wall that borders the empty space around the floor |
| architecture | inside_wall | `#6E6E6E` | every other wall |
| architecture | solid_floor | `#A8A8A8` | planks, stone tiles |
| architecture | difficult_floor | `#8B6B4A` | mud, broken tiles; slows movement |
| wallitems | window | `#5AC8FA` | |
| wallitems | broken_window | `#2F7FA8` | |
| wallitems | battlement | `#A39BD0` | opening in a wall for shooting through |
| architecture | door | `#FF8C00` | |
| architecture | double_door | `#C65D00` | |
| architecture | gate | `#7A3300` | |
| architecture | open_doorway | `#FFCBA4` | archway, missing door |
| architecture | secret_door | `#FF0090` | looks like a wall until found |
| architecture | secret_exit | `#B000FF` | looks like a wall until found; leads to the next location, not to a room |
| architecture | bridge | `#D2A45A` | floor over water or a chasm |
| stairs | stairs_up_entrance | `#0050FF` | first step, where you step on to go up |
| stairs | stairs_up_middle | `#7DA2FF` | the rest of these stairs |
| stairs | stairs_down_entrance | `#001E8C` | first step, where you step on to go down |
| stairs | stairs_down_middle | `#5B6BB8` | the rest of these stairs |
| stairs | ladder_up | `#00C8B4` | |
| stairs | ladder_down | `#006E64` | |
| stairs | secret_ladder_up | `#00FF6A` | looks like a ceiling until found |
| stairs | secret_ladder_down | `#5C4A00` | trapdoor; looks like a floor until found |
| secrets | floor_secret | `#00FF00` | something hidden under the floor |
| secrets | wall_secret | `#3D00B8` | something hidden in the wall, such as a safe behind a painting |
| rugs | rug | `#C0FFC0` | under a bed or table, along a hallway, or a doormat |
| architecture | pillar | `#64748B` | |
| architecture | water | `#3A86FF` | |
| architecture | chasm | `#120A1F` | |
| furniture | single_sleeping_spot | `#2ECC40` | bed, straw, sleeping bag |
| furniture | double_sleeping_spot | `#1E9E30` | double bed |
| furniture | giant_sleeping_spot | `#0F6B1E` | king's bed |
| furniture | single_sitting_spot | `#FF69B4` | chair, stool, log |
| furniture | double_sitting_spot | `#C2337F` | bench, couch, pew |
| furniture | standing_surface | `#B5482A` | table, desk, shop counter |
| furniture | dining_surface | `#9ACD32` | the table that people eat at |
| furniture | bedside_surface | `#9C5FFF` | nightstand |
| furniture | storage | `#FFC107` | chest, wardrobe, barrels |
| furniture | work_spot | `#78303C` | stove, anvil, loom |
| furniture | hearth | `#FF3B1F` | fireplace |
| furniture | centerpiece | `#E040FB` | altar, throne, statue |
| furniture | burial_spot | `#6A1B9A` | coffin, sarcophagus |
| furniture | passable_decoration | `#00FFFF` | buckets, small things on the floor |
| furniture | blocking_decoration | `#008B8B` | spinning wheel, broken column |
| wallitems | wall_decoration | `#7FFFD4` | painting, banner, animal hide |
| clutter | general_clutter | `#B8C480` | plates, tools, vases |
| clutter | weapon_clutter | `#8FA3B8` | knives, swords |
| clutter | scientific_clutter | `#1976D2` | scrolls, books |
| clutter | food_clutter | `#F4A6A0` | bread, leftovers |
| clutter | evil_clutter | `#8E0038` | bones, pentagrams |
| clutter | rubble_clutter | `#6B7B3A` | broken glass, stones |
| clutter | surface_scientific_clutter | `#197693` | open book or scroll on a table |
| clutter | surface_food_clutter | `#EF8D86` | plate or leftovers on a table |
| lighting | standing_light | `#FFFF00` | floor lamp, campfire, brazier |
| lighting | surface_light | `#FFF59D` | table lamp, candle |
| lighting | wall_light | `#C6FF00` | torch |
| lighting | ceiling_light | `#FFFFFF` | chandelier |

A passable decoration is usually a larger object that was put there on purpose. Clutter is smaller, loose or messy. The two `surface_` kinds are always on a table and all others always on the floor, so the consumer can choose fitting items for each.

The type name is in the manifest. For hand-made images without a manifest, the consumer has to know the type some other way.

The cheat sheet will be generated from `Objects.json` (section 9), which the library also uses, so the two cannot drift apart.

## 6. File format

Each `.ora` follows the OpenRaster layout: `mimetype`, `stack.xml`, `data/*.png`, `mergedimage.png` and `Thumbnails/thumbnail.png`.

- Layers are 8-bit RGBA. Alpha is always 0 or 255.
- We write every layer at full canvas size with offset 0,0. Art programs may crop layers when saving, so readers should respect the `x` and `y` offsets in `stack.xml`.
- Readers should use the separate layers, not `mergedimage.png`, where upper layers hide lower ones.

### Layers of a floor

Each floor of the result has:

- **Layers:** a dictionary with the layer as key. The value is another dictionary, from position to item ID. So a square has at most one item in each layer, and a door replaces the wall on its square. Every floor has all eight layers, even when one is empty.
- **Rooms:** the name and all squares of each room and hallway, wall squares too. Secret rooms are listed too, paddings are not. No square is in two rooms.

Each generation step adds its own items when it is finished:

| Step | Adds |
|---|---|
| Map plan | architecture: walls, then floors, then doors. Then the stairs and ladders on stairs |
| Windows | wallitems: the windows. The wall below them stays |
| Furniture | furniture, and the wall decorations on wallitems |
| Rugs | rugs |
| Lights | lighting |
| Clutter | clutter |
| Secrets | secrets |

The console app also saves the map as `dictionary.json` next to the images, so the consumer can see the model and write code for it. It can be read back into the same classes with Newtonsoft.Json. A position is written as `"x, y"`.

The map plan stays internal. The steps still need it, because it knows more, such as which squares belong to the same table.

### Drawing

The color of an item is looked up in `Objects.json` when a file is written.

All layers are drawn by the same loop, from bottom to top, and nothing in it is made for one layer. An empty layer is saved as an empty image. A room file uses the same layers, but only the squares of its room.

The exporter is in the console app for now, and uses only the result and `Objects.json`. Whether it moves into the library is decided later. It must not need a package or Windows.

### Files per scope

| Scope | Files |
|---|---|
| Room | `room.ora` |
| Map | For every floor: `floor_0_full.ora`, `floor_0_architecture.ora`, `floor_0_preview.png`, and one file for each room and hallway with its name (section 10, "Room names"): `floor_0_Bedroom1.ora`, `floor_0_Kitchen1.ora`, ... |

The number after `floor_` is the floor number, so the first underground floor is `floor_-1_full.ora`. The names are the same when there is only one floor.

Every run also returns `manifest.json` and two settings files: `GenerationSettings.input.json`, exactly as passed in by the caller, and `GenerationSettings.resolved.json`, with every field filled in.

- **Full map:** all layers filled in.
- **Architecture map:** the same map with only the `architecture`, `stairs` and `wallitems` layers filled in, because the windows are on `wallitems`. The other layers exist but are empty.

Both are always generated, and the consumer decides which to use.

**Preview:** the whole floor as a normal PNG with all layers on top of each other, and each square enlarged to 32×32 pixels. It is only for people to look at.

Each room file is an exact cut-out of its floor's full map. Pixels belonging to a neighboring room are left transparent. Corridors and secret padding appear only on the two floor maps. Secret rooms and hallways get their own file like any other room.

## 7. Manifest

Not built yet. The consumer first looks at the images, and then we decide what it needs.

Holds only what pixels cannot show:

- library version, seed and `PixelSize`
- the type name that was used, and a checksum of its type file and of `Objects.json`
- each floor: number and the names of its two map files
- each room: its name (section 10, "Room names"), file name, purpose, whether it is secret, floor number, and its position and size on the full map
- each secret padding: floor number, position and size
- each door, double door, gate, open doorway or secret door: floor number, position, and the rooms, corridor, hallway or outside it connects
- each staircase or ladder: floor number, position and the floor it leads to

## 8. Shapes and placement

### Shapes

- **Fixed:** the item always has the listed size and may be rotated by 90°.
- **Continuous:** all pixels of one color that touch side by side in the same room are one object, in any shape. One pixel of `standing_surface` is a small table, two are always one table, and an L-shape can be a shop counter. Diagonal contact does not count, and neither does an object in the next room, on the other side of the wall. The type file sets how many pixels an object may have.

### Architecture and stairs

| ID | Shape | Can be walked on |
|---|---|---|
| solid_floor, difficult_floor | any area | yes |
| outside_wall, inside_wall, water, chasm | any area | no |
| bridge | any area; does not have to touch walls or other floors | yes |
| window, broken_window, battlement | 1×1 to 1×4, in line with the wall | no |
| door, open_doorway, secret_door, secret_exit | 1×1, in a wall | yes |
| double_door | 1×2, in line with the wall | yes |
| gate | 1×4, in line with the wall | yes |
| stairs_up_entrance, stairs_down_entrance | 1×1, one for each square of the width | yes |
| stairs_up_middle, stairs_down_middle | any area, behind the entrances | yes |
| ladder_up, ladder_down, secret_ladder_up, secret_ladder_down | 1×1 | yes |
| pillar | 1×1 | no |
| floor_secret, wall_secret | 1×1 | changes nothing |
| rug | a rectangle | changes nothing |

**Stairs** are read like a table: entrance and middle squares of one direction that touch are one staircase. Straight stairs have a row of entrances at one short end, as wide as the stairs, and the middle behind it. Turning stairs are an L of three squares, with the entrance at one end of it. A spiral staircase is a 2×2 square with one entrance and three middle squares. Stairs of 2×2 have two entrances, so the two are never mixed up.

### Furniture

| ID | Shape | Likes and dislikes | Open front | Blocks movement |
|---|---|---|---|---|
| single_sleeping_spot | 1×2 | touches_wall 100, corner 2, hearth -2, all sleeping spots -3 | no | yes |
| double_sleeping_spot | 2×2 | touches_wall 100, corner -2, hearth -2, all sleeping spots -3 | no | yes |
| giant_sleeping_spot | 3×3 | touches_wall 100, corner 2, hearth -2, all sleeping spots -3 | no | yes |
| single_sitting_spot | 1×1 | dining_surface 4, standing_surface 4, hearth 2, wall 1, single_sitting_spot -2 | no | yes |
| double_sitting_spot | 1×2 | hearth 3, standing_surface 2, centerpiece 2, wall 1, dining_surface -3 | no | yes |
| standing_surface | continuous | all sleeping spots 3, work_spot 2, wall -1 | no | yes |
| dining_surface | continuous | middle 10, wall -1 | no | yes |
| bedside_surface | 1×1 | wall 1, bedside_surface -2. Placed as a child of a bed (section 9) | no | yes |
| storage | continuous | wall 100, storage 2, corner 1, window -1 | yes | yes |
| work_spot | continuous | back_to_wall 100, wall -5, standing_surface 2, hearth 2, window 1 | yes | yes |
| hearth | continuous | wall 100, window -3, all sleeping spots -2 | yes | yes |
| centerpiece | continuous | middle 10 | no | yes |
| burial_spot | 1×2 | none yet | no | yes |
| passable_decoration | continuous | hearth 2, all sleeping spots -2, wall -1 | no | no |
| blocking_decoration | continuous | corner 2, wall 1, window -1 | no | yes |
| wall_decoration | continuous | none; hangs on a wall, never in a corner or at a window | no | no |

**Likes and dislikes** are one list per object, with a name and a number. They belong to the object; a square only knows what is near it. For every place, the numbers are added up over all squares the object would cover, and the place with the highest sum wins. All places that are compared have the same number of squares.

| Name | Counts |
|---|---|
| `wall` | for each wall square it stands on |
| `touches_wall` | once, if any square is a wall square. Beds use this, so that they can also stand with only the head at the wall |
| `back_to_wall` | once, if one of the longest sides lies fully against a wall. Work spots use this instead of `wall`, which would make them as long as possible. Together with `wall` -5, a work spot of 4 squares is 2×2 where that fits, and stays out of corners |
| `middle` | once: 1 in the middle of the room, and less in even steps towards its walls. Width and height count half each. Half a square off still counts as the middle, because an even and an odd size never line up. In a room that is not a rectangle, it is the middle of the largest rectangle inside it. A negative number is ignored: to keep something away from the middle, let it like `wall` |
| `corner` | for each wall square where two walls meet |
| `window` | for each square with a window. It is also a wall square |
| an object ID | for each square near such an object: all points directly beside it, half two steps away, so with one square in between or diagonally, none further away |

"Beside" means sharing a side, never diagonal, and always inside the same room. A door square is not a wall, but a secret door or secret exit counts as one, because it has `LooksLikeWall` in `Objects.json`. A square counts once for each kind of object, however many of that kind are near it.

There is no separate "must": 100 is large enough to win whenever there is such a place. If there is none, the object stands somewhere else, which is rare and looks like a quirk of the people who live there. Only objects that hang on a wall have a fixed rule: without a place on a wall, they are left out.

**Open front:** the squares in front of the object, away from its wall, must be open when it is placed. Afterwards only things that do not block movement can go there. The back is the side that lies fully against a wall, and the front is the side opposite. So a storage of three squares in a corner has its long side at the wall as its back, not its short end. The consumer can read the front from the image with the same rule. Only a square object in a corner has two such sides, and then either can be its back. If no side lies fully against a wall, the front is away from any wall it touches, and without a wall it can be any side.

The numbers are a first guess, to be tuned with real rooms.

### Clutter

Every piece of clutter is one pixel and never blocks movement. Two pieces can be next to each other.

| ID | Placed on | Likes and dislikes |
|---|---|---|
| general_clutter, weapon_clutter, rubble_clutter | floor | wall 1, clutter -3 |
| scientific_clutter | floor | standing_surface 2, dining_surface 2, bedside_surface 2, wall 1, clutter -3 |
| food_clutter | floor | standing_surface 2, dining_surface 2, clutter -3 |
| evil_clutter | floor | standing_surface 1, dining_surface 1, bedside_surface 1, both sitting spots 1, wall 1, clutter -3 |
| surface_scientific_clutter | standing_surface, dining_surface or bedside_surface | none |
| surface_food_clutter | standing_surface or dining_surface | none |

`clutter` stands for any clutter on the floor, of the same or another kind. It spreads the pieces out. Clutter on tables does not count for it. The distances count as for furniture.

### Lights

| ID | Shape | Placed on | Likes and dislikes | Blocks movement |
|---|---|---|---|---|
| standing_light | 1×1 | empty floor | corner 2, double_sitting_spot 1, single_sitting_spot -1, all sleeping spots -2 | yes |
| surface_light | 1×1 | standing_surface, dining_surface or bedside_surface | all sleeping spots 2, work_spot 2 | no |
| wall_light | 1×1 | wall square, also above furniture, never in a corner or at a window | wall_middle 2 | no |
| ceiling_light | 1×1 | above anything inside the room, except stairs and ladders | middle 100, dining_surface 2, standing_surface 2, wall -2 | no |

The likes work like those of furniture, with one more name. `wall_middle` counts 1 in the middle of a free stretch of wall, and less in even steps towards its ends. A stretch is a row of squares along one wall, inside one zone (section 10, "Placing lights"), where a wall light can go. So corners, doors, windows and everything a wall light cannot share a square with end it. If a stretch has two middle squares, both count 1.

For a ceiling light, being directly above an object counts double, so 2 instead of 1. A ceiling light that likes `middle` only gets the place it likes best in the whole room (section 10, "Placing lights").

The library does not know how bright a light is: a candle and a lamp are both a `surface_light`. The consumer decides that, and which lights are on.

Wall lights and wall decorations are on a wall square of their own room, so it is clear which room they belong to. They hang above the floor, so the marks for furniture (section 10) do not matter for them, and they do not change any: furniture can stand below them. A wall square holds only one thing that hangs there: a window, a wall decoration or a wall light. They never hang at a door, except a secret one.

### Rules

1. Every square of a door, double door, gate or open doorway stays empty. On the wall squares next to a door, double door or gate, only things that do not block movement are allowed, so the door has space to open to either side, in both rooms. The squares next to an open doorway can be used. On a secret door or secret exit, passable decorations, wall decorations, wall lights and clutter are allowed, so they can hide it. The open square in front of each entrance of a staircase also stays empty, and one square beside each ladder.
2. Every door, staircase and ladder, secret ones included, can be reached from every other one on the same floor without crossing anything that blocks movement. Movement is in four directions.
3. All open squares of a room are connected, and every piece of furniture has at least one of them beside it. Things that hang on a wall or the ceiling do not need one.
4. Two separate objects of the same ID never touch side by side, except fixed 1×1 items such as single sitting spots. This keeps the image readable without shading.
5. Clutter and a surface light never share a pixel.
6. Furniture, clutter and lights are only placed on `solid_floor`, `difficult_floor` and wall squares. Solid wall that belongs to no room is never used.
7. The number of lights depends on the size of the room and its `LightCoverage` (section 9). A hearth counts as a light, because it has `GivesLight` in `Objects.json`. Two lights are never less than 3 squares apart.
8. Windows are never in corners. A door is only in a corner if there is no other place for it, only next to stairs or a ladder if the only other places are in corners, and doors of any kind are never directly next to each other.
9. A single room has at least one door. Windows appear only in types that allow them, and never underground.
10. A door on a full map that borders empty space or the edge of the image leads outside, except a `secret_exit`. There is no separate entrance color.
11. A closed area of floor with no door, stairs or ladder of any kind is secret padding.

The tables in this section are stored in `Objects.json`. The numbered rules are part of the library.

## 9. TypeRules

Each type is one JSON file, loaded into a `TypeRules` class. Adding a type, such as a fortress, means adding `Fortress.json`. The library does not need rebuilding.

### Files

```
Rules/
  Objects.json
  Types/
    Default.json
    NobleHouse.json
    Village.json
    Crypt.json
```

- **`Types/*.json`:** one file per type. The file name without `.json` is the type name used in `GenerationSettings`.
- **`Objects.json`:** shared by all types. It holds the color and layer of every ID in section 5, and its shape and placement from section 8. Keeping it in one place gives each color a single meaning in every type.

New furniture, clutter and lights can be added without a rebuild: add the item to `Objects.json`, then use its ID in the type file. The consumer has to learn the new color. Before adding one, check whether an existing ID already covers its purpose. New architecture and new parts of stairs need a rebuild.

### Which file is loaded

| `Type` in GenerationSettings | Result |
|---|---|
| Matches a file in `Rules/Types` | That file |
| Not set, or matches no file | One file is rolled from all files in the folder, `Default.json` included |
| No files in the folder | Exception |

- Names ignore upper and lower case.
- Rolling a file gives no warning. The manifest and the resolved settings say which type was used.
- Files are read again on every run, so edits apply without a restart.
- A file is used as it is. Missing fields are not filled in or checked, and keep the default value of their property. JSON that cannot be read gives the error from Newtonsoft.Json.
- The roll does not look at `Scopes`. If the rolled type does not support the scope, that is an error (section 3).
- A missing `Objects.json` is an exception. The library has no built-in copies of any rule file.
### What needs a rebuild

Type files change content, sizes and counts. A new way of building the map does not fit in a file. `Generator` names the algorithm to use: `Rooms` for everything in this spec, and later `Terrain` for Forest.

### Fields

| Field | Meaning |
|---|---|
| `Generator` | `Rooms` |
| `Scopes` | Scopes this type supports |
| `NumberOfRooms` | Groups of room counts, each with a `Weight`, `Min` and `Max`. A group is picked by weight, then a count inside it |
| `NumberOfSecretRooms`, `NumberOfSecretPaddings` | Groups in the same format. If left out or empty, the standard chances are used (section 10, "Secret rooms and padding"). For none, use a group from 0 to 0 |
| `NumberOfFloorSecrets`, `NumberOfWallSecrets` | Groups in the same format, for the secret niches of the whole map. If left out or empty, there are none (section 10, "Placing secrets") |
| `CorridorWidth` | Range for how wide corridors are, without walls. A missing `Min` means 1, and a missing `Max` means the same as `Min` |
| `HallwayWidth` | Range for how wide hallways are, without walls. At least 2. A hallway with stairs in it is made wide enough for them. Empty means no hallways. `Adjacent` floors work better with them ([known issues](KNOWN_ISSUES.md)) |
| `PreferHallways` | How a floor that needs a way through gets one: `true` adds a hallway, `false` turns an optional room into a hall. `false` if left out (section 10) |
| `MinRoomsForHallway` | An `Adjacent` floor with at least this many rooms gets a hallway or hall, and with `PreferHallways` always a hallway; left out means room count alone never adds one. Dead ends can still require one (section 10) |
| `BottomFloor`, `TopFloor` | Ranges for the lowest and the highest normal floor. Extra floors are not counted |
| `UpperFloorSize` | How much space the rooms of an upper floor should need, in percent of those on the floor below it (section 10, "Sharing rooms by space"). A missing end means the same as the other one. 60 to 90 if left out |
| `LargestFloorLevel` | The number of the largest floor (section 10). 0 if left out |
| `LengthToWidth` | How many times longer than wide a rolled map is, whichever side is longer. A missing end means no limit |
| `RoomCoverage` | How much of the largest floor its rooms cover, in percent, if it uses `Corridor`. The floor stops shrinking once it is reached. Low means far apart; empty means as close together as the rooms and corridors allow. A `Min` of 0 is the same as leaving it out. To get sparse maps, set a `Min` above 0: with only a `Max`, that coverage is used |
| `FloorShapes`, `ConnectionTypes` | Values that can be rolled. One value means it is always used; empty means any |
| `UndergroundConnectionTypes` | The same for floors below 0; empty means they match the other floors |
| `FloorLinks` | The kinds of stairs and ladders between floors, each with a `Weight`. `Drawing` is what the stairs look like, and `Width` makes them wider (section 10, "Stairs between floors"). Any kind can be left out or added. A ladder is also used where stairs do not fit, even if it is not listed |
| `LargestFloorLinks` | The same for the way up from the largest floor, which can have more impressive stairs. If left out, `FloorLinks` counts for it too |
| `StairRooms` | Whether stairs on `Adjacent` floors stand in a small closed room of their own, in a corner of the house. `false` if left out: then they stand in an open room or a hallway (section 10, "Stairs between floors") |
| `Doors` | Door IDs that can be used: `door`, `double_door`, `gate`, `open_doorway`. Used for rooms without their own list, and for the way into the map (section 10) |
| `ExtraEntrances` | Range for how many more ways into the map there are, such as a back door, on top of the one that every map has. They are only in rooms with `CanHaveExtraEntrance`. A missing `Min` means 0, and a missing `Max` means the same as `Min`. If left out, there are none (section 10, "The way in") |
| `Windows` | Window IDs that can be used in outside walls: `window`, `broken_window`, `battlement`. Empty means no windows |
| `Hallway` | The rules for every hallway, with fields of a room: `Doors`, `CanHaveExtraEntrance`, `MaxWindows`, `WindowSizes`, `Objects`, `Fullness`, `NumberOfRugs`, `Rugs`, `Lights`, `LightCoverage`, `Clutter` and `ClutterFullness`. They mean the same as for a room, below, and other fields are not used. If `Hallway` is left out, hallways use the `Doors` of the type, can have windows, and stay empty |
| `Rooms` | List of room purposes, below |

Each entry in `Rooms`:

| Field | Meaning |
|---|---|
| `Purpose` | Name, used by `RoomPurpose` |
| `Count` | How many per map; no `Max` means no limit |
| `ScalesEvery` | Makes this a scaling room: one for every this many rooms (section 10) |
| `MaxPerFloor` | Limit per floor, optional |
| `OnFloors` | Floor numbers it can appear on; a missing `Min` or `Max` means no limit |
| `TopFloorOnly` | Whether it is always at the very top, such as an attic. All rooms with it share one extra floor, right above `TopFloor` (section 10, "Extra floors"). `false` if left out. Not used by secret rooms |
| `BottomFloorOnly` | The same for the very bottom, right below `BottomFloor` |
| `Weight` | How often it is chosen for rooms left over after the minimum counts and scaling rooms. Not used by scaling rooms |
| `IsHall` | Whether this is a hall: a large room with no special use. It counts as a room and is picked like any other, and an optional room can be turned into one when a floor needs a way through |
| `IsSecret` | Whether this is a secret room. It is never picked as a normal room, and its size range is also used for padding. Its `Doors` should be `secret_door` |
| `PassThrough` | Whether a route to another room can lead through it; `false` makes it a dead end |
| `HasEntrance` | Whether the map entrance is placed here |
| `CanHaveExtraEntrance` | Whether one of the `ExtraEntrances` can be here. `false` if left out. A secret room should not have it, because the door would give it away |
| `AllowStairs` | Whether stairs can stand in this room on an `Adjacent` floor. `false` if left out. It only counts together with `PassThrough`: a dead end never gets stairs, even if this is `true`. Ladders do not need it, and with `StairRooms` it is not used (section 10, "Stairs between floors") |
| `PrefersLadder` | Whether a ladder suits this room better than stairs, such as in a cellar. `false` if left out. Only a floor where all rooms have it gets a ladder for this reason (section 10, "Stairs between floors") |
| `ShortSide`, `LongSide` | Size ranges, without walls |
| `Shapes` | Allowed room shapes. Round and Cave are only used on `Corridor` floors and for single rooms (section 10) |
| `MinArmWidth` | How wide each arm of an LShape room is at least, without walls. 2 if left out |
| `Doors` | Door IDs this room allows, for a secret room `secret_door`. If left out or empty, the `Doors` of the type is used |
| `MaxWindows` | How many wall squares of this room can be windows, all together. 0 means none, left out means no limit |
| `WindowSizes` | How often each window size is rolled: a list with a `Size` from 1 to 4 and a `Weight`. A size that is not listed is not used. If left out or empty, all four are equally likely |
| `Objects` | The furniture of the room, below |
| `Fullness` | How many of the squares of the room are covered by objects, in percent. Wall squares count too. Only required objects can go over `Max` |
| `NumberOfRugs` | Groups of rug counts, in the format of `NumberOfRooms`. If left out or empty, the room has no rugs |
| `Rugs` | The kinds of rugs, below. If left out or empty, the room has no rugs |
| `Lights` | The kinds of lights, a list with the fields of `Objects`. `Children`, `Size` and `Count.Min` are not used |
| `LightCoverage` | How many light pixels the room has, in percent of its floor squares. If left out, the room has no lights |
| `Clutter` | The kinds of clutter, a list with the fields of `Objects`. `Children`, `Count` and `Size` are not used. The kinds of one entry are all for tables or all for the floor |
| `ClutterFullness` | How much clutter the room has, in percent of the squares where it can be. Tables and floor are counted separately, with the same percentage. If left out, the room has no clutter |

Each entry of `Objects` has these fields. They work like the ones of rooms:

| Field | Meaning |
|---|---|
| `Item` | The item ID |
| `AnyOf` | Used instead of `Item`: a list of items, below. One of them is rolled for each object |
| `Count` | How many a room has. `Min` is 0 if left out: the object is optional. No `Max` means no limit, which suits decorations |
| `Weight` | How often it is picked while the room is filled up. 0 if left out: only the `Min` is placed |
| `Size` | The number of pixels in one continuous object, 1 if left out |
| `Children` | Objects that stand beside the `Item`, below. Left out: none. With `AnyOf`, it is not used here, because each item has its own |

Each item of `AnyOf` has an `Item`, its own `Children`, and a `Weight` that says how often it is rolled compared to the others. This weight is at least 1, and 1 if left out. The `Weight` of the entry says how often the entry is picked. So a room can have one or two beds of any kind, and a double bed can have more nightstands than a single one.

**Children:** objects that belong to another one, such as the chairs of a table. The object with the list is their parent. They are placed right after it, only on squares beside it, and their numbers count for each parent, not for the room. An entry in `Children` uses `Item` or `AnyOf`, `Count` and `Size`. A missing `Max` of its `Count` means the same as its `Min`. `Weight` is not used, and children have no children of their own. For now, only furniture can be a child, not clutter. The type file holds this list and not `Objects.json`, because a dining table needs more chairs than a kitchen table. An object can also be listed on its own, and then stands anywhere in the room.

**Rugs:** each entry of `Rugs` has these fields:

| Field | Meaning |
|---|---|
| `At` | Where the rug is: `Under`, `InFrontOf`, `Middle` or `Entrance` (section 10, "Placing rugs") |
| `Item` | The furniture ID that the rug belongs to. Only for `Under` and `InFrontOf` |
| `Size` | Range for the number of squares of the rug. A missing `Max` means the same as `Min`. Needed for `InFrontOf`, with a `Min` of 4 or more, because such a rug is at least 2 wide. Not for the others, because the others get their size from the furniture or the room |
| `Gap` | How many squares stay free between the rug and the squares along the walls. Only for `Middle`. 0 if left out |
| `Weight` | How often it is picked, compared to the others. 1 if left out |

Furniture and wall decorations in `Objects.json` can have a `RugGap`: how many squares every rug stays away from it, also diagonally. It does nothing for lights and clutter, which are placed after the rugs, or for doors, windows and stairs. The hearth has 1, because a rug near a fire is dangerous. If left out, rugs can be right beside it and under it.

`Objects` can use any furniture ID, plus `pillar` and `difficult_floor`. These two are not built yet: entries with them are skipped until Crypt is built.

`water`, `chasm` and `bridge` can be drawn by artists, but the generator does not place them yet.

Every range has a `Min` and a `Max`. Unknown fields are ignored. An item ID that is not in `Objects.json` is an error, but not in the `Item` of a rug: such a rug is never placed.

### Example

A shortened `Village.json` with one room:

```json
{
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
  "CorridorWidth": { "Min": 1, "Max": 3 },
  "HallwayWidth": { "Min": 2, "Max": 2 },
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
  "Hallway": { "Doors": ["open_doorway"] },
  "Rooms": [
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
        { "Item": "passable_decoration", "Weight": 1, "Size": { "Min": 1, "Max": 4 } }
      ],
      "Fullness": { "Min": 25, "Max": 45 },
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
    }
  ]
}
```

### Starter content (proposed)

Sizes are short side × long side. "Required" objects have a `Count.Min` of 1 or more, "Optional" ones of 0. Fullness and light coverage are in percent.

#### Village

Always `Adjacent` unless the settings ask for `Corridor`; cellars are always `Adjacent`, because they are built too. `BottomFloor` -1 to 0, `TopFloor` 0 to 2, `UpperFloorSize` 40 to 80. Uses `door` and `window`. Prefers hallways, always 3 wide, from 5 rooms on a floor, or fewer if dead ends would block it. Floor 0 is the largest. Maps are up to 2 times longer than wide, and rooms cover 40–70% of a corridor map. Corridors are 1–3 wide. The arms of an LShape LivingRoom are at least 3 wide.

Doors by room:

| Rooms | Doors |
|---|---|
| Bedroom, Storage, Attic, Cellar | `door` |
| LivingRoom, Hall, hallways | `open_doorway` |
| Kitchen, DiningRoom | `door`, `open_doorway` |
| Way into the map | `door` |

`Village` has 0 or 1 extra ways in. They can be in a Kitchen, DiningRoom, Bedroom, Storage, Hall or hallway: a bedroom can have a door to a garden, and a storage room one for heavy crates.

SecretRoom lists `secret_door`. On a hidden floor its way in is a secret ladder instead.

Windows by room, with the weights of each size:

| Rooms | `MaxWindows` | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|
| LivingRoom | 8 | 10 | 40 | 30 | 20 |
| DiningRoom, Hall | 6 | 10 | 40 | 30 | 20 |
| Kitchen | 6 | 40 | 50 | 10 | |
| Bedroom | 6 | 25 | 60 | 15 | |
| Attic | 2 | 75 | 25 | | |
| Hallways | 12 | 40 | 40 | 20 | |
| Storage, Cellar, SecretRoom | 0 | | | | |

| Rooms | Weight |
|---|---|
| 3–5 | 70 |
| 6–9 | 25 |
| 10–15 | 5 |

| Purpose | Per map | On floors | Size | Required | Optional | Fullness | Light coverage |
|---|---|---|---|---|---|---|---|
| LivingRoom | 1, has entrance | 0 | 6–8 × 6–10 | dining_surface with 1–4 single_sitting_spot | hearth, double_sitting_spot, storage, standing_surface, wall_decoration, passable_decoration, blocking_decoration | 25–40 | 4–8 |
| Kitchen | 1 | 0 | 5–7 × 5–8 | work_spot, standing_surface with 0–2 single_sitting_spot | storage, passable_decoration | 25–45 | 4–8 |
| Bedroom | 1–4, one per 4 rooms | 0 and up | 5–7 × 5–8 | single_sleeping_spot with 0–1 bedside_surface, or double_sleeping_spot with 1–2 | storage, 0–1 passable_decoration | 25–45 | 3–6 |
| DiningRoom | 0–1 | 0 | 5–7 × 6–9 | dining_surface with 2–6 single_sitting_spot | hearth, storage, wall_decoration, passable_decoration | 30–45 | 4–8 |
| Storage | any | 0 and up | 4–6 × 4–7 | storage | storage, passable_decoration, blocking_decoration | 30–50 | 0–4 |
| Cellar | 0–4 | underground | 4–7 × 4–8 | storage | storage, standing_surface, passable_decoration, blocking_decoration | 25–45 | 0–4 |
| Attic | 0–1 | extra floor above `TopFloor` | 5–8 × 5–10 | none | storage, single_sleeping_spot, passable_decoration, blocking_decoration | 15–35 | 0–4 |
| Hall | 0–1, rare | 0 and up | 6–8 × 6–10 | none | standing_surface, single_sitting_spot, double_sitting_spot, hearth, storage, wall_decoration, passable_decoration, blocking_decoration | 25–40 | 4–8 |
| SecretRoom | secret rooms only | any | 3–4 × 3–4 | storage | standing_surface | 15–35 | 0–6 |

How many of each object a room has, as `Min`–`Max`. Decorations have no limit. Hallways have a fullness of 0–30% and the decorations of a Hall. A work spot has 2–4 squares, and a hearth 2–3.

| Purpose | Objects |
|---|---|
| LivingRoom | table 1–2, chair 1–4, bench 0–2, hearth 0–1, storage 0–3 |
| Kitchen | work spot 1–2, table 1–2, chair 0–3, storage 0–4 |
| Bedroom | bed 1–2, nightstand 0–4, storage 0–2 |
| DiningRoom | table 1, chair 2–6, hearth 0–1, storage 0–2 |
| Storage | storage 1–6 |
| Cellar | storage 1–6, table 0–1 |
| Attic | storage 0–4, bed 0–1 |
| Hall | table 0–2, chair 0–4, bench 0–3, hearth 0–1, storage 0–3 |
| Hallways | bench 0–2, chair 0–2, storage 0–2 |
| SecretRoom | storage 1–2, table 0–1 |

How often each kind of light is picked, as weights. Hallways have a light coverage of 4–10%. A room has at most one ceiling light. They are rare, because they are a luxury in a village house, and hallways have none. A small hallway or landing can stay dark.

| Purpose | surface_light | standing_light | wall_light | ceiling_light |
|---|---|---|---|---|
| LivingRoom | 3 | 3 | 2 | 1 |
| Kitchen | 3 | – | 4 | – |
| Bedroom | 5 | 4 | 1 | – |
| DiningRoom | 4 | 1 | 2 | 1 |
| Storage, Cellar | – | 1 | 4 | – |
| Attic | – | 3 | – | – |
| Hall | 1 | 2 | 4 | 1 |
| SecretRoom | 2 | – | 3 | – |
| Hallways | – | 1 | 9 | – |

Bedroom, Storage, Cellar, Attic and SecretRoom are dead ends. The others have `PassThrough`. LivingRoom and Hall have `AllowStairs`. Attic has `PrefersLadder`.

| Per map | 0 | 1 | 2 |
|---|---|---|---|
| Secret rooms | 70 | 25 | 5 |
| Secret paddings | 50 | 35 | 15 |
| Floor secrets | 50 | 35 | 15 |
| Wall secrets | 50 | 35 | 15 |

Default has no secret room of its own (see "Secret rooms and padding" in section 10).

Clutter by room, with the weights of each kind and the `ClutterFullness` in percent:

| Rooms | Clutter | Fullness |
|---|---|---|
| LivingRoom | general 4, scientific 2, food 1, surface_scientific 2, surface_food 2 | 15–30 |
| Kitchen | general 1, food 3, surface_food 4 | 15–30 |
| Bedroom | general 3, scientific 1, surface_scientific 1 | 10–25 |
| DiningRoom | general 1, food 2, surface_food 3 | 10–25 |
| Cellar, Attic, Storage | general 3, rubble 2, scientific 1, weapon 1 | 20–35 |
| Hall | general 3, scientific 1, food 1, surface_scientific 2, surface_food 2 | 10–25 |
| SecretRoom | scientific 1, weapon 1, evil 1 | 20–35 |
| Hallways | general 2, rubble 1 | 5–15 |

Rugs by room, with the weights of each number and each kind. Kitchen, Cellar, Attic, Storage and SecretRoom have none:

| Rooms | 0 | 1 | 2 | Kinds |
|---|---|---|---|---|
| LivingRoom | 20 | 45 | 35 | Under dining_surface 5, Under standing_surface 2, Under double_sitting_spot 3, InFrontOf hearth 3 with a size of 4–6, Entrance 2 |
| Hall | 20 | 45 | 35 | Under standing_surface 5, Under double_sitting_spot 3, InFrontOf hearth 3 with a size of 4–6, Entrance 2 |
| Bedroom | 40 | 45 | 15 | Under double_sleeping_spot 5, Under single_sleeping_spot 4, Entrance 1 |
| DiningRoom | 40 | 60 | 0 | Under dining_surface 1 |
| Hallways | 40 | 45 | 15 | Middle 4, Entrance 1 |

#### NobleHouse

A first version, to be tuned. It is `Village` with larger rooms, 8 to 16 rooms, `TopFloor` 1 to 2 and `UpperFloorSize` 60 to 100. At 100, the house looks like a cube. Only the type file differs, there is no code for it.

- **More rooms:** Lounge, Library, Study and Office are optional, on any floor from 0 up. There are 1 to 3 ServantBedrooms, which can also be underground. A DiningRoom is required.
- **Sizes:** each room of Village is at least 1 larger in every direction, apart from the SecretRoom.
- **Beds:** one for each Bedroom, mostly double or giant. ServantBedrooms have only single beds.
- **Ways in:** `double_door`, with 1 or 2 extra ones.
- **Stairs:** no ladders are rolled, and most stairs on the largest floor are 2 wide. Stairs stand in rooms of their own (`StairRooms`). A ladder is still used where stairs do not fit, which happened to 12 stairs in 1,000 houses. See "Stairs in large houses" in section 10.
- **Ladders:** Cellar and Attic have `PrefersLadder`. An attic always gets one, because it has a floor of its own. A cellar did not in any of 1,000 houses, because there was always a bedroom on its floor too.

#### Crypt (later)

A draft, to be finished once the whole workflow works for Village.

`Adjacent`, because a crypt is built, with any floor shape. Most of its rooms are underground. `BottomFloor` -2 to 0, `TopFloor` 0. Uses `door`, `double_door` and `open_doorway`, and no windows. No hallways.

| Rooms | Weight |
|---|---|
| 6–10 | 60 |
| 11–16 | 30 |
| 17–25 | 10 |

| Purpose | Per map | On floors | Size | Required | Optional | Fullness | Light coverage |
|---|---|---|---|---|---|---|---|
| Antechamber | 1, has entrance | 0 | 5–8 × 5–8 | none | centerpiece, pillar, double_sitting_spot, wall_decoration, rubble_clutter | 10–25 | open |
| BurialChamber | 1 or more, one per 3 rooms | any | 7–12 × 7–12 | burial_spot | burial_spot, centerpiece, pillar, blocking_decoration, evil_clutter, rubble_clutter, difficult_floor | 20–40 | open |
| Chapel | any, 1 per floor at most | any | 8–12 × 8–14 | centerpiece | double_sitting_spot, pillar, wall_decoration, evil_clutter, general_clutter | 20–40 | open |
| Ossuary | any | any | 5–9 × 5–9 | evil_clutter | burial_spot, storage, blocking_decoration, rubble_clutter, difficult_floor | 20–40 | open |

All crypt rooms have `PassThrough`. LShape rooms need at least 7×7. Round and Cave are not used, because they are only for `Corridor` floors.

#### Default

An ordinary type for more generic dungeons and for testing. It can be rolled like any other. `Corridor` or `Adjacent`, any floor shape, floor 0 only. Uses `door`, and no windows. No hallways. Room groups are the same as Village. Maps are up to 3 times longer than wide, and rooms cover 25–60% of a corridor map. Corridors are 1–3 wide.

| Purpose | Per map | On floors | Size | Required | Optional | Fullness | Light coverage |
|---|---|---|---|---|---|---|---|
| Room | 1 or more, first has entrance | any | 5–9 × 5–9 | none | standing_surface, single_sitting_spot, storage, passable_decoration, blocking_decoration | 15–35 | 0–6 |

Its clutter is `general_clutter`, with a `ClutterFullness` of 10–25%. The room has `PassThrough`. Its shapes are Rectangle, Round and Cave, so the last two can be seen on corridor maps.

All floors of one map have the same image size, so positions match between floors. A smaller floor leaves the rest of its image empty.

## 10. Generation

Generation goes from the most general decision to the most specific one. A full map is planned first, then each room is filled in. A single room is a plan with one room, so both use the same steps from then on.

### Planning a full map (`GenerateOverallMap`)

This section describes the "smallest first" workflow.

1. **Check the settings:** see "Checking the settings" below. This happens before anything is rolled.
2. **Connection types:** decide one for floor 0 and up, and one for underground floors. A map can have both, but the type of a floor never changes afterwards.
3. **Room count:** use `NumberOfRooms` from the settings, or roll a group from the type file by weight and then a number inside that group. The count covers all floors. It includes halls, but not hallways, secret rooms or paddings. Use or roll `NumberOfSecretRooms` and `NumberOfSecretPaddings` in the same way.
4. **List of rooms:** add the minimum count of every purpose, then the scaling rooms, then the secret rooms and paddings. From here on, one check handles the whole list, and secret rooms are not treated differently until their own rules apply (see "Secret rooms and padding"). If the largest floor is `Adjacent`, its floor shape is chosen here too (see "Floor shapes").
5. **Floors:** the floors the list needs come first, then additional ones (see "Choosing the floors").
6. **Optional rooms:** fill the rest of the room count by weight, without passing any maximum. Only purposes that can go on the chosen floors are picked, so an optional room never adds a floor.
7. **Rooms on floors:** put every room on a floor its rules allow (see "Order of the rooms" and "Sharing rooms by space"), and then sort the floors by size (see "Sorting the floors").
8. **Shapes and stairs:** choose the shape of each room, the kind of stairs or ladder between each pair of floors, and where the stairs stand (see "Stairs between floors").
9. **Start size:** the size the floors start with, before they shrink (see "Start size").
10. **Place every floor** with all rooms at their smallest size, starting with the largest floor (see "Placing the rooms").
11. **Grow and shrink:** make rooms larger and floors smaller, until they match (see "Growing and shrinking").
12. **Stairs and ladders:** link the finished floors one pair at a time, starting at the largest floor. Stairs already have their place, and ladders get one now (see "Stairs between floors").
13. **Virtual rooms:** find a use for the space that is left over (see "Virtual rooms").
14. **Connections:** choose which rooms are linked and the exact position of each door, and shorten the corridors.
15. **Outside walls:** add the way in and the extra ones (see "The way in" and "Extra ways in"), and mark which wall squares of each room face the outside.

**Checking the settings:** these are certain to fail, so they give an error right away:

- The caller set the floor range, and a required room needs a floor outside it.
- The rooms that must be on the largest floor do not fit in the map size at their smallest.
- All required rooms together need more space at their smallest than all floors have.
- A required room is longer than the map at its smallest.
- There are fewer rooms than required rooms, or fewer rooms than floors.
- The caller set a `FloorShape`, and the largest floor cannot get the rooms it needs (see "Floor shapes").

The check only looks at area and length. Rooms can pass it and still not fit side by side, which shows when they are placed.

**Choosing the floors:**

1. Floor 0 is always there.
2. For each room on the list that cannot go on a floor that is already there, add the floor closest to 0 that it can go on. The list has the required rooms and the secret rooms. Paddings are on it too, but never add a floor. Add `LargestFloorLevel` if the caller set it, and every floor in between.
3. Roll the bottom and top floor from the ranges of the type file, but never leave out a floor from the steps above. The smallest range of the type is a promise: a type with `TopFloor` 3 to 5 always has floors 0 to 3. Floors set by the caller are used as they are.

An additional floor is only added if a room can go there, and if there are enough rooms for every floor. That room can be an optional one, or a required one that can also go on other floors, such as the bedroom of a small house. If the caller set only one end of the range, the other one is chosen in this way. If the rolled `NumberOfRooms` is too low for the floors a map must have, it is raised. If it is too high for the chosen floors, more floors are added within the ranges of the type file.

**Extra floors:** rooms with `TopFloorOnly` are always at the very top of the map, such as an attic. They share one extra floor right above `TopFloor`. Rooms with `BottomFloorOnly` share one right below `BottomFloor`. Without such rooms there is no extra floor.

- **Not a normal floor:** "the floors" in this section are the normal ones, from `BottomFloor` to `TopFloor`. The resolved settings only hold these too. A house with only floor 0 can have an attic on floor 1.
- **Room count:** these rooms count in `NumberOfRooms`, but do not fill a normal floor. `OnFloors` counts for them too.
- **Secret rooms:** one can be on an extra floor, next to the normal rooms or alone. Alone, it makes the floor a hidden one (see "Secret rooms and padding"). If `HiddenFloors` or `SecretExit` asks for a hidden floor there, optional rooms of that extra floor are not picked, and a required one is an error.
- **If they do not fit:** optional rooms, so more than the `Min` of their `Count`, are left out one by one with a warning. If none are left, there is no extra floor, and its secret room goes to another one. A required room that does not fit is an error. The resolved `NumberOfRooms` still counts a room that was left out, so that a rerun gives the same map.

**Floors for secret rooms:** a floor that was added for a secret room gets a normal room if one can go there. If not, it becomes a hidden floor. If the caller set the floors and none of them can have the secret room, a rolled secret room is left out with a warning, and the resolved settings hold the lower number. One that the caller asked for is an error.

**Smallest room:** every room is at least 3×3. This is a rule of the code, not a setting. It is also true for secret rooms and paddings. If the range of a room allows less, that is a mistake in the type file. There is a warning, and the room is made larger.

**Order of the rooms:** rooms are put on floors in this order, and in the same order when a floor cannot hold all of its rooms:

| Order | Rooms |
|---|---|
| 1 | Required rooms with only one possible floor. If no such room has `HasEntrance`, one other room with it is kept for floor 0 |
| 2 | Required rooms with a choice of floors. Scaling rooms count as required |
| 3 | Optional rooms |
| 4 | Rooms of the extra floors |
| 5 | Secret rooms |
| 6 | Secret paddings |

The largest floor gets the rooms its floor shape needs right after group 1, before any other floor gets a room from group 2 or 3. They are taken in the order above, and one of them must have `PassThrough`. If there are not enough rooms for this and for every floor, additional floors are left out, and then a rolled `NumberOfRooms` is raised.

Then each floor that is still empty gets a room from group 2, or from group 3 if none can go there. Secret rooms and paddings do not fill a floor. For the floors below the upper ones, the floor is picked at random. The largest floor gets the most rooms there; other floors only get more if there is no other place.

**Sharing rooms by space:** upper floors are those above ground and above the largest floor. Each one rolls a percentage from `UpperFloorSize`, and should need that much of the space of the floor below it. With rolls of 80% and 70%, floors 0 to 2 share their rooms 100 to 80 to 56. The space is the smallest size of all rooms of a floor together, without hallways.

- A room first rolls a floor like any other. If that is one of the floors that share, it goes to the one that is the least full for its part instead, with this room on it. So floors below ground get about as many rooms as before.
- Required rooms go before optional ones, and larger ones before smaller ones.
- An upper floor only gets more space than the floor below it if there is no other way.
- Rooms are never split, so the percentage is not exact. If too few rooms can go upstairs, the upper floors stay smaller. This is common in `Village`, where the living room and the kitchen must be on floor 0.
- The finished floors differ a little from it, because rooms grow, and hallways and stairs are added.

**Sorting the floors:** this is still needed for floors below ground, and for houses with few rooms, where each floor gets one at random first. Real houses get smaller further up, so the floors above the largest one are sorted by the space their rooms need. The one that needs the most is the closest to the largest floor. The same is done with the floors below it. The space is the smallest size of all rooms of a floor together, without hallways.

- Two floors only trade their rooms if every room is allowed on its new floor. If both need the same space, nothing changes.
- The largest floor, the extra floors and floor 0 stay as they are. The rooms of floor 0 were chosen for the way into the map.

**Own walls:** the rooms are laid out with shared walls: neighbors overlap by one square, as if the walls were drawn through the middle of these squares. Afterwards, one step splits every shared wall, so that each room and hallway gets its own. A room of the layout then becomes 1 smaller in each direction, and the rooms cover the same area without overlapping. So the layout works with every size 1 larger than in the settings and the type file, map sizes included. Every description of the layout in this section means shared walls. Everything after the split, such as doors, windows, furniture and the finished map, means own walls.

A square belongs to a room after the split if it and the squares to its right, below it and diagonally between those were all part of the room before. This works for every shape. Stairs stay on their squares.

A wall square of a room is a square that has a square of something else beside it. In an L-shaped room, the square at the inner corner only touches the outside diagonally, so it is a normal floor square.

**Two workflows:** `Adjacent` and `Corridor` floors are built by separate workflows. The workflow is chosen once for each floor, and the steps inside it do not check the connection type again. Whatever both need is shared code.

| | Adjacent | Corridor |
|---|---|---|
| Space a floor needs | shared walls, the hallway and the floor shape | corridors |
| Way through | hallway or hall, open zone and strips | not needed, corridors lead to every room |
| Room shapes | Rectangle, LShape | Rectangle, LShape, Round, Cave |
| Shrinks until | the rooms cannot grow any more; the rest is virtual rooms | the rooms fill it, or `RoomCoverage` is reached |
| Doors | between rooms, with extra ones for loops | to corridors, which are then shortened |
| Shared | order of the rooms, start size, moving rooms, growing and shrinking, choosing and placing doors, stairs, the way in, outside walls | the same |

**Room shapes:** when a room gets its floor, its shapes are taken from its `Shapes` list, and one is chosen. On an `Adjacent` floor, Round and Cave are left out. A room with no shape left cannot go on that floor, and a purpose with no possible floor is not picked at all. A room that later moves to another floor gets its shape again in the same way. So a type file should list Rectangle for any room that every map needs.

**Start size:** the size set by the caller, or a size worked out by the generator. It is a maximum, and the map can come out smaller. The generator uses the space the neediest floor would need with all its rooms at their largest, secret rooms and paddings included, and with the widest hallway or corridors. The space for its stairs is counted too. The proportions are rolled from `LengthToWidth`. If the caller set only one side, the other is worked out to match. If the largest floor uses `Corridor` and has a `RoomCoverage`, the start size leaves enough space for it.

**Placing the rooms:** every floor is placed before any floor shrinks. The largest floor has the start size. Every other floor may use all of the space inside the largest one, so not the missing corner of an L-shape. Rooms have their smallest size, and hallways and corridors their narrowest width. These steps are tried in order:

1. Place all rooms of the floor, with their shapes. Several sub-seeds are tried. On an `Adjacent` floor, the stairs already have their place, and the rooms are laid out around them. If that does not work, the stairs get up to 5 other places, and then they become a ladder. If stairs in a stair room move or are dropped, the neighbor that is already placed is laid out again too. Of the ways to cut a floor, the one that leaves the least empty space is used. On floors above the largest one, squares that stick out over the floor below count as much as empty ones. Ladders play no part yet.
2. Make all rooms of the floor rectangles, and try again.
3. Place the rooms one by one in the order above, and keep those that fit. The others are left over.

Each room that is left over is then tried on every other floor its rules allow, floors that are already placed included. Every floor keeps at least one room. A padding that fits nowhere is left out with a warning. Before any other room is given up, its floor is cut in many more ways. If that does not help either, it is an error. Rooms are never dropped quietly, so a map always has the number of rooms that was set or rolled.

A room matters more than stairs. If this ends in an error, all floors are placed once more with ladders instead of stairs, and only then it counts.

**Growing and shrinking:** the largest floor goes first, then the others, going outward from it. Each floor repeats these steps:

1. Some random rooms grow by one row or column. A room stops at its largest size. A hallway grows wider in the same way, up to the `Max` of `HallwayWidth`. A stairwell never gets wider.
2. The spare space is halved, in width and in height. `LengthToWidth` is kept where possible.

It ends when there is no spare space left. If no room can grow any more, the floor shrinks to what its rooms use. For example:

| Round | Space | Rooms use |
|---|---|---|
| Start | 20×16 | 12×10 |
| 1 | 16×13 | 13×11 |
| 2 | 14×12 | 14×12, done |

- A floor never gets smaller than what its rooms use.
- The largest floor never gets smaller than what any other floor needs with its rooms at their smallest. If the rooms of the largest floor do not fill that space, the rest becomes virtual rooms on `Adjacent` floors.
- Other floors stay inside the largest one. They are a single rectangle, apart from a landing at their edge and parts that were cut off. A floor with stairs lies in the same corner as its neighbor. Where a floor with a ladder lies is decided when it gets the ladder.
- Stairs hold a floor in a corner of its neighbor. If the neighbor is not the largest floor, the floor can only be larger than it on a side where the neighbor's own stairs are at the same side of the house. Otherwise it would stick out of the largest floor.
- A floor above the largest one does not grow past the floor below it, so that it does not stick out over its edge. It is only larger if the way it was cut needs that with its rooms at their smallest.
- Rooms grow by moving the cuts between them (see "Layouts"), not one by one. So rooms never run into each other, and growing cannot fail.
- On a `Corridor` floor that is the largest, a coverage is rolled from `RoomCoverage`. The floor stops shrinking once its rooms cover that much.

**Room sizes:** a room is never smaller than its range. On `Corridor` floors it is never larger either. On `Adjacent` floors, neighbors can share one depth, so each side can be up to 2 squares over the range. For example, a room of at most 7×8 can become 9×10. This is the same for every floor shape. Secret rooms and paddings stay inside their range, because a large one would stand out. Space that is left over becomes a virtual room.

**Virtual rooms:** a virtual room is leftover space on an `Adjacent` floor that no room takes. It only exists during planning. When all floors have their stairs and ladders, each virtual room is divided like a floor, in two rounds. **The first round is switched off for now,** because only about 1 of 9,500 maps got a hall from it. The code is kept, marked as obsolete.

1. **At most one hall:** if a room with `IsHall` can be on this floor and fits in its size range, with a door to an open room or hallway, one is placed. What is left stays a virtual room. The `Max` of its `Count` is not checked, because it is an extra room, but `MaxPerFloor` is. No hall is added if the only room on the floor is a dead end with stairs or a ladder in it. If several halls are possible, each is equally likely.
2. **Everything else.** First come decoys, at most 2 extra ones per floor. The rest is cut off the floor, with a warning that the shape can be irregular.

A part that another floor lies over or under, or that has rooms all around it, cannot be cut off. It becomes solid wall, whatever its size.

The extra decoys and rooms come on top of the numbers that were set or rolled, also if those are 0. They are not written into the resolved settings, so a rerun gives the same map.

**Same result again:** the resolved settings hold the start size, not the final size. The final size is in the manifest. Whether a size was set by the caller or worked out makes no difference after step 9, so running the resolved settings gives the same map.

**Hallways and halls:**

- A **hallway** is a narrow passage on an `Adjacent` floor. It is not a room: it does not count towards `NumberOfRooms`, and has no purpose. It does get a name, a place in the list of rooms and a file of its own, unlike a corridor. A hallway is placed together with the rooms, at the `Min` of `HallwayWidth`, and can grow up to its `Max`. It has the same width along its length, and is never shorter than it is wide.
- A **hall** is a large room with no special use. It counts as a room, and the type file defines it like any other, with `IsHall`.

An `Adjacent` floor needs one of them in any of these cases:

- It has at least `MinRoomsForHallway` rooms. If the type prefers halls, a hall that is already there is enough. Otherwise the floor gets a hallway as well, because many dead ends do not fit around the open rooms alone.
- It has two or more dead ends and no room with `PassThrough`, even if it has fewer rooms than that. An upper floor with only two bedrooms is an example.
- Its only normal room is a dead end between two stair rooms. This floor always gets a hallway, if the type has any, so that nobody has to cross a bedroom to get further up. With only one stair room, it gets none.

`PreferHallways` decides which one it gets:

- **`true`:** a hallway. If `HallwayWidth` is empty, a hall.
- **`false`:** a hall, which takes the place of the largest optional room on this floor or another one, so the room count stays the same and the floor does not need much more space. If there is no room to replace or no hall allowed on this floor, a hallway.

If neither is possible, the dead ends that cannot be reached are treated as rooms that do not fit. Floors that use `Corridor` need neither, because corridors already link their rooms.

**Scaling rooms:** the count is the number of rooms divided by `ScalesEvery`, rounded to the nearest whole number (halves round up), then kept within `Count`. With `ScalesEvery` 4, a house with 5 rooms has 1 bedroom, 12 rooms have 3, and 15 rooms have 4.

### Layouts

Both layouts use binary space partitioning guided by the rooms:

1. Split the rooms into two groups.
2. Cut the space in two, so that both groups fit at their smallest size.
3. Repeat on both sides until every piece holds one room.

The order of the cuts is decided once, with all rooms at their smallest. Growing and shrinking only move the cuts, and share the spare space between both sides. A cut leaves a shared wall on `Adjacent` floors, and a gap for a corridor on `Corridor` floors. The space never runs out. On `Adjacent` floors, what the rooms may not take is left over as virtual rooms. Neither arm of an L-shaped room is narrower than `MinArmWidth`.

**Corridor:** rooms stand apart, and corridors run between them.

- **Corridors:** every cut leaves a gap for one corridor between the two halves. The direction of the cut switches each time, so each corridor ends at an earlier one and all of them are connected. Corridors are always straight and meet at T-junctions. Each one rolls one width from `CorridorWidth` and keeps it along its length. If the floor does not fit, all corridors get the narrowest width. Corridors have their own walls and meet rooms at a door.
- **Length:** corridors are shortened to what doors, stairs and other corridors need. If a corridor could also reach another one at its far end, it does so half of the time, which makes a loop.
- **Rooms:** each room is placed against the corridor next to it, and has a size within its range. The missing corner of an L-shaped room stays empty.
- **Round:** the largest oval that fits the rectangle of the room.
- **Cave:** grows from the side at the corridor to random neighboring squares until about 65% of the floor in the rectangle is filled. Holes, and gaps with only space for walls, are filled afterwards, so it usually ends up about 72–75% full. It is always in one piece.
- **Round and Cave** stay inside the rectangle the room was given, with walls around the shape, and always have a place for a door to the corridor. Both need a rectangle of at least 7×7, so that is their smallest size. If the range of the room does not allow it, another shape of the room is rolled, or a Rectangle if there is none. These numbers are part of what the shapes mean, not type settings.
- **Doors:** each room has one door to a corridor. An open room next to another corridor gets a door there too, half of the time.

**Adjacent:** rooms fill their pieces up to their size limit (see "Room sizes"). An L-shaped room gets one extra piece, which is joined to it. L-shaped rooms are placed first, so each can choose a room that fits its missing corner before other rooms take it. If no room fits there, the L-shaped room becomes a rectangle. Neighbors share one wall, and a door in it appears in both rooms' files. The floor is first divided into two zones, so that dead ends never block the way:

```
+------+------+------+
| Dead | Dead | Dead |   strip, one room deep
| end  | end  | end  |
+--  --+--  --+--  --+
| Open       | Open  |   open zone
|                    |
+--------------------+
```

- **Open zone:** all rooms with `PassThrough`, halls included, and the hallway if there is one. Every cut leaves an open room on both sides, so they always connect.
- **Strips:** all dead ends, secret rooms and paddings included, along one side of the open zone or two opposite sides, and always one room deep. Two strips never meet in a corner, because a dead end there would not touch an open room. They are only cut crosswise, so each dead end has a full side against the open zone. If a door would land on the wall between two open rooms, the floor is cut again.
- **Hallway:** runs straight along the whole floor, with a strip of dead ends on one side. On the other side are the open rooms, a second strip, or the outer wall. It is as long as the floor needs.
- **Secret rooms and paddings** do not count when deciding whether a floor needs a hallway or hall. If the only normal room on a floor is a dead end, they are placed against that room.
- The sides that get strips, and how deep the strips are, are rolled so floors look different.
- The room with the entrance keeps an outside wall, so strips never surround it.
- More dead ends than the strips can hold are treated as rooms that do not fit.
- A floor with a single room has no zones.

**Floor shapes:** LShape and TShape are made of 2 rectangles and UShape of 3. One of them is the middle part, and the others are wings that are reached from it. Each rectangle is cut on its own.

- **Middle part:** needs at least one open room. A wing can hold a single dead end and nothing else, because no other room lies behind it. A wing with more rooms follows the same rules as any other floor space.
- **Number of rooms:** the largest floor needs at least 3 rooms for UShape, and 2 for LShape and TShape. Secret rooms, paddings and hallways do not count. A village with 3 rooms and a UShape therefore has one floor.
- **Strips** do not go where the rectangles meet, unless a wing holds a single dead end.
- **Choosing a shape:** the shape is set by the caller or rolled before the rooms are chosen, and the rooms then suit it (see "Order of the rooms"). From there on it makes no difference whether it was set or rolled, so a rerun gives the same map. A shape is only rolled if the room count and the floors the map must have leave enough rooms for it. Rectangle is always possible.
- **Wings of a UShape:** the smallest size of a wing is what its rooms need at their smallest. It grows and shrinks with its rooms. The two wings can have different widths and lengths. At least 1 empty square is left between their walls.

Most floor shapes always cover the same share of the area they are drawn in: Rectangle 100%, LShape 75% and TShape 70%. A UShape has no fixed share, because its wings follow their rooms. This is part of what the shapes mean, not a type setting.

`ConnectionType` applies to floor 0 and up. Underground floors use `UndergroundConnectionTypes` if the type file sets it, and otherwise the same type as the other floors. This lets a built place have caves below it.

**Largest floor:** `LargestFloorLevel` says which floor is the largest. That floor sets the size of the map, and never gets smaller than any other floor needs. Every other floor stays inside its area. Other floors only get more rooms than the largest floor if there is no other place for them.

| Example | Level | Result |
|---|---|---|
| Village house | 0 | The ground floor is the largest |
| Crypt | -1 | A small entrance above a large underground |
| City in the treetops | 5 | A small way in on the ground, with the city at the top of the climb |

- The way into the map stays on floor 0, whichever floor is the largest.
- If the caller sets the level, the map always has that floor.
- If the level comes from the type file and the map does not have that floor, the closest floor it does have is used.

There is no support for a floor that reaches outside the largest one, or for two unrelated places in one map. A cavern under a village house is made as two maps, one for the house and one for the cavern. This is on purpose, to keep the generator small.

### Secret rooms and padding

A gap in the middle of a map would give a secret room away. Secret padding is a sealed decoy, so a gap may or may not hide something.

- **Standard secret room:** a type without a secret room of its own gets the one from the table of Village, with `secret_door`, and a type without its own chances gets those of Village. They are fixed values in one helper class, which holds all standard objects of this kind.
- **Every type has them:** on `Adjacent` floors, every type allows secret rooms, and so paddings too. Any building can turn out to be a villain's lair, and players should never be able to rule that out. This is a rule of the code. The caller can still ask for 0.
- **Rooms like any other:** secret rooms and paddings are rolled at the start, are on the same list, and go through the same steps as all other rooms. They do not count towards `NumberOfRooms`, scaling rooms or hallways, and never have windows, stairs or the way in.
- **Same look:** both use the size range of the secret room and are placed by the same rules, so a padding cannot be told from a secret room.
- **Padding:** walls around an empty floor, with no door and no items. It can appear on maps with no secret rooms. It is only used on `Adjacent` floors, because corridor floors already have gaps between rooms.
- **Way in:** a secret room is a dead end, so it has exactly one. It is a secret door, from its own `Doors` list. It can lead to any normal room, a hallway or a corridor.
- **Hidden floors:** a hidden floor has one secret room and nothing else, such as a secret cellar under a house. When a secret room gets its floor, it can also roll the extra floor just below or above the others. If that floor has normal rooms, such as an attic, the secret room is beside them, and the floor is not hidden. If not, the type file must allow that floor, and the caller must not have set that end of the floor range. A hidden floor gets its own files. The resolved settings list it in `HiddenFloors`, while `BottomFloor` and `TopFloor` hold the other floors, so a rerun hides the same floors.
- **Secret exit:** with `SecretExit`, the lowest floor is always a hidden one, also if the caller set `BottomFloor`. The type file must allow one of its secret rooms there. This secret room gets one `secret_exit` in a wall, placed like a door. It leads to no room, and only marks where the next location starts, such as a cave below a witch's house.
- **Secret ladders:** only used to reach a hidden floor. They can be in any room, hallway or corridor of the floor next to it. The end there is `secret_ladder_up` or `secret_ladder_down`. The end inside the secret room is a normal ladder, because it is only secret from outside.

### Connections

- Every room on a floor can be reached.
- A room without `PassThrough` is a dead end: no route to another room may lead through it.
- Stairs and ladders are placed as described in "Stairs between floors". If a ladder is in a dead end, routes may lead through that room.
- **The way in:** when the map is done, floor 0 is checked for a door that leads outside. If there is none, one is added in an outside wall. This is one function that works for every connection type. It tries these rooms in order: rooms with `HasEntrance`, other open rooms, the hallway, dead ends. It never uses a secret room, and the door never opens onto stairs or a ladder. If the way in is in a dead end, routes begin there.
- **Extra ways in:** after that, floor 0 gets as many more doors that lead outside as `ExtraEntrances` rolls, for example a back door. Each is in a random room or hallway that has `CanHaveExtraEntrance` and no door outside yet, but never in a stair room, stairwell or landing. Places where one of the type's `Doors` fits go first, so that a small door is only used if there is no such place. It faces another direction than all other doors outside, so there are never more than four. It uses the `Doors` of the type, like the first one, and never stands beside another door. If no place is left, there are fewer, with a warning if that is less than `Min`. Only the type file decides which rooms can have one.
- Outside means empty space connected to the edge of the map. A closed gap between rooms is not outside, so walls facing it are not outside walls.
- A dead end has exactly one door. The way into the map and secret doors do not count towards this. A dead end that is alone on its floor needs no door, because it is reached by its ladder. If the floor has a landing, the room has a door to it.
- On an `Adjacent` floor, two open rooms or hallways that share a wall and have no door between them yet get an extra one half of the time, so there can be loops. Stair rooms count as hallways here.

**Kind of door:** each door is rolled from the door lists in the type file. A room or hallway without its own list uses the `Doors` of the type.

| Door between | Kinds to roll from |
|---|---|
| A dead end and an open room or hallway | The list of the dead end |
| Two open rooms, or an open room and a hallway | The kinds both lists allow. If they have none in common, the `Doors` of the type |
| Two dead ends, when the floor starts in one of them | The same as for two open rooms |
| A secret room and anything else | The list of the secret room |
| A room and a corridor | The list of the room |
| A room and the outside | The `Doors` of the type, not the list of the room |

If the rolled kind is too long for the wall, the other kinds it was rolled from are tried. If none fits, a normal `door` is used, even if it is not listed. A secret door always fits, because it takes one square.

### The map plan

Planning returns a `MapPlan`:

| Part | Holds |
|---|---|
| Map | Width, height and floor range |
| Rooms | List of rooms, below |
| Paddings | Floor number, position and size |
| Corridors and hallways | Floor number, squares, width, and their doors, listed like those of a room. Hallways also have wall squares, outside wall squares and windows |
| Stairs | Position, floor, and the floor they lead to |
| Solid wall | Floor number and squares |

| Room field | Meaning |
|---|---|
| ID, purpose, floor, secret or not | Which room it is |
| Position, size, shape | Where it is on the map, with its wall squares |
| Floor squares | The squares that are not at a wall |
| Wall squares | The other squares of the room, with corners, doors and windows. Things can stand on them, except on doors |
| Connections | One per door: position, door kind, and whether it leads to a room, a corridor, a hallway or outside |
| Outside wall squares | Outside walls without the doors in them. Empty means the room has no outside wall |
| Windows | Kind and squares of each window |

Two rooms can lie side by side without being connected. A door between two rooms has squares in both, and each room lists the ones in its own walls.

**Outside and inside walls:** a wall square is an `outside_wall` if the empty space around the floor is beside it, and an `inside_wall` if not. A square that borders both is an `outside_wall`. The same rule is used for rooms, hallways, paddings and solid wall, on every floor, also underground.

**Calculated once:** the floor and wall squares of a room or hallway are set when it gets its final place, and do not change after that. Every later step uses them and never works them out again. A door or window does not remove a square from the wall squares. The squares of doors and windows are listed on their own, so the plain wall is the wall squares without those.

### Windows

Windows are added once the map plan is finished, and before anything is placed in the rooms. This step works on the plan and never asks how a floor was made, so it is the same for every kind of floor. It does not change rooms or doors.

**Which rooms:** every room and hallway on floor 0 and up that has an outside wall, unless its maximum is 0. Secret rooms and paddings never have windows. If `Windows` of the type is empty, there are none at all.

**Free squares:** outside wall squares that are not a door and have no stairs or ladder on them. A corner of a room is never free. Furniture in front of windows is part of the furniture rules.

**Steps for each room or hallway:**

1. Group the free squares by wall. A wall is one straight side of the room. A door can split it into rows, which still count as one wall.
2. Divide `MaxWindows` over the walls by their free squares: with 6, walls of 4 and 8 free squares get 2 and 4. The shares are rounded so that they add up to `MaxWindows`. Between equal walls, chance decides. If no wall can use its share, because every size the room allows is larger, the wall with the most free squares gets all of it, as long as one of the sizes fits there.
3. For each wall:
   1. **Size:** roll one size for the whole wall by weight, from the sizes that fit in its longest row and in its share. If none fits, the wall gets no windows.
   2. **Number:** roll from 1 up to one for every 4 free squares, rounded up, but never more than fit in the rows and the share. All these numbers are equally likely.
   3. **Rows:** each window goes to the row with the most free squares per window, counting the new one, if it still fits there. So two rows of 6 and 4 squares get one window each. Between equal rows, chance decides.
   4. **Places:** the windows of a row are spread evenly, with at least 1 wall square between two of them. Squares that cannot be divided go to the ends of the row first, so windows avoid corners where they can. A window can be next to a door.
4. The kind of each window is rolled from `Windows`.

So every room with a free outside wall gets at least one window, unless its `MaxWindows` is too small for the sizes it allows. The maximum is never exceeded.

One wall never mixes sizes, but different walls and rooms can have different ones. Symmetry for rectangular houses comes later. Other floor shapes do not need it.

### Filling a room

1. Draw the floor, walls, doors and windows from the plan.
2. Place the furniture, as described below.
3. Place the rugs, as described below.
4. Place the lights, as described below.
5. Place the clutter, as described below.
6. Place the secrets, as described below.
7. Draw the layers and export.

For a single room, the purpose, size and shape come from the settings or are rolled, and it gets at least one door. All its walls count as outside walls.

### Room names

Every room and hallway has a name that is unique on the map: its purpose and a number, such as `Bedroom1`, `Bedroom2` or `DiningRoom1`. Hallways and landings are `Hallway1`, `Hallway2` and so on. Each kind is counted on its own over the whole map, starting at 1. Warnings about a room use its name and floor.

### Placing furniture

Furniture is placed after the windows, one room at a time. Like the windows, this step never asks how a floor was made. Hallways are filled in the same way as rooms, with the rules from `Hallway`. Corridors and paddings get no furniture.

**Marks:** every square of the room, wall squares included, has one of three marks. A mark can only get stricter.

| Mark | What can go there | Squares |
|---|---|---|
| Closed | nothing | on all other doors, on stairs and ladders, on the open square in front of each entrance of a staircase, on one square beside each ladder, and where something already stands |
| Walkable | only things that do not block movement | on a door with `LooksLikeWall`, so a secret door or secret exit, on the wall squares next to a door with `KeepsSidesOpen`, so a door, double door or gate, and the open front of an object |
| Free | everything | the rest, also at windows |

**Steps for each room or hallway:**

1. Mark the squares.
2. Place the `Min` of every entry in `Objects`, in the order of the file. Each object gets its children right after it is placed, before the next object.
3. Calculate how much of the floor is covered now, children included. Roll the fullness between that and the `Max` of `Fullness`, or between its `Min` and `Max` if less than the `Min` is covered. If the `Max` is already reached, the room is finished. The rolled fullness, rounded down to whole squares, gives the number of squares that are left for more objects.
4. Pick an entry by weight that is below its `Max` and has an object small enough for the squares that are left. Only such objects and sizes are rolled: with one square left, that can be a chair or a storage of one square, but not a bench. An entry with children is only picked if the object and the `Min` of its children are small enough together. Place the object and its children, and subtract their squares. Children above their `Min` are only added while there are squares left. Repeat until no square is left or no entry can be picked. An entry that finds no place in the room is not picked again.

So only required objects and their children can take a room over its `Max`. A room can end below its `Min` when nothing small enough is left to pick or finds a place.

**Placing one object:**

1. Roll its ID and size. A continuous object is a rectangle of that many squares, which can be one square wide.
2. List every place where it fits, turned as well.
3. Drop each place that breaks a mark or a rule of section 8. For an object that blocks movement, this includes that all open squares stay connected, and that everything placed so far still has an open square beside it. Nothing has to be removed later.
4. Pick the place with the highest sum of likes and dislikes. Between equal places, chance decides.

If an object fits nowhere, smaller sizes are tried first, then the other IDs of its entry. If none fits, it is left out, with a warning if it was required.

**Placing the children of an object:** for each entry in `Children`, roll a number between its `Min` and `Max`. Place that many in the same way as other objects, with one more rule: every square of a child shares a side with its parent. So a bench stands along a table, never with one end to it. If there is no place for the `Min`, there is a warning. If there is no place for more than that, the rest is left out without a warning.

Stairs and ladders do not count as open squares, so nobody has to cross them to get past.

### Placing rugs

Rugs are placed after the furniture, one room or hallway at a time. They never block anything and set no marks, so they do not change where furniture, lights, clutter or secrets are. Corridors and paddings get none.

**Steps for each room or hallway:**

1. Roll the number of rugs from `NumberOfRugs`.
2. Pick an entry of `Rugs` by weight that still has a place, and one of its places by chance.
3. Repeat until the number is reached or no entry has a place. There is never a warning, because rugs are always optional.

**Where a rug can be:** every rug is a rectangle. Only a rug `Under` something can be on wall squares, because its furniture often stands there. The others stay on the floor inside the walls. A rug is never on the squares of a door, on stairs or a ladder, and never closer to an object than its `RugGap`. Two rugs in one room never touch, not even diagonally, because touching squares of one item count as one object. Furniture can cover a rug completely. It still counts, because the picture of a chair or a table can be partly transparent, or smaller than its squares.

| `At` | Places |
|---|---|
| `Under` | One for each `Item` in the room. The rug is as large as the item plus one square on each side. Where a rug cannot be on all of that, it is the largest rectangle that still has the whole item on it. If there is none, there is no place |
| `InFrontOf` | One for each `Item` in the room, on its open front and as close to it as `RugGap` allows. The rug has `Size` squares, is at least 2 wide, as close to a square as possible, and in line with the middle of the item as well as possible. If a size does not fit or cannot be 2 wide, the next smaller one is tried, down to the `Min` of `Size` |
| `Middle` | The largest rectangle in the room where a rug can be, made smaller by `Gap` on each side. In a hallway 3 wide, this is a runner 1 wide along the whole length. A hallway 2 wide has only wall squares, so it gets none |
| `Entrance` | One square, just inside a door that leads outside. A `secret_exit` does not count |

So a single bed with its head at a wall gets a rug of 3×3, a double bed one of 3×4, and a single bed in a corner one of 2×3.

### Placing lights

Lights are placed after the furniture, one room or hallway at a time, with the rules from `Hallway` for hallways. Corridors and paddings get none. This step continues with the marks that the furniture left, and does not work them out again. It does not change any furniture.

The goal is lights in logical places, of kinds that suit the room, and roughly as many as its size needs. How far a light shines is not calculated.

**Steps for each room or hallway:**

1. Roll the coverage from `LightCoverage`. That percentage of all squares of the room, rounded up, is the number of lights the room should have. Furniture and windows make no difference.
2. Divide the floor squares into that many zones, as described below.
3. Go through the zones in random order. A zone with an object that has `GivesLight`, such as a hearth, already has its light. Every other zone gets one light.
4. If the `Min` of `LightCoverage` is above 0 and the room has no light at all, not even a hearth, there is a warning. If only some zones have none, there is no warning.

**Zones:** the floor squares are split in two again and again, until there is one zone for each light. Each cut goes straight across the longer side of the part. The lights of the part are divided over both halves as evenly as possible, and the cut is where the floor squares are divided in the same proportion, as closely as possible. This counts squares, so it works for every room shape. Zones only exist while lights are placed.

**Placing the light of a zone:**

1. List every place in the zone for each entry of `Lights` that is below its `Max` (section 8). Standing lights follow the marks and rules of furniture. Surface lights stand on furniture, and wall and ceiling lights hang above the floor, so the marks do not matter for them, and they do not change any.
2. Drop each place that is less than 3 squares from another light, also from one in another zone or an object with `GivesLight`. The distance is counted in steps to the side, up or down, never diagonally.
3. Pick one of the entries that still have a place, by weight, and roll one of its kinds that have a place, also by weight. If there is none, the zone stays dark.
4. The place with the highest sum of likes and dislikes wins. Between equal places, chance decides.

**Ceiling lights that like `middle`** look at the whole room instead of the zone, and only at the place they like best there. If that is too close to another light, the kind has no place. Such a light can end up in another zone, and the one that rolled it still gets its own. But the room never gets more lights than it has zones without a hearth. So if the middle already had a light, another zone can stay dark.

All lights are one pixel now. A larger one would count for as many zones as it has pixels. That is added together with the first such light. The minimum distance of 3 is a first guess.

### Placing clutter

Clutter is placed after the lights, one room or hallway at a time, with the rules from `Hallway` for hallways. Corridors and paddings get none. This step continues with the marks that the furniture and lights left. How much furniture a room has makes no difference.

**Steps for each room or hallway:**

1. Roll one percentage from `ClutterFullness`.
2. Fill the tables, with the entries whose objects have `StandsOn`.
3. Fill the floor, with all other entries.

**Filling the tables or the floor:**

1. Count the squares that its entries can use. On tables, those are the squares of the objects in `StandsOn` without a table light. On the floor, those are all squares that are not marked as closed. A square below a wall light or a ceiling light can be used.
2. The percentage of these squares, rounded up, is the number of pieces. So if a room has any free square on its tables, at least one piece is placed there. With two free bedside tables, one of them can stay empty.
3. Pick an entry by weight and roll one of its kinds, also by weight. The piece goes to the free square it likes best. Between equal squares, chance decides. If a kind has no free square, the other kinds of the entry are tried. If none has one, the entry is not picked again.
4. Repeat until the number is reached or no entry is left.

There is never a warning, because clutter is always optional.

### Placing secrets

A secret is a niche of one square, for loot or a switch. The library only gives its place, and the consumer decides what it is. Secrets are placed last, so they change nothing else in the map.

1. Roll the number of floor secrets and of wall secrets, if the caller did not set them.
2. For each one, pick a random room or hallway that still has a place, on any floor. Secret rooms count too. Corridors and paddings do not.
3. Pick one of its places by chance:
   - **`floor_secret`:** any floor square that is not a wall square. It can be under furniture. It is never on stairs or a ladder.
   - **`wall_secret`:** a wall square with a wall decoration. If the room has none left, any wall square where one could hang: not in a corner, and not at a window, a door or stairs. It can be behind a wall light.

A square has one secret at most. If no room has a place left, the map gets fewer, with a warning.

### Stairs between floors

- Every pair of neighboring floors is linked by one staircase or ladder. A hidden floor is linked only by its secret ladder.
- An `up` on one floor has its matching `down` on the same squares of the floor above. A secret ladder pairs with a normal one.
- A middle floor has both an `up` and a `down`, at different positions.
- Stairs only ever link floors. The way outside is always a door.

**Kinds:** the type file lists them with a weight, and one is rolled for each pair of floors. The way up from the largest floor uses `LargestFloorLinks`, all other pairs use `FloorLinks`.

- `Item` is `stairs` or `ladder`. A ladder is always 1×1.
- `Drawing` shows the stairs from above, with one text for each row of squares. It is `[".UE."]` if left out.
- `Width` 2 adds a second row to straight stairs, on the side away from the wall. It is 1 if left out. Turning stairs do not use it.

| In a drawing | Means |
|---|---|
| `U` | the entrance on the lower floor |
| `E` | the entrance on the upper floor |
| `m` | the middle, for longer or turning stairs |
| `.` | a square that stays open, in front of an entrance |
| space | not part of the stairs |

The first row is at the wall, and its left end is at the corner of the house. So where a drawing starts decides where the stairs can stand: with a dot, anywhere along the wall, and with anything else, only right in the corner.

```
.UE.     .UmE.     mE.
                   U
                   .
1×2      1×3       turning, in a corner
```

These drawings are the ones that are used and tested. A type file can have others, and they are not checked for mistakes. If a kind is left out, the others are picked more often.

**Entrances:** the entrance is the first step, so it is part of the stairs. The two floors use the same squares, but different ends as the entrance: you step on at one end and off at the other. Which end is on which floor is random. In front of every entrance is an open square. It can be a wall square of the room, and a door can be on it. On each floor, all squares except its own entrance count as the middle.

**On `Adjacent` floors,** stairs always stand against an outside wall. Both floors share a corner of the house, and the stairs are at the same distance from it on both. So they line up whatever size the floors get.

1. **Choose the place,** before any room is placed: a corner of the house, one of its two walls, and a distance along that wall. Turning stairs have no distance. If a floor has stairs up and down, the second ones are usually at the other end of the same wall, and otherwise at the other wall of the same corner.
2. **Place the rooms around it:** the stairs stand in an open room with `AllowStairs` if the floor has one, and that room gets the corner. Otherwise they stand in the hallway, which then runs along that wall. A floor with neither gets a stairwell: a hallway only as wide as the stairs need, along that side of the floor. It is not a room and does not count towards `NumberOfRooms`. There is always a way past the stairs.
3. **If the rooms do not fit,** see "Placing the rooms". The stairs move, and then become a ladder.
4. **Link the floors:** the largest floor is done first, then the floors above it going up, then the floors below it going down. Each new floor is moved so that its corner is over the one of the floor before it. With a ladder, an upper floor goes where it sticks out the least over the edge of the floor below it, which is nearly always not at all.
5. **Make them wider:** stairs with `Width` 2 get their second row if both floors still work with it. Otherwise they stay 1 wide.

**With `StairRooms`,** steps 1 and 2 are different. All drawings work in a stair room.

- **The room:** a small hallway with its own walls, and with the rules from `Hallway`. It is as long as the stairs and the open squares in front of them need. It stands in a corner of the house, at the end of a row of closed rooms, and is as deep as that row, so that it has a door to the hallway or open room behind it. Without closed rooms on that side, it stands beside the open rooms, which then form a row too. Other closed rooms can have their door in it.
- **Its size:** it does not count towards `NumberOfRooms`, and its space comes on top of that of the rooms. So the floor gets larger, but keeps its shape.
- **Its corner:** the first stairs get any corner, and the next ones the opposite one, so that everybody has to cross the floor to get further. The same goes for floor 0 with stairs up and down. If the rooms do not fit, the stairs move to any corner that the stairs next to them do not use.
- **The other rooms** are divided as if there were no stairs, so closed rooms can be on both sides of the floor.
- **If its stairs become a ladder** after the floor was placed, the stair room becomes a virtual room, unless a room can only be reached through it. The same goes for a stairwell.

**`PrefersLadder`:** the pair gets a ladder from the start if all rooms of its outer floor have it, secret ones not counted. The outer floor is the one further from the largest floor. This also works without `StairRooms`.

**Ladders** go into the finished floor, which can be moved and mirrored for it. The floors behind it are mirrored too, so that their stairs still fit. The first of these that works on both floors is used:

1. An open room, hallway or virtual room, whatever its `AllowStairs`. In a virtual room, it gets a landing of the size it needs, and the rest stays a virtual room.
2. A new landing at the edge, in the same spot on both floors, where it touches an open room or hallway on each. It uses a missing corner of the floor if it can. It makes the floor larger, but never larger than the start size, and on other floors never outside the largest one, whose own new landing counts as part of it.
3. A dead end, with a warning. Any room can hold one, apart from secret rooms.
4. A longer landing, with up to 4 free squares, because the open rooms of the two floors can be too far apart for the smallest one.
5. If nothing works, it is an error.

A landing is a small hallway. It has the ladder and one free square, so it is 2×3. The only normal room on a floor without a hallway counts as open, so a ladder there needs no warning. Hidden floors keep their own rule for secret ladders.

**For stairs and ladders:**

- **Free squares:** they never split the free squares around them, so nobody has to cross them to get past. In a hallway 1 wide, a ladder stands at an end.
- **Doors:** no door opens onto stairs or a ladder, on either floor. This includes the secret ladders of hidden floors, secret doors and the way into the map.

`Corridor` floors choose no place beforehand. They only get straight stairs of 1×2 or ladders, in an open room or a corridor, and stairs there have the same entrances. If only one of two linked floors is `Adjacent`, they get a ladder, and only that one can get a landing.

**Planned for later:**

- **A stair tower** for houses with 4 or more floors, counted from floor 0. It is at the side or in the middle, and is the same on every floor.
- **Stairs in large houses,** such as those of nobles, which should keep their stairs. See below.

**Stairs in large houses (in progress).** Stairs took a whole outside wall of a floor, in its hallway or an open room. Then all closed rooms had to fit in one row at the other side, instead of two, and many stairs became a ladder. It is solved in three steps. With the first one, this is left in 1,000 `NobleHouse` maps, measured on 2027-01-01:

| Stairs | Became a ladder |
|---|---|
| To the floor below floor 0 | 0 of 479 |
| From floor 0 to 1 | 6 of 1,000 |
| From floor 1 to 2 | 6 of 513 |

The ladders to attics are not counted here, because they are wanted: 112 from floor 1 to 2, and 134 from floor 2 to 3.

1. **Stair rooms (built).** See "With `StairRooms`" above. Of 507 floors 1 with two stairs, 83 have them at the same side. On floor 0, it was 117 of 476.
   - **On floor 0,** this is mostly in L-shaped houses. All floors are over the same part of the L, and the stairs are in opposite corners of that part.
   - **On floor 1,** they can be at the same side because floor 2 needs more space than floor 1. It can only be larger on a side where the stairs of floor 1 are at the same side. It is more common if floor 1 has a single closed room with a hallway beside it. See `KNOWN_ISSUES.md`.
2. **Spiral stairs** of 2×2, which fit in a smaller and square room. Both floors use the same four squares, but each floor can turn them freely. Going clockwise, the last step up comes just before the entrance, and the last step down just after it, so that the spiral always winds the same way. So a floor in the middle can have both in the same four squares. Order then: opposite corners, a spiral there, one spiral that all floors share, a ladder. Sometimes, by weight, the shared one is chosen from the start.
3. **A hall in the middle with grand stairs** from floor 0 to 1, 3 or more wide. Closed rooms are on both sides of it. The floor above is moved so that its hall is over the one below. The stairs further up, and those down from floor 0, are in stair rooms.

Villages have no stair rooms. They lost 25 stairs in 1,000 maps.

### Randomness

- The library uses its own random number generator, not `System.Random`.
- Each stage and each room gets its own sub-seed. Changing the furniture does not change the walls.
- Running the resolved settings with the same seed and rule files reproduces the same map.
- Type files are sorted by name before a random pick, so the result does not depend on the operating system.
- Adding or removing a type file can change which type a seed picks when `Type` is not set or matches no file. Set `Type` to an existing file to avoid this.

### Known issues

The `Adjacent` workflow is complete. What is known and left as it is for now is listed in [KNOWN_ISSUES.md](KNOWN_ISSUES.md).

## 11. Forest (later)

- Diffusion-limited aggregation creates passable and non-passable terrain.
- Unreachable passable areas are found with a flood fill and turned into thick trees.
- Non-passable terrain becomes thick trees. Passable terrain becomes clearings.
- Clearings are filled with single trees, bushes and similar content.

Forest will be a type file that uses a new `Terrain` generator. Until that is built, there is no `Forest.json`, so asking for Forest rolls one of the existing files.

## 12. Work phases

The whole workflow is built for Village first, from the top down. Other types are added afterwards as type files.

| Phase | Done when |
|---|---|
| 1. Foundation | Settings, `Objects.json`, `Village.json` and `Default.json` load, settings are checked and resolved, and seeded randomness works |
| 2. Export | A hand-made map plan is drawn and saved as `.ora` files that open correctly in Krita or GIMP |
| 3. Adjacent maps | `GenerateOverallMap` plans village floors with rooms, hallways, doors, windows and aligned stairs, and exports the architecture maps |
| 4. Corridor floors | Villages that ask for `Corridor` are planned with every room reachable |
| 5. Secrets | Secret rooms and padding appear at the expected rates and look the same on the map |
| 6. Filling rooms | Every room gets furniture, clutter and lights, and passes every placement rule across many seeds |
| 7. Single rooms | The Room scope works through the same steps as a map |
| 8. More types | Crypt works by adding `Crypt.json`, with no code changes. Then TownHouse, Manor and Dungeon, the Terrain generator for Forest, and traps, enemies and loot |

Every phase includes tests that the same seed gives the same output. Tests also use a small made-up type file with different settings from Village, so Village-only assumptions are caught early.

**Test houses:** a small set of finished map plans is saved as JSON with the tests. The steps that come after the map plan, such as windows and furniture, are tested on them, so no map has to be generated first. It is a quick check, not a full one. The set has real houses and a few hand-made ones for special cases.
