# Known issues

Problems that are known and left as they are for now. Most were found in the two reviews of `Adjacent` floors on 2026-12-28. The seeds are for whole maps with `ConnectionType` `Adjacent`, unless a point says otherwise. A later version can give other maps for the same seeds. The numbers and seeds are from before every room got its own walls on 2026-12-30, unless a point says otherwise.

## Maps that fail

A map that cannot be planned gives a `MapPlanningException`. The library does not try again on its own. This is by design: the caller passes a new seed.

- **Types without hallways:** more dead ends can be rolled than the open rooms on a floor can connect, if no hall is allowed there either. `Village` without its hallway failed in 167 of 1,000 maps, for example with seeds 3 and 35. Until this is fixed, give types with `Adjacent` floors a `HallwayWidth`. A possible fix is to never roll more dead ends than a floor can connect.
- **Small map sizes:** with at most 14x12 squares, 185 of 600 maps of `Village` failed. Every room has its own walls, so rooms need more space than before, and smaller sizes fail even more often. Without a set size, none of 600 failed. Measured with the stairs of 2026-12-31.
- **Large maps:** `Village` with 15 rooms failed in 39 of 2,000 maps, for example with seeds 16, 28 and 92. With 6, 9 or 12 rooms, it did not fail. On 2027-01-01, none of 800 with 15 rooms failed.
- **Default settings, rarely:** 1 of 2,000 maps of `Village` failed, because the storage did not fit on any floor (seed 1685). Measured on 2026-12-31.
- **`LargestFloorLevel` 1 with 8 rooms:** 15 of 3,000 maps of `Village` failed, for example with seeds 547, 764 and 816. The error only says "Sequence contains no elements". It comes from `AdjacentSplitter`, which gets an empty list. Measured on 2026-12-31.
- **Other settings, rarely:** 1 of 2,000 maps of `Village` failed in each of these cases:
  - the floors are set (seed 1770)
  - the map size is set (seed 560)
  - 3 secret rooms and 3 paddings are asked for (seed 1174)
  - `LargestFloorLevel` is set (seed 746)
- **Only very small rooms:** if every room is exactly 4×4, a UShape failed in 448 of 600 maps.

## Maps that work, but are not perfect

- **Narrow arms:** an arm of an LShape room can be narrower than `MinArmWidth`. This happened in 1 of 600 maps of a type with large rooms (seed 128), and never in `Village`.
- **Closed off entrance room:** solid wall can close off the room that should have the way in. Another room then gets it, with a warning. This happened in 1 or 2 of 2,000 maps of `Village` with 15 rooms (seed 446).
- **Loose squares of solid wall:** a few can be left on maps that mix `Adjacent` and `Corridor` floors. This happened in 6 of 3,000 maps of `Village` with `Corridor` above ground and `Adjacent` below.
  - **Effect:** only extra wall. Every room can still be reached.
  - **Cause:** the wall is kept because it lies under a corridor, and then that part of the corridor is removed when corridors are shortened.
  - **Fix:** it goes away when `Corridor` is replaced.
- **Floors that stick out:** an upper floor can stick out over the edge of the floor below it. In 1,000 maps each, this happened to 34 of 820 floors above floor 1 in `NobleHouse`, and to 38 of 462 in `Village`. Measured on 2027-01-01. There are two causes:
  - Its rooms need more space at their smallest, in every way to cut the floor that was tried.
  - Another way to cut it would stay over the floor below, but leaves more empty space or does not work with the stairs.
- **Stairs at the same side of a floor with one closed room:** with a hallway that links its two stair rooms, the stairs are moved to the same side more often. The cause is not known. In 250 maps of `NobleHouse` with 6 rooms, 25 of 128 floors 1 with two stairs have them at the same side. In default houses, it is rare. Measured on 2027-01-01.
- **Landings that stick out:** a landing for a ladder can look like a small tower beside the house. There were 10 in 300 default `Village` maps. Stairs no longer need one.
- **Few stairs from floor 1 to floor 2:** 31% of the rolled stairs become a ladder in default `Village` maps, because floor 2 does not fit with them. Stairs hold floor 2 in a corner of floor 1, so it often cannot be larger than floor 1. What counts is how large floor 2 is compared to floor 1, not how large the floors are. Left as it is for villages, but large houses must keep their stairs, see "Planned for later" in "Stairs between floors" of the [spec](SPEC.md). On 2027-01-01, floors were sorted by size and the attic got its own floor, which helps: in 1,000 maps, 8 of 102 stairs from floor 1 to 2 are lost instead of 27. The table is older. Measured on 2026-12-31 in 4,000 maps for each case, and 2,000 for the last one:

  | Case | Lost from floor 1 to 2 | Lost from floor 0 to 1 |
  |---|---|---|
  | `Village` as it is | 127 of 408 (31%) | 90 of 2,501 (3.6%) |
  | Largest size of every room +2 | 124 of 408 (30%) | 51 of 2,501 (2.0%) |
  | Smallest and largest size +2 | 146 of 408 (36%) | 94 of 2,499 (3.8%) |
  | Smallest and largest size +4 | 155 of 408 (38%) | 97 of 2,498 (3.9%) |
  | Map size set to 40x40 | 127 of 408 (31%) | 85 of 2,501 (3.4%) |
  | 12 rooms | 426 of 620 (69%) | 634 of 2,501 (25%) |
  | Only the attic on floor 2 | 15 of 408 (3.7%) | 110 of 2,501 (4.4%) |
  | `LargestFloorLevel` 1 | 55 of 354 (16%) | 68 of 938 (7.2%) |

  In `Village` as it is, by the number of rooms without secret ones: 90 of 111 (81%) were lost with more rooms on floor 2 than on floor 1, 32 of 266 (12%) with as many, and 5 of 31 (16%) with fewer. With one room on each floor, it was 6 of 224 (2.7%).
