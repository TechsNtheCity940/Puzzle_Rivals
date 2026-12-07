using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ComboRushPuzzle : BasePuzzle
{
    public int columns = 6;
    public int rows = 7;
    public GameObject tilePrefab;
    public Transform gridContainer;
    public float tileSpacing = 70f;

    [Header("UI")]
    public Slider comboTimerSlider;
    public TextMeshProUGUI comboText;
    public TextMeshProUGUI multiplierText;
    public TextMeshProUGUI scoreText;
    public Sprite[] matchBurstFrames;

    [Header("Match Three")]
    [SerializeField, Min(1)] private int winScore = 320;
    [SerializeField, Min(.1f)] private float streakWindow = 2.2f;
    private static readonly Color[] TileColors = {Color.red, Color.blue, Color.green, Color.yellow, Color.magenta};
    private const float SwapSeconds = .12f;
    private const float BurstSeconds = .18f;
    private const float DropSeconds = .24f;
    private ComboRushTile[,] grid;
    private ComboRushTile selected;
    private Coroutine turn;
    private bool resolving;
    private int totalScore;
    private int roundGoal;
    private System.Random openingRefills;
    private int openingRefillSeed;
    private int successfulSwaps;
    public int SuccessfulSwaps=>successfulSwaps;
    private int currentCombo;
    private int lastCascadeWaves;
    private float currentMultiplier = 1f;
    private float comboTimer;
    private bool hudReady;
    private TextMeshProUGUI howTo;
    private float noticeUntil;
    private string notice;
    public string MoveNotice => Time.time<noticeUntil ? notice : "";
    private void SetMoveNotice(string message,float duration)
    {
        notice=message;noticeUntil=Time.time+duration;
    }

    public int Score => totalScore;
    public int GoalScore => roundGoal;
    public bool CanWinInOneOpeningSwap() => successfulSwaps == 0 && !OpeningIsSafe(ReadColors(), openingRefillSeed);
    public int ComboStreak => currentCombo;
    public float ScoreMultiplier => currentMultiplier;
    public bool IsResolving => resolving;
    public int LastCascadeWaves => lastCascadeWaves;
    public float TileSpacing => tileSpacing;

    protected override bool HandlesDirectionalInversion => true;

    public override void InitializePuzzle()
    {
        CancelTurn();
        puzzleName = "Combo Rush";
        isSolved = isTimedOut = isRunning = false;
        isInteractable = true;
        freezeTimer = 0;
        isInverted = false;
        timeRemaining = puzzleTime;
        totalScore = currentCombo = lastCascadeWaves = successfulSwaps = 0;
        roundGoal = ScoreGoalCurve.Combo(winScore, difficulty);
        SetMoveNotice("",0);
        currentMultiplier = 1f;
        comboTimer = 0f;
        columns = Mathf.Max(3, columns);
        rows = Mathf.Max(3, rows);
        ConfigureHud();
        PopulateGrid();
        UpdateUI();
    }

    protected override void Update()
    {
        base.Update();
        if (!isRunning || isSolved || isTimedOut || resolving || freezeTimer > 0f) return;
        if (comboTimer > 0)
        {
            comboTimer = Mathf.Max(0, comboTimer - Time.deltaTime);
            if (comboTimer == 0)
            {
                currentCombo = 0;
                currentMultiplier = 1f;
                UpdateUI();
            }
            else if (comboTimerSlider != null) comboTimerSlider.SetValueWithoutNotify(comboTimer / streakWindow);
        }
    }

    public override void StopPuzzle()
    {
        base.StopPuzzle();
        CancelTurn();
    }

    protected override void OnDisable() { base.OnDisable(); CancelTurn(); }

    private void CancelTurn()
    {
        if (turn != null) StopCoroutine(turn);
        turn = null;
        resolving = false;
        SetSelection(null);
    }

    private void ConfigureHud()
    {
        if (hudReady) return;
        hudReady = true;
        if (gridContainer is RectTransform board) board.anchoredPosition = new Vector2(0, -64f);
        PlaceLabel(comboText, new Vector2(-165, 278), new Vector2(188, 36));
        PlaceLabel(multiplierText, new Vector2(165, 278), new Vector2(130, 36));
        PlaceLabel(scoreText, new Vector2(0, 278), new Vector2(210, 36));
        if (comboTimerSlider != null)
        {
            var bar = (RectTransform)comboTimerSlider.transform;
            bar.anchoredPosition = new Vector2(0, 246);
            bar.sizeDelta = new Vector2(430, 10);
            comboTimerSlider.minValue = 0f;
            comboTimerSlider.maxValue = 1f;
            comboTimerSlider.interactable = false;
            var fill = comboTimerSlider.fillRect == null ? null : comboTimerSlider.fillRect.GetComponent<Image>();
            if (fill != null) fill.color = new Color(.2f, .88f, .98f);
        }
        var reference = scoreText != null ? scoreText : comboText;
        if (reference != null)
        {
            var go = new GameObject("ComboSwapGuide", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(reference.transform.parent, false);
            howTo = go.GetComponent<TextMeshProUGUI>();
            if (reference.font != null) howTo.font = reference.font;
            howTo.text = "SWIPE UP OR DOWN TO LINE UP 3+";
            howTo.color = new Color(.85f, .94f, 1f);
            PlaceLabel(howTo, new Vector2(0, 323), new Vector2(510, 35));
        }
    }

    private static void PlaceLabel(TextMeshProUGUI label, Vector2 origin, Vector2 size)
    {
        if (label == null) return;
        var r = label.rectTransform;
        r.anchorMin = r.anchorMax = Vector2.one * .5f;
        r.anchoredPosition = origin;
        r.sizeDelta = size;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12f;
        label.fontSizeMax = 27f;
        label.raycastTarget = false;
    }

    private Vector2 BoardPosition(int x, int y) =>
        new Vector2((x - (columns - 1) * .5f) * tileSpacing,
                    (y - (rows - 1) * .5f) * tileSpacing);

    private void PopulateGrid()
    {
        grid = new ComboRushTile[columns, rows];
        if (gridContainer == null || tilePrefab == null)
        {
            Debug.LogError("Combo Rush must have a grid container and a tile prefab.", this);
            return;
        }

        for (int i = gridContainer.childCount - 1; i >= 0; i--)
        {
            var g = gridContainer.GetChild(i).gameObject;
            g.SetActive(false);
            Destroy(g);
        }

        var colors = GenerateOpening();
        if (successfulSwaps == 0)
        {
            // Preserve score-only wins without a lucky opening jackpot. The
            // accepted first turn uses the exact refill sequence checked here.
            do
            {
                openingRefillSeed = rng.Next();
                if (OpeningIsSafe(colors, openingRefillSeed)) break;
                colors = GenerateOpening();
            }
            while (true);
            openingRefills = new System.Random(openingRefillSeed);
        }
        for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
                grid[x, y] = CreateTile(x, y, colors[x, y], y);
    }

    private int[,] GenerateOpening()
    {
        var colors = new int[columns, rows];
        for (int attempt = 0; attempt < 24; attempt++)
        {
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int c = rng.Next(TileColors.Length);
                while ((x >= 2 && colors[x-1,y] == c && colors[x-2,y] == c) ||
                       (y >= 2 && colors[x,y-1] == c && colors[x,y-2] == c))
                    c = (c + 1) % TileColors.Length;
                colors[x,y] = c;
            }
            if (FindSwap(colors, false, out _, out _)) return colors;
        }

        // Known stable layout with a legal first move for all supported dimensions.
        int start = rng.Next(TileColors.Length);
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
                colors[x,y] = (start + x + 2*y) % TileColors.Length;
        colors[2,0] = colors[1,1] = colors[0,0];
        return colors;
    }

    private ComboRushTile CreateTile(int x, int y, int color, int visualRow)
    {
        var tile = Instantiate(tilePrefab, gridContainer).GetComponent<ComboRushTile>();
        if (tile == null)
        {
            Debug.LogError("Combo Rush tile prefab lacks ComboRushTile.", this);
            return null;
        }
        var rect = (RectTransform)tile.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
        rect.sizeDelta = Vector2.one * (tileSpacing * .965f);
        rect.anchoredPosition = BoardPosition(x, visualRow);
        tile.Setup(x, y, this, color, TileColors[color]);
        return tile;
    }

    private void SetSelection(ComboRushTile tile)
    {
        if (selected != null) selected.SetSelected(false);
        selected = tile;
        if (selected != null) selected.SetSelected(true);
    }

    private bool IsLive(ComboRushTile tile) =>
        tile != null && tile.isActiveAndEnabled && grid != null &&
        tile.x >= 0 && tile.x < columns && tile.y >= 0 && tile.y < rows && grid[tile.x, tile.y] == tile;

    // Accept two taps as an accessible equivalent of a one-cell vertical swipe.
    public void TapTile(ComboRushTile tile)
    {
        if (!CanAcceptInput() || !inputEnabled || resolving || !IsLive(tile)) return;
        if (selected == tile) SetSelection(null);
        else if (IsLive(selected) && selected.x == tile.x && Mathf.Abs(selected.y - tile.y) == 1)
            TrySwap(selected, tile);
        else SetSelection(tile);
    }

    public bool SwipeTile(ComboRushTile tile, int verticalDirection)
    {
        if (!CanAcceptInput() || !inputEnabled || resolving || !IsLive(tile) || Mathf.Abs(verticalDirection) != 1) return false;
        if (isInverted) verticalDirection = -verticalDirection;
        int destination = tile.y + verticalDirection;
        return destination >= 0 && destination < rows && TrySwap(tile, grid[tile.x, destination]);
    }

    private bool TrySwap(ComboRushTile a, ComboRushTile b)
    {
        if (!CanAcceptInput() || resolving || !IsLive(a) || !IsLive(b) || a == b ||
            a.x != b.x || Mathf.Abs(a.y - b.y) != 1) return false;

        SetSelection(null);
        if (a.colorID == b.colorID)
        {
            SetMoveNotice("Identical gems. Try a different pair.",1.25f);
            return false;
        }
        SetMoveNotice("",0);
        resolving = true;
        lastCascadeWaves = 0;
        AssignSwap(a, b);
        var matches = ReadMatches(ReadColors());
        bool productive = matches.Contains(new Vector2Int(a.x,a.y)) || matches.Contains(new Vector2Int(b.x,b.y));
        bool won = false;
        if (productive)
        {
            successfulSwaps++;
            won = CreditWave(matches.Count);
        }
        turn = StartCoroutine(ResolveTurn(a, b, matches, productive, won));
        if (won) Solve(); // Never lose a valid final input to the swap/burst animation.
        return true;
    }

    private IEnumerator ResolveTurn(ComboRushTile a, ComboRushTile b, HashSet<Vector2Int> matches, bool productive, bool won)
    {
        yield return AnimateTiles(new List<ComboRushTile> { a, b }, SwapSeconds, false);
        if (!won && (!isRunning || isTimedOut)) { FinishTurn(); yield break; }

        if (!productive)
        {
            AssignSwap(a, b);
            yield return AnimateTiles(new List<ComboRushTile> { a, b }, SwapSeconds, false);
            SetMoveNotice("No match. Try another vertical swap.",1.35f);
            PlayErrorSound();
            FinishTurn();
            yield break;
        }

        while (matches.Count > 0 && !isTimedOut && (isRunning || won))
        {

            foreach (var cell in matches)
            {
                var piece = grid[cell.x,cell.y];
                if (piece == null) continue;
                PlayMatchBurst((RectTransform)piece.transform);
                grid[cell.x,cell.y] = null;
                piece.gameObject.SetActive(false);
                Destroy(piece.gameObject);
            }

            yield return new WaitForSeconds(BurstSeconds);
            if (!won && (!isRunning || isTimedOut)) break;
            yield return DropAndRefill();
            if (won || !isRunning || isTimedOut || lastCascadeWaves >= 24)
            {
                // Restore the old no-moves recovery for a wave chain that
                // reached the safety limit without reaching the score goal.
                if (!won && isRunning && lastCascadeWaves >= 24) matches = ReadMatches(ReadColors());
                break;
            }
            matches = ReadMatches(ReadColors());
            if (matches.Count == 0) break;
            won = CreditWave(matches.Count);
            if (won) Solve();
        }

        if (isRunning && !isTimedOut)
        {
            if (matches.Count > 0 || !FindSwap(ReadColors(), false, out _, out _))
            {
                if (howTo != null) howTo.text = "NO MOVES • SHUFFLING";
                SetMoveNotice("No moves left. Shuffling the board.",1.3f);
                yield return new WaitForSeconds(.25f);
                if (!isRunning) yield break;
                PopulateGrid();
                if (howTo != null) howTo.text = "SWIPE UP OR DOWN TO LINE UP 3+";
            }
            FinishTurn();
        }
        else FinishTurn();
    }

    private static float WaveMultiplier(int chain, int wave) =>
        Mathf.Min(3.5f, 1f + .20f * (chain - 1) + .25f * (wave - 1));

    private bool CreditWave(int count)
    {
        lastCascadeWaves++;
        currentCombo++;
        currentMultiplier = WaveMultiplier(currentCombo, lastCascadeWaves);
        int points = Mathf.RoundToInt(BasePoints(count) * currentMultiplier);
        totalScore += points;
        comboTimer = streakWindow;
        ReportPoints(points);
        UpdateUI();
        return totalScore >= roundGoal;
    }

    private bool OpeningIsSafe(int[,] initial, int refillSeed)
    {
        for (int x = 0; x < columns; x++)
        for (int y = 0; y < rows - 1; y++)
        {
            if (initial[x,y] == initial[x,y+1]) continue;
            var cells = (int[,])initial.Clone();
            (cells[x,y], cells[x,y+1]) = (cells[x,y+1], cells[x,y]);
            var matches = ReadMatches(cells);
            if (!matches.Contains(new Vector2Int(x,y)) && !matches.Contains(new Vector2Int(x,y+1))) continue;
            var refills = new System.Random(refillSeed);
            int projected = 0;
            for (int wave = 1; wave <= 24 && matches.Count > 0; wave++)
            {
                projected += Mathf.RoundToInt(BasePoints(matches.Count) * WaveMultiplier(wave,wave));
                if (projected >= roundGoal) return false;
                for (int col = 0; col < columns; col++)
                {
                    int write = 0;
                    for (int read = 0; read < rows; read++)
                        if (!matches.Contains(new Vector2Int(col,read))) cells[col,write++] = cells[col,read];
                    while (write < rows) cells[col,write++] = refills.Next(TileColors.Length);
                }
                matches = ReadMatches(cells);
            }
        }
        return true;
    }

    private void FinishTurn()
    {
        resolving = false;
        turn = null;
    }

    private void AssignSwap(ComboRushTile a, ComboRushTile b)
    {
        int y = a.y;
        grid[a.x,a.y] = b;
        grid[b.x,b.y] = a;
        a.y = b.y;
        b.y = y;
    }

    private IEnumerator DropAndRefill()
    {
        var falling = new List<ComboRushTile>();
        for (int x = 0; x < columns; x++)
        {
            int write = 0;
            for (int read = 0; read < rows; read++)
            {
                var tile = grid[x,read];
                if (tile == null) continue;
                if (read != write)
                {
                    grid[x,write] = tile;
                    grid[x,read] = null;
                    tile.y = write;
                    falling.Add(tile);
                }
                write++;
            }
            int spawn = rows;
            while (write < rows)
            {
                var refills = successfulSwaps == 1 ? openingRefills : rng;
                var tile = CreateTile(x, write, refills.Next(TileColors.Length), spawn++);
                grid[x,write++] = tile;
                if (tile != null) falling.Add(tile);
            }
        }
        yield return AnimateTiles(falling, DropSeconds, true);
    }

    private IEnumerator AnimateTiles(List<ComboRushTile> tiles, float duration, bool gravity)
    {
        var origins = new Vector2[tiles.Count];
        for (int i = 0; i < tiles.Count; i++)
            origins[i] = ((RectTransform)tiles[i].transform).anchoredPosition;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            yield return null;
            elapsed += Time.deltaTime;
            float p = Mathf.Clamp01(elapsed / duration);
            float eased = gravity ? p*p : p*p*(3f-2f*p);
            for (int i = 0; i < tiles.Count; i++)
            {
                var tile = tiles[i];
                if (tile != null)
                    ((RectTransform)tile.transform).anchoredPosition =
                        Vector2.LerpUnclamped(origins[i], BoardPosition(tile.x,tile.y), eased);
            }
        }
    }

    private int[,] ReadColors()
    {
        var colors = new int[columns,rows];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
                colors[x,y] = grid[x,y] == null ? -1 : grid[x,y].colorID;
        return colors;
    }

    private static HashSet<Vector2Int> ReadMatches(int[,] colors)
    {
        var matches = new HashSet<Vector2Int>();
        int w = colors.GetLength(0), h = colors.GetLength(1);
        for (int y=0;y<h;y++)
        for(int x=0;x<w;)
        {
            int end=x+1, c=colors[x,y];
            while(end<w && colors[end,y]==c) end++;
            if(c>=0 && end-x>=3) for(int i=x;i<end;i++) matches.Add(new Vector2Int(i,y));
            x=end;
        }
        for (int x=0;x<w;x++)
        for(int y=0;y<h;)
        {
            int end=y+1, c=colors[x,y];
            while(end<h && colors[x,end]==c) end++;
            if(c>=0 && end-y>=3) for(int i=y;i<end;i++) matches.Add(new Vector2Int(x,i));
            y=end;
        }
        return matches;
    }

    private static bool FindSwap(int[,] colors,bool best,out Vector2Int from,out Vector2Int to)
    {
        from=to=default;
        int score=0;
        int w=colors.GetLength(0), h=colors.GetLength(1);
        for(int y=0;y<h-1;y++)
        for(int x=0;x<w;x++)
        {
            int a=colors[x,y], b=colors[x,y+1];
            if(a==b || a<0 || b<0) continue;
            colors[x,y]=b;colors[x,y+1]=a;
            var matches=ReadMatches(colors);
            colors[x,y]=a;colors[x,y+1]=b;
            var first=new Vector2Int(x,y);
            var second=new Vector2Int(x,y+1);
            if(matches.Count<=score || (!matches.Contains(first) && !matches.Contains(second))) continue;
            from=first;to=second;score=matches.Count;
            if(!best)return true;
        }
        return score>0;
    }

    public override void AutoSolveChunk()
    {
        if (!CanAcceptInput() || resolving || grid == null) return;
        if (FindSwap(ReadColors(), true, out var a, out var b))
            TrySwap(grid[a.x,a.y],grid[b.x,b.y]);
    }

    private void PlayMatchBurst(RectTransform cell)
    {
        if (matchBurstFrames == null || matchBurstFrames.Length == 0) return;
        var effect = new GameObject("GemMatchBurst", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)effect.transform;
        rect.SetParent(cell.parent, false);
        rect.anchorMin = cell.anchorMin;
        rect.anchorMax = cell.anchorMax;
        rect.anchoredPosition = cell.anchoredPosition;
        rect.sizeDelta = cell.sizeDelta * 1.45f;
        var image = effect.GetComponent<Image>();
        image.raycastTarget = false;
        image.preserveAspect = true;
        var animator = effect.AddComponent<UISpriteSheetAnimator>();
        animator.PlaySet(matchBurstFrames, 32f, false, () => { if (effect != null) Destroy(effect); });
        Destroy(effect, .65f);
    }

    private static int BasePoints(int count) => count switch
    {
        3 => 20,
        4 => 38,
        5 => 62,
        6 => 90,
        _ => 90 + (count-6)*15
    };

    private void UpdateUI()
    {
        if (comboText != null) comboText.text = $"CHAIN {currentCombo}";
        if (multiplierText != null) multiplierText.text = $"x{currentMultiplier:F1}";
        if (scoreText != null) scoreText.text = $"{totalScore} / {roundGoal}";
        if (comboTimerSlider != null) comboTimerSlider.SetValueWithoutNotify(comboTimer / streakWindow);
    }

    public override void ScramblePuzzle()
    {
        CancelTurn();
        SetMoveNotice("Board shuffled.",1.2f);
        PopulateGrid();
        if (howTo != null) howTo.text = "SWIPE UP OR DOWN TO LINE UP 3+";
    }
}