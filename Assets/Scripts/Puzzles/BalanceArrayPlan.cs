using System;
using System.Collections.Generic;

// Pure rule model shared by human turns, bots and the seeded regression checker.
public sealed class BalanceArrayPlan
{
    public const int Trays = 3;
    public const int WeightCount = Trays * 2;
    public int[] Weights { get; }
    public int[] Targets { get; }
    public int OpeningDistance { get; }
    public int OpeningAmbiguity => TargetAmbiguity(Weights, Targets);
    // These six-weight families can leave every tray with a plausible wrong pair.
    // The regular graph solver still verifies all actual openings.
    private static readonly int[][] HardFamilies = {
        new[] { 1, 2, 3, 4, 5, 7 }, new[] { 1, 3, 4, 5, 6, 7 },
        new[] { 2, 3, 4, 5, 6, 8 }, new[] { 2, 4, 5, 6, 7, 8 },
        new[] { 3, 4, 5, 6, 7, 9 }, new[] { 3, 5, 6, 7, 8, 9 },
        new[] { 1, 2, 3, 5, 6, 9 }, new[] { 1, 4, 5, 7, 8, 9 }
    };
    public int Sum(int tray) => Weights[tray * 2] + Weights[tray * 2 + 1];
    public bool Matched(int tray) => Sum(tray) == Targets[tray];
    public bool Solved => Matched(0) && Matched(1) && Matched(2);
    public static bool Legal(int a, int b) => a >= 0 && b >= 0 && a < WeightCount && b < WeightCount &&
        Math.Abs(a / 2 - b / 2) == 1;

    private BalanceArrayPlan(int[] weights, int[] targets, int depth)
    {
        Weights = weights;
        Targets = targets;
        OpeningDistance = depth;
    }

    public static BalanceArrayPlan Generate(System.Random rng, int difficulty, string previousOpening = null)
    {
        int tier = Math.Min(4, Math.Max(1, difficulty));
        int depth = tier == 1 ? 3 : 4;
        // The existing three-tray/eight-edge swap graph has a four-swap
        // ceiling. Later tiers increase the number of plausible pairings
        // rather than pretending higher shortest paths can be generated.
        int leastAmbiguity = tier <= 2 ? 0 : tier - 1;
        int mostAmbiguity = tier <= 2 ? 1 : leastAmbiguity;
        for (int attempt = 0; attempt < 240; attempt++)
        {
            var bag = tier == 4 ? (int[])HardFamilies[rng.Next(HardFamilies.Length)].Clone() :
                new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
            Shuffle(bag, rng);
            var weights = new int[WeightCount];
            Array.Copy(bag, weights, WeightCount);
            var targets = Sums(weights);
            if (targets[0] == targets[1] || targets[0] == targets[2] || targets[1] == targets[2]) continue;
            Shuffle(weights, rng);
            var candidate = Candidate(weights, targets, previousOpening, depth, leastAmbiguity, mostAmbiguity);
            if (candidate != null) return candidate;
        }

        // Exhaustively try a deterministic fallback family, never a trivial
        // numbered shuffle that bypasses the solver or repeats the last board.
        var fixedSet = tier == 4 ? HardFamilies[rng.Next(HardFamilies.Length)] : new[] { 1, 2, 3, 4, 5, 8 };
        var goals = new List<int[]>();
        foreach (var permutation in Permutations((int[])fixedSet.Clone(), 0))
        {
            var sums = Sums(permutation);
            int ambiguity = TargetAmbiguity(fixedSet, sums);
            if (sums[0] != sums[1] && sums[0] != sums[2] && sums[1] != sums[2] &&
                ambiguity >= leastAmbiguity && ambiguity <= mostAmbiguity) goals.Add(sums);
        }
        var fallbackTargets = goals[rng.Next(goals.Count)];
        foreach (var opening in Permutations((int[])fixedSet.Clone(), 0))
        {
            var candidate = Candidate(opening, fallbackTargets, previousOpening, depth, leastAmbiguity, mostAmbiguity);
            if (candidate != null) return candidate;
        }
        // Random search above resolves normal seeds. The exhaustive fallback
        // includes alternate goals if this particular target is constrained.
        foreach (var goalsForTray in goals)
        foreach (var opening in Permutations((int[])fixedSet.Clone(), 0))
        {
            var candidate = Candidate(opening, goalsForTray, previousOpening, depth, leastAmbiguity, mostAmbiguity);
            if (candidate != null) return candidate;
        }
        throw new InvalidOperationException("No verified Balance Array board");
    }

