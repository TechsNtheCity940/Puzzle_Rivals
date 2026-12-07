using System;
using System.Collections.Generic;
using UnityEngine;

// Generates three physically buildable source-to-battery routes on one set of
// hex pieces. Only one planted route has the requested total; other legitimate
// routes remain legal if their independently evaluated charge is exact.
internal sealed class HexChargeBoard
{
    internal static readonly Vector2Int[] Directions =
    {
        new(1, 0), new(0, 1), new(-1, 1), new(-1, 0), new(0, -1), new(1, -1)
    };

    internal readonly int Width, Height, Target;
    internal readonly Vector2Int Source, Battery;
    internal readonly int[,] Charge, Opening;
    internal readonly bool[,] Straight;
    internal readonly IReadOnlyList<Vector2Int>[] Routes;
    private readonly Dictionary<Vector2Int, int>[] turns;

    private sealed class Route
    {
        public readonly List<Vector2Int> Cells;
        public readonly Dictionary<Vector2Int, int> Faces;
        public readonly Dictionary<Vector2Int, bool> Shapes;

        public Route(List<Vector2Int> cells)
        {
            Cells = new List<Vector2Int>(cells);
            Faces = new Dictionary<Vector2Int, int> { [Cells[0]] = Direction(Cells[0], Cells[1]) };
            Shapes = new();
            for (int i = 1; i < Cells.Count - 1; i++)
            {
                var p = Cells[i];
                int from = Direction(p, Cells[i - 1]), to = Direction(p, Cells[i + 1]);
                Shapes[p] = (from + 3) % 6 == to;
                Faces[p] = Rotation(Shapes[p], from, to);
            }
        }
    }

    private HexChargeBoard(int width, int height, Route[] routes, int difficulty, System.Random random)
    {
        Width = width; Height = height;
        Source = routes[1].Cells[0]; Battery = routes[1].Cells[routes[1].Cells.Count - 1];
        Routes = new IReadOnlyList<Vector2Int>[3];
        turns = new Dictionary<Vector2Int, int>[3];
        Charge = new int[width, height];
        Opening = new int[width, height];
        Straight = new bool[width, height];
        var used = new HashSet<Vector2Int>();
        var exclusive = new List<Vector2Int>[3];
        bool spaceForExtraCharge = true;
        for (int i = 0; i < routes.Length; i++)
        {
            Routes[i] = routes[i].Cells.AsReadOnly();
            turns[i] = routes[i].Faces;
            exclusive[i] = Exclusive(routes[i], routes[(i + 1) % 3], routes[(i + 2) % 3]);
            spaceForExtraCharge &= exclusive[i].Count >= 3;
            foreach (var point in routes[i].Shapes.Keys)
            {
                Straight[point.x, point.y] = routes[i].Shapes[point];
                used.Add(point);
            }
        }
        Target = spaceForExtraCharge ? (difficulty >= 3 ? random.Next(6, 9) : random.Next(5, 7)) : 5;
        for (int i = 0; i < routes.Length; i++)
        {
            var charged = exclusive[i];
            Shuffle(charged, random);
            // Force more than one contributing tile on every candidate route.
            Charge[charged[0].x, charged[0].y] = 1;
            Charge[charged[1].x, charged[1].y] = 1;
            for (int remaining = Target + i - 3; remaining > 0; remaining--)
            {
                var options = charged.FindAll(p => Charge[p.x, p.y] < 3);
                var chosen = options[random.Next(options.Count)];
                Charge[chosen.x, chosen.y]++;
            }
        }

        for (int x = 0; x < Width; x++)
        for (int y = 0; y < Height; y++)
        {
            var point = new Vector2Int(x, y);
            Opening[x, y] = random.Next(6);
            if (used.Contains(point) || point == Source || point == Battery) continue;
            Straight[x, y] = random.Next(2) == 0;
            if (random.Next(4) == 0) Charge[x, y] = random.Next(1, 4);
        }

        // Start with real conduits on all three routes, not random shapes for
        // the decoys. The exact route has independent opening corrections.
        foreach (var p in turns[2]) Opening[p.Key.x, p.Key.y] = p.Value;
        foreach (var p in turns[0]) Opening[p.Key.x, p.Key.y] = p.Value;
        var exactInterior = new List<Vector2Int>();
        foreach (var p in turns[1])
        {
            Opening[p.Key.x, p.Key.y] = p.Value;
            if (p.Key != Source) exactInterior.Add(p.Key);
        }
        Shuffle(exactInterior, random);
        int tier = Mathf.Clamp(difficulty, 1, 4);
        int corrections = Mathf.Min(tier + 2, exactInterior.Count);
        // Harder cycles increase the verified minimum, not just the target.
        // Keep the guaranteed route within one extra move of its tier goal.
        var offsets = new int[corrections];
        for (int i = 0; i < corrections; i++) offsets[i] = 1;
        int moves = MinimumForTier(tier) + random.Next(2);
        for (int pending = moves - corrections; pending > 0; pending--)
        {
            var options = new List<int>();
            for (int i = 0; i < corrections; i++)
            {
                var at = exactInterior[i];
                if (offsets[i] < (Straight[at.x, at.y] ? 2 : 3)) options.Add(i);
            }
            if (options.Count == 0) break;
            offsets[options[random.Next(options.Count)]]++;
        }
        for (int i = 0; i < corrections; i++)
        {
            var p = exactInterior[i];
            Opening[p.x, p.y] = Mod6(Opening[p.x, p.y] - offsets[i]);
        }
        Opening[Battery.x, Battery.y] = 0;
    }

