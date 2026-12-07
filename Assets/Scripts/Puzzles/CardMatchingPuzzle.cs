using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using System.Collections.Generic;

public class CardMatchingPuzzle : BasePuzzle
{
    public const int RequiredPairs = 3;
    public const int MismatchesAllowed = 2;
    const float FlipFps = 40f;

    [Header("Card Matching")]
    public int columns = 4;
    public int rows = 3;
    public GameObject cardPrefab;
    public RectTransform gridContainer;
    public float tileSpacing = 245f;
    public float cardSize = 220f;

    [Header("Start Preview")]
    public float previewDuration = 2.5f;

    [Header("Art")]
    public Sprite cardBack;
    public Sprite[] cardFaces;
    public Sprite[] flipAnimation;

    public int MatchedPairs { get; private set; }
    public int Mismatches { get; private set; }
    public bool FailedByMismatches { get; private set; }
    public bool IsPreviewing { get; private set; }
    public float ActivePreviewSeconds => Mathf.Max(0f,previewDuration) *
        (1f-.15f*Mathf.Clamp(difficulty-1,0,3));

    readonly List<GridTile> cards = new();
    readonly HashSet<GridTile> faceDown = new();
    GridTile first;
    TMP_Text progress, directions;
    Sprite[] openFrames, closeFrames;
    bool busy, ready;

    protected override void BuildBoard()
    {
        StopAllCoroutines();
        busy = false;
        ready = false;
        first = null;
        MatchedPairs = 0;
        Mismatches = 0;
        FailedByMismatches = false;
        IsPreviewing = false;
        foreach (var tile in cards)
        {
            if (tile == null) continue;
            tile.OnClicked -= OnCardClicked;
            tile.gameObject.SetActive(false);
            Destroy(tile.gameObject);
        }
        cards.Clear();
        faceDown.Clear();

        var faces = new List<int>();
        var unique = new HashSet<Sprite>();
        if (cardFaces != null)
            for (int i = 0; i < cardFaces.Length; i++)
                if (cardFaces[i] != null && unique.Add(cardFaces[i])) faces.Add(i);
        int pairs = Mathf.Min(columns * rows / 2, faces.Count);
        if (pairs < RequiredPairs || cardPrefab == null || gridContainer == null ||
            cardPrefab.GetComponent<GridTile>() == null)
        {
            Debug.LogError("Card Match requires a grid, a GridTile card prefab, and at least three distinct faces.", this);
            return;
        }

        var validFlip = new List<Sprite>();
        if (flipAnimation != null)
            foreach (var sprite in flipAnimation) if (sprite != null) validFlip.Add(sprite);
        openFrames = validFlip.ToArray();
        validFlip.Reverse();
        closeFrames = validFlip.ToArray();

        Shuffle(faces);
        var deck = new List<int>();
        for (int i = 0; i < pairs; i++)
        {
            deck.Add(faces[i]);
            deck.Add(faces[i]);
        }
        Shuffle(deck);

        // Preserve the existing 4x3 card artwork footprint and centered layout.
        int usedRows = Mathf.CeilToInt(deck.Count / (float)columns);
        for (int index = 0; index < deck.Count; index++)
        {
            int y = index / columns, x = index % columns;
            int thisRow = Mathf.Min(columns, deck.Count - y * columns);
            var tile = Instantiate(cardPrefab, gridContainer).GetComponent<GridTile>();
            var rt = (RectTransform)tile.transform;
            rt.sizeDelta = new Vector2(cardSize, cardSize);
            rt.anchoredPosition = new Vector2((x - (thisRow - 1) * .5f) * tileSpacing,
                ((usedRows - 1) * .5f - y) * tileSpacing);
            tile.Init(x, y, deck[index]);
            tile.SetSprite(cardBack);
            tile.Image.color = Color.white;
            tile.OnClicked += OnCardClicked;
            cards.Add(tile);
            faceDown.Add(tile);
        }
        BindText();
        ShowProgress();
        ready = true;
    }

    void BindText()
    {
        TMP_Text heading = null;
        foreach (var label in GetComponentsInChildren<TMP_Text>(true))
        {
            if (label.name == "Title") heading = label;
            if (label.name == "PuzzleHelp") directions = label;
            if (label.name == "ScoreText") progress = label;
        }
        if (progress == null)
        {
            progress = new GameObject("ScoreText", typeof(RectTransform), typeof(TextMeshProUGUI))
                .GetComponent<TMP_Text>();
            progress.rectTransform.SetParent(transform,false);
        }
        // Use the authored title's coordinate space, but keep enough room for
        // the two counters to remain separate from the goal and the card grid.
        if (heading != null)
        {
            var pt = progress.rectTransform;
            pt.SetParent(heading.rectTransform, false);
            pt.anchorMin = pt.anchorMax = new Vector2(.5f, 0f);
            pt.pivot = new Vector2(.5f, 1f);
            pt.anchoredPosition = new Vector2(0f, -47f);
            pt.sizeDelta = new Vector2(970f, 56f);
            if (heading.font != null) progress.font = heading.font;
        }
        progress.gameObject.SetActive(true);
        progress.fontSize = 41;
        progress.enableAutoSizing = false;
        progress.alignment = TextAlignmentOptions.Center;
        progress.fontStyle = FontStyles.Bold;
        progress.raycastTarget = false;
        if (directions != null)
        {
            directions.text = "MATCH 3 PAIRS  /  THIRD MISS FAILS";
            directions.enableAutoSizing = false;
            directions.fontSize = 38;
            directions.raycastTarget = false;
        }
    }

