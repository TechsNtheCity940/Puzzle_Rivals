using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// Retain the serialized component type so both overlay prefabs and the
// already-shipped rotation slot now point at Balance Array.
public sealed class NeonNudgePuzzle : BasePuzzle, IPointerClickHandler
{
    [HideInInspector] public RectTransform orb;
    [HideInInspector] public RectTransform goal;
    [HideInInspector] public GameObject obstaclePrefab;
    [HideInInspector] public RectTransform obstacleContainer;
    [HideInInspector] public float nudgeForce, drag, bounce;
    public float PlayHalfHeight => 345f;
    public void UseArenaPlayfield() { }
    public void OnNudge(Vector2 direction) { }
    public void OnPointerClick(PointerEventData pointer) { }

    private const float SettleDuration = .27f;
    private static readonly Color32 White = new(239, 248, 255, 255);
    private static readonly Color32 Cyan = new(110, 221, 255, 255);
    private static readonly Color32 Gold = new(255, 215, 120, 255);
    private static readonly Color32 Lime = new(167, 241, 166, 255);
    private static readonly Color32 InactiveRail = new(26, 87, 106, 255);
    private static Sprite deckArt, trayArt, weightArt, selectionArt;
    private readonly RectTransform[] weightSlots = new RectTransform[BalanceArrayPlan.WeightCount];
    private readonly RectTransform[] tokens = new RectTransform[BalanceArrayPlan.WeightCount];
    private readonly Image[] selection = new Image[BalanceArrayPlan.WeightCount];
    private readonly Image[] rail = new Image[BalanceArrayPlan.Trays];
    private readonly TMP_Text[] totals = new TMP_Text[BalanceArrayPlan.Trays];
    private readonly TMP_Text[] differences = new TMP_Text[BalanceArrayPlan.Trays];
    private BalanceArrayPlan board;
    private TMP_Text localGuide;
    private TMP_FontAsset font;
    private string lastOpening;
    private int picked = -1, animFirst = -1, animSecond = -1, swaps;
    private float settleTimer;
    private string guidance;
    public RectTransform BalanceBoard { get; private set; }
    public IReadOnlyList<RectTransform> WeightSlots => weightSlots;
    public int OpeningDistance => board?.OpeningDistance ?? -1;
    public int SwapCount => swaps;
    public string BalanceGuide => guidance ?? "Tap two weights on neighboring trays to swap them.";
    public string BalanceStatus { get; private set; }
    public int WeightAt(int slot) => board.Weights[slot];
    public bool NextSwap(out int first, out int second)
    {
        first = second = -1;
        return board != null && board.NextSwap(out first, out second);
    }

