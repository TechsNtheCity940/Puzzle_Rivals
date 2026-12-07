using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Each duel seat owns its own fitted stage. Prefabs still build their controls at
// design size; only their common coordinate space is scaled, so pointer geometry
// follows the tiles and a wide puzzle does not make the other side smaller.
public sealed class BvBBoardFit : MonoBehaviour
{
    readonly Vector3[] corners = new Vector3[4];
    RectTransform viewport, design;
    GameObject board;
    BasePuzzle activePuzzle;
    Rect measured;
    Vector2 lastSize;
    int settleFrame;
    RectTransform summary;
    TMP_Text heading, instructions, readout;
    bool hasCompactSummary;
    float nextSummaryRefresh;
    const float SummaryBand = .138f;
    public Rect PlayAreaBounds { get; private set; }
    public Rect VisibleContentBounds { get; private set; }

    public RectTransform Design => design;

    public void Attach(RectTransform seat)
    {
        viewport = seat;
        design = new GameObject("DuelBoardDesign", typeof(RectTransform)).GetComponent<RectTransform>();
        design.SetParent(viewport, false);
        design.anchorMin = design.anchorMax = design.pivot = new Vector2(.5f, .5f);
        design.sizeDelta = new Vector2(1080f, 1920f);
        design.anchoredPosition = Vector2.zero;
        summary = new GameObject("Duel Puzzle Readout", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        summary.SetParent(viewport, false);
        Span(summary, new Vector2(.025f, 1f-SummaryBand), new Vector2(.975f, 1f));
        var panel = summary.GetComponent<Image>();
        panel.color = new Color32(12, 22, 38, 234);
        panel.raycastTarget = false;
        heading = MakeLabel("Duel puzzle name", .66f, .98f, new Color32(247, 250, 255, 255), true);
        instructions = MakeLabel("Duel puzzle instructions", .27f, .66f, new Color32(221, 237, 247, 255));
        readout = MakeLabel("Duel puzzle status", .02f, .27f, new Color32(140, 228, 247, 255));
        summary.gameObject.SetActive(false);
    }

    static void Span(RectTransform r, Vector2 min, Vector2 max)
    {
        r.anchorMin = min;
        r.anchorMax = max;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    TMP_Text MakeLabel(string name, float low, float high, Color32 color, bool bold = false)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(summary, false);
        Span(label.rectTransform, new Vector2(.025f, low), new Vector2(.975f, high));
        label.enableAutoSizing = true;
        label.fontSize = 53;
        label.fontSizeMin = 16;
        label.fontSizeMax = 65;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        label.raycastTarget = false;
        label.richText = false;
        label.color = color;
        return label;
    }

    public void Bind(GameObject next, BasePuzzle puzzle)
    {
        board = next;
        activePuzzle = puzzle;
        hasCompactSummary = puzzle is RuneTracerPuzzle or NeonNudgePuzzle or PipePulsePuzzle or CollapseGridPuzzle;
        summary.gameObject.SetActive(hasCompactSummary);
        if (hasCompactSummary)
        {
            var source = board.GetComponentInChildren<TMP_Text>(true);
            var font = source != null && source.font != null ? source.font : TMP_Settings.defaultFontAsset;
            if (font != null) heading.font = instructions.font = readout.font = font;
            RefreshSummary();
        }
        nextSummaryRefresh = Time.unscaledTime + .08f;
        design.localScale = Vector3.one;
        design.anchoredPosition = Vector2.zero;
        Canvas.ForceUpdateCanvases();
        MeasureAndFit();
        // Let built-in layouts and deferred destruction settle once. Subsequent
        // resizes reuse stable bounds so animation won't make the board pop.
        settleFrame = Time.frameCount + 2;
    }

    void RefreshSummary()
    {
        string name, guide, status;
        switch (activePuzzle)
        {
            case RuneTracerPuzzle cargo:
                name = "CARGO LOCK"; guide = cargo.CargoGuide; status = cargo.CargoStatus;
                break;
            case NeonNudgePuzzle balance:
                name = "BALANCE ARRAY"; guide = balance.BalanceGuide; status = balance.BalanceStatus;
                break;
            case PipePulsePuzzle pipe:
                name = "PIPE PULSE";
                guide = "Connect IN to OUT. Weak pipes burst; route around them.";
                var meter = pipe.reservoirSlider;
                status = pipe.ReceiverFilling ? "OUTFLOW REACHED" :
                    meter != null ? $"FLOW {meter.value:0}/{meter.maxValue:0}   |   BURSTS {pipe.BurstCount}" : $"BURSTS {pipe.BurstCount}";
                break;
            case CollapseGridPuzzle tower:
                name = "COLLAPSE GRID"; guide = tower.TowerGuide; status = tower.TowerStatus;
                break;
            default: return;
        }
        SetText(heading, name);
        SetText(instructions, guide);
        SetText(readout, status);
    }

    static void SetText(TMP_Text target, string value)
    {
        value ??= "";
        if (target.text != value) target.text = value;
    }

    static bool Within(Transform visual, Transform root) =>
        root != null && (visual == root || visual.IsChildOf(root));

    bool IsSuperseded(Graphic visual)
    {
        if (!hasCompactSummary) return false;
        Transform t = visual.transform;
        switch (activePuzzle)
        {
            case RuneTracerPuzzle cargo when cargo.BoardSurface != null:
                // New Cargo controls all live on its dynamically authored
                // playfield, including Undo. Outside it is the old rune UI.
                return !Within(t, cargo.BoardSurface.parent);
            case NeonNudgePuzzle balance when balance.BalanceBoard != null:
                return !Within(t, balance.BalanceBoard);
            case PipePulsePuzzle pipe:
                // Preserve the pipes and both source/receiver animations.
                // Authored header and remote slider are superseded by summary.
                return (pipe.reservoirSlider != null && Within(t, pipe.reservoirSlider.transform))
                    || HasLabelAncestor(t, "Title", "Guide");
            case CollapseGridPuzzle tower:
                return visual == tower.instructionText || visual == tower.progressText ||
                    HasLabelAncestor(t, "Title", "PuzzleHelp");
            default:
                return false;
        }
    }

    bool HasLabelAncestor(Transform visual, string first, string second)
    {
        for (var t = visual; t != null && t != board.transform; t = t.parent)
            if (t.name == first || t.name == second) return true;
        return false;
    }

    static bool IsOuterFrame(Image image, Transform boardRoot)
    {
        var sprite = image.sprite;
        if (sprite != null && sprite.name == "panel_dialog") return true;
        if (image.transform == boardRoot) return true;
        var r = image.rectTransform.rect;
        if (r.width < 350 || r.height < 410) return false;
        if (image.name == "PuzzleGuide" || image.name == "RuleBanner") return false;
        if (image.name == "Panel" || image.name == "BackgroundPanel" || image.name == "BoardBackground")
            return sprite == null;
        return sprite == null && image.color.maxColorComponent < .3f;
    }

    void MeasureAndFit()
    {
        if (board == null) return;
        var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var high = -low;
        TargetShootingPuzzle shooter = activePuzzle as TargetShootingPuzzle;
        foreach (Graphic g in board.GetComponentsInChildren<Graphic>(false))
        {
            if (!g.isActiveAndEnabled || IsDuelEffect(g.transform)) continue;
            var rect = g.rectTransform;
            if (IsSuperseded(g))
            {
                // Leave layout transforms and inputs in place; only replace
                // duplicate/obsolete graphics, not the gameplay objects.
                if (g is TMP_Text text) text.enabled = false;
                else { var color = g.color; color.a = 0; g.color = color; }
                continue;
            }
            if (g is Image image && IsOuterFrame(image, board.transform))
            {
                // A prefab root is sometimes also its input surface. Retain its
                // event hooks and change only the decorative pixels.
                var c = image.color; c.a = 0; image.color = c;
                continue;
            }
            if (g.color.a < .055f || rect.rect.width < 1 || rect.rect.height < 1) continue;
            if (shooter != null && shooter.spawnArea != null &&
                (rect == shooter.spawnArea || rect.IsChildOf(shooter.spawnArea))) continue;
            if (g is TMP_Text tmp)
            {
                if (string.IsNullOrWhiteSpace(tmp.text)) continue;
                tmp.ForceMeshUpdate();
                var glyphs = tmp.textBounds;
                if (glyphs.size.x <= 1 || glyphs.size.y <= 1) continue;
                Include(rect, Rect.MinMaxRect(glyphs.min.x, glyphs.min.y, glyphs.max.x, glyphs.max.y), ref low, ref high);
            }
            else
            {
                Include(rect, rect.rect, ref low, ref high);
            }
        }
        if (shooter != null && shooter.spawnArea != null)
        {
            Vector2 reach = Vector2.Scale(shooter.spawnArea.rect.size, new Vector2(.425f, .375f));
            if (shooter.targetPrefab != null && shooter.targetPrefab.TryGetComponent<RectTransform>(out var target))
                reach += target.rect.size * shooter.targetScale * .52f;
            Include(shooter.spawnArea, new Rect(shooter.spawnArea.rect.center - reach, reach * 2f), ref low, ref high);
        }
        measured = high.x - low.x >= 20 && high.y - low.y >= 20
            ? Rect.MinMaxRect(low.x, low.y, high.x, high.y)
            : new Rect(-440, -420, 880, 840);
        Fit();
    }

    bool IsDuelEffect(Transform t)
    {
        for (; t != null && t != design; t = t.parent)
            if (t.name == "DuelAttackFx") return true;
        return false;
    }

    void Include(RectTransform rect, Rect local, ref Vector2 low, ref Vector2 high)
    {
        corners[0] = new Vector3(local.xMin, local.yMin);
        corners[1] = new Vector3(local.xMin, local.yMax);
        corners[2] = new Vector3(local.xMax, local.yMax);
        corners[3] = new Vector3(local.xMax, local.yMin);
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 p = design.InverseTransformPoint(rect.TransformPoint(corners[i]));
            low = Vector2.Min(low, p);
            high = Vector2.Max(high, p);
        }
    }