    internal static int MinimumForTier(int difficulty) => 2 * Mathf.Clamp(difficulty, 1, 4) + 1;

    internal static HexChargeBoard Generate(int width, int height, int difficulty, System.Random random)
    {
        var battery = new Vector2Int(width / 2, height / 2);
        var border = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
            if (x == 0 || y == 0 || x == width - 1 || y == height - 1) border.Add(new(x, y));
        Shuffle(border, random);
        int minimum = MinimumForTier(difficulty);
        foreach (var source in border)
        {
            var pool = new List<Route>();
            Gather(new List<Vector2Int>{source}, -1, pool, battery, width, height);
            Shuffle(pool, random);
            for (int i = 0; i < pool.Count; i++)
            for (int j = i + 1; j < pool.Count; j++)
            {
                if (!Compatible(pool[i], pool[j])) continue;
                for (int k = j + 1; k < pool.Count; k++)
                {
                    var a = pool[i]; var b = pool[j]; var c = pool[k];
                    if (!Compatible(a, c) || !Compatible(b, c) ||
                        Exclusive(a, b, c).Count < 2 || Exclusive(b, c, a).Count < 2 || Exclusive(c, a, b).Count < 2)
                        continue;
                    var order = new List<Route>{a, b, c};
                    Shuffle(order, random);
                    if (difficulty >= 3 && order[1].Cells.Count < 6)
                    {
                        int longer = order.FindIndex(r => r.Cells.Count >= 6);
                        if (longer >= 0) (order[1], order[longer]) = (order[longer], order[1]);
                    }
                    for (int trial = 0; trial < 5; trial++)
                    {
                        var board = new HexChargeBoard(width, height, order.ToArray(), difficulty, random);
                        if (!board.CanWinWithin(board.Opening, minimum - 1)) return board;
                    }
                }
            }
        }

        throw new InvalidOperationException("Exact Charge could not generate three compatible paths.");
    }

    private static void Gather(List<Vector2Int> path, int heading, List<Route> pool, Vector2Int end, int width, int height)
    {
        var p = path[path.Count - 1];
        int edges = path.Count - 1;
        if (p == end)
        {
            if (edges >= 4) pool.Add(new Route(path));
            return;
        }
        Vector2Int d = end - p;
        int remaining = 7 - edges;
        if (remaining <= 0 || Math.Max(Math.Max(Math.Abs(d.x), Math.Abs(d.y)), Math.Abs(d.x + d.y)) > remaining) return;
        for (int f = 0; f < Directions.Length; f++)
        {
            int delta = Mod6(f - heading);
            if (heading >= 0 && delta != 0 && delta != 1 && delta != 5) continue;
            var next = p + Directions[f];
            if (next.x < 0 || next.y < 0 || next.x >= width || next.y >= height || path.Contains(next)) continue;
            path.Add(next);
            Gather(path, f, pool, end, width, height);
            path.RemoveAt(path.Count - 1);
        }
    }