    protected override void BuildBoard()
    {
        font = GetComponentInChildren<TMP_Text>(true)?.font ?? TMP_Settings.defaultFontAsset;
        if (BalanceBoard != null)
        {
            BalanceBoard.gameObject.SetActive(false);
            Destroy(BalanceBoard.gameObject);
        }
        if (orb != null) orb.gameObject.SetActive(false);
        if (goal != null) goal.gameObject.SetActive(false);
        if (obstacleContainer != null) obstacleContainer.gameObject.SetActive(false);
        foreach (var r in GetComponentsInChildren<RectTransform>(true))
            if (r.name == "PuzzleGuide") r.gameObject.SetActive(false);
        foreach (var image in GetComponentsInChildren<Image>(true))
            if (image.name == "Panel") image.raycastTarget = false;

        puzzleName = "Balance Array";
        board = BalanceArrayPlan.Generate(rng, difficulty, lastOpening);
        lastOpening = board.Signature();
        picked = animFirst = animSecond = -1;
        swaps = 0;
        settleTimer = 0;
        guidance = null;
        if (deckArt == null) deckArt = Resources.Load<Sprite>("BalanceArray/deck");
        if (trayArt == null) trayArt = Resources.Load<Sprite>("BalanceArray/tray");
        if (weightArt == null) weightArt = Resources.Load<Sprite>("BalanceArray/weight");
        if (selectionArt == null) selectionArt = Resources.Load<Sprite>("BalanceArray/selection");
        BalanceBoard = Rect((RectTransform)transform, "Balance Array Board", Vector2.zero, new Vector2(1032f, 704f));
        Picture(BalanceBoard, "Balance Deck", Vector2.zero, BalanceBoard.rect.size, deckArt, new Color32(13, 26, 40, 255));
        for (int t = 0; t < BalanceArrayPlan.Trays; t++) BuildTray(t);
        for (int i = 0; i < weightSlots.Length; i++) BuildWeight(i);

        var input = Picture(BalanceBoard, "BalanceInput", Vector2.zero, new Vector2(1032, 704), null, Color.clear);
        input.canvasRenderer.cullTransparentMesh = false;
        input.raycastTarget = true;
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        entry.callback.AddListener(OnBoardClick);
        input.gameObject.AddComponent<EventTrigger>().triggers.Add(entry);
        localGuide = Label(BalanceBoard, "Balance prompt", "Swap weights between neighboring trays.", new Vector2(0, -309), new Vector2(960, 47), 34f, Cyan);
        Refresh();
    }

    private void BuildTray(int tray)
    {
        float x = TrayX(tray);
        var root = Rect(BalanceBoard, "Tray " + (char)('A' + tray), new Vector2(x, 22), new Vector2(303, 586));
        Picture(root, "Tray Plate", Vector2.zero, root.rect.size, trayArt, new Color32(30, 53, 72, 255));
        Label(root, "Target", $"{(char)('A' + tray)}   TARGET {board.Targets[tray]}", new Vector2(0, 232), new Vector2(287, 52), 40f, Gold);
        rail[tray] = Picture(root, "Balance Indicator", new Vector2(0, -111), new Vector2(248, 10), null, InactiveRail);
        totals[tray] = Label(root, "Current Weight", "", new Vector2(0, -167), new Vector2(284, 66), 54, Cyan);
        differences[tray] = Label(root, "Balance Delta", "", new Vector2(0, -229), new Vector2(281, 44), 37, White);
    }

    private void BuildWeight(int slot)
    {
        var position = WeightPosition(slot);
        weightSlots[slot] = Rect(BalanceBoard, "Weight slot " + (slot + 1), position, new Vector2(254, 140));
        selection[slot] = Picture(weightSlots[slot], "Selection Rail", Vector2.zero, new Vector2(253, 137), selectionArt, Gold);
        selection[slot].enabled = false;
        var token = tokens[slot] = Rect(BalanceBoard, "Weight " + board.Weights[slot], position, new Vector2(224, 111));
        Picture(token, "Weight Metal", Vector2.zero, token.rect.size, weightArt, new Color32(40, 92, 116, 255));
        Label(token, "Weight Number", board.Weights[slot].ToString(), new Vector2(0, 4), new Vector2(162, 92), 73f, White);
    }

    private void OnBoardClick(BaseEventData data)
    {
        if (!CanAcceptInput() || settleTimer > 0 || data is not PointerEventData pointer ||
            pointer.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(BalanceBoard, pointer.position, pointer.pressEventCamera, out var local))
            return;
        for (int i = 0; i < weightSlots.Length; i++)
        {
            var offset = local - WeightPosition(i);
            if (Mathf.Abs(offset.x) <= weightSlots[i].rect.width * .5f && Mathf.Abs(offset.y) <= weightSlots[i].rect.height * .5f)
            {
                SelectWeight(i);
                return;
            }
        }
    }

