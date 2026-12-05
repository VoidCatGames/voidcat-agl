# Golden check — VoidCat fork

Proves an engine change leaves every layout **bit-identical** (canvaskit_34). `GoldenReplay` lays out a fixed
set of graphs through CodeCompass's `VCGraphLayout` (CanvasKit — the only way CodeCompass reaches the engine) and
compares a SHA-256 of each result with the stored one. The hash covers every node position, every sampled route
point, group boxes and reversed edges, with floats written as their exact bits, so a one-ulp move fails.

## The sets
- `requests/*.req` — 28 requests Lookout really sent the engine inside Unity (captured by CodeCompass's
  `LookoutAglRequestCapture`): node sizes from Unity's text measurement, ports, edges, options, and (`ADJ`) the
  positions Lookout's reposition hook set. Examples, Stress, Sovereign and the whole CodeCompass project; full
  layouts, re-routes in every routing mode, class layouts. Hashes: `expected_unity*.tsv`.
- 360 seeded random graphs (generated in code, no data): sizes, groups, ports on every face, multi-edges,
  self-loops, cycles, weights; both algorithms, both directions, every routing, with and without a hook.
  Hashes: `expected_random*.tsv`.

## One hash file per platform
The engine calls `Math.Sin`, `Cos`, `Atan2` and `Pow`, and .NET takes those from the operating system's math
library: Windows and Linux can round the last bit differently. MDS (Stress) iterates and spline routing builds on
such values, so a last-bit difference can move a layout. On 2026-12-04, at the same commits, 3 of the 360 random
cases (069, 195, 249: Stress, Splines) came out differently on Windows than on Linux: one by a last bit, two by up
to 1.5 px. So each platform keeps its own hashes: `expected_<set>.tsv` is Linux's, `expected_<set>.windows.tsv`
Windows's. `check` reads this platform's file, and `write` writes only this platform's file.

A layout change has to be checked, and the hashes written, on each platform: run `check` on the other platform before
`write` there, so its file is only rewritten for the change you meant.

## Run
1. Build the engine: `dotnet build -c Release GraphLayout/MSAGL`
2. Unity must have compiled CodeCompass at least once (the tool loads `Library/ScriptAssemblies/VoidCat.CanvasKit.Editor.dll`).
3. `dotnet run -c Release --project tools/golden -- check`

Options: `--threads N` (sets every `AglThreading` switch — path search, cone spanner; default 1, set after CanvasKit's layout
provider has set its own counts; every count must give the same hashes),
`--repeat N` (lays each case out N times in the same process; all must match), `--dump <folder>` (writes each
layout's text, for diffing). Folders are assumed side by side (`..\CodeCompass`) and Unity 6000.6.12f1; override
with `-p:CodeCompass=... -p:UnityManaged=... -p:AglDll=...` (all three: see `GoldenReplay.csproj`).

`write` instead of `check` rewrites the hash files. Do that **only** when a layout change is intended and has been
reviewed — and say so in the commit. Note: the hashes depend on CanvasKit's `AglLayoutProvider` too (it samples
the routes), so a CanvasKit change that moves layouts also needs new hashes here and in CodeCompass's
`CanvasKit/Tests/AglGolden~/expected.tsv` (the same dump, on a subset of the requests).

Hashes as stored: engine `voidcat` @ 282f0c6, CodeCompass with the LeftRight-ports fix (2026-10-08), on Linux.
The same layouts pass on Linux at `voidcat` @ 412a51f with CanvasKit @ 7a8d7de (2026-12-04). Windows hashes: written
2026-12-04 at those commits.
