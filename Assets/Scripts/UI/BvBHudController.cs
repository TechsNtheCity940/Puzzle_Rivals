using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using System.Collections.Generic;

// Drives the Brain VS Brain HUD: two score meters (you vs opponent), a centre
// notification banner for attacks/defenses, and a result banner. Binds to
// BrainVSBrainManager events.
public class BvBHudController : MonoBehaviour
{
    [Header("Score Meters")]
    public Image playerMeterFill;     // Image type = Filled (Vertical)
    public Image opponentMeterFill;
    public TMP_Text playerScoreText;
    public TMP_Text opponentScoreText;
    public TMP_Text playerNameText;
    public TMP_Text opponentNameText;

    [Header("Notifications")]
    public TMP_Text notificationText; // flashes attack/defense messages

    [Header("Result")]
    public GameObject resultBanner; // legacy banner (superseded by leaderboard)
    public TMP_Text resultText;

    [Header("Leaderboard / Restart")]
    public MatchLeaderboard leaderboardPrefab;
    public float restartDelay = 5f;
    public string matchSceneName = "Match";

    private BrainVSBrainManager match;
    private Coroutine notifyRoutine;
    private MatchLeaderboard leaderboard;
    private bool restarting;
    private DuelReadout playerReadout;
    private DuelReadout opponentReadout;
    private Image notificationBack;

    private sealed class DuelReadout
    {
        public TMP_Text name, score, charge, defense;
        public Image chargeFill;
        public float firedUntil;
    }

    private static readonly Color PlayerAccent = new Color32(255, 137, 227, 255);
    private static readonly Color RivalAccent = new Color32(92, 227, 255, 255);
    private static readonly Color Panel = new Color32(12, 20, 38, 244);
    private static readonly Color Ink = new Color32(233, 243, 255, 255);


    private IEnumerator Start()
    {
        if (resultBanner != null) resultBanner.SetActive(false);
        if (notificationText != null) notificationText.text = "";

        float timeout = 10f;
        while (BrainVSBrainManager.Instance == null && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }

        match = BrainVSBrainManager.Instance;
        if (match == null)
        {
            Debug.LogWarning("BvBHudController: no BrainVSBrainManager found.");
            yield break;
        }

        BuildDuelReadouts();
        if (playerNameText != null)
            playerNameText.text = ProfileManager.Instance != null && ProfileManager.Instance.currentProfile != null
                ? ProfileManager.Instance.currentProfile.playerName + " (YOU)"
                : "YOU";
        if (opponentNameText != null) opponentNameText.text = match.opponentIsBot ? "BOT OPPONENT" : "OPPONENT";

        match.OnScoreChanged += HandleScoreChanged;
        match.OnAttackCharged += HandleAttackCharge;
        match.OnNotification += HandleNotification;
        match.OnMatchEnded += HandleMatchEnded;

        RefreshMeters();
    }

    private void OnDestroy()
    {
        if (match != null)
        {
            match.OnScoreChanged -= HandleScoreChanged;
            match.OnAttackCharged -= HandleAttackCharge;
            match.OnNotification -= HandleNotification;
            match.OnMatchEnded -= HandleMatchEnded;
        }
    }
    
    private void HandleScoreChanged()
    {
        RefreshMeters();
    }
    
    private void HandleAttackCharge(bool isPlayer)
    {
        var side = isPlayer ? playerReadout : opponentReadout;
        if (side == null) return;
        side.firedUntil = Time.unscaledTime + .45f;
        RefreshMeters();
    }

    private void Update()
    {
        bool expired = false;
        if (playerReadout != null && playerReadout.firedUntil > 0f && playerReadout.firedUntil <= Time.unscaledTime)
        {
            playerReadout.firedUntil = 0f; expired = true;
        }
        if (opponentReadout != null && opponentReadout.firedUntil > 0f && opponentReadout.firedUntil <= Time.unscaledTime)
        {
            opponentReadout.firedUntil = 0f; expired = true;
        }
        if (expired) RefreshMeters();
    }

    private void HandleNotification(string message, Color color)
    {
        ShowNotification(message, color);
    }
    
    private void HandleMatchEnded(bool playerWon)
    {
        ShowResult(playerWon);
    }

