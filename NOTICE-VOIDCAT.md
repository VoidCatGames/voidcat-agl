# NOTICE — VoidCat AGL

**VoidCat AGL** is a fork of **Microsoft Automatic Graph Layout (MSAGL)**
by VoidCat Studios LLC.

- Upstream project: https://github.com/microsoft/automatic-graph-layout
- Upstream copyright: © Microsoft Corporation
- Upstream license: MIT (see `LICENSE` at the root of this repository —
  unchanged from upstream and applying to this fork in full)
- Fork point: upstream `master` @ commit `d3ae8e8` (2026-07-12)
- Fork maintained at: https://github.com/VoidCatGames/voidcat-agl

Only the core layout engine (`GraphLayout/MSAGL`, built as
`VoidCat.Agl.dll`) is built and distributed by VoidCat Studios. The
remaining projects in this repository (viewers, samples, tests) are
retained as-is from upstream and are not built or shipped.

## Modifications by VoidCat Studios LLC

All VoidCat changes are marked in-source with `// VoidCat fork:` comments
and live on the `voidcat` branch; `master` remains a clean mirror of
upstream.

1. **External package dependencies removed**
   (`GraphLayout/MSAGL/AutomaticGraphLayout.csproj`): dropped the
   `DotNet.ReproducibleBuilds` (build tooling) and `System.Text.Json`
   package references and NuGet packing configuration, making the core
   build fully self-contained.
2. **`System.Text.Json` usage removed**
   (`GraphLayout/MSAGL/DebugHelpers/DebugCurveCollection.cs`): the
   debug-curve file dump/read helpers are disabled no-ops. This was the
   sole use of the dependency; no layout functionality is affected.
3. **Assembly and namespace rename**: `Microsoft.Msagl` →
   `VoidCat.Agl` throughout the core project (scripted:
   `tools/voidcat-rename.ps1`; assembly name `VoidCat.Agl.dll`). The
   rename exists to (a) avoid duplicate-assembly collisions in Unity
   projects that also contain the original `Microsoft.Msagl.dll`, and
   (b) avoid distributing a modified library under Microsoft's name.
   It does not assert any change of copyright: the renamed code remains
   © Microsoft Corporation under the MIT license, with VoidCat
   modifications © VoidCat Studios LLC under the same license.
4. **Rectilinear path search: in-edges walked by index**
   (`Routing/Rectilinear/SsstRectilinearPath.cs`, `Routing/Visibility/VisibilityVertex.cs`): the A* search
   iterated each vertex's in-edges through `IEnumerable`, boxing an enumerator per vertex expansion (4 million on a
   107-event graph's Rectilinear re-route); it now walks the list by index, as it already walked out-edges. Same
   edges, same order.
5. **Rectilinear path search: priority queue without a dictionary**
   (`Routing/Rectilinear/VertexEntryQueue.cs`, new; `SsstRectilinearPath.cs`, `VertexEntry.cs`): the search's queue
   is the same binary heap as `GenericBinaryHeapPriorityQueue<T>` — same layout, comparisons and sift order, so
   entries leave in the same order, ties included — but each entry carries its own heap element instead of a
   `Dictionary` lookup (a hash, an insert and a remove per entry).
6. **Rectilinear path search: inner loop trimmed** (`SsstRectilinearPath.cs`, `VertexEntry.cs`): cost weights
   read from fields, the target point read once per search, the direction to a neighbour computed once and passed
   down instead of recomputed, neighbour slots cleared inline. Every arithmetic expression is unchanged.
7. **Rectilinear path search: entries are their own heap elements** (`VertexEntryQueue.cs`, `VertexEntry.cs`):
   the heap index and priority live on the entry, not in a second object per entry. Same comparisons, same values.
8. **Optional parallel rectilinear path search** (`Core/AglThreading.cs`, new public API;
   `MsmtRectilinearPath.cs`, `SsstRectilinearPath.cs`, `VisibilityVertexRectilinear.cs`):
   `AglThreading.RectilinearPathSearchThreads` (default 1 = the upstream loop, unchanged). Above 1, a single-stage
   path's source/target vertex pairs are searched on worker threads, each in its own per-vertex entry slot, and
   folded in pair order; a pair is only ever taken from a search run with the cost bound the sequential loop would
   have given it (pairs after an improvement are searched again), so the result is the sequential one.