    void ShowProgress()
    {
        if (progress == null) return;
        progress.color = Mismatches > MismatchesAllowed ? new Color32(255, 125, 131, 255) : Color.white;
        progress.text = FailedByMismatches
            ? "FAILED  •  THIRD MISS"
            : $"PAIRS {MatchedPairs}/{RequiredPairs}    MISSES {Mismatches}/{MismatchesAllowed}";
    }

    public override void ScramblePuzzle()
    {
        bool wasRunning = isRunning;
        BuildBoard(); // An in-progress scramble intentionally hides the new faces.
        if (!ready) { FailPuzzle(); return; }
        if (!wasRunning) StartPuzzle(); // restart an interrupted opening preview
    }

    public override void StartPuzzle()
    {
        if (!ready)
        {
            FailPuzzle();
            return;
        }
        if (IsPreviewing || isRunning) return;
        IsPreviewing = true;
        StartCoroutine(PreviewThenStart());
    }

    public override void StopPuzzle()
    {
        base.StopPuzzle();
        StopAllCoroutines();
        busy = false;
        IsPreviewing = false;
    }

    IEnumerator PreviewThenStart()
    {
        busy = true;
        foreach (var card in cards) card.SetSprite(cardFaces[card.type]);
        yield return new WaitForSeconds(ActivePreviewSeconds);
        foreach (var card in cards) BeginFlip(card,closeFrames);
        if (closeFrames.Length > 0) yield return new WaitForSeconds(FlipSeconds);
        foreach (var card in cards) Settle(card,cardBack);
        busy = false;
        IsPreviewing = false;
        base.StartPuzzle();
    }

    float FlipSeconds => Mathf.Max(.08f, openFrames.Length / FlipFps);

    static void BeginFlip(GridTile card, Sprite[] frames)
    {
        if (frames.Length == 0) return;
        var anim = card.GetComponent<UISpriteSheetAnimator>();
        if (anim == null) anim = card.gameObject.AddComponent<UISpriteSheetAnimator>();
        anim.playOnEnable = false;
        anim.PlaySet(frames,FlipFps,false);
    }

    static void Settle(GridTile card, Sprite face)
    {
        var anim = card.GetComponent<UISpriteSheetAnimator>();
        if (anim != null) anim.Stop();
        card.SetSprite(face);
    }

    void OnCardClicked(UITile raw)
    {
        if (raw is not GridTile card || !CanAcceptInput() || busy || !faceDown.Remove(card)) return;
        StartCoroutine(Reveal(card));
    }

    IEnumerator Reveal(GridTile card)
    {
        busy = true;
        BeginFlip(card,openFrames);
        if (openFrames.Length > 0) yield return new WaitForSeconds(FlipSeconds);
        Settle(card,cardFaces[card.type]);
        if (first == null)
        {
            first = card;
            busy = false;
            yield break;
        }

        var other = first;
        first = null;
        bool matched = other.type == card.type;
        yield return new WaitForSeconds(matched ? .24f : .42f);
        if (!isRunning || isSolved || isTimedOut) yield break;
        if (matched)
        {
            MarkMatched(other);
            MarkMatched(card);
            MatchedPairs++;
            ShowProgress();
            busy = false;
            if (MatchedPairs >= RequiredPairs) Solve();
            yield break;
        }

        Mismatches++;
        if (Mismatches > MismatchesAllowed)
        {
            FailedByMismatches = true;
            ShowProgress();
            FailPuzzle();
            yield break;
        }

        ShowProgress();
        PlayErrorSound();
        BeginFlip(other,closeFrames);
        BeginFlip(card,closeFrames);
        if (closeFrames.Length > 0) yield return new WaitForSeconds(FlipSeconds);
        Settle(other,cardBack);
        Settle(card,cardBack);
        faceDown.Add(other);
        faceDown.Add(card);
        busy = false;
    }

    static void MarkMatched(GridTile tile)
    {
        tile.Image.color=new Color32(165,223,189,255);
        var r=new GameObject("Matched check",typeof(RectTransform),typeof(TextMeshProUGUI))
            .GetComponent<RectTransform>();
        r.SetParent(tile.transform,false);
        r.anchorMin=r.anchorMax=new Vector2(1,1);
        r.pivot=new Vector2(1,1);
        r.sizeDelta=new Vector2(83,50);
        r.anchoredPosition=new Vector2(-6,-7);
        var label=r.GetComponent<TextMeshProUGUI>();
        label.text="OK";label.fontSize=34;label.alignment=TextAlignmentOptions.Center;
        label.fontStyle=FontStyles.Bold;label.color=new Color32(180,255,195,255);
        label.raycastTarget=false;
    }

    void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    public override void AutoSolveChunk()
    {
        if (busy || !CanAcceptInput()) return;
        if (first != null)
        {
            foreach (var tile in cards)
            {
                if (tile.type != first.type || !faceDown.Contains(tile)) continue;
                OnCardClicked(tile);
                return;
            }
            return;
        }
        foreach (var tile in cards)
        {
            if (!faceDown.Contains(tile)) continue;
            OnCardClicked(tile);
            return;
        }
    }
}