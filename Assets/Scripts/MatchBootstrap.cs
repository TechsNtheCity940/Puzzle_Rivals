using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

// Lives in the Match scene. Reads GameState.currentMode and boots the right
// match controller:
//   FFA -> RankedMatchManager (random holder, overlay puzzle, bomb passing)
//   BVB -> BrainVSBrainManager (1v1 race; each side gets its own overlay)
// The 8 overlay prefabs are assigned in the inspector (set when the scene is
// built). A Canvas + EventSystem are ensured at runtime.
public class MatchBootstrap : MonoBehaviour
{
    [Header("Puzzle Overlays (one per type)")]
    public List<GameObject> overlayPrefabs = new List<GameObject>();

    [Header("Refs")]
    public Canvas canvas;
    public GameObject bombPrefab;

    [Header("HUD Roots (toggled by mode)")]
    public GameObject ffaHudRoot;
    public GameObject bvbHudRoot;

    [Header("Duel Arena")]
    [SerializeField] private UnityEngine.UI.Image arenaBackdrop;
    [SerializeField] private Sprite duelArenaBackdrop;
    [SerializeField] private GameObject ffaArenaActors;

    [Header("Bot Tuning (BVB opponent)")]
    public float bvbBotInterval = 1.1f;

    [Header("Matchmaking")]
    public float searchTimeout = 6f;

    // Every match first searches for real players via NetManager, then fills any
    // unfilled lobby slots with AI bots before booting the mode.
    // PRACTICE MODE: If isPracticeMode is true, skip matchmaking and directly create bot-filled result.
    private IEnumerator Start()
        {
            EnsureCanvas();

            GameState.Mode mode = GameState.Instance != null ? GameState.Instance.currentMode : GameState.Mode.FFA;
            if (mode == GameState.Mode.NONE) mode = GameState.Mode.FFA;
            bool isPracticeMode = GameState.Instance != null && GameState.Instance.isPracticeMode;
            bool isBvb = mode == GameState.Mode.BVB;

            int totalSlots = isBvb ? 2 : 4;
            int localSlot = GameState.Instance != null ? GameState.Instance.localPlayerIndex : 0;
            localSlot = Mathf.Clamp(localSlot, 0, totalSlots - 1);

            // Hide gameplay HUDs during the search.
            if (ffaHudRoot != null) ffaHudRoot.SetActive(false);
            if (bvbHudRoot != null) bvbHudRoot.SetActive(false);

            int seed = System.Environment.TickCount;
            if (isBvb) ApplyDuelArena();

            // Build loading screen with player cards
            var loadingScreenGO = new GameObject("LoadingScreen", typeof(RectTransform));
            loadingScreenGO.transform.SetParent(canvas.transform, false);
            var loadingScreen = loadingScreenGO.AddComponent<LoadingScreen>();
        
            // Configure the loading screen
            ConfigureLoadingScreen(loadingScreen, totalSlots, seed);
        
        
            MatchmakingResult mm = null;

            // PRACTICE MODE: Skip live matchmaking and use pre-created bot-filled result
            if (isPracticeMode)
            {
                Debug.Log("[MatchBootstrap] Practice mode: skipping live matchmaking, using bots only");
                mm = CreateBotFilledResult(totalSlots, localSlot);
                loadingScreen.ShowFromMatchmakingResult(mm, localSlot);
                loadingScreen.RefreshStatusWithTimeout(mm.realPlayers, mm.botCount, "PRACTICE VS. BOTS");
            }
            else
            {
                // CRITICAL FIX: Must yield return the IEnumerator, otherwise the coroutine never executes!
                // The previous pattern of calling FindMatch without yield return caused matchmaking to never complete.
                // This fix ensures the coroutine properly executes in WebGL builds.
                EnsureNetManager();
                loadingScreen.ShowSearching(localSlot);
                yield return NetManager.Instance.FindMatch(totalSlots, localSlot, searchTimeout, result => 
                {
                    mm = result;
                    loadingScreen.ShowFromMatchmakingResult(result, localSlot);
                    loadingScreen.ShowMatchFound(result.realPlayers, result.botCount);
                });
            
                // Matchmaking result should now be in mm (callback was invoked)
                // No need for manual polling loop - the coroutine completes when matchmaking finishes
            
                if (mm == null)
                {
                    // Fallback: Create bot-filled result with proper player info
                    // This should not happen if FindMatch callback was invoked correctly
                    mm = new MatchmakingResult { totalSlots = totalSlots, realPlayers = 1, botCount = totalSlots - 1,
                        humanSlots = new List<int> { localSlot } };
                    mm.players = new List<PlayerInfo>();
                    for (int i = 0; i < totalSlots; i++)
                    {
                        bool isHuman = i == localSlot;
                        string tag = isHuman ? "YOU" : "";
                        mm.players.Add(new PlayerInfo(i, isHuman, tag, isHuman));
                        mm.playerNames.Add(tag);
                    }
                    // Generate bot puzzle tags for non-local slots
                    if (totalSlots > 1)
                    {
                        var loading = loadingScreen;
                        for (int slot = 0; slot < totalSlots; slot++)
                        {
                            if (slot != localSlot)
                            {
                                string botTag = loading != null ? loading.GenerateBotPuzzleTag(slot) : $"Bot-{slot}";
                                mm.playerNames[slot] = botTag;
                                if (slot < mm.players.Count)
                                    mm.players[slot].puzzleTag = botTag;
                            }
                        }
                    }
                    loadingScreen.ShowFromMatchmakingResult(mm, localSlot);
                }

                // If no real players found, inform user bots are being used
                if (mm.realPlayers <= 1)
                {
                    loadingScreen.ShowMatchFound(1, totalSlots - 1);
                }
            }

            // Keep the full IDs visible first on loading, then show the same
            // roster against the actual arena while the match is readied.
            yield return new WaitForSecondsRealtime(1.25f);
            loadingScreen.ShowArenaLobby(isPracticeMode, mm.realPlayers, mm.botCount);
            yield return new WaitForSecondsRealtime(1.45f);
        
            // Clean up loading screen
            Object.Destroy(loadingScreenGO);

            // Reveal the correct HUD and boot the mode with the resolved roster.
            if (ffaHudRoot != null) ffaHudRoot.SetActive(!isBvb);
            if (bvbHudRoot != null) bvbHudRoot.SetActive(isBvb);

            if (isBvb) BootBrainVsBrain(seed, mm, isPracticeMode, localSlot);
            else BootFFA(seed, mm);
        }

