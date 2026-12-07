using UnityEngine;
using UnityEngine.Events;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System;

namespace PuzzleRivals.SceneArena
{
    /// <summary>
    /// Manages ranked matches with proper player tracking and round progression.
    /// Supports both local AI opponents and future networked multiplayer.
    /// </summary>
    public class RankedMatchManager : MonoBehaviour
    {
        public static RankedMatchManager Instance;

        [Header("Match Settings")]
        public int seed;
        public List<Player> activePlayers = new List<Player>();
        public List<Player> roundPlayerSequence = new List<Player>();
        public Dictionary<int, RankedArenaPuzzleType> playerPuzzles = new Dictionary<int, RankedArenaPuzzleType>();

        [Header("State")]
        public int currentRoundIndex = 1;
        public Player currentBombHolder;
        public bool isMatchComplete = false;
        public Player winner;
        public float currentSpeedMultiplier = 1.0f;
        public float speedIncreasePerSolve = 0.05f;
        public int maxRounds = 3;

        [Header("Positions")]
        public Vector3 solvingSpot = new Vector3(0, -8, 0);

        [Header("UI")]
        public List<GameObject> puzzlePrefabs = new List<GameObject>();
        public GameObject puzzleOverlay;
        
        [Header("Networking")]
        public bool useOnlineMatchmaking = false;  // Set to true when Supabase integration is complete
        public string matchSessionId;
        public List<string> connectedPlayerIds = new List<string>();

        [Header("Events")]
        public UnityEvent<Player, Player> OnPlayerEliminated;
        public UnityEvent<Player> OnMatchComplete;