9. **Spline routes no longer depend on earlier layouts** (`Core/Geometry/Point.cs`, `Routing/SplineRouter.cs`):
   the bundler's random step directions (`Point.RandomPoint`, used by simulated annealing) came from one static
   `Random(1)` for the whole process, so multi-edges and bundled Splines came out differently depending on what
   had been laid out before. Each `SplineRouter` run now starts its own `Random(1)`, per thread, and puts the
   previous one back afterwards. A layout now gives the routes the first layout in a fresh process gave.
10. **Rectilinear path search: no allocation per expansion** (`Routing/Rectilinear/SearchScratch.cs`, new;
   `SsstRectilinearPath.cs`, `MsmtRectilinearPath.cs`, `VertexEntry.cs`, `VertexEntryQueue.cs`,
   `VisibilityVertexRectilinear.cs`): vertex entries, the priority queue and the visited list come from a scratch
   object per search slot that is emptied when the next edge starts (the previous edge's entries are dead by then);
   a vertex's four-entry array is kept between searches and marked not live instead of dropped. Every entry is
   filled exactly as a new one was, so searches see the same values in the same order. Allocation per Rectilinear
   re-route: 343 → 132 MB (107-event graph), 718 → 298 MB (whole CodeCompass project).
11. **Parallel rectilinear path search: one hand-off per path found** (`MsmtRectilinearPath.cs`,
   `SsstRectilinearPath.cs`): instead of rounds of one pair per thread, all remaining pairs are searched until one
   finds a path (the calling thread searches too); searches on later pairs then give up, as their results would be
   discarded. Still folded in pair order with the sequential bounds (item 8), so the result is the sequential one.
   Only runs with `AglThreading.RectilinearPathSearchThreads` above 1.
12. **Optional parallel cone spanner** (`Core/AglThreading.cs`: `ConeSpannerThreads`, default 1 = upstream, and
   `ForEachIndex`; `Routing/Spline/ConeSpanner/ConeSpanner.cs`, `LineSweeper.cs`): the spline router's visibility
   graph over obstacles with no border polyline (the top level — where nearly all its time goes) sweeps its cone
   directions on several threads. Each sweep records the edges it would add instead of adding them; they are then
   added direction by direction, so the graph receives exactly the sequential loop's AddEdge calls in its order.
   Sweeps with a border polyline (inside a cluster) insert points into it, so they stay sequential.
13. **Rectangle trees built without boxing** (`Core/Geometry/RTree/RectangleNode.cs`): for point rectangles
   (`RectangleNode<T, Point>`) the tree is built on unboxed `Rectangle` values — the same seeds, comparisons, unions
   and areas in the same order — instead of through `IRectangle<Point>`, which boxed a new rectangle for every union.
   Same tree, node for node. The bundler's triangulation tree on the whole CodeCompass project: ≈ 175 → 55 ms.
14. **Network simplex layering: edges walked by index** (`Layout/Layered/Layering/NetworkSimplex.cs`;
   `Core/GraphAlgorithms/BasicGraphOnEdges.cs`: `OutEdgeArray`/`InEdgeArray`): the subtree walk, cut and layer
   updates ran `foreach` over each vertex's edge arrays through `IList`, allocating an enumerator per vertex visit,
   once per simplex iteration. They now index the arrays — same edges, same order (out-edges, then in-edges).
   Layered layout of the 107-event graph ≈ 25–30 % faster; 47 MB less allocated per layout.
15. **Progress events only built when heard** (`Core/AlgorithmBase.cs`): `ProgressSteps` created a
   `ProgressChangedEventArgs` on every step and then dropped it when nothing listened (≈ 13 MB per layout of the
   107-event graph). It is now created only when there is a listener. Progress reporting is unchanged.
16. **`PixelPoint` given a namespace** (`Layout/OverlapRemovalFixedSegments/PixelPoint.cs`): the internal struct was
   the assembly's only type outside a namespace, which the Unity Asset Store Validator reports. It is now in
   `VoidCat.Agl.Layout.OverlapRemovalFixedSegments`, beside the two classes that use it. No code changed.

"Microsoft" is a trademark of Microsoft Corporation. This fork is not
endorsed by, affiliated with, or supported by Microsoft.

_This NOTICE ships alongside `VoidCat.Agl.dll` (together with the MIT
license text as `LICENSE-MSAGL.txt`) in VoidCat Studios products, including
the CodeCompass Unity package._
