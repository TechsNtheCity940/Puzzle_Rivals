using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class RankedMatchManager : MonoBehaviour
{
    public static RankedMatchManager Instance;

    [Header("Match Settings")]
    public int seed;
    public List<Player> activePlayers = new List<Player>();
    // Preserve eliminated players for HUD cards and final standings.
    public List<Player> allPlayers = new List<Player>();
    public List<Player> roundPlayerSequence = new List<Player>();
    public Dictionary<int, RankedArenaPuzzleType> playerPuzzles = new Dictionary<int, RankedArenaPuzzleType>();
    
    [Header("State")]
    public int currentRoundIndex = 1;
    public Player currentBombHolder;
    public bool isMatchComplete = false;
    public Player winner;
    public float currentSpeedMultiplier = 1.0f;
    public float speedIncreasePerSolve = 0.05f;

    [Header("Positions")]
    public Vector3 solvingSpot = new Vector3(0, -8, 0);

    [Header("UI")]
    public List<GameObject> puzzlePrefabs = new List<GameObject>();
    public GameObject puzzleOverlay;
    public Canvas matchCanvas;
    public GameObject bombPrefab;
    
    // Events for HUD
    public event System.Action OnMatchStateChanged;
    public event System.Action<Player> OnMatchEnded;

    private System.Random rng;
    private string _currentPuzzleKey;
    private BasePuzzle _activePuzzle;
    private System.Action<BasePuzzle> _activePuzzleSolved;
    private Coroutine _botSolveRoutine;
    private Coroutine finishPresentation;

    // A cycle is the entire shuffled roster, regardless of successful solves,
    // eliminations, or who held the bomb. Both variants start fresh each match.
    private sealed class PresentedPuzzleBag
    {
        private readonly List<RankedArenaPuzzleType> remaining = new();
        private readonly HashSet<RankedArenaPuzzleType> unavailable = new();
        private RankedArenaPuzzleType? previous;
        public int Cycle { get; private set; }

        public bool TryPeek(System.Random random, out RankedArenaPuzzleType puzzle)
        {
            if (remaining.Count == 0)
            {
                remaining.AddRange(RankedArena.PuzzleTypes.Distinct().Where(type => !unavailable.Contains(type)));
                if (remaining.Count == 0)
                {
                    puzzle = default;
                    return false;
                }
                Cycle++;
                for (int i = remaining.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (remaining[i], remaining[j]) = (remaining[j], remaining[i]);
                }
                int last = remaining.Count - 1;
                if (last > 0 && remaining[last] == previous)
                    (remaining[last], remaining[0]) = (remaining[0], remaining[last]);
            }
            puzzle = remaining[remaining.Count - 1];
            return true;
        }

        public void SkipUnavailable(RankedArenaPuzzleType puzzle)
        {
            unavailable.Add(puzzle);
            remaining.Remove(puzzle);
        }

        public void MarkPresented(RankedArenaPuzzleType puzzle)
        {
            int last = remaining.Count - 1;
            if (last < 0 || remaining[last] != puzzle)
                throw new System.InvalidOperationException("Puzzle rotation changed before presentation.");
            remaining.RemoveAt(last);
            previous = puzzle;
        }
    }

    private PresentedPuzzleBag puzzleRotation;
    private System.Action<BasePuzzle> activePuzzleFailed;
    public int PuzzleCycle => Mathf.Max(1, puzzleRotation?.Cycle ?? 1);
    public float CycleFuseSeconds => FuseForCycle(PuzzleCycle);

    // The initial squeeze is deliberately easy to follow: 120, 105, 90, 75,
    // 60, 45, 30. Deeper matches shorten in smaller steps to keep turns usable.
    public static int FuseForCycle(int cycle)
    {
        int next = Mathf.Max(0, cycle - 1);
        return next <= 6 ? 120 - 15 * next : Mathf.Max(18, 30 - 3 * Mathf.Min(4, next - 6));
    }

    // Reference to the persistent Bomb for fuse tracking.
    private Bomb _bomb;
    private FFALivePuzzleLayout liveLayout;

    private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }
        
            // Auto-populate puzzlePrefabs if empty (for runtime fallback)
            if (puzzlePrefabs == null || puzzlePrefabs.Count == 0)
            {
                AutoPopulatePuzzlePrefabs();
            }
        }
    
        private void AutoPopulatePuzzlePrefabs()
        {
            // Try to load from Resources folder first
            var resourcesPrefabs = Resources.LoadAll<GameObject>("Prefabs");
            if (resourcesPrefabs != null)
            {
                puzzlePrefabs = new List<GameObject>(resourcesPrefabs);
                Debug.Log($"[AutoPopulate] Loaded {puzzlePrefabs.Count} prefabs from Resources/Prefabs");
                return;
            }
        
            // Fallback: scan Assets/Prefabs folder at runtime (requires Editor or build-time setup)
            // This is a best-effort attempt - prefabs should be assigned in Editor Inspector
            if (puzzlePrefabs == null || puzzlePrefabs.Count == 0)
            {
                Debug.LogWarning("[AutoPopulate] No puzzle prefabs found. Please assign them in the RankedMatchManager Inspector.");
            }
        }

    public void InitializeMatch(List<Player> players, int matchSeed, List<int> humanSlots = null)
    {
        if (players == null || players.Count == 0)
        {
            Debug.LogError("RankedMatchManager: cannot start a match without players.");
            return;
        }
        Debug.Log($"Initializing Match with {players.Count} players and seed {matchSeed}.");

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayArenaMusic();
        }

        allPlayers = new List<Player>(players);
        activePlayers = new List<Player>(players);
        seed = matchSeed;
        rng = new System.Random(seed);
        currentRoundIndex = 1;
        isMatchComplete = false;
        winner = null;
        currentSpeedMultiplier = 1f;
        puzzleRotation = new PresentedPuzzleBag();
        playerPuzzles.Clear();

        foreach (var p in activePlayers)
        {
            p.puzzlesSolved = 0;
            p.isEliminated = false;
            p.hasBomb = false;
            p.isBot = humanSlots == null ? !p.isLocal : !humanSlots.Contains(p.playerId);
        }

        liveLayout = FFALivePuzzleLayout.Bind(matchCanvas);
        PuzzlePool.EnsureInstance();
        StartNewRound();
    }

    public void StartNewRound()
    {
        if (activePlayers.Count <= 1)
        {
            EndMatch();
            return;
        }

        Debug.Log($"Starting Round {currentRoundIndex} with {activePlayers.Count} players.");
        
        // Shuffle player order for this round
        roundPlayerSequence = activePlayers.OrderBy(x => rng.Next()).ToList();
        
        playerPuzzles.Clear();


        // First player in sequence starts with the bomb
        currentBombHolder = roundPlayerSequence[0];
        
        // Move current holder to center, then start puzzle
        MoveToSolvingSpot(currentBombHolder);
        
        // Trigger UI update
        if (UIManager.Instance != null)
        {
            UIManager.Instance.UpdateRound(currentRoundIndex, activePlayers.Count);
            if (ProfileManager.Instance != null && ProfileManager.Instance.currentProfile != null)
            {
                UIManager.Instance.UpdatePlayerCard(ProfileManager.Instance.currentProfile);
            }
        }
        
        OnMatchStateChanged?.Invoke();
    }

    private void MoveToSolvingSpot(Player player)
    {
        // Player data class doesn't have physical movement - skip for now
        SetupBombForPlayer(player);
    }

    private void SetupBombForPlayer(Player player)
    {
        if (player == null || isMatchComplete) return;

        if (_bomb == null) _bomb = FindAnyObjectByType<Bomb>();
        if (_bomb == null && bombPrefab != null)
            _bomb = Instantiate(bombPrefab, Vector3.zero, Quaternion.identity).GetComponent<Bomb>();

        if (_bomb == null)
        {
            Debug.LogError("RankedMatchManager: Bomb prefab is missing or has no Bomb component. Assign it on MatchBootstrap.");
            return;
        }

        _bomb.AttachToPlayer(player);
        player.hasBomb = true;
        _bomb.SetLit(false);
        StartPuzzleForPlayer(player);
    }

    private void StartPuzzleForPlayer(Player player)
    {
        if (player == null || isMatchComplete) return;
        // A broken board must not forfeit the holder's turn or stop the match.
        while (puzzleRotation.TryPeek(rng, out var type))
        {
            if (!TryPresentPuzzle(player, type))
            {
                puzzleRotation.SkipUnavailable(type);
                continue;
            }
            puzzleRotation.MarkPresented(type);

            // Account for the board before the bot can pass the bomb.
            if (player.isBot)
                _botSolveRoutine = StartCoroutine(AutoSolveBot(_activePuzzle));
            return;
        }

        Debug.LogError("RankedMatchManager: match aborted because no playable puzzle prefabs are available.");
        isMatchComplete = true;
        ReturnCurrentPuzzle();
        _bomb?.SetLit(false);
        player.hasBomb = false;
        OnMatchEnded?.Invoke(null);
    }

    private bool TryPresentPuzzle(Player player, RankedArenaPuzzleType pType)
    {
        if (player == null || isMatchComplete) return false;
        Debug.Log($"Player {player.playerName} starting puzzle: {pType}");

        string fragment = RankedArena.PrefabNameFragment(pType);
        GameObject prefab = puzzlePrefabs.Find(p => p != null &&
            p.name.IndexOf(fragment, System.StringComparison.OrdinalIgnoreCase) >= 0 &&
            p.GetComponentInChildren<BasePuzzle>(true) != null);
        if (prefab == null && pType == RankedArenaPuzzleType.ScoreAttack)
            prefab = Resources.Load<GameObject>("Prefabs/ScoreAttackOverlay");
        if (prefab == null || prefab.GetComponentInChildren<BasePuzzle>(true) == null)
        {
            Debug.LogError($"RankedMatchManager: no playable prefab found for {pType} (expected '{fragment}' with a BasePuzzle).");
            return false;
        }

        ReturnCurrentPuzzle();
        PuzzlePool pool = PuzzlePool.EnsureInstance();
        _currentPuzzleKey = prefab.name;
        Canvas targetCanvas = matchCanvas != null ? matchCanvas : FindAnyObjectByType<Canvas>();
        liveLayout?.PrepareBoard();
        Transform parent = liveLayout != null ? liveLayout.BoardParent : targetCanvas != null ? targetCanvas.transform : null;
        puzzleOverlay = pool.Get(_currentPuzzleKey, prefab, parent);
        puzzleOverlay.SetActive(true);

        _activePuzzle = puzzleOverlay.GetComponentInChildren<BasePuzzle>(true);
        if (_activePuzzle == null)
        {
            Debug.LogError($"RankedMatchManager: prefab '{prefab.name}' has no BasePuzzle component.");
            // Do not put an invalid instance back into the pool.
            Destroy(puzzleOverlay);
            puzzleOverlay = null;
            ReturnCurrentPuzzle();
            return false;
        }

        _activePuzzle.inputEnabled = player.isLocal;
        _activePuzzle.allowAutomatedInput = player.isBot;
        _activePuzzleSolved = puzzle => PresentSolveThenPass(puzzle, player);
        _activePuzzle.OnSolved += _activePuzzleSolved;
        if (_activePuzzle is CardMatchingPuzzle or CollapseGridPuzzle)
        {
            activePuzzleFailed = puzzle =>
            {
                if (puzzle is CardMatchingPuzzle card && card.FailedByMismatches &&
                    _activePuzzle == card && currentBombHolder == player && !isMatchComplete)
                    PresentPuzzleFailure(card, player, .45f);
                else if (puzzle is CollapseGridPuzzle tower && tower.IsDemolitionFailure &&
                    _activePuzzle == tower && currentBombHolder == player && !isMatchComplete)
                    PresentPuzzleFailure(tower, player, CollapseGridPuzzle.CollapsePresentationTime);
            };
            _activePuzzle.OnTimedOut += activePuzzleFailed;
        }
        liveLayout?.ConfigureBoard(_activePuzzle);
        _activePuzzle.InitializePuzzle(PuzzleCycle, rng.Next());
        // Clock starts only once the puzzle is built. The same fixture also
        // drives the mode's own timer readout and rejects all expired inputs.
        if (_bomb != null)
        {
            _bomb.ResetToSeconds(CycleFuseSeconds);
            _activePuzzle.BindArenaClock(() => _bomb != null ? _bomb.CurrentFuseRemaining : 0f,
                CycleFuseSeconds);
        }
        _activePuzzle.StartPuzzle();
        liveLayout?.ShowBoard(puzzleOverlay);
        _bomb?.SetLit(true);

        playerPuzzles[player.playerId] = pType;
        return true;
    }

    private IEnumerator AutoSolveBot(BasePuzzle puzzle)
    {
        // Let bots visibly read and make real puzzle moves. Tougher boards take
        // additional decision time rather than awarding scripted wins.
        float pace = .35f + .06f * Mathf.Min(6, PuzzleCycle - 1);
        yield return new WaitForSeconds(.45f + (currentBombHolder.playerId % 3) * .15f);
        while (puzzle != null && puzzle == _activePuzzle && !puzzle.isSolved && !puzzle.isTimedOut && !isMatchComplete)
        {
            puzzle.AutoSolveChunk();
            yield return new WaitForSeconds(pace);
        }
        if (puzzle == _activePuzzle) _botSolveRoutine = null;
    }

    private void PresentSolveThenPass(BasePuzzle puzzle, Player player)
    {
        if (isMatchComplete || player != currentBombHolder || puzzle != _activePuzzle) return;
        // These puzzles start their last burst or charge on the same frame as
        // Solve(). Don't pool away that visual before the first frame renders.
        float hold = puzzle switch {
            HexPulsePuzzle => .62f,
            PipePulsePuzzle => .72f,
            MirrorMazePuzzle mirror => mirror.FinishPresentationSeconds,
            CircuitScramblePuzzle => .45f,
            ComboRushPuzzle => .55f,
            ScoreAttack => .45f,
            GridShiftPuzzle => .20f,
            RuleBreakerPuzzle => .40f,
            LinkLockPuzzle or TargetShootingPuzzle or BinaryBurstPuzzle => .45f,
            CardMatchingPuzzle => .40f,
            RuneTracerPuzzle => .42f, // Cargo Lock: let the final crate dock.
            NeonNudgePuzzle => .38f,  // Balance Array: let the last tray settle.
            CollapseGridPuzzle => CollapseGridPuzzle.CollapsePresentationTime,
            _ => 0f
        };
        if (hold <= 0f) { OnPuzzleSolved(player); return; }
        if (finishPresentation != null) return;
        if (_bomb != null) _bomb.SetLit(false); // Successful solve: fuse stops now.
        finishPresentation = StartCoroutine(FinishThenPass(puzzle, player, hold));
    }

    private void PresentPuzzleFailure(BasePuzzle puzzle,Player player,float seconds)
    {
        if(finishPresentation!=null)return;
        if(_bomb!=null)_bomb.SetLit(false);
        finishPresentation=StartCoroutine(FinishPuzzleFailure(puzzle,player,seconds));
    }

    private IEnumerator FinishPuzzleFailure(BasePuzzle puzzle,Player player,float seconds)
    {
        yield return new WaitForSeconds(seconds);
        finishPresentation=null;
        if(_activePuzzle==puzzle && currentBombHolder==player && !isMatchComplete)_bomb?.Explode();
    }

    private IEnumerator FinishThenPass(BasePuzzle puzzle, Player player, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        finishPresentation = null;
        if (_activePuzzle == puzzle && currentBombHolder == player && !isMatchComplete)
            OnPuzzleSolved(player);
    }

    private void ReturnCurrentPuzzle()
    {
        if (finishPresentation != null)
        {
            StopCoroutine(finishPresentation);
            finishPresentation = null;
        }
        if (_botSolveRoutine != null)
        {
            StopCoroutine(_botSolveRoutine);
            _botSolveRoutine = null;
        }

        if (_activePuzzle != null)
        {
            if (_activePuzzleSolved != null) _activePuzzle.OnSolved -= _activePuzzleSolved;
            if (activePuzzleFailed != null) _activePuzzle.OnTimedOut -= activePuzzleFailed;
            _activePuzzle.StopPuzzle();
            _activePuzzle.BindArenaClock(null, 0f);
        }
        _activePuzzle = null;
        _activePuzzleSolved = null;
        activePuzzleFailed = null;

        if (puzzleOverlay != null)
        {
            PuzzlePool.EnsureInstance().Return(puzzleOverlay);
            puzzleOverlay = null;
        }
        liveLayout?.ClearBoard();
        _currentPuzzleKey = null;
    }

    public void OnPuzzleSolved(Player player)
    {
        if (isMatchComplete || player == null || player != currentBombHolder || _activePuzzle == null || !_activePuzzle.isSolved) return;

        Debug.Log($"Player {player.playerName} solved their puzzle!");
        player.hasBomb = false;
        ReturnCurrentPuzzle();

        // Find next player in sequence
        int currentIndex = roundPlayerSequence.IndexOf(player);
        int nextIndex = (currentIndex + 1) % roundPlayerSequence.Count;
        Player nextPlayer = roundPlayerSequence[nextIndex];
        
        // Update solved count and transfer ownership before starting the next puzzle.
        player.puzzlesSolved++;
        currentBombHolder = nextPlayer;
        MoveToSolvingSpot(nextPlayer);
        OnMatchStateChanged?.Invoke();
    }

    // Resolve deadline once, from the bomb. Collapse Grid may hold for its
    // authored failure animation; all other modes follow normal elimination.
    internal bool ResolveArenaFuseExpiry(Bomb source)
    {
        if (source != _bomb || isMatchComplete || source.currentHolder != currentBombHolder ||
            _activePuzzle == null) return false;
        if (finishPresentation != null) return true;
        _activePuzzle.ExpireArenaClock();
        return finishPresentation != null;
    }

    public void OnBombExploded(Player holder)
    {
        if (isMatchComplete || holder == null || holder != currentBombHolder || !activePlayers.Contains(holder)) return;

        Debug.Log($"Bomb exploded! Player {holder.playerName} is eliminated.");
        holder.isEliminated = true;
        // Arena effects belong to gameplay, even if a HUD card could not be built.
        FFAArenaCharacterController.Instance?.PlayEliminationSequence(holder.playerId, null);
        holder.hasBomb = false;
        ReturnCurrentPuzzle();
        if (_bomb != null) _bomb.SetLit(false);
        activePlayers.Remove(holder);
        
        currentRoundIndex++;
        
        if (activePlayers.Count > 1)
        {
            StartCoroutine(StartNextRoundAfterDelay());
        }
        else
        {
            EndMatch();
        }
        
        OnMatchStateChanged?.Invoke();
    }

    private IEnumerator StartNextRoundAfterDelay()
    {
        yield return new WaitForSeconds(2f);
        StartNewRound();
    }

    private void EndMatch()
    {
        if (isMatchComplete) return;
        isMatchComplete = true;
        ReturnCurrentPuzzle();
        
        // Cleanup bomb
        if (_bomb != null)
        {
            _bomb.SetLit(false);
        }
        
        List<MatchResult> results = new List<MatchResult>();

        if (activePlayers.Count == 1)
        {
            winner = activePlayers[0];
            Debug.Log($"Match Complete! Winner is {winner.playerName}");
        }

        var profile = ProfileManager.Instance != null ? ProfileManager.Instance.currentProfile : null;
        if (profile != null)
        {
            bool isWinner = winner != null && winner.playerName == profile.playerName;
            bool awardGuest = !RivalCloudAccount.SignedIn;
            int xp = awardGuest ? (isWinner ? 200 : 50) : 0;
            int coins = awardGuest ? (isWinner ? 100 : 20) : 0;

            if (awardGuest)
            {
                if (SeasonPassManager.Instance != null) SeasonPassManager.Instance.AddXP(xp);
                profile.coins += coins;
                if (isWinner) profile.totalWins++;
                ProfileManager.Instance.SaveProfile();
            }
            results.Add(new MatchResult { playerName = profile.playerName, score = 0, isWinner = isWinner, xpGained = xp, coinsGained = coins });
        }

        OnMatchEnded?.Invoke(winner);
        
    }
    
    // Fuse access for HUD
    public float CurrentFuseNormalized => _bomb != null ? _bomb.CurrentFuseNormalized : 0f;
    public float CurrentFuseRemaining => _bomb != null ? _bomb.CurrentFuseRemaining : 0f;
    
    // Results for leaderboard
    public List<Player> GetRankedResults()
    {
        // A survivor wins even if someone knocked out earlier solved more puzzles.
        return allPlayers.OrderByDescending(p => p == winner).ThenByDescending(p => p.puzzlesSolved).ToList();
    }

    // Results for leaderboard (as MatchResult list)
    public List<MatchResult> GetRankedMatchResults()
    {
        var results = new List<MatchResult>();
        foreach (var p in allPlayers)
        {
            results.Add(new MatchResult
            {
                playerName = p.playerName,
                score = p.puzzlesSolved,
                isWinner = p == winner,
                xpGained = 0,
                coinsGained = 0
            });
        }
        return results;
    }
    
    private void OnDestroy()
    {
        ReturnCurrentPuzzle();
        if (Instance == this) Instance = null;
    }

}
