// VoidCat fork: the golden check (canvaskit_34). Lays out a fixed set of graphs through CanvasKit's
// VCGraphLayout — the only way CodeCompass reaches the engine — and compares a SHA-256 of every result
// (every node position, every sampled route, floats as their exact bits) with the stored hashes.
// An engine change that moves anything by one ulp shows up here. See README.md.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using VoidCat.CanvasKit.Layouts;

static class GoldenReplay {
    static readonly CultureInfo INV = CultureInfo.InvariantCulture;

    // A case builds a FRESH request + options every time it is laid out.
    sealed class Case { public string Name; public Func<(VCGraphLayoutRequest, VCGraphLayoutOptions)> Make; }

    static int Main(string[] args) {
        // CanvasKit's and Unity's assemblies come from the CodeCompass project and the Unity install
        // (GoldenReplay.csproj puts the folders in the runtime config).
        var probe = ((AppContext.GetData("GoldenReplay.ProbeDirs") as string) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            var n = new AssemblyName(e.Name).Name;
            foreach (var d in probe) { var p = Path.Combine(d, n + ".dll"); if (File.Exists(p)) return Assembly.LoadFrom(p); }
            return null;
        };
        return Run(args);
    }

    static int Run(string[] args) {
        var mode = args.Length > 0 ? args[0] : "check";
        if (mode != "check" && mode != "write") { Usage(); return 2; }
        int threads = 1, repeat = 1;
        string dumpDir = null;
        for (var i = 1; i < args.Length; i++) {
            switch (args[i]) {
                case "--threads": threads = int.Parse(args[++i], INV); break;
                case "--repeat":  repeat  = int.Parse(args[++i], INV); break;
                case "--dump":    dumpDir = args[++i]; break;
                default: Usage(); return 2;
            }
        }
        var here = AppContext.GetData("GoldenReplay.Dir") as string ?? Directory.GetCurrentDirectory();
        // CanvasKit's layout provider sets the engine's thread counts for the machine when it first loads; load it
        // now, so --threads (or the default of 1) is what the layouts run with.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(
            typeof(VCGraphLayout).Assembly.GetType(PROVIDER_TYPE, throwOnError: true).TypeHandle);
        SetThreads(threads);