        private System.Random rng;
        private List<Player> participants = new List<Player>();
        private int localPlayerId = 0;  // Local player is always player 0

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) Destroy(gameObject);
        }

        /// <summary>
        /// Initializes a local match with AI players
        /// </summary>
        public void InitializeMatch(List<Player> players, int matchSeed)
        {
            if (players == null)
            {
                Debug.LogError("Ranked match could not start: player list was null.");
                return;
            }

            List<Player> validPlayers = players.Where(p => p != null).Distinct().ToList();
            if (validPlayers.Count < 2)
            {
                Debug.LogError($"Ranked match requires at least 2 players; found {validPlayers.Count}.");
                return;
            }

            StopAllCoroutines();
            seed = matchSeed;
            rng = new System.Random(seed);
            activePlayers = new List<Player>(validPlayers);
            participants = new List<Player>(validPlayers);
            roundPlayerSequence.Clear();
            playerPuzzles.Clear();
            currentRoundIndex = 1;
            currentBombHolder = null;
            winner = null;
            isMatchComplete = false;
            currentSpeedMultiplier = 1f;

            // Initialize all players
            foreach (Player player in participants)
            {
                player.isAlive = true;
                player.hasBomb = false;
                player.transform.position = GetSpawnPosition(player.playerId);
                
                RankedBotController bot = player.GetComponent<RankedBotController>();
                if (bot != null) bot.CancelTurn();
            }

            Debug.Log($"Starting ranked match: {validPlayers.Count} players. Seed {matchSeed}.");

            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayArenaMusic();

            Bomb bomb = FindAnyObjectByType<Bomb>(FindObjectsInactive.Include);
            if (bomb != null)
            {
                bomb.gameObject.SetActive(true);
                bomb.transform.SetParent(null);
                bomb.currentHolder = null;
                bomb.isExploding = false;
                bomb.ResetTimer(1f);
            }

            StartNewRound();
        }

        /// <summary>
        /// Initializes an online match via Supabase
        /// </summary>
        public void InitializeOnlineMatch(string sessionId, List<string> playerIds)
        {
            useOnlineMatchmaking = true;
            matchSessionId = sessionId;
            connectedPlayerIds = new List<string>(playerIds);
            
            Debug.Log($"Starting online match session: {sessionId} with {playerIds.Count} players");
            
            // TODO: Integrate with SupabaseService to sync state
            // await SupabaseService.Instance.JoinMatchSession(sessionId);
        }

        /// <summary>
        /// Gets spawn position for a player based on their ID
        /// </summary>
        private Vector3 GetSpawnPosition(int playerId)
        {
            // Arrange players in a circle or specific formation
            float angle = (360f / participants.Count) * playerId;
            float radius = 5f;
            float x = Mathf.Cos(angle * Mathf.Deg2Rad) * radius;
            float z = Mathf.Sin(angle * Mathf.Deg2Rad) * radius;
            return new Vector3(x, 0, z);
        }

        public void StartNewRound()
        {
            if (isMatchComplete) return;
            if (activePlayers.Count <= 1)
            {
                EndMatch();
                return;
            }

            currentRoundIndex++;
            if (currentRoundIndex > maxRounds)
            {
                EndMatch();
                return;
            }

            Debug.Log($"Starting Round {currentRoundIndex} with {activePlayers.Count} players.");

            roundPlayerSequence = activePlayers.OrderBy(x => rng.Next()).ToList();
            playerPuzzles.Clear();

            foreach (Player player in activePlayers)
            {
                RankedArenaPuzzleType puzzleType = RankedArena.PuzzleTypes[rng.Next(RankedArena.PuzzleTypes.Count)];
                playerPuzzles[player.playerId] = puzzleType;
            }

            currentSpeedMultiplier = 1f + (currentRoundIndex - 1) * 0.2f;
            currentBombHolder = roundPlayerSequence[0];

            if (UIManager.Instance != null)
            {
                UIManager.Instance.UpdateRound(currentRoundIndex, activePlayers.Count);
                if (ProfileManager.Instance != null && ProfileManager.Instance.currentProfile != null)
                    UIManager.Instance.UpdatePlayerCard(ProfileManager.Instance.currentProfile);
            }

            MoveToSolvingSpot(currentBombHolder);
        }

        private void MoveToSolvingSpot(Player player)
        {
            if (player == null || !player.isAlive) return;
            player.SetMoveTarget(solvingSpot, () => SetupBombForPlayer(player));
        }

        private void SetupBombForPlayer(Player player)
        {
            if (isMatchComplete || player == null || !player.isAlive || player != currentBombHolder) return;

            Bomb bomb = FindAnyObjectByType<Bomb>(FindObjectsInactive.Include);
            if (bomb == null)
            {
                Debug.LogError("Ranked match cannot continue: no Bomb exists in the GameScene.");
                return;
            }

            if (!bomb.gameObject.activeSelf) bomb.gameObject.SetActive(true);
            bomb.isExploding = false;
            bomb.AttachToPlayer(player);
            player.hasBomb = true;
            bomb.ResetTimer(currentSpeedMultiplier);

            BasePuzzle puzzle = StartPuzzleForPlayer(player);
            RankedBotController bot = player.GetComponent<RankedBotController>();
            if (bot != null && puzzle != null)
                bot.BeginTurn(puzzle, currentRoundIndex, currentSpeedMultiplier, bomb.timer);
        }

        private BasePuzzle StartPuzzleForPlayer(Player player)
        {
            if (!playerPuzzles.TryGetValue(player.playerId, out RankedArenaPuzzleType puzzleType))
            {
                Debug.LogError($"No puzzle assigned to player {player.playerName}.");
                return null;
            }

            Debug.Log($"Player {player.playerName} starting puzzle: {puzzleType}");

            if (puzzleOverlay != null) Destroy(puzzleOverlay);
            GameObject prefab = null;

            switch (puzzleType)
            {
                case RankedArenaPuzzleType.GridLogic: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Collapse")); break;
                case RankedArenaPuzzleType.PatternRecall: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Mirror")); break;
                case RankedArenaPuzzleType.PipePulse: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Pipe")); break;
                case RankedArenaPuzzleType.ComboRush: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Combo")); break;
                case RankedArenaPuzzleType.RuleBreaker: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Rule")); break;
                case RankedArenaPuzzleType.LinkLock: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Link")); break;
                case RankedArenaPuzzleType.MazeRush: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Maze")); break;
                case RankedArenaPuzzleType.CircuitScramble: prefab = puzzlePrefabs.Find(p => p != null && p.name.Contains("Circuit")); break;
            }

            if (prefab == null && puzzlePrefabs.Count > 0)
                prefab = puzzlePrefabs.Find(p => p != null);

            if (prefab == null)
            {
                Debug.LogError("No puzzle prefabs are assigned to RankedMatchManager.");
                return null;
            }

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                Debug.LogError("Cannot display ranked puzzle: no Canvas exists in GameScene.");
                return null;
            }

            puzzleOverlay = Instantiate(prefab, canvas.transform);
            puzzleOverlay.SetActive(true);

            BasePuzzle puzzle = puzzleOverlay.GetComponentInChildren<BasePuzzle>();
            if (puzzle != null)
            {
                puzzle.isPlayerControlled = player.GetComponent<RankedBotController>() == null;
                puzzle.InitializePuzzle();
                puzzle.StartPuzzle();
            }
            else
            {
                Debug.LogError($"Puzzle prefab {prefab.name} has no BasePuzzle component.");
            }

            // Set player color
            if (player.spriteRenderer != null)
            {
                // Apply player color to visual elements
            }

            return puzzle;
        }

        public void OnPuzzleSolved(Player player)
        {
            if (isMatchComplete || player == null || player != currentBombHolder) return;

            Debug.Log($"Player {player.playerName} solved their puzzle.");

            RankedBotController bot = player.GetComponent<RankedBotController>();
            if (bot != null) bot.CancelTurn();

            player.hasBomb = false;
            if (puzzleOverlay != null) Destroy(puzzleOverlay);

            currentSpeedMultiplier += speedIncreasePerSolve;

            int currentIndex = roundPlayerSequence.IndexOf(player);
            if (currentIndex < 0 || roundPlayerSequence.Count == 0) return;

            // Check if round should end (after maxRounds)
            if (currentRoundIndex >= maxRounds)
            {
                EndMatch();
                return;
            }

            int nextIndex = (currentIndex + 1) % roundPlayerSequence.Count;
            Player nextPlayer = roundPlayerSequence[nextIndex];

            if (nextPlayer == null || !nextPlayer.isAlive) return;
            currentBombHolder = nextPlayer;
            
            if (useOnlineMatchmaking)
            {
                // Sync state to network
                StartCoroutine(SyncBombHandoffToServer(nextPlayer));
            }
            
            MoveToSolvingSpot(nextPlayer);
        }

        private IEnumerator SyncBombHandoffToServer(Player nextPlayer)
        {
            yield return new WaitForSeconds(0.1f);
            
            // TODO: Implement Supabase state sync
            // SupabaseService.Instance.SyncMatchState(matchSessionId, ...);
        }

        public void OnBombExploded(Player holder)
        {
            if (isMatchComplete || holder == null || !activePlayers.Contains(holder)) return;

            Debug.Log($"Bomb exploded! {holder.playerName} is eliminated.");

            RankedBotController bot = holder.GetComponent<RankedBotController>();
            if (bot != null) bot.CancelTurn();

            holder.hasBomb = false;
            if (useOnlineMatchmaking)
            {
                // Notify network of elimination
                // SupabaseService.Instance.NotifyElimination(matchSessionId, holder.playerId);
            }
            
            holder.Eliminate();
            activePlayers.Remove(holder);
            currentBombHolder = null;

            if (puzzleOverlay != null) Destroy(puzzleOverlay);

            if (activePlayers.Count > 1)
                StartCoroutine(StartNextRoundAfterDelay());
            else
                EndMatch();
        }

        private IEnumerator StartNextRoundAfterDelay()
        {
            yield return new WaitForSeconds(2f);
            
            Bomb bomb = FindAnyObjectByType<Bomb>(FindObjectsInactive.Include);
            if (bomb != null)
            {
                bomb.gameObject.SetActive(true);
                bomb.transform.SetParent(null);
                bomb.currentHolder = null;
                bomb.isExploding = false;
                bomb.ResetTimer(1f);
            }

            StartNewRound();
        }

        private void EndMatch()
        {
            if (isMatchComplete) return;
            isMatchComplete = true;

            if (activePlayers.Count == 1)
            {
                winner = activePlayers[0];
                Debug.Log($"Match complete. Winner: {winner.playerName}");
            }
            else
            {
                Debug.Log("Match complete. No survivors!");
            }

            if (puzzleOverlay != null) Destroy(puzzleOverlay);

            bool localPlayerWon = winner != null && winner.playerId == localPlayerId;
            bool awardGuest = !RivalCloudAccount.SignedIn;
            int localXP = awardGuest ? (localPlayerWon ? 200 : 50) : 0;
            int localCoins = awardGuest ? (localPlayerWon ? 100 : 20) : 0;

            if (awardGuest && ProfileManager.Instance != null && ProfileManager.Instance.currentProfile != null)
            {
                if (SeasonPassManager.Instance != null) SeasonPassManager.Instance.AddXP(localXP);
                ProfileManager.Instance.currentProfile.coins += localCoins;
                if (localPlayerWon) ProfileManager.Instance.currentProfile.totalWins++;
                else ProfileManager.Instance.currentProfile.totalLosses++;
                ProfileManager.Instance.SaveProfile();
            }

            List<MatchResult> results = new List<MatchResult>();
            foreach (Player player in participants)
            {
                bool isWinner = player == winner;
                bool isLocal = player.playerId == localPlayerId;
                results.Add(new MatchResult
                {
                    playerName = player.playerName,
                    score = player.score,
                    isWinner = isWinner,
                    xpGained = isLocal ? localXP : 0,
                    coinsGained = isLocal ? localCoins : 0
                });
            }

            if (MatchScoreboardUI.Instance != null)
                MatchScoreboardUI.Instance.Show(results);
            
            OnMatchComplete?.Invoke(winner);
        }

        private void Update()
        {
            if (useOnlineMatchmaking)
            {
                // Poll for network updates
                // if (SupabaseService.Instance.HasUpdates()) { ... }
            }

            if (UnityEngine.InputSystem.Keyboard.current == null) return;

            if (UnityEngine.InputSystem.Keyboard.current.spaceKey.wasPressedThisFrame && currentBombHolder != null)
                OnPuzzleSolved(currentBombHolder);

            if (UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                Bomb bomb = FindAnyObjectByType<Bomb>(FindObjectsInactive.Include);
                if (bomb != null && bomb.gameObject.activeInHierarchy) bomb.Explode();
            }
        }
    }
}