    private void RefreshMeters()
    {
        if (match == null) return;
        float target = Mathf.Max(1, match.targetScore);
        float pNorm = Mathf.Clamp01((float)match.playerPoints / target);
        float oNorm = Mathf.Clamp01((float)match.opponentPoints / target);

        if (playerMeterFill != null) playerMeterFill.fillAmount = pNorm;
        if (opponentMeterFill != null) opponentMeterFill.fillAmount = oNorm;
        if (playerScoreText != null) playerScoreText.text = $"{match.playerPoints} / {match.targetScore}";
        if (opponentScoreText != null) opponentScoreText.text = $"{match.opponentPoints} / {match.targetScore}";
        RefreshCombat(playerReadout, match.playerPoints, match.lastPlayerAttackCheckpoint, match.playerDefenseInventory);
        RefreshCombat(opponentReadout, match.opponentPoints, match.lastOpponentAttackCheckpoint, match.opponentDefenseInventory);

    }

    private void BuildDuelReadouts()
    {
        if (transform is not RectTransform parent || playerReadout != null) return;
        var font = playerNameText != null ? playerNameText.font : TMP_Settings.defaultFontAsset;

        // Keep serialized references intact; BvB owns these original display
        // children. The shared FFA and results canvases are left alone.
        foreach (Transform child in parent)
            child.gameObject.SetActive(false);

        playerReadout = MakeSide(parent, "Player combat readout", .035f, .48f, PlayerAccent, font);
        opponentReadout = MakeSide(parent, "Opponent combat readout", .52f, .965f, RivalAccent, font);
        playerNameText = playerReadout.name;
        opponentNameText = opponentReadout.name;
        playerScoreText = playerReadout.score;
        opponentScoreText = opponentReadout.score;
        playerMeterFill = opponentMeterFill = null; // Replaced by explicit score and combat displays.

        var signal = Area(parent, "Combat notification", .18f, .801f, .82f, .855f);
        notificationBack = Plate(signal, Panel);
        notificationBack.enabled = false;
        notificationText = Label(Area(signal, "Notice copy", .025f, .08f, .975f, .92f),
            "Combat notice", font, Ink, 43, TextAlignmentOptions.Center);
        parent.SetAsLastSibling();
    }

    private static DuelReadout MakeSide(RectTransform parent, string label, float left, float right, Color accent, TMP_FontAsset font)
    {
        var panel = Area(parent, label, left, .859f, right, .985f);
        Plate(panel, Panel);
        Plate(Area(panel, "Accent", 0, .962f, 1, 1), accent);
        var row = new DuelReadout();
        row.name = Label(Area(panel, "Duelist", .028f, .63f, .62f, .96f), "Duelist name", font, Ink, 42, TextAlignmentOptions.Left);
        row.score = Label(Area(panel, "Points", .63f, .63f, .972f, .96f), "Score", font, accent, 40, TextAlignmentOptions.Right);
        row.charge = Label(Area(panel, "Charge", .028f, .31f, .25f, .62f), "Attack charge", font, accent, 32, TextAlignmentOptions.Left);
        var track = Area(panel, "Attack track", .28f, .40f, .972f, .53f);
        Plate(track, new Color32(41, 57, 84, 255));
        row.chargeFill = Plate(Area(track, "Charge fill", 0, 0, 0, 1), accent);
        row.defense = Label(Area(panel, "Defense row", .028f, .045f, .972f, .33f), "Stored defenses", font, Ink, 41, TextAlignmentOptions.Left);
        return row;
    }

    private void RefreshCombat(DuelReadout side, int points, int lastCheckpoint, List<DefenseType> inventory)
    {
        if (side == null) return;
        float progress = match.attackPointThreshold > 0
            ? Mathf.Clamp01((float)(points - lastCheckpoint) / match.attackPointThreshold) : 0f;
        bool fired = side.firedUntil > Time.unscaledTime;
        if (fired) progress = 1f;
        side.charge.text = fired ? "ATK 100% FIRED" : $"ATK {Mathf.FloorToInt(progress * 100f)}%";
        side.chargeFill.rectTransform.anchorMax = new Vector2(progress, 1);
        side.defense.text = FormatDefenses(inventory);
    }