        Console.WriteLine($"platform: {Platform}");
        var ok = true;
        ok &= RunSet("unity",  RequestCases(Path.Combine(here, "requests")), here, mode, repeat, dumpDir);
        ok &= RunSet("random", RandomCases(360),                             here, mode, repeat, dumpDir);
        Console.WriteLine(mode == "write" ? "hashes written" : ok ? "ALL GOLDEN OK" : "GOLDEN FAILED");
        return ok ? 0 : 1;
    }

    static void Usage() =>
        Console.WriteLine("usage: GoldenReplay [check|write] [--threads N] [--repeat N] [--dump <folder>]");

    // Every AglThreading switch the engine has (each must give the same layouts at any count).
    static void SetThreads(int n) {
        foreach (var p in typeof(VoidCat.Agl.Core.AglThreading).GetProperties())
            if (p.PropertyType == typeof(int) && p.CanWrite && p.Name.EndsWith("Threads")) p.SetValue(null, n);
    }

    const string PROVIDER_TYPE = "VoidCat.CanvasKit.Layouts.AglLayoutProvider";

    // The engine calls Math.Sin, Cos, Atan2 and Pow, which .NET takes from the operating system's math library, and
    // Windows and Linux can differ in the last bit. A last-bit difference can move a Stress layout or a spline route,
    // so each platform keeps its own hashes: expected_<set>.tsv is Linux's, expected_<set>.windows.tsv Windows's.
    static string Platform =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    // The hash file for this platform: expected_<set>.tsv on Linux, expected_<set>.<platform>.tsv elsewhere.
    static string ExpectedPath(string here, string set) =>
        Path.Combine(here, Platform == "linux" ? $"expected_{set}.tsv" : $"expected_{set}.{Platform}.tsv");

    static bool RunSet(string set, List<Case> cases, string here, string mode, int repeat, string dumpDir) {
        var expectedPath = ExpectedPath(here, set);
        if (mode == "check" && !File.Exists(expectedPath)) {
            Console.WriteLine($"{set}: no hashes for {Platform} ({Path.GetFileName(expectedPath)}). Run write on this platform first, on an engine that passes elsewhere.");
            return false;
        }
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        if (mode == "check")
            foreach (var raw in File.ReadAllLines(expectedPath)) {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t'); expected[f[0]] = f[1];
            }
        var written = new StringBuilder();
        written.Append("# SHA-256 of each case's layout dump (GoldenReplay.Dump). Regenerate only when a layout change is intended.\n");
        var failures = 0; var sw = Stopwatch.StartNew();
        foreach (var c in cases) {
            string first = null;
            for (var r = 0; r < repeat; r++) {
                var dump = Layout(c);
                if (r == 0) {
                    first = dump;
                    if (dumpDir != null) { Directory.CreateDirectory(Path.Combine(dumpDir, set)); File.WriteAllText(Path.Combine(dumpDir, set, c.Name.Replace('/', '_') + ".txt"), dump); }
                } else if (dump != first) { Console.WriteLine($"  {set}: {c.Name}: layout {r + 1} differs from layout 1"); failures++; break; }
            }
            var hash = Hash(first);
            written.Append(c.Name).Append('\t').Append(hash).Append('\n');
            if (mode == "check") {
                if (!expected.TryGetValue(c.Name, out var want)) { Console.WriteLine($"  {set}: {c.Name}: no stored hash"); failures++; }
                else if (want != hash) { Console.WriteLine($"  {set}: {c.Name}: layout changed"); failures++; }
            }
        }
        if (mode == "write") File.WriteAllText(expectedPath, written.ToString());
        Console.WriteLine($"{set}: {cases.Count} cases, {failures} failed, {sw.ElapsedMilliseconds} ms");
        return failures == 0;
    }

    static string Layout(Case c) {
        try { var (req, opt) = c.Make(); return Dump(VCGraphLayout.Compute(req, opt)); }
        catch (Exception e) { return "EXC " + e.GetType().Name + "\n"; }   // type only: messages differ by runtime
    }

    static string Hash(string dump) {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(dump));
        var sb = new StringBuilder(64);
        foreach (var b in bytes) sb.Append(b.ToString("x2", INV));
        return sb.ToString();
    }

    // Exact bits, so the text is the same on every runtime.
    static string F(float v) => BitConverter.ToInt32(BitConverter.GetBytes(v), 0).ToString("x8", INV);

    // Same text as CodeCompass's AglGoldenReplayTests.Dump — the two hash the same layouts.
    static string Dump(VCGraphLayoutResult r) {
        var sb = new StringBuilder();
        foreach (var kv in r.Positions.OrderBy(k => k.Key, StringComparer.Ordinal))
            sb.Append("P ").Append(kv.Key).Append(' ').Append(F(kv.Value.x)).Append(',').Append(F(kv.Value.y)).Append('\n');
        var routes = r.Routes.Select((x, i) => (x, i)).OrderBy(t => t.x.FromId, StringComparer.Ordinal).ThenBy(t => t.x.ToId, StringComparer.Ordinal).ThenBy(t => t.i);
        foreach (var (x, _) in routes) {
            sb.Append("R ").Append(x.FromId).Append("->").Append(x.ToId).Append(' ').Append(x.Kind);
            foreach (var p in x.Points) sb.Append(' ').Append(F(p.x)).Append(',').Append(F(p.y));
            sb.Append('\n');
        }
        if (r.GroupBoxes != null)
            foreach (var kv in r.GroupBoxes.OrderBy(k => k.Key, StringComparer.Ordinal))
                sb.Append("G ").Append(kv.Key).Append(' ').Append(F(kv.Value.xMin)).Append(',').Append(F(kv.Value.yMin)).Append(',')
                  .Append(F(kv.Value.width)).Append(',').Append(F(kv.Value.height)).Append('\n');
        if (r.ReversedEdges != null)
            foreach (var e in r.ReversedEdges.OrderBy(t => t.fromId, StringComparer.Ordinal).ThenBy(t => t.toId, StringComparer.Ordinal))
                sb.Append("V ").Append(e.fromId).Append("->").Append(e.toId).Append('\n');
        return sb.ToString();
    }

    // CAPTURED REQUESTS: ─────────────────────────────────────────────────────
    // What Lookout really sent the engine inside Unity (CodeCompass's LookoutAglRequestCapture): node sizes from
    // Unity's text measurement, ports, edges, options, and (ADJ) the positions Lookout's hook set.

    static float P(string s) => float.Parse(s, NumberStyles.Float, INV);

    static List<Case> RequestCases(string folder) =>
        Directory.GetFiles(folder, "*.req").OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => { var lines = File.ReadAllText(p).Split('\n'); return new Case { Name = Path.GetFileNameWithoutExtension(p), Make = () => Load(lines) }; })
            .ToList();

    static (VCGraphLayoutRequest, VCGraphLayoutOptions) Load(string[] lines) {
        var req = new VCGraphLayoutRequest(); var opt = new VCGraphLayoutOptions();
        var nodes = new Dictionary<string, VCGraphNode>(StringComparer.Ordinal);
        Dictionary<string, Vector2> adj = null;
        foreach (var raw in lines) {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            var f = line.Split('\t');
            switch (f[0]) {
                case "GROUP": req.AddGroup(new VCGraphGroup(f[1], f[2].Length == 0 ? null : f[2])); break;
                case "NODE": { var n = new VCGraphNode(f[1], new Vector2(P(f[2]), P(f[3])), f[4] == "-" ? null : f[4]); nodes[f[1]] = n; req.AddNode(n); break; }
                case "PORT": nodes[f[1]].AddPort(new VCGraphPort(f[2], (VCPortSide)int.Parse(f[3], INV), P(f[4]))); break;
                case "EDGE": req.AddEdge(new VCGraphEdge(f[1], f[2], P(f[3]), f[4] == "-" ? null : f[4], f[5] == "-" ? null : f[5])); break;
                case "OPT":
                    opt.Algorithm = (VCLayoutAlgorithm)int.Parse(f[1], INV); opt.Direction = (VCLayoutDirection)int.Parse(f[2], INV);
                    opt.Routing = (VCEdgeRouting)int.Parse(f[3], INV); opt.RankSep = P(f[4]); opt.NodeSep = P(f[5]); opt.GroupMargin = P(f[6]); break;
                case "ADJ": (adj ??= new Dictionary<string, Vector2>(StringComparer.Ordinal))[f[1]] = new Vector2(P(f[2]), P(f[3])); break;
            }
        }
        if (adj != null) { var kept = adj; opt.AdjustPositions = pos => { foreach (var kv in kept) pos[kv.Key] = kv.Value; }; }
        return (req, opt);
    }

    // SEEDED RANDOM GRAPHS: ──────────────────────────────────────────────────
    // Sizes, groups, ports on every face, multi-edges, self-loops, cycles, weights; both algorithms, both
    // directions, every routing, with and without a reposition hook. Same draws on every run and runtime.

    static List<Case> RandomCases(int count) {
        var list = new List<Case>();
        for (var seed = 0; seed < count; seed++) {
            var s = seed;
            var shape = new System.Random(1000 + s);
            var routing = (VCEdgeRouting)(s % 3);
            var algorithm = shape.Next(4) == 0 ? VCLayoutAlgorithm.Stress : VCLayoutAlgorithm.Layered;
            var direction = shape.Next(2) == 0 ? VCLayoutDirection.TopDown : VCLayoutDirection.LeftRight;
            var hook = shape.Next(3) == 0;
            var n = 2 + shape.Next(s % 10 == 9 ? 120 : 40);
            list.Add(new Case { Name = $"random/{s:D3}/{algorithm}/{direction}/{routing}/n{n}{(hook ? "/hook" : "")}", Make = () => {
                var r = new System.Random(s);
                var req = new VCGraphLayoutRequest();
                var groups = r.Next(3) == 0 ? 1 + r.Next(4) : 0;
                for (var g = 0; g < groups; g++) req.AddGroup(new VCGraphGroup("G" + g, "Group " + g));
                var ports = new List<(string node, string port)>();
                for (var i = 0; i < n; i++) {
                    var node = new VCGraphNode("N" + i, new Vector2(20 + r.Next(220), 20 + r.Next(140)), groups > 0 && r.Next(3) > 0 ? "G" + r.Next(groups) : null);
                    if (r.Next(3) == 0) { var k = 1 + r.Next(5); for (var p = 0; p < k; p++) { var id = $"N{i}#p{p}"; node.AddPort(new VCGraphPort(id, (VCPortSide)r.Next(4), (float)r.NextDouble())); ports.Add(("N" + i, id)); } }
                    req.AddNode(node);
                }
                var m = (int)(n * (0.8 + r.NextDouble() * 1.6));
                for (var j = 0; j < m; j++) {
                    var a = r.Next(n); var b = r.Next(10) == 0 ? a : r.Next(n);
                    string pa = null, pb = null;
                    if (ports.Count > 0 && r.Next(2) == 0) { var c = ports.Where(p => p.node == "N" + a).ToList(); if (c.Count > 0) pa = c[r.Next(c.Count)].port; }
                    if (ports.Count > 0 && r.Next(2) == 0) { var c = ports.Where(p => p.node == "N" + b).ToList(); if (c.Count > 0) pb = c[r.Next(c.Count)].port; }
                    var w = r.Next(5) == 0 ? 2f : 1f;
                    req.AddEdge(new VCGraphEdge("N" + a, "N" + b, w, pa, pb));
                    if (r.Next(8) == 0) req.AddEdge(new VCGraphEdge("N" + a, "N" + b, w, pa, pb));
                }
                var opts = new VCGraphLayoutOptions { Algorithm = algorithm, Direction = direction, Routing = routing, RankSep = 30 + r.Next(90), NodeSep = 10 + r.Next(60) };
                if (hook) {
                    var shift = new System.Random(s + 7);
                    opts.AdjustPositions = pos => { foreach (var k in pos.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList()) if (shift.Next(4) == 0) pos[k] += new Vector2(shift.Next(80) - 40, shift.Next(80) - 40); };
                }
                return (req, opts);
            } });
        }
        return list;
    }
}
