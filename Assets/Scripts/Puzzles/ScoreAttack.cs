using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using TMPro;

public sealed class ScoreAttack : BasePuzzle
{
    [Header("Score Attack")]
    public Transform spawnArea;
    public GameObject targetPrefab;
    public int baseTargetScore = 1000;
    public int scorePerHit = 100;
    public float targetSpawnInterval = .72f;

    [Header("UI")]
    public TMP_Text scoreText;
    public Slider scoreSlider;
    public Image fillImage;

    [Header("Art")]
    public Sprite floorSprite;
    public Sprite scoreTargetSprite;
    public Sprite[] shatterRedFrames, shatterBlueFrames, shatterGreenFrames, shatterPurpleFrames;
    public float shatterFps = 18f;

    const int SlotsAcross = 4;
    const int SlotsHigh = 3;
    const int MaxActive = 3;
    const float PitchX = 207, PitchY = 174;
    static readonly Color32 Ink = new(235, 251, 255, 255);
    static readonly Color32 Cyan = new(112, 232, 255, 255);
    static readonly Color32 Gold = new(255, 212, 103, 255);
    static readonly Color32 Deck = new(16, 31, 47, 255);

    sealed class Mark
    {
        public int slot, worth;
        public float expires, period;
        public RectTransform visual;
        public Image countdown;
    }

    readonly Mark[] marks = new Mark[SlotsAcross * SlotsHigh];
    readonly float[] retiring = new float[SlotsAcross * SlotsHigh];
    float age, nextSpawn;
    int emitted, previousSlot = -1;
    int currentScore, targetScore;
    TMP_Text localScore;
    Image localFill;
    public RectTransform AttackBoard { get; private set; }
    public RectTransform InputSurface { get; private set; }
    public int Score => currentScore;
    public int GoalScore => targetScore;
    public string ScoreReadout => $"SCORE  {currentScore} / {targetScore}";
    public string ScoreGuide => "Hit marked targets. Gold is worth double.";

    public bool TryReadTarget(out Vector2 windowPoint, out int worth)
    {
        windowPoint = default; worth = 0;
        Mark oldest = NextTarget();
        if (oldest == null) return false;
        windowPoint = Position(oldest.slot);
        worth = oldest.worth;
        return true;
    }

    protected override void BuildBoard()
    {
        if (AttackBoard != null)
        {
            AttackBoard.gameObject.SetActive(false);
            Destroy(AttackBoard.gameObject);
        }
        System.Array.Clear(marks, 0, marks.Length);
        System.Array.Clear(retiring, 0, retiring.Length);
        age = 0;
        emitted = 0;
        previousSlot = -1;
        currentScore = 0;
        targetScore = ScoreGoalCurve.Attack(baseTargetScore, difficulty);
        nextSpawn = SpawnInterval;
        puzzleName = "Score Attack";
        var parent = spawnArea != null ? spawnArea : transform;
        AttackBoard = MakeRect(parent, "Score Attack Board", Vector2.zero, new Vector2(920, 710));
        var background = MakeImage(AttackBoard, "Range Deck", Vector2.zero, AttackBoard.rect.size, floorSprite, Deck);
        // Authored range backdrop stays subdued behind the readable targets.
        if (background.sprite != null) background.color = new Color(.45f, .58f, .70f, 1f);
        for (int i = 0; i < marks.Length; i++)
        {
            Vector2 p = Position(i);
            MakeImage(AttackBoard, "Target Socket", p, new Vector2(192, 158), null, new Color32(22, 42, 59, 255));
            MakeImage(AttackBoard, "Socket Edge", p + new Vector2(0,-76), new Vector2(190, 3), null, new Color32(44, 74, 91, 255));
        }
        var rail = MakeImage(AttackBoard, "Score Rail", new Vector2(0, -320), new Vector2(810, 15), null, new Color32(38, 66, 86, 255));
        localFill = MakeImage(rail.rectTransform, "Score Fill", Vector2.zero, rail.rectTransform.rect.size, null, Cyan);
        localFill.type = Image.Type.Simple;
        localFill.rectTransform.pivot = new Vector2(0, .5f);
        localFill.rectTransform.anchoredPosition = new Vector2(-405,0);
        localScore = MakeText(AttackBoard, "Score Total", "", new Vector2(0, -279), new Vector2(810, 55), 53f, Ink);
        var input = MakeImage(AttackBoard, "ScoreAttackInput", new Vector2(0, 34),
            new Vector2(PitchX * SlotsAcross, PitchY * SlotsHigh), null, Color.clear);
        input.raycastTarget = true;
        input.canvasRenderer.cullTransparentMesh = false;
        InputSurface = input.rectTransform;
        var eventEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        eventEntry.callback.AddListener(OnBoardClicked);
        input.gameObject.AddComponent<EventTrigger>().triggers.Add(eventEntry);
        SpawnTarget();
        SpawnTarget();
        UpdateReadout();
    }

    private float SpawnInterval => Mathf.Clamp(targetSpawnInterval, .45f, .90f);