    private void SelectWeight(int slot)
    {
        if (picked == slot)
        {
            picked = -1;
            guidance = null;
        }
        else if (picked < 0 || picked / 2 == slot / 2)
        {
            picked = slot;
            guidance = "Selected. Tap a weight on a neighboring tray.";
        }
        else if (!BalanceArrayPlan.Legal(picked, slot))
        {
            guidance = "Only neighboring trays can swap. Use the middle tray.";
            PlayErrorSound();
        }
        else
        {
            SwapWeights(picked, slot);
            return;
        }
        Refresh();
    }

    private void SwapWeights(int first, int second)
    {
        if (!CanAcceptInput() || settleTimer > 0 || !board.TrySwap(first, second)) return;
        picked = -1;
        animFirst = first;
        animSecond = second;
        settleTimer = SettleDuration;
        swaps++;
        guidance = null;
        tokens[first].SetAsLastSibling();
        tokens[second].SetAsLastSibling();
        PlayRotateSound();
        Refresh();
        // A valid final input owns the result. The visuals can settle while
        // the arena pauses the fuse and holds presentation before handoff.
        if (board.Solved) Solve();
    }

    protected override void Update()
    {
        base.Update();
        if (settleTimer <= 0 || animFirst < 0) return;
        settleTimer = Mathf.Max(0, settleTimer - Time.deltaTime);
        float travel = 1f - settleTimer / SettleDuration;
        float easing = Mathf.SmoothStep(0, 1, travel);
        Vector2 offset = Vector2.up * Mathf.Sin(travel * Mathf.PI) * 43f;
        Vector2 first = WeightPosition(animFirst), second = WeightPosition(animSecond);
        tokens[animFirst].anchoredPosition = Vector2.Lerp(first, second, easing) + offset;
        tokens[animSecond].anchoredPosition = Vector2.Lerp(second, first, easing) - offset;
        if (settleTimer > 0) return;
        (tokens[animFirst], tokens[animSecond]) = (tokens[animSecond], tokens[animFirst]);
        animFirst = animSecond = -1;
    }

    private void Refresh()
    {
        int matched = 0;
        for (int t = 0; t < BalanceArrayPlan.Trays; t++)
        {
            int sum = board.Sum(t), delta = sum - board.Targets[t];
            totals[t].text = "TOTAL " + sum;
            totals[t].color = delta == 0 ? Lime : Cyan;
            differences[t].text = delta == 0 ? "BALANCED" : delta < 0 ? $"{-delta} LIGHT" : $"{delta} HEAVY";
            differences[t].color = delta == 0 ? Lime : White;
            rail[t].color = delta == 0 ? Lime : InactiveRail;
            if (delta == 0) matched++;
        }
        for (int i = 0; i < selection.Length; i++) selection[i].enabled = i == picked;
        if (localGuide != null) localGuide.text = board.Solved ? "ALL TRAYS BALANCED" : "MATCH ALL THREE TOTALS";
        BalanceStatus = $"TRAYS  {matched} / 3     |     SWAPS  {swaps}";
        if (board.Solved) guidance = "All trays balanced.";
    }

    public override void AutoSolveChunk()
    {
        if (CanAcceptInput() && settleTimer <= 0 && NextSwap(out int a, out int b)) SwapWeights(a, b);
    }

    private static float TrayX(int tray) => (tray - 1) * 326f;
    private static Vector2 WeightPosition(int slot) => new(TrayX(slot / 2), slot % 2 == 0 ? 143f : -2f);

    private static RectTransform Rect(RectTransform parent, string label, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image Picture(RectTransform parent, string label, Vector2 position, Vector2 size, Sprite sprite, Color fallback)
    {
        var image = Rect(parent, label, position, size).gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = sprite;
        image.color = sprite != null ? Color.white : fallback;
        return image;
    }

    private TMP_Text Label(RectTransform parent, string label, string text, Vector2 position, Vector2 size, float px, Color color)
    {
        var tmp = Rect(parent, label, position, size).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.raycastTarget = false;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = px;
        tmp.color = color;
        tmp.fontStyle = FontStyles.Bold;
        tmp.text = text;
        return tmp;
    }
}

