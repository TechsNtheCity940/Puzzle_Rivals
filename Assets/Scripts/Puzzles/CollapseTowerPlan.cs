using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Logical structural graph. Every gold core has a bearing path to a foundation.
// Cut tiles are transverse ties: releasing one transfers load to its adjacent joint.
public sealed class CollapseTowerPlan
{
    public const int Width = 12;
    public const int Height = 14;
    public enum Role { Empty, Cut, Bearing, Core, Foundation, Frame }
    public enum Result { Cut, Braced, LostBearing, HitCore, Overloaded, Cleared, Ignored }
    public sealed class Cell
    {
        public Role role;
        public Vector2Int? bearingBelow, transferTo;
        public bool removed, braced, essentialJoint;
        public float durability;
        public bool UnderLoad => durability > 0;
    }

    public readonly Cell[,] cells = new Cell[Width, Height];
    public readonly List<Vector2Int> cuts = new(), cores = new(), joints = new();
    public readonly float warningTime;
    public int CutsLeft { get; private set; }
    public Vector2Int FailureSite { get; private set; }
    public bool Done { get; private set; }
    public int ActiveWarnings
    {
        get { int n = 0; foreach (var p in joints) if (At(p).UnderLoad) n++; return n; }
    }

    private CollapseTowerPlan(float durability) { warningTime = durability; }
    public Cell At(Vector2Int p) => cells[p.x, p.y];

    public static CollapseTowerPlan Generate(int difficulty, System.Random rng)
    {
        int tier = Mathf.Clamp(difficulty, 1, 4);
        float warning = 4.8f - (tier - 1) * .43f;
        int desiredExtras = tier - 1 + rng.Next(2);
        // For dense random routes, retry only while meaningful. A separated
        // straight-shaft fallback keeps every sector and the same cut budget.
        for (int attempt = 0; attempt < 64; attempt++)
        {
            var board = new CollapseTowerPlan(warning);
            int count = rng.Next(tier, tier + 5);
            board.RouteCores(count, rng, false);
            if (!board.PlaceCuts(rng, desiredExtras, tier)) continue;
            board.FillScaffold(rng);
            board.CutsLeft = board.cuts.Count;
            return board;
        }
        var fallback = new CollapseTowerPlan(warning);
        fallback.RouteCores(tier, rng, true);
        if (!fallback.PlaceCuts(rng, desiredExtras, tier))
            throw new InvalidOperationException("Separated shafts did not leave room for all scheduled cuts.");
        fallback.FillScaffold(rng);
        fallback.CutsLeft = fallback.cuts.Count;
        return fallback;
    }

    private void RouteCores(int count, System.Random rng, bool straight)
    {
        // Separate spans keep two gold blocks from stacking in one little column.
        // Each span has a different floor, elbow locations, and foundation inlet.
        int[] split = new int[count + 1];
        split[count] = Width;
        for (int i = 1; i < count; i++)
        {
            int middle = i * Width / count;
            split[i] = Mathf.Clamp(middle + (straight ? 0 : rng.Next(-1, 2)), split[i - 1] + 1, Width - (count - i));
        }
        for (int i = 0; i < count; i++)
        {
            int lo = split[i], hi = split[i + 1];
            int x = straight ? (lo + hi - 1) / 2 : rng.Next(lo, hi), top = rng.Next(1, 9);
            var core = new Vector2Int(x, top);
            cores.Add(core);
            cells[x, top] = new Cell { role = Role.Core, bearingBelow = new Vector2Int(x, top + 1) };
            for (int y = top + 1; y < Height - 1; y++)
            {
                var p = new Vector2Int(x, y);
                int nextX = x;
                if (!straight && rng.Next(0, 3) == 0)
                {
                    int shift = rng.Next(2) == 0 ? -1 : 1;
                    if (x + shift < lo || x + shift >= hi) shift = -shift;
                    if (x + shift >= lo && x + shift < hi) nextX = x + shift;
                }
                var down = new Vector2Int(nextX, y + 1);
                var elbow = new Vector2Int(nextX, y);
                cells[x, y] = new Cell { role = Role.Bearing, bearingBelow = nextX == x ? down : elbow };
                joints.Add(p);
                if (nextX != x)
                {
                    cells[nextX, y] = new Cell { role = Role.Bearing, bearingBelow = down };
                    joints.Add(elbow);
                }
                x = nextX;
            }
            cells[x, Height - 1] = new Cell { role = Role.Foundation };
        }
    }

    private bool PlaceCuts(System.Random rng, int extras, int tier)
    {
        int[] floors = { 0, 4, 9, Height - 1 };
        // A minimum of one cut per sector guarantees actual decisions, not just
        // art, in each third of the tower horizontally and vertically.
        var sectors = new List<int>();
        for (int i = 0; i < 9; i++) sectors.Add(i);
        Shuffle(sectors, rng);
        foreach (int sector in sectors)
        {
            int col = (sector % 3) * 4, row = sector / 3;
            var candidates = Pairs(col, col + 4, floors[row], floors[row + 1]);
            if (candidates.Count == 0) return false;
            AddPair(candidates[rng.Next(candidates.Count)]);
        }
        for (int i = 0; i < extras; i++)
        {
            var candidates = Pairs(0, Width, 0, Height - 1);
            if (tier >= 3 || (i == 0 && rng.Next(0, 4) != 0))
            {
                var loaded = new HashSet<Vector2Int>();
                foreach (var cut in cuts) loaded.Add(At(cut).transferTo.Value);
                var repeated = candidates.FindAll(p => loaded.Contains(p.joint));
                if (repeated.Count > 0) candidates = repeated;
            }
            if (candidates.Count == 0) return false;
            AddPair(candidates[rng.Next(candidates.Count)]);
        }
        return true;
    }

