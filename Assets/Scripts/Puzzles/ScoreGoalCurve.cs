using System;

public static class ScoreGoalCurve
{
    // Difficulty 1 is the first rotation. Use degrees of repeat growth that
    // stay within a playable fuse even on very long matches.
    public static int Repeats(int difficulty, int maximum) => Math.Min(Math.Max(1, difficulty) - 1, maximum);
    public static int Combo(int baseScore, int difficulty) => Math.Max(320, baseScore) + 80 * Repeats(difficulty, 6);
    public static int Rule(int difficulty) => 250 + 50 * Repeats(difficulty, 7);
    public static int Attack(int baseScore, int difficulty) => Math.Max(200, baseScore) + 200 * Repeats(difficulty, 7);
    public static int Mash(int minimum, int maximum, int difficulty, Random rng)
    {
        int first = Math.Max(12, minimum + 1);
        int spread = Math.Max(1, Math.Min(4, maximum - first + 1));
        int extra = Repeats(difficulty, 6);
        return first + extra * 4 + rng.Next(spread);
    }
    public static int Hunt(int minimum, int maximum, int difficulty, Random rng)
    {
        int first = Math.Max(4, minimum + 1);
        int spread = Math.Max(1, Math.Min(2, maximum - first + 1));
        int extra = Repeats(difficulty, 7);
        return first + extra * 2 + rng.Next(spread);
    }
}

