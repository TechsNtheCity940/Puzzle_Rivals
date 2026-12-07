using System;
using System.Collections.Generic;

// Cargo board rules, independent of UI and frame time. Each crate is labelled and
// only its own dock counts. Packed state: player, then each labelled crate (6 bits each).
public sealed class CargoLockBoard
{
    public const int Width = 7, Height = 7, Cells = Width * Height;
    const int Bits = 6, Mask = 63;
    public readonly bool[] Walls;
    public readonly int[] Docks;
    public readonly int InitialState;
    public readonly int[] OpeningSolution;

    CargoLockBoard(bool[] walls, int[] docks, int state, int[] solution = null)
    {
        Walls = walls; Docks = docks; InitialState = state; OpeningSolution = solution;
    }

    public static int Cell(int x, int y) => x + y * Width;
    public static int X(int cell) => cell % Width;
    public static int Y(int cell) => cell / Width;
    public static int Player(int state) => state & Mask;
    public static int Crate(int state, int id) => (state >> (Bits * (id + 1))) & Mask;
    static int Put(int state, int slot, int value)
    {
        int shift = Bits * slot;
        return (state & ~(Mask << shift)) | (value << shift);
    }

    // North (0), east (1), south (2), west (3). Invalid neighbors never wrap rows.
    public static int Neighbor(int cell, int direction)
    {
        if (cell < 0 || cell >= Cells || direction < 0 || direction > 3) return -1;
        if (direction == 0) return Y(cell) > 0 ? cell - Width : -1;
        if (direction == 1) return X(cell) < Width - 1 ? cell + 1 : -1;
        if (direction == 2) return Y(cell) < Height - 1 ? cell + Width : -1;
        return X(cell) > 0 ? cell - 1 : -1;
    }

    public int CrateAt(int state, int cell)
    {
        for (int i = 0; i < Docks.Length; i++) if (Crate(state, i) == cell) return i;
        return -1;
    }

    public int Docked(int state)
    {
        int count = 0;
        for (int i = 0; i < Docks.Length; i++) if (Crate(state, i) == Docks[i]) count++;
        return count;
    }

    public bool IsOpen(int cell) => cell >= 0 && cell < Cells && !Walls[cell];

    public bool TryMove(int state, int direction, out int next, out int pushed)
    {
        next = state; pushed = -1;
        int cell = Neighbor(Player(state), direction);
        if (!IsOpen(cell)) return false;
        int crate = CrateAt(state, cell);
        if (crate >= 0)
        {
            int landing = Neighbor(cell, direction);
            if (!IsOpen(landing) || CrateAt(state, landing) >= 0) return false;
            next = Put(next, crate + 1, landing);
            pushed = crate;
        }
        next = Put(next, 0, cell);
        return true;
    }

    public int[] FindSolution(int from, int moveCap = 45, int visitCap = 55000)
    {
        var seen = new Dictionary<int, (int parent, int direction, int depth)> { [from] = (-1, -1, 0) };
        var q = new Queue<int>(); q.Enqueue(from);
        while (q.Count > 0)
        {
            var current = q.Dequeue();
            var info = seen[current];
            if (Docked(current) == Docks.Length)
            {
                var path = new List<int>(info.depth);
                for (int cursor = current; cursor != from;)
                {
                    var prev = seen[cursor];
                    path.Add(prev.direction);
                    cursor = prev.parent;
                }
                path.Reverse(); return path.ToArray();
            }
            if (info.depth >= moveCap) continue;
            for (int d = 0; d < 4; d++)
            {
                if (!TryMove(current, d, out var next, out _) || seen.ContainsKey(next)) continue;
                if (seen.Count >= visitCap) return null;
                seen[next] = (current, d, info.depth + 1);
                q.Enqueue(next);
            }
        }
        return null;
    }

    // Exhaust flattened states under a push budget, with a dominance test: reaching
    // a position using fewer pushes is never worse, regardless of walking count.
    public bool CanWinWithPushBudget(int state, int maximum)
    {
        var best = new Dictionary<int, int> { [state] = 0 };
        var q = new Queue<int>(); q.Enqueue(state);
        while (q.Count > 0)
        {
            var current = q.Dequeue();
            if (Docked(current) == Docks.Length) return true;
            for (int d = 0; d < 4; d++)
            {
                if (!TryMove(current, d, out var next, out var crate)) continue;
                int pushes = best[current] + (crate >= 0 ? 1 : 0);
                if (pushes > maximum || (best.TryGetValue(next, out int old) && old <= pushes)) continue;
                best[next] = pushes;
                q.Enqueue(next);
            }
        }
        return false;
    }

    public int FindCorneredCrate(int state)
    {
        // Conservative warning, not a failure rule: wrong-dock corners are
        // irreversible without Undo, but other more complex traps still exist.
        for (int i = 0; i < Docks.Length; i++)
        {
            int cell = Crate(state, i);
            if (cell == Docks[i]) continue;
            if ((!IsOpen(Neighbor(cell,0)) || !IsOpen(Neighbor(cell,2))) &&
                (!IsOpen(Neighbor(cell,1)) || !IsOpen(Neighbor(cell,3)))) return i;
        }
        return -1;
    }