    private List<(Vector2Int cut, Vector2Int joint)> Pairs(int x0, int x1, int y0, int y1)
    {
        var options = new List<(Vector2Int cut, Vector2Int joint)>();
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            if (cells[x, y] != null) continue;
            for (int dx = -1; dx <= 1; dx += 2)
            {
                int ax = x + dx;
                if (ax < 0 || ax >= Width) continue;
                var neighbor = cells[ax, y];
                if (neighbor == null || neighbor.role == Role.Bearing)
                    options.Add((new Vector2Int(x, y), new Vector2Int(ax, y)));
            }
        }
        return options;
    }

    private void AddPair((Vector2Int cut, Vector2Int joint) pair)
    {
        if (At(pair.joint) == null)
        {
            // A secondary joint bears a section of the surrounding steel frame,
            // independently from the gold core's primary path.
            cells[pair.joint.x, pair.joint.y] = new Cell { role = Role.Bearing, essentialJoint = true };
            joints.Add(pair.joint);
        }
        cuts.Add(pair.cut);
        cells[pair.cut.x, pair.cut.y] = new Cell { role = Role.Cut, transferTo = pair.joint };
    }

    private void FillScaffold(System.Random rng)
    {
        var optional = new List<Vector2Int>();
        int population = 0, phase = rng.Next(0, 5);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            if (cells[x, y] != null) { population++; continue; }
            bool horizontal = y == Height - 1 || ((y + phase) % 4 == 1 && (x + phase) % 5 != 2);
            bool vertical = (x + (y / 3) + phase) % 4 == 0;
            if (horizontal || vertical)
            {
                cells[x, y] = new Cell { role = Role.Frame };
                population++;
            }
            else optional.Add(new Vector2Int(x, y));
        }
        Shuffle(optional, rng);
        int target = rng.Next(126, 141);
        foreach (var p in optional)
        {
            if (population >= target) break;
            cells[p.x, p.y] = new Cell { role = Role.Frame };
            population++;
        }
    }

    private static void Shuffle<T>(List<T> items, System.Random rng)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    public string Signature()
    {
        var result = new StringBuilder();
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            var cell = cells[x, y];
            if (cell == null) continue;
            if (cell.role == Role.Core) result.Append('G').Append(x).Append(',').Append(y).Append(';');
            if (cell.bearingBelow is Vector2Int down)
                result.Append('P').Append(x).Append(',').Append(y).Append('>').Append(down.x).Append(',').Append(down.y).Append(';');
            if (cell.role == Role.Cut) result.Append('C').Append(x).Append(',').Append(y).Append('>').Append(cell.transferTo.Value.x).Append(';');
        }
        return result.ToString();
    }

    public bool CoresIntact()
    {
        foreach (var core in cores)
        {
            var p = core;
            for (int step = 0; step < Width * Height; step++)
            {
                var node = At(p);
                if (node == null || node.removed) return false;
                if (node.role == Role.Foundation) break;
                if (!node.bearingBelow.HasValue) return false;
                p = node.bearingBelow.Value;
                if (step == Width * Height - 1) return false;
            }
        }
        return true;
    }

    public Result Apply(Vector2Int p)
    {
        if (Done || p.x < 0 || p.x >= Width || p.y < 0 || p.y >= Height) return Result.Ignored;
        var node = At(p);
        if (node == null || node.removed) return Result.Ignored;
        switch (node.role)
        {
            case Role.Core:
                // The protective interlock fails the run without swapping out the gold piece.
                return Lose(p, Result.HitCore);
            case Role.Bearing when node.UnderLoad:
                node.braced = true;
                node.durability = 0;
                return FinishIfReady(Result.Braced);
            case Role.Bearing:
            case Role.Foundation:
                node.removed = true;
                if (node.essentialJoint || !CoresIntact()) return Lose(p, Result.LostBearing);
                return Result.Ignored;
            case Role.Cut:
                node.removed = true;
                CutsLeft--;
                var at = node.transferTo.Value;
                var joint = At(at);
                if (joint.UnderLoad)
                {
                    joint.durability -= 1.35f;
                    if (joint.durability <= 0f) return Lose(at, Result.Overloaded);
                }
                else joint.durability = warningTime + (joint.braced ? .65f : 0f);
                joint.braced = false;
                return FinishIfReady(Result.Cut);
            default:
                return Result.Ignored;
        }
    }

    public Result Advance(float elapsed)
    {
        if (Done) return Result.Ignored;
        foreach (var p in joints)
        {
            var node = At(p);
            if (!node.UnderLoad) continue;
            node.durability -= elapsed;
            if (node.durability <= 0f) return Lose(p, Result.Overloaded);
        }
        return Result.Ignored;
    }

    private Result Lose(Vector2Int p, Result result)
    {
        FailureSite = p;
        Done = true;
        return result;
    }

    private Result FinishIfReady(Result ongoing)
    {
        if (CutsLeft != 0 || ActiveWarnings != 0 || !CoresIntact()) return ongoing;
        Done = true;
        return Result.Cleared;
    }
}