    void Fit()
    {
        lastSize = viewport.rect.size;
        float reserved = hasCompactSummary ? lastSize.y * SummaryBand : 0;
        var center = new Vector2(0, -reserved * .5f);
        PlayAreaBounds = new Rect(center - new Vector2(lastSize.x, lastSize.y-reserved)*.5f,
            new Vector2(lastSize.x, lastSize.y-reserved));
        var room = PlayAreaBounds.size * .976f;
        if (room.x <= 1 || room.y <= 1 || measured.width <= 1 || measured.height <= 1) return;
        float scale = Mathf.Min(room.x / measured.width, room.y / measured.height);
        design.localScale = new Vector3(scale, scale, 1);
        design.anchoredPosition = center - measured.center * scale;
        VisibleContentBounds = new Rect(center + (measured.min - measured.center) * scale, measured.size * scale);
    }

    void LateUpdate()
    {
        if (board == null) return;
        if (hasCompactSummary && Time.unscaledTime >= nextSummaryRefresh)
        {
            nextSummaryRefresh = Time.unscaledTime + .08f;
            RefreshSummary();
        }
        if (settleFrame >= 0 && Time.frameCount >= settleFrame)
        {
            settleFrame = -1;
            MeasureAndFit();
        }
        else if ((viewport.rect.size - lastSize).sqrMagnitude > 1f) Fit();
    }
}