    private void ConfigureLoadingScreen(LoadingScreen loadingScreen, int totalSlots, int seed)
    {
        var hud = ffaHudRoot != null ? ffaHudRoot.GetComponentInChildren<FFAHudController>(true) : null;
        loadingScreen.ConfigureRoster(hud != null ? hud.cardPrefab : null, totalSlots, seed);
    }

    // ---- 4-Player Ranked Free-For-All ----

    private void BootFFA(int seed, MatchmakingResult mm)
    {
        var go = new GameObject("RankedMatchManager");
        var mgr = go.AddComponent<RankedMatchManager>();
        mgr.puzzlePrefabs = new List<GameObject>(overlayPrefabs);
        mgr.matchCanvas = canvas;
        mgr.bombPrefab = bombPrefab;
        mgr.InitializeMatch(CreateRosterPlayers(4, mm), seed, mm?.humanSlots);
        Debug.Log("MatchBootstrap: started 4-Player Ranked FFA.");
    }

    // ---- Brain VS Brain (1v1) ----

    private void BootBrainVsBrain(int seed, MatchmakingResult mm, bool practice, int localSlot)
    {
        ApplyDuelArena();
        var go = new GameObject("BrainVSBrainManager");
        var bvb = go.AddComponent<BrainVSBrainManager>();
        // A lobby count alone is not evidence of a live opponent. Practice
        // always uses a bot, and empty/offline lobbies use the same bot path.
        bool liveOpponent = HasLiveDuelOpponent(mm, practice, localSlot);
        bvb.realPlayers = liveOpponent ? 2 : 1;
        bvb.opponentIsBot = !liveOpponent;
        bvb.canvas = canvas;
        bvb.overlayPrefabs = new List<GameObject>(overlayPrefabs);
        bvb.InitializeMatch(seed);
        if (bvbHudRoot != null) bvbHudRoot.transform.SetAsLastSibling();
        Debug.Log("MatchBootstrap: started Brain VS Brain.");
    }

