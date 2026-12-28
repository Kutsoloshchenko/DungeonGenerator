# Adjacent benchmark

**Paused:** set before the workflow was finished. Changes are not measured against it for now. It is measured again when the workflow is complete.

What the `Adjacent` workflow has to match, set on 2026-12-27. Each case has 1,000 villages, seeds 1 to 1,000, with `ConnectionType` set to `Adjacent` and everything else rolled unless the case names it.

| Case | Failed maps | Maps with a room over its range | Of those, more than 2 squares over on a side | Worst side | Maps with an oversized secret room | Maps with an oversized padding | Extra paddings | Maps with a door at stairs or a ladder | Maps with stairs | Average ms | Typical ms |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Default | 0 | 35 | 8 | 6 | 0 | 0 | 183 | 0 | 515 | 8.3 | 4.1 |
| 12 rooms | 0 | 96 | 27 | 9 | 0 | 0 | 226 | 0 | 564 | 17.5 | 10.0 |
| LShape | 0 | 78 | 19 | 6 | 0 | 0 | 105 | 0 | 513 | 12.4 | 4.9 |
| TShape | 0 | 129 | 49 | 8 | 0 | 0 | 122 | 0 | 506 | 13.2 | 5.2 |
| UShape | 0 | 714 | 95 | 7 | 0 | 1 | 36 | 0 | 328 | 11.4 | 6.4 |
| UShape, 3 rooms | 0 | 999 | 1 | 4 | 0 | 0 | 16 | 0 | 0 | 4.7 | 4.5 |
| 14x12 | 128 | 16 | 1 | 4 | 4 | 5 | 167 | 0 | 392 | 3.6 | 2.6 |

All failed maps gave a clear error, and none crashed. All tests in `AdjacentMapTests` and `SmokeTest` passed.

**After a change:**

- **Worse:** an error. Find the cause before going on.
- **Better:** find out where the improvement comes from. It can then become the new benchmark.
- **Reading the counts:** the same code always gives the same counts, so any difference comes from a change. Extra paddings and maps with stairs are neither better nor worse, but a difference there needs an explanation too. On UShape floors, normal rooms may be over their range.
- **Reading the times:** they differ between runs and computers. Measure the old and new code on the same computer, one after the other, before calling it slower. They come from seeds 1 to 300 in a Release build, one map at a time. Typical is the median.
- **Changes to `Village.json`** change the counts too. Measure again and agree on a new benchmark.