    protected override void Update()
    {
        base.Update();
        if (!isRunning || isTimedOut || isSolved || freezeTimer > 0f) return;
        age += Time.deltaTime;
        for (int i = 0; i < marks.Length; i++)
        {
            var mark = marks[i];
            if (mark == null) continue;
            if (age >= mark.expires)
            {
                marks[i] = null;
                mark.visual.gameObject.SetActive(false);
                Destroy(mark.visual.gameObject);
            }
            else mark.countdown.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                138f * Mathf.Clamp01((mark.expires - age) / mark.period));
        }
        if (age < nextSpawn) return;
        nextSpawn = age + SpawnInterval;
        SpawnTarget();
    }

    private void SpawnTarget()
    {
        var candidates = new List<int>();
        int active = 0;
        for (int i = 0; i < marks.Length; i++)
        {
            if (marks[i] != null) { active++; continue; }
            if (retiring[i] <= age && i != previousSlot) candidates.Add(i);
        }
        if (active >= MaxActive || candidates.Count == 0) return;
        int slot = candidates[rng.Next(candidates.Count)];
        previousSlot = slot;
        bool bonus = ++emitted % 5 == 0;
        int worth = Mathf.Max(1, scorePerHit) * (bonus ? 2 : 1);
        float lifetime = bonus ? 1.9f : 3.3f;
        var visual = MakeRect(AttackBoard, "Score Mark " + (slot + 1), Position(slot), new Vector2(165, 148));
        // Whole plate, ring, value, and visible burn-down distinguish the
        // short-lived two-point type without requiring color vision.
        MakeImage(visual, "Target Plate", new Vector2(0,0), visual.rect.size, null,
            bonus ? new Color32(90, 59, 21, 255) : new Color32(22,75,99,255));
        var target = MakeImage(visual, "Styled Bullseye", new Vector2(0, 18), new Vector2(106, 99), scoreTargetSprite,
            bonus ? Gold : Cyan);
        target.color = bonus ? Gold : Cyan;
        MakeText(visual, "Point Value", "+" + worth, new Vector2(0,-43), new Vector2(153,44), 40, Ink);
        var fill = MakeImage(visual, "Target Fuse", new Vector2(0,-65), new Vector2(138, 6), null, bonus ? Gold : Cyan);
        fill.rectTransform.pivot = new Vector2(0,.5f);
        fill.rectTransform.anchoredPosition = new Vector2(-69,-65);
        marks[slot] = new Mark { slot=slot, worth=worth, expires=age+lifetime, period=lifetime, visual=visual, countdown=fill };
    }

    private void OnBoardClicked(BaseEventData evt)
    {
        if (!CanAcceptInput() || evt is not PointerEventData pointer || pointer.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(AttackBoard, pointer.position, pointer.pressEventCamera, out var local)) return;
        for (int i = 0; i < marks.Length; i++)
        {
            var p = local - Position(i);
            if (Mathf.Abs(p.x) > 84 || Mathf.Abs(p.y) > 75) continue;
            var mark = marks[i];
            if (mark != null) Hit(mark);
            return;
        }
    }

    private bool Hit(Mark mark)
    {
        if (!CanAcceptInput() || mark == null || marks[mark.slot] != mark || mark.expires <= age) return false;
        marks[mark.slot] = null; // Invalidates queued taps before mutating score.
        currentScore += mark.worth;
        UpdateReadout();
        PlayShatter(mark);
        if (currentScore >= targetScore) Solve();
        return true;
    }

    private Mark NextTarget()
    {
        Mark mostUrgent = null;
        foreach (var mark in marks)
        {
            if (mark == null || mark.expires <= age) continue;
            if (mostUrgent == null || mark.expires < mostUrgent.expires) mostUrgent = mark;
        }
        return mostUrgent;
    }

    public override void AutoSolveChunk()
    {
        if (CanAcceptInput()) Hit(NextTarget());
    }

    private void PlayShatter(Mark mark)
    {
        mark.visual.gameObject.SetActive(false);
        Destroy(mark.visual.gameObject);
        var frames = mark.worth > Mathf.Max(1, scorePerHit) ? shatterPurpleFrames : shatterBlueFrames;
        if (frames == null || frames.Length == 0) frames = shatterRedFrames;
        float duration = Mathf.Min(.52f, (frames?.Length ?? 0) / Mathf.Max(.01f, shatterFps));
        retiring[mark.slot] = age + duration;
        if (frames == null || frames.Length == 0) return;
        var image = MakeImage(AttackBoard, "Score Shatter", Position(mark.slot), new Vector2(195, 171), frames[0], Color.white);
        var animation = image.gameObject.AddComponent<UISpriteSheetAnimator>();
        animation.PlaySet(frames, shatterFps, false, () => { if (image != null) Destroy(image.gameObject); });
        Destroy(image.gameObject,.56f);
    }

    private void UpdateReadout()
    {
        if (localScore != null) localScore.text = ScoreReadout;
        if (localFill != null)
            localFill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                810f * Mathf.Clamp01((float)currentScore / targetScore));
        if (scoreText != null) scoreText.text = ScoreReadout;
        if (scoreSlider != null)
        {
            scoreSlider.maxValue = targetScore;
            scoreSlider.SetValueWithoutNotify(currentScore);
        }
        if (fillImage != null) fillImage.color = currentScore >= targetScore ? Color.green : (Color)Cyan;
    }

    static Vector2 Position(int slot) => new((slot % SlotsAcross - 1.5f) * PitchX, (1f - slot / SlotsAcross) * PitchY + 34f);

    static RectTransform MakeRect(Transform parent, string title, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(title, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
        rect.anchoredPosition = position;
        rect.localScale = Vector3.one;
        rect.sizeDelta = size;
        return rect;
    }

    static Image MakeImage(RectTransform parent, string title, Vector2 position, Vector2 size, Sprite sprite, Color fallback)
    {
        var image = MakeRect(parent,title,position,size).gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = sprite;
        image.color = sprite == null ? fallback : Color.white;
        return image;
    }

    static TMP_Text MakeText(RectTransform parent, string title, string content, Vector2 position, Vector2 size, float fontsize, Color ink)
    {
        var label = MakeRect(parent,title,position,size).gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontsize;
        label.fontStyle = FontStyles.Bold;
        label.color = ink;
        label.text = content;
        return label;
    }
}

