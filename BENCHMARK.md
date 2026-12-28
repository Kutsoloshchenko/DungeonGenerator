# Adjacent benchmark

**Proposed:** measured on 2026-12-28 on commit `e717fa0`, with the finished workflow. It replaces the old benchmark once it is accepted.

Each case has 1,000 villages, seeds 1 to 1,000, with `ConnectionType` set to `Adjacent` and everything else rolled unless the case names it.

## Must stay 0

These were 0 in every case:

- crashes, meaning any error other than the planned ones
- maps with a normal room more than 2 squares over its range on a side
- maps with a secret room or padding over its range
- maps with a door right next to stairs or a ladder
- maps with loose solid wall that should have been cut off

## Counts

All counts are maps out of 1,000, except extra paddings, which are counted one by one.

| Case | Failed | Room 1 or 2 over its range | Part cut off | Solid wall | Landing | Stairs | Ladder | Ladder in a dead end | Way in through another room | Extra paddings |
|---|---|---|---|---|---|---|---|---|---|---|
| Default | 0 | 72 | 55 | 27 | 358 | 496 | 567 | 11 | 0 | 24 |
| 6 rooms | 0 | 85 | 50 | 27 | 365 | 535 | 624 | 14 | 0 | 28 |
| 9 rooms | 0 | 209 | 71 | 22 | 172 | 548 | 621 | 25 | 0 | 19 |
| 12 rooms | 0 | 228 | 87 | 34 | 67 | 556 | 613 | 18 | 0 | 40 |
| 15 rooms | 15 | 341 | 157 | 47 | 42 | 558 | 607 | 17 | 2 | 124 |
| LShape | 0 | 56 | 37 | 19 | 359 | 500 | 568 | 12 | 0 | 8 |
| TShape | 0 | 79 | 43 | 26 | 359 | 495 | 574 | 5 | 0 | 3 |
| UShape | 0 | 891 | 197 | 76 | 266 | 387 | 474 | 5 | 3 | 71 |
| UShape, 3 rooms | 0 | 1,000 | 260 | 6 | 0 | 0 | 173 | 0 | 0 | 106 |
| 14x12 | 158 | 72 | 60 | 32 | 326 | 426 | 520 | 10 | 0 | 31 |

All failed maps gave a clear error that a room does not fit on any floor. Ladders include the ones to hidden floors.

## Times

Milliseconds for each map, in a Release build, one map at a time, seeds 1 to 1,000. Typical is the median.

| Case | Average | Typical | 99 of 100 are under | Slowest (seed) |
|---|---|---|---|---|
| Default | 4.0 | 2.7 | 20 | 58 (402) |
| 6 rooms | 3.0 | 2.5 | 8 | 11 (999) |
| 9 rooms | 4.0 | 3.1 | 11 | 14 (765) |
| 12 rooms | 5.1 | 4.0 | 13 | 16 (341) |
| 15 rooms | 11.0 | 5.4 | 251 | 320 (92) |
| LShape | 2.5 | 2.0 | 10 | 15 (157) |
| TShape | 2.6 | 2.1 | 10 | 19 (609) |
| UShape | 4.9 | 4.5 | 12 | 21 (609) |
| UShape, 3 rooms | 3.7 | 3.8 | 5 | 5 (410) |
| 14x12 | 4.4 | 1.8 | 21 | 29 (746) |

## Compared with the old benchmark

The old one was set on 2026-12-27, before the workflow was finished. It had 7 of these 10 cases.

| Case | Failed, old | Failed, new | Room over its range, old | New | More than 2 over, old | New | Average ms, old | New |
|---|---|---|---|---|---|---|---|---|
| Default | 0 | 0 | 35 | 72 | 8 | 0 | 8.3 | 4.0 |
| 12 rooms | 0 | 0 | 96 | 228 | 27 | 0 | 17.5 | 5.1 |
| LShape | 0 | 0 | 78 | 56 | 19 | 0 | 12.4 | 2.5 |
| TShape | 0 | 0 | 129 | 79 | 49 | 0 | 13.2 | 2.6 |
| UShape | 0 | 0 | 714 | 891 | 95 | 0 | 11.4 | 4.9 |
| UShape, 3 rooms | 0 | 0 | 999 | 1,000 | 1 | 0 | 4.7 | 3.7 |
| 14x12 | 128 | 158 | 16 | 72 | 1 | 0 | 3.6 | 4.4 |

- **Better:** no room is more than 2 squares over its range any more. Before, the worst was 9.
- **Worse, 14x12 fails more often:** the hallways of `Village` are now always 2 wide. With the old width of 1 to 2, the same code fails 115 times.
- **More rooms are 1 or 2 squares over** in five of the seven cases. The rules allow this, but the cause was not looked into.
- **Times are only a rough comparison:** the old ones came from seeds 1 to 300 and an earlier run.

## After a change

- **Worse:** an error. Find the cause before going on.
- **Better:** find out where the improvement comes from. It can then become the new benchmark.
- **Reading the counts:** the same code always gives the same counts, so any difference comes from a change. Landings, stairs, ladders and extra paddings are neither better nor worse, but a difference there needs an explanation too.
- **Reading the times:** they differ between runs and computers. Measure the old and new code on the same computer, one after the other, before calling it slower.
- **Changes to `Village.json`** change the counts too. Measure again and agree on a new benchmark.
