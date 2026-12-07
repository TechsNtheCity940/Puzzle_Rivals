using UnityEngine;
using System.Collections.Generic;
using System.Linq;

namespace PuzzleRivals.SceneArena
{
    public class MatchInitializer : MonoBehaviour
    {
        private void Start()
        {
            Debug.Log("MatchInitializer Start running.");

            if (GameManager.Instance != null && GameManager.Instance.currentMode == GameManager.GameMode.BrainVSBrain)
            {
                SetupBrainVSBrain();
                return;
            }

            SetupRankedAIMatch();
        }

        private void SetupRankedAIMatch()
        {
            RankedMatchManager manager = FindAnyObjectByType<RankedMatchManager>();
            if (manager == null)
            {
                GameObject managerObject = new GameObject("RankedMatchManager");
                manager = managerObject.AddComponent<RankedMatchManager>();
            }

            List<Player> players = FindObjectsByType<Player>(FindObjectsSortMode.None)
                .Where(player => player != null)
                .OrderBy(player => player.playerId)
                .ToList();

            int targetCount = GameManager.Instance != null ? GameManager.Instance.targetPlayerCount : 4;
            targetCount = Mathf.Clamp(targetCount, 2, 4);

            if (players.Count < targetCount)
            {
                Debug.LogWarning($"Ranked match requested {targetCount} seats but the scene only contains {players.Count} player objects. Starting with the available seats.");
            }

            if (players.Count < 2)
            {
                Debug.LogError("Ranked match cancelled: GameScene must contain at least two Player objects.");
                return;
            }

            if (players.Count > targetCount)
                players = players.Take(targetCount).ToList();

            int seed = Random.Range(1, int.MaxValue);
            string[] botNames = { "Rookie Bot", "Tactician Bot", "Ace Bot" };
            float[] botSkills = { 0.78f, 0.96f, 1.16f };

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                player.playerId = i;
                player.isAlive = true;
                player.hasBomb = false;

                if (i == 0)
                {
                    if (ProfileManager.Instance != null && ProfileManager.Instance.currentProfile != null)
                        player.playerName = ProfileManager.Instance.currentProfile.playerName;
                    else if (string.IsNullOrWhiteSpace(player.playerName))
                        player.playerName = "You";

                    Debug.Log($"Ranked seat {i + 1}: human player '{player.playerName}'.");
                    continue;
                }

                string botName = botNames[(i - 1) % botNames.Length];
                float skill = botSkills[(i - 1) % botSkills.Length];
                RankedBotController bot = player.GetComponent<RankedBotController>();
                if (bot == null) bot = player.gameObject.AddComponent<RankedBotController>();
                bot.Configure(player, botName, skill, seed + i * 7919);

                Debug.Log($"Ranked seat {i + 1}: {botName} (AI skill {skill:F2}).");
            }

            manager.InitializeMatch(players, seed);
        }

        private void SetupBrainVSBrain()
        {
            BrainVSBrainManager manager = FindAnyObjectByType<BrainVSBrainManager>();
            if (manager == null)
            {
                GameObject go = new GameObject("BrainVSBrainManager");
                manager = go.AddComponent<BrainVSBrainManager>();
            }

            manager.InitializeMatch(Random.Range(0, 10000));

            List<Player> allPlayers = new List<Player>(FindObjectsByType<Player>(FindObjectsSortMode.None));
            if (allPlayers.Count >= 1)
            {
                for (int i = 1; i < allPlayers.Count; i++)
                    allPlayers[i].gameObject.SetActive(false);

                GameObject aiGo = new GameObject("OpponentAI");
                aiGo.AddComponent<BrainOpponentAI>();
            }
        }
    }
}