    private static string FormatDefenses(List<DefenseType> inventory)
    {
        if (inventory == null || inventory.Count == 0) return "DEFENSE  0 STORED";
        int block = 0, rebound = 0, absorb = 0, autoSolve = 0;
        foreach (var d in inventory)
        {
            switch (d)
            {
                case DefenseType.Block: block++; break;
                case DefenseType.Rebound: rebound++; break;
                case DefenseType.Absorb: absorb++; break;
                case DefenseType.AutoSolve: autoSolve++; break;
            }
        }
        var parts = new List<string>(4);
        if (block > 0) parts.Add($"Block {block}");
        if (rebound > 0) parts.Add($"Rebound {rebound}");
        if (absorb > 0) parts.Add($"Absorb {absorb}");
        if (autoSolve > 0) parts.Add($"Auto-Solve {autoSolve}");
        return $"DEF {inventory.Count}: {string.Join("  /  ", parts)}";
    }

    private static RectTransform Area(RectTransform parent, string label, float x0, float y0, float x1, float y1)
    {
        var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(x0, y0);
        rect.anchorMax = new Vector2(x1, y1);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static Image Plate(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text Label(RectTransform rect, string label, TMP_FontAsset font, Color color, float max, TextAlignmentOptions align)
    {
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.name = label;
        if (font != null) text.font = font;
        text.color = color;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12;
        text.fontSizeMax = max;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.alignment = align;
        text.raycastTarget = false;
        text.richText = false;
        return text;
    }

    private void ShowNotification(string message, Color color)
    {
        if (notificationText == null) return;
        if (notifyRoutine != null) StopCoroutine(notifyRoutine);
        notifyRoutine = StartCoroutine(FlashNotification(message, color));
    }

    private IEnumerator FlashNotification(string message, Color color)
    {
        notificationText.text = message;
        notificationText.color = Color.Lerp(color, Color.white, .40f);
        if (notificationBack != null) notificationBack.enabled = true;
        float t = 2f;
        while (t > 0f)
        {
            t -= Time.deltaTime;
            Color c = notificationText.color;
            c.a = Mathf.Clamp01(t / 2f);
            notificationText.color = c;
            yield return null;
        }
        notificationText.text = "";
        if (notificationBack != null) notificationBack.enabled = false;
    }

    private void ShowResult(bool playerWon)
    {
        if (resultBanner != null) resultBanner.SetActive(false);

        ShowLeaderboard(playerWon);

        if (!restarting)
        {
            restarting = true;
            StartCoroutine(RestartAfterDelay());
        }
    }

    private void ShowLeaderboard(bool playerWon)
    {
        if (leaderboardPrefab == null || match == null) return;

        var lib = CosmeticLibrary.Instance;
        string localName = ProfileManager.Instance != null && ProfileManager.Instance.currentProfile != null
            ? ProfileManager.Instance.currentProfile.playerName + " (YOU)"
            : "YOU";

        string winnerName = playerWon ? localName : "OPPONENT";
        string loserName = playerWon ? "OPPONENT" : localName;
        int winnerPts = playerWon ? match.playerPoints : match.opponentPoints;
        int loserPts = playerWon ? match.opponentPoints : match.playerPoints;

        var entries = new List<LeaderboardEntry>
        {
            new LeaderboardEntry
            {
                playerName = winnerName,
                scoreLabel = "SCORE: " + winnerPts,
                placeLabel = "1ST",
                emblem = lib != null ? lib.EmblemForRank(2) : null // gold
            },
            new LeaderboardEntry
            {
                playerName = loserName,
                scoreLabel = "SCORE: " + loserPts,
                placeLabel = "2ND",
                emblem = lib != null ? lib.EmblemForRank(1) : null // silver
            }
        };

        if (leaderboard == null)
        {
            Canvas canvas = FindAnyObjectByType<Canvas>();
            Transform parent = canvas != null ? canvas.transform : null;
            leaderboard = Instantiate(leaderboardPrefab, parent);
            RectTransform rt = leaderboard.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
        }
        leaderboard.Show("RESULTS", entries);
    }

    private IEnumerator RestartAfterDelay()
    {
        yield return new WaitForSeconds(restartDelay);
        UnityEngine.SceneManagement.SceneManager.LoadScene(matchSceneName);
    }
}