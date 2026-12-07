using UnityEngine;
using System;
using System.Collections;

namespace PuzzleRivals.SceneArena
{
    /// <summary>
    /// Temporary local matchmaking opponent for Ranked FFA.
    /// It plays within the existing bomb/puzzle turn loop and can later be
    /// replaced by a network-backed opponent/player controller.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RankedBotController : MonoBehaviour
    {
        [SerializeField] private Player controlledPlayer;
        [SerializeField, Range(0.5f, 1.5f)] private float skill = 1f;
        [SerializeField] private string botLabel = "AI Opponent";

        private System.Random rng;
        private Coroutine turnRoutine;
        private RankedMatchManager matchManager;

        public string BotLabel => botLabel;
        public float Skill => skill;

        public void Configure(Player player, string displayName, float skillLevel, int seed)
        {
            controlledPlayer = player;
            botLabel = string.IsNullOrWhiteSpace(displayName) ? "AI Opponent" : displayName;
            skill = Mathf.Clamp(skillLevel, 0.5f, 1.5f);
            rng = new System.Random(seed);
            if (controlledPlayer != null)
                controlledPlayer.playerName = botLabel;
        }

        public void BeginTurn(BasePuzzle puzzle, int round, float bombSpeedMultiplier, float availableBombTime)
        {
            CancelTurn();

            if (controlledPlayer == null || !controlledPlayer.isAlive || puzzle == null)
                return;

            puzzle.isPlayerControlled = false;
            matchManager = RankedMatchManager.Instance;
            turnRoutine = StartCoroutine(SolveTurn(puzzle, round, bombSpeedMultiplier, availableBombTime));
        }

        public void CancelTurn()
        {
            if (turnRoutine == null) return;
            StopCoroutine(turnRoutine);
            turnRoutine = null;
        }

        private IEnumerator SolveTurn(BasePuzzle puzzle, int round, float bombSpeedMultiplier, float availableBombTime)
        {
            // A short thinking pause makes bot turns feel less mechanical.
            float thinkTime = Range(0.8f, 2.2f);
            yield return new WaitForSeconds(thinkTime);

            if (!IsStillMyTurn(puzzle)) yield break;

            float puzzleBaseline = GetPuzzleSolveTime(puzzle);
            float roundPressure = 1f + Mathf.Max(0, round - 1) * 0.035f;
            float speedPressure = Mathf.Max(1f, bombSpeedMultiplier);
            float variance = Range(0.88f, 1.18f);
            float solveTime = Mathf.Clamp((puzzleBaseline * roundPressure * variance) / skill, 4f, 27f);

            // Bots can lose too. If the bomb's remaining real-time window is too
            // short, the bot keeps working and the normal bomb timer eliminates it.
            float realTimeRemaining = availableBombTime / speedPressure;
            if (solveTime >= realTimeRemaining)
            {
                yield return new WaitForSeconds(Mathf.Max(0.1f, realTimeRemaining));
                turnRoutine = null;
                yield break;
            }

            yield return new WaitForSeconds(solveTime);

            if (!IsStillMyTurn(puzzle)) yield break;

            puzzle.SolvePuzzle();
            if (matchManager != null)
                matchManager.OnPuzzleSolved(controlledPlayer);

            turnRoutine = null;
        }

        private bool IsStillMyTurn(BasePuzzle puzzle)
        {
            return this != null &&
                   isActiveAndEnabled &&
                   controlledPlayer != null &&
                   controlledPlayer.isAlive &&
                   matchManager != null &&
                   !matchManager.isMatchComplete &&
                   matchManager.currentBombHolder == controlledPlayer &&
                   puzzle != null &&
                   !puzzle.isSolved &&
                   !puzzle.isTimedOut;
        }

        private float GetPuzzleSolveTime(BasePuzzle puzzle)
        {
            string name = puzzle.puzzleName ?? puzzle.GetType().Name;

            if (name.IndexOf("Circuit", StringComparison.OrdinalIgnoreCase) >= 0) return 15f;
            if (name.IndexOf("Maze", StringComparison.OrdinalIgnoreCase) >= 0) return 17f;
            if (name.IndexOf("Rule", StringComparison.OrdinalIgnoreCase) >= 0) return 14f;
            if (name.IndexOf("Link", StringComparison.OrdinalIgnoreCase) >= 0) return 16f;
            if (name.IndexOf("Combo", StringComparison.OrdinalIgnoreCase) >= 0) return 12f;
            if (name.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0) return 13f;
            if (name.IndexOf("Collapse", StringComparison.OrdinalIgnoreCase) >= 0) return 14f;
            if (name.IndexOf("Mirror", StringComparison.OrdinalIgnoreCase) >= 0) return 13f;

            return 14f;
        }

        private float Range(float min, float max)
        {
            if (rng == null) rng = new System.Random(Environment.TickCount);
            return (float)(min + rng.NextDouble() * (max - min));
        }

        private void OnDisable()
        {
            CancelTurn();
        }
    }
}