    private static bool Compatible(Route a, Route b)
    {
        foreach (var entry in a.Shapes)
            if (b.Shapes.TryGetValue(entry.Key, out bool straight) && straight != entry.Value) return false;
        return true;
    }

    private static List<Vector2Int> Exclusive(Route a, Route b, Route c)
    {
        var result = new List<Vector2Int>();
        foreach (var p in a.Cells)
            if (a.Shapes.ContainsKey(p) && !b.Shapes.ContainsKey(p) && !c.Shapes.ContainsKey(p)) result.Add(p);
        return result;
    }

    internal int RouteFace(int route, Vector2Int cell) => turns[route].TryGetValue(cell, out int face) ? face : 0;
    internal bool Inside(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < Width && p.y < Height;

    internal bool HasPort(Vector2Int p, int side, int facing)
    {
        if (p == Battery) return true;
        facing = Mod6(facing);
        if (p == Source) return facing == side;
        return side == facing || side == (facing + (Straight[p.x, p.y] ? 3 : 2)) % 6;
    }

    // One output from the source gives one continuous path; a malformed loop
    // is bounded by the visited set. Charge is never counted twice.
    internal bool Trace(Func<Vector2Int, int> facing, out int total, bool[,] live)
    {
        total = 0;
        var p = Source;
        int entering = -1;
        while (Inside(p) && !live[p.x, p.y])
        {
            live[p.x, p.y] = true;
            total += Charge[p.x, p.y];
            if (p == Battery) return true;
            int outgoing = -1;
            int currentFacing = facing(p);
            for (int f = 0; f < Directions.Length; f++)
                if (f != entering && HasPort(p, f, currentFacing)) { outgoing = f; break; }
            if (outgoing < 0) return false;
            var next = p + Directions[outgoing];
            entering = (outgoing + 3) % 6;
            if (!Inside(next) || !HasPort(next, entering, facing(next))) return false;
            p = next;
        }
        return false;
    }

    internal bool CanWinWithin(int[,] facing, int budget)
    {
        return Search(Source, -1, 0, budget, facing, new bool[Width, Height]);
    }

    private bool Search(Vector2Int p, int entering, int sum, int budget, int[,] facing, bool[,] visited)
    {
        if (!Inside(p) || visited[p.x, p.y]) return false;
        sum += Charge[p.x, p.y];
        if (sum > Target) return false; // all increments are nonnegative
        if (p == Battery) return sum == Target;
        visited[p.x, p.y] = true;
        int max = Mathf.Min(budget, p != Source && Straight[p.x, p.y] ? 2 : 5);
        for (int cost = 0; cost <= max; cost++)
        {
            int f = Mod6(facing[p.x, p.y] + cost);
            if (entering >= 0 && !HasPort(p, entering, f)) continue;
            for (int side = 0; side < Directions.Length; side++)
            {
                if (side == entering || !HasPort(p, side, f)) continue;
                if (Search(p + Directions[side], (side + 3) % 6, sum, budget - cost, facing, visited))
                {
                    visited[p.x, p.y] = false;
                    return true;
                }
            }
        }
        visited[p.x, p.y] = false;
        return false;
    }

    private static int Direction(Vector2Int a, Vector2Int b)
    {
        for (int i = 0; i < Directions.Length; i++)
            if (a + Directions[i] == b) return i;
        throw new InvalidOperationException("Non-adjacent hexes in a planted charge route.");
    }

    private static int Rotation(bool straight, int a, int b)
    {
        for (int i = 0; i < 6; i++)
        {
            int j = (i + (straight ? 3 : 2)) % 6;
            if ((i == a && j == b) || (i == b && j == a)) return i;
        }
        throw new InvalidOperationException("Planted route contains an unsupported conduit bend.");
    }

    private static int Mod6(int value) => (value % 6 + 6) % 6;

    private static void Shuffle<T>(List<T> list, System.Random random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}