    static bool[] Perimeter()
    {
        var walls = new bool[Cells];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
            walls[Cell(x,y)] = x == 0 || y == 0 || x == Width - 1 || y == Height - 1;
        return walls;
    }

    bool[] Reachable(int state)
    {
        var visited = new bool[Cells];
        var q = new Queue<int>();
        int known = Player(state);
        q.Enqueue(known); visited[known] = true;
        while (q.Count > 0)
        {
            int current = q.Dequeue();
            for (int d = 0; d < 4; d++)
            {
                int next = Neighbor(current,d);
                if (!IsOpen(next) || visited[next] || CrateAt(state,next) >= 0) continue;
                q.Enqueue(next); visited[next] = true;
            }
        }
        return visited;
    }

    public static CargoLockBoard Generate(int difficulty, Random rng)
    {
        int tier = Math.Min(4, Math.Max(1, difficulty));
        int count = tier >= 3 ? 3 : 2;
        int minimumPushes = tier + 3;
        int walkCap = tier == 4 ? 27 : 20 + tier * 2;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            bool[] walls = Perimeter();
            var open = new List<int>(25);
            var inner = new List<int>(9);
            for (int y = 1; y < Height - 1; y++)
            for (int x = 1; x < Width - 1; x++)
            {
                int cell = Cell(x, y); open.Add(cell);
                if (x > 1 && x < Width - 2 && y > 1 && y < Height - 2) inner.Add(cell);
            }
            Shuffle(inner,rng);
            // Baffles avoid a featureless room; 2-3 interior blocks leave maneuvers readable.
            int wallCount = rng.Next(tier >= 2 ? 2 : 1, tier >= 4 ? 5 : 4);
            for (int i = 0; i < wallCount; i++) walls[inner[i]] = true;
            open.RemoveAll(p=>walls[p]); Shuffle(open,rng);
            var docks = new int[count];
            int docked = 0, cursor = 0;
            for (; cursor < open.Count && docked < count; cursor++)
            {
                int pos = open[cursor];
                if ((X(pos)==1 || X(pos)==Width-2) && (Y(pos)==1 || Y(pos)==Height-2)) continue;
                docks[docked++] = pos;
            }
            if (docked != count || cursor >= open.Count) continue;
            int state = open[cursor];
            for (int i = 0; i < count; i++) state = Put(state, i + 1, docks[i]);
            var layout = new CargoLockBoard(walls, docks, state);
            var arrangements = new HashSet<int> { state >> Bits };
            // Build backward from a cleared board. Every reverse pull is legal to
            // replay as a forward push plus walking, with no pulls in actual play.
            int depth = rng.Next(minimumPushes, minimumPushes + 4);
            for (int step = 0; step < depth; step++)
            {
                var walk = layout.Reachable(state);
                var pulls = new List<int>();
                for (int id = 0; id < count; id++)
                for (int d = 0; d < 4; d++)
                {
                    int current = Crate(state,id), old = Neighbor(current,d);
                    int stand = Neighbor(old,d);
                    if (!layout.IsOpen(old) || !walk[old] || !layout.IsOpen(stand) || layout.CrateAt(state,stand)>=0) continue;
                    int next = Put(Put(state,id+1,old),0,stand);
                    if (!arrangements.Contains(next >> Bits)) pulls.Add(next);
                }
                if (pulls.Count == 0) break;
                state = pulls[rng.Next(pulls.Count)]; arrangements.Add(state >> Bits);
            }
            if (layout.Docked(state) != 0 || layout.FindCorneredCrate(state) >= 0) continue;
            if (layout.CanWinWithPushBudget(state, minimumPushes - 1)) continue;
            int[] solution = layout.FindSolution(state, walkCap);
            if (solution == null) continue;
            return new CargoLockBoard(walls, docks, state, solution);
        }

        // An all-seed safety net is playable under the same budget, and is
        // mirrored vertically/horizontally with seeded color order and start.
        bool[] fixedWalls = Perimeter();
        int[] fixedDocks = new int[count];
        int home = rng.Next(2)==0 ? 1 : 5;
        int direction = home==1 ? 1 : -1;
        // Start behind all lanes; an extra row of travel in one lane raises
        // the fallback's certified push floor for cycles two and four.
        int fixedState = Cell(rng.Next(2,5),3+direction*2);
        var lanes = new List<int>(count) { 2, 4 };
        if (count==3) lanes.Add(3);
        Shuffle(lanes,rng);
        for (int i = 0; i < count; i++)
        {
            fixedDocks[i] = Cell(lanes[i],home);
            int cargoRow = 3 + (i == 0 && tier % 2 == 0 ? direction : 0);
            fixedState = Put(fixedState,i+1,Cell(lanes[i],cargoRow));
        }
        var fallback = new CargoLockBoard(fixedWalls,fixedDocks,fixedState);
        return new CargoLockBoard(fixedWalls,fixedDocks,fixedState,fallback.FindSolution(fixedState));
    }

    static void Shuffle<T>(List<T> items,Random rng)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i+1);
            (items[i],items[j]) = (items[j],items[i]);
        }
    }
}