    private static IEnumerable<int[]> Permutations(int[] values, int index)
    {
        if (index == values.Length)
        {
            yield return (int[])values.Clone();
            yield break;
        }
        for (int i = index; i < values.Length; i++)
        {
            Swap(values, index, i);
            foreach (var child in Permutations(values, index + 1)) yield return child;
            Swap(values, index, i);
        }
    }

    private static BalanceArrayPlan Candidate(int[] weights, int[] targets, string previous,
        int requiredDepth, int leastAmbiguity, int mostAmbiguity)
    {
        var current = Sums(weights);
        if (current[0] == targets[0] || current[1] == targets[1] || current[2] == targets[2]) return null;
        int ambiguity = TargetAmbiguity(weights, targets);
        if (ambiguity < leastAmbiguity || ambiguity > mostAmbiguity) return null;
        int depth = FindShortest(weights, targets, out _, out _);
        if (depth != requiredDepth) return null;
        var board = new BalanceArrayPlan(weights, targets, depth);
        return board.Signature() == previous ? null : board;
    }

    public static int TargetAmbiguity(int[] weights, int[] targets)
    {
        int alternatives = 0;
        foreach (int target in targets)
        {
            int pairs = 0;
            for (int i = 0; i < weights.Length - 1; i++)
            for (int j = i + 1; j < weights.Length; j++)
                if (weights[i] + weights[j] == target) pairs++;
            alternatives += Math.Max(0, pairs - 1);
        }
        return alternatives;
    }

    public string Signature() => $"{Key(Weights)}:{Targets[0]}/{Targets[1]}/{Targets[2]}";
    public bool NextSwap(out int first, out int second) => FindShortest(Weights, Targets, out first, out second) > 0;

    public bool TrySwap(int first, int second)
    {
        if (Solved || !Legal(first, second)) return false;
        Swap(Weights, first, second);
        return true;
    }

    public static int FindShortest(int[] opening, int[] targets, out int first, out int second)
    {
        first = second = -1;
        var queue = new Queue<(int[] weights, int depth, int first, int second)>();
        var visited = new HashSet<int> { Key(opening) };
        queue.Enqueue(((int[])opening.Clone(), 0, -1, -1));
        while (queue.Count != 0)
        {
            var head = queue.Dequeue();
            if (Matches(head.weights, targets))
            {
                first = head.first;
                second = head.second;
                return head.depth;
            }

            for (int tray = 0; tray < Trays - 1; tray++)
            for (int a = tray * 2; a < tray * 2 + 2; a++)
            for (int b = (tray + 1) * 2; b < (tray + 1) * 2 + 2; b++)
            {
                var child = (int[])head.weights.Clone();
                Swap(child, a, b);
                if (visited.Add(Key(child)))
                    queue.Enqueue((child, head.depth + 1, head.depth == 0 ? a : head.first,
                        head.depth == 0 ? b : head.second));
            }
        }
        return -1;
    }

    // Slot order does not affect a tray's sum or its available trades.
    private static int Key(int[] weights)
    {
        int key = 0;
        for (int i = 0; i < WeightCount; i += 2)
            key = key * 100 + Math.Min(weights[i], weights[i + 1]) * 10 + Math.Max(weights[i], weights[i + 1]);
        return key;
    }

    private static int[] Sums(int[] w) => new[] { w[0] + w[1], w[2] + w[3], w[4] + w[5] };
    private static bool Matches(int[] w, int[] t) =>
        w[0] + w[1] == t[0] && w[2] + w[3] == t[1] && w[4] + w[5] == t[2];

    private static void Swap(int[] values, int a, int b)
    {
        (values[a], values[b]) = (values[b], values[a]);
    }

    private static void Shuffle(int[] values, System.Random rng)
    {
        for (int i = values.Length - 1; i > 0; i--) Swap(values, i, rng.Next(i + 1));
    }
}