    private static bool HasLiveDuelOpponent(MatchmakingResult match, bool practice, int localSlot)
    {
        if (practice || match == null || !match.online || match.realPlayers < 2 || match.humanSlots == null)
            return false;
        int opponentSlot = localSlot == 0 ? 1 : 0;
        return match.humanSlots.Contains(localSlot) && match.humanSlots.Contains(opponentSlot);
    }

    private void ApplyDuelArena()
    {
        if (ffaArenaActors != null) ffaArenaActors.SetActive(false);
        if (arenaBackdrop == null || duelArenaBackdrop == null) return;
        arenaBackdrop.sprite = duelArenaBackdrop;
        arenaBackdrop.preserveAspect = true;
        var rect = arenaBackdrop.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    
    private List<Player> CreateRosterPlayers(int count, MatchmakingResult result)
    {
        var players = new List<Player>();
        int localSlot = Mathf.Clamp(GameState.Instance != null ? GameState.Instance.localPlayerIndex : 0, 0, count-1);
        for (int i = 0; i < count; i++)
        {
            var entry = result?.players?.Find(info => info != null && info.slot == i);
            bool local = i == localSlot;
            bool human = local || (result?.humanSlots?.Contains(i) ?? false);
            string tag = LoadingScreen.RosterTag(local, entry?.puzzleTag, i, human);
            var player = new Player(i, tag, local) { isBot = !human };
            players.Add(player);
        }
        return players;
    }

    // ---- NetManager / Search overlay ----

    private void EnsureNetManager()
    {
        if (NetManager.Instance == null)
            new GameObject("NetManager").AddComponent<NetManager>();
    }

    private GameObject BuildSearchOverlay(out TextMeshProUGUI mainText, out TextMeshProUGUI subText)
    {
        var root = new GameObject("MatchmakingOverlay", typeof(RectTransform));
        root.transform.SetParent(canvas.transform, false);
        var rt = root.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        var bg = root.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.05f, 0.09f, 0.96f);

        mainText = CreateOverlayText(root.transform, "Main", 54, new Vector2(0, 40), new Color(0f, 0.9f, 1f));
        mainText.fontStyle = FontStyles.Bold;
        subText = CreateOverlayText(root.transform, "Sub", 32, new Vector2(0, -40), new Color(0.8f, 0.85f, 0.95f));
        return root;
    }

    private TextMeshProUGUI CreateOverlayText(Transform parent, string name, int size, Vector2 pos, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(1000, 90);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = ""; t.fontSize = size; t.color = color;
        t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false;
        return t;
    }

    // ---- Canvas / EventSystem ----

    private void EnsureCanvas()
    {
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            var go = new GameObject("MatchCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
        }
        if (FindAnyObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    // ---- Practice Mode Helpers ----

    /// <summary>
    /// Creates a bot-filled matchmaking result for practice mode.
    /// This skips live matchmaking and fills all non-local slots with AI bots.
    /// </summary>
    private MatchmakingResult CreateBotFilledResult(int totalSlots, int localSlot)
    {
        var result = new MatchmakingResult { totalSlots = totalSlots };
        result.humanSlots = new List<int> { localSlot };
        result.online = false;
        result.realPlayers = 1;
        result.botCount = totalSlots - 1;
        result.roomId = "PRACTICE_" + UnityEngine.Random.Range(1000, 9999);

        result.players = new List<PlayerInfo>();
        result.playerNames = new List<string>();

        // Generate player info for each slot
        string[] botNames = { "ALPHA", "BETA", "GAMMA", "DELTA", "EPSILON", "ZETA", "ETA", "THETA" };

        for (int i = 0; i < totalSlots; i++)
        {
            bool isHuman = i == localSlot;
            bool isLocal = i == localSlot;
            string tag = isHuman ? "YOU" : (i < botNames.Length ? botNames[i] : "BOT" + i);
            var playerInfo = new PlayerInfo(i, isHuman, tag, isLocal);
            result.players.Add(playerInfo);
            result.playerNames.Add(tag);

            if (!isHuman)
            {
                result.aiSlots.Add(i);
            }
        }

        Debug.Log($"[MatchBootstrap] CreateBotFilledResult: {result.realPlayers} real players, {result.botCount} bots, roomId={result.roomId}");
        return result;
    }
}