- **More ladders on small maps:** with at most 14x12 squares, 54 of 313 rolled stairs from floor 0 to 1 became a ladder. A map with rooms that do not fit gets ladders before it fails.
- **Solid wall instead of stairs:** if stairs become a ladder after the floor beside them was placed, the stair room or stairwell there is removed. If another floor lies over or under it, it becomes solid wall. Stair rooms were removed in 19 of 250 maps of `NobleHouse` with a UShape, and some of them became solid wall, for example with seed 10. That was before rooms were shared by space, and it is probably more now, because more stairs are lost there. In 1,000 default maps each of `NobleHouse` and `Village`, no stair room or stairwell was left without stairs. Measured on 2027-01-01.
- **Few stairs in noble houses with a UShape:** since rooms are shared by space, upper floors are larger and fit less often with the stairs. In 500 maps of `NobleHouse`, these stairs became a ladder. Other shapes lose few. Measured on 2027-01-01.

  | Stairs | Before sharing by space | Now |
  |---|---|---|
  | To the floor below floor 0 | 44 of 247 | 96 of 247 |
  | From floor 0 to 1 | 111 of 500 | 175 of 500 |
  | From floor 1 to 2 | 79 of 256 | 99 of 256 |

- **More solid wall in large houses:** larger upper floors also leave more space that no room can use. 725 of 1,000 default `NobleHouse` maps have some solid wall, and it was 636 before rooms were shared by space. Measured on 2027-01-01.
- **Long stairwells:** about 7 in 10 stairs ends on the other floors of `Village` are in a stairwell, because those floors often have no open room for them. It runs along a whole side of the floor, so it can look like a narrow hallway.
- **Narrow gaps of solid wall:** two parts of a floor can leave a gap one square wide between them, which is filled with solid wall. In 3 of 1,000 maps of the tests, it reached the outer edge.
- **Irregular floors:** leftover space that is cut off can leave a floor with an odd outline, with a warning. This happens in about 30% of default `Village` maps. It was 18% before secret rooms and decoys became smaller. Measured on 2026-12-31. It was more frequent with a UShape in an earlier measurement. Since rooms are shared by space, it is also more frequent in houses with many rooms: 146 of 300 maps of `NobleHouse` with 16 rooms and `TopFloor` 2, instead of 84, and 149 of 300 of `Village` with 15, instead of 101.
- **Doors beside doors:** if a wall has no other place, a door can be beside another one, or even share a square with it. This happened on 4 of 2,879 floors, all of a type made for the tests. Measured with own walls.

## Type files are not checked

Type files are assumed to be correct. A mistake in one can give an unclear error or a wrong map. Checks come later.

## Not covered by a test

- solid wall that closes off the entrance room
- a floor that needs a hallway or hall only because all its rooms are dead ends
- landings that are larger than needed
- the kind of door between two open rooms
- `MaxPerFloor` when a room moves to another floor
- the seed when floors are linked

## Small clean-ups for later

None of these change what the library does.

- `FloorLayout`: `GetAreas` and `GetDoorPlaces` remember their first answer and ignore `rules` after that. The comments should say so.
- `FloorStack`: `Space` means something else than in `FloorLayout`, and the `Area` property has the same name as the `Area` type.
- `FloorGenerators` and `SettingsCheck` contain the same check of a room's floors. It could be one method on `RoomRules`.
- `SettingsService` and `SettingsCheck` both check for too few rooms.
- `FloorGenerators.FindForExtraFloors` is only used by `RoomChoice`, and could move there.
- `AdjacentGrower` takes `GrowTries` from a helper of another service. The number belongs in shared code.
- `AdjacentSplitter`: the arguments of `MakeLShape(room, corner, true, true, false)` should be named.
- The sort by `Y` and then `X` is written out six times.
- `Enums`: `RoomSizes` and `MovedRooms` are not used. If they are removed, the other numbers must stay the same, or all maps change.
- `SquareGeometryTests` also tests `FloorOutline`, which should have its own file.
- `AddHalls` is not used now. It is kept on purpose and marked as obsolete.
