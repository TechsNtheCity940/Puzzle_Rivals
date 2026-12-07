using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using TMPro;

public class RuleBreakerPuzzle : BasePuzzle
{
    public int columns = 6;
    public int rows = 6;
    public GameObject tilePrefab;
    public Transform gridContainer;
    public float tileSpacing = 75f;

    [Header("UI")]
    public TextMeshProUGUI ruleDescriptionText;
    public TextMeshProUGUI ruleTimerText;
    public TextMeshProUGUI scoreText;

    [Header("Assets")]
    public Sprite[] shapeSprites;
    public Sprite[] confirmFrames;
    public Color[] tileColors = { Color.red, Color.blue, Color.green, Color.yellow, Color.cyan };

    private RuleBreakerTile[,] grid;
    private List<RuleBreakerTile> selectedTiles = new List<RuleBreakerTile>();
    
    private enum RuleType { ColorMatch, SumMatch, ShapeMatch, Symmetry }
    private RuleType currentRule;
    private int ruleParameter; // Target sum, required count, etc.
    private float ruleChangeTimer;
    private float ruleChangeInterval = 20f;
    
    private const int PointsPerSet=50;
    private int currentScore;
    private int winScore=250;
    public int Score => currentScore;
    public int GoalScore => winScore;
    public int CompletedSets => currentScore/PointsPerSet;
    public int RequiredSets => winScore/PointsPerSet;

    public override void InitializePuzzle()
    {
        puzzleName = "Rule Breaker";
        currentScore=0;
        winScore=ScoreGoalCurve.Rule(difficulty);
        GenerateGrid();
        SwitchRule();
        UpdateUI();
    }

    public override void ScramblePuzzle()
    {
        // Reshuffle the current grid without deleting score already earned.
        GenerateGrid();
        SwitchRule(forceDifferent:true);
        UpdateUI();
    }

    private void GenerateGrid()
    {
        foreach(Transform child in gridContainer)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        grid = new RuleBreakerTile[columns, rows];

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                CreateTile(x, y);
            }
        }
    }

    private Vector2 BoardPosition(int x, int y) => new Vector2((x - (columns - 1) * 0.5f) * tileSpacing, (y - (rows - 1) * 0.5f) * tileSpacing);

    private void CreateTile(int x, int y)
    {
        GameObject go = Instantiate(tilePrefab, gridContainer);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchoredPosition = BoardPosition(x, y);

        RuleBreakerTile tile = go.GetComponent<RuleBreakerTile>();
        int num = rng.Next(1, 10);
        
        int colorCount = (PuzzleAssetLibrary.Instance != null && PuzzleAssetLibrary.Instance.ruleColors != null && PuzzleAssetLibrary.Instance.ruleColors.Length > 0) 
            ? PuzzleAssetLibrary.Instance.ruleColors.Length : tileColors.Length;
        int colorIdx = rng.Next(0, colorCount);
        Color color = (PuzzleAssetLibrary.Instance != null && PuzzleAssetLibrary.Instance.ruleColors != null && PuzzleAssetLibrary.Instance.ruleColors.Length > colorIdx)
            ? PuzzleAssetLibrary.Instance.ruleColors[colorIdx] : tileColors[colorIdx];

        Sprite[] availableShapes = shapeSprites != null && shapeSprites.Length > 0
            ? shapeSprites : PuzzleAssetLibrary.Instance?.ruleShapes;
        int shapeCount = availableShapes != null ? availableShapes.Length : 0;
        int shapeIdx = rng.Next(0, shapeCount);
        Sprite shape = shapeCount > 0 ? availableShapes[shapeIdx] : null;

        tile.Setup(x, y, this, num, colorIdx, shapeIdx, color, shape);
        grid[x, y] = tile;
        
        Button btn = go.GetComponent<Button>();
        if(btn!=null)
        {
            // The canonical prefab already wires this callback. Adding it
            // again selected and immediately deselected the same tile.
            var click=btn.onClick;
            for(int i=0;i<click.GetPersistentEventCount();i++)
                if(click.GetPersistentTarget(i)==tile &&
                   click.GetPersistentMethodName(i)==nameof(RuleBreakerTile.OnClick) &&
                   click.GetPersistentListenerState(i)!=UnityEngine.Events.UnityEventCallState.Off)
                    return;
            click.AddListener(tile.OnClick);
        }
    }

    protected override void Update()
    {
        base.Update();
        if (!isRunning || isSolved || isTimedOut || freezeTimer > 0f) return;

        ruleChangeTimer -= Time.deltaTime;
        if (ruleTimerText != null) ruleTimerText.text = $"Rule Change: {Mathf.CeilToInt(ruleChangeTimer)}s";

        if (ruleChangeTimer <= 0) SwitchRule(true);
    }

    private void SwitchRule(bool forceDifferent = false)
    {
        int next=forceDifferent?rng.Next(0,3):rng.Next(0,4);
        if(forceDifferent && next>=(int)currentRule)next++;
        currentRule=(RuleType)next;
        ruleChangeTimer = ruleChangeInterval;
        if(ruleTimerText!=null)ruleTimerText.text = $"Rule Change: {Mathf.CeilToInt(ruleChangeTimer)}s";
        selectedTiles.Clear();
        // Deselect all
        foreach (var tile in grid) if (tile != null) tile.SetSelected(false);

        ruleParameter = currentRule switch {
            RuleType.ColorMatch => rng.Next(3, 6), RuleType.SumMatch => rng.Next(8, 20),
            RuleType.ShapeMatch => rng.Next(3,5), _ => rng.Next(0, 2)
        };
        EnsureFeasibleRule();
    }

    private void EnsureFeasibleRule()
    {
        if (ChooseLegalSet() == null)
        {
            if(currentRule==RuleType.ColorMatch || currentRule==RuleType.ShapeMatch)
            {
                var max = grid.Cast<RuleBreakerTile>().Where(t=>t!=null)
                    .GroupBy(t=>currentRule==RuleType.ColorMatch?t.colorID:t.shapeID)
                    .Select(g=>g.Count()).DefaultIfEmpty(0).Max();
                ruleParameter=Mathf.Min(ruleParameter,max);
            }
            if(currentRule==RuleType.SumMatch)
            {
                var pair=grid.Cast<RuleBreakerTile>().Where(t=>t!=null).Take(2).ToArray();
                if(pair.Length==2)ruleParameter=pair[0].number+pair[1].number;
            }
        }
        if (ruleDescriptionText != null)
            ruleDescriptionText.text = currentRule switch {
                RuleType.ColorMatch => $"Pick {ruleParameter} of the same COLOR",
                RuleType.SumMatch => $"Pick tiles totaling exactly {ruleParameter}",
                RuleType.ShapeMatch => $"Pick {ruleParameter} of the same SHAPE",
                _ => ruleParameter == 0 ? "Pick 2 mirrored across the horizontal center" :
                    "Pick 2 mirrored across the vertical center"
            };
    }

    private List<RuleBreakerTile> ChooseLegalSet()
    {
        var tiles = grid.Cast<RuleBreakerTile>().Where(t=>t!=null).ToArray();
        if (currentRule == RuleType.ColorMatch || currentRule == RuleType.ShapeMatch)
            return tiles.GroupBy(t=>currentRule==RuleType.ColorMatch?t.colorID:t.shapeID)
                .Where(g=>ruleParameter>0 && g.Count()>=ruleParameter).Select(g=>g.Take(ruleParameter).ToList()).FirstOrDefault();
        if (currentRule == RuleType.Symmetry)
        {
            foreach (var t in tiles)
            {
                var other=ruleParameter==0 ? grid[t.x,rows-1-t.y] : grid[columns-1-t.x,t.y];
                if(other!=null && other!=t)return new List<RuleBreakerTile>{t,other};
            }
            return null;
        }
        var sums = new List<RuleBreakerTile>[ruleParameter+1];
        sums[0] = new List<RuleBreakerTile>();
        foreach(var tile in tiles)
            for(int total=ruleParameter;total>=tile.number;total--)
                if(sums[total]==null && sums[total-tile.number]!=null)
                    sums[total]=new List<RuleBreakerTile>(sums[total-tile.number]){tile};
        return sums[ruleParameter];
    }

    public override void AutoSolveChunk()
    {
        if(!CanAcceptInput())return;
        var move=ChooseLegalSet();
        if(move==null)return;
        if(selectedTiles.Any(tile=>!move.Contains(tile)))ClearSelection();
        foreach(var tile in move)
            if(!selectedTiles.Contains(tile))OnTileClicked(tile);
    }

    public void OnTileClicked(RuleBreakerTile tile)
    {
        if (!CanAcceptInput() || tile == null || grid[tile.x,tile.y] != tile) return;
        if (selectedTiles.Contains(tile))
        {
            selectedTiles.Remove(tile);
            tile.SetSelected(false);
        }
        else
        {
            selectedTiles.Add(tile);
            tile.SetSelected(true);
            CheckRule();
        }
    }

    private void CheckRule()
    {
        bool success = false;
        switch (currentRule)
        {
            case RuleType.ColorMatch:
                if (selectedTiles.Count == ruleParameter)
                {
                    int firstColor = selectedTiles[0].colorID;
                    success = selectedTiles.TrueForAll(t => t.colorID == firstColor);
                }
                break;
            case RuleType.SumMatch:
                int sum = 0;
                foreach (var t in selectedTiles) sum += t.number;
                if (sum == ruleParameter) success = true;
                else if (sum > ruleParameter)
                {
                    RejectSelection();
                }
                break;
case RuleType.ShapeMatch:
                if (selectedTiles.Count == ruleParameter)
                {
                    int firstShape = selectedTiles[0].shapeID;
                    success = selectedTiles.TrueForAll(t => t.shapeID == firstShape);
                }
                break;
            case RuleType.Symmetry:
                if (selectedTiles.Count == 2)
                {
                    RuleBreakerTile t1 = selectedTiles[0];
                    RuleBreakerTile t2 = selectedTiles[1];
                    if (ruleParameter == 0) // Horizontal mirror
                        success = (t1.x == t2.x && t1.y == (rows - 1 - t2.y));
                    else // Vertical mirror
                        success = (t1.y == t2.y && t1.x == (columns - 1 - t2.x));
                    
                    if (!success) RejectSelection();
                }
                break;
        }

        if (success) ProcessSolve();
        else if ((currentRule == RuleType.ColorMatch || currentRule == RuleType.ShapeMatch) && selectedTiles.Count >= ruleParameter) RejectSelection();
    }

    private void RejectSelection()
    {
        PlayErrorSound();
        if(selectedTiles.Count>0 && VFXManager.Instance!=null)
            VFXManager.Instance.PlayWrongEffect(selectedTiles[selectedTiles.Count-1].transform.position);
        ClearSelection();
    }

    private void ClearSelection()
    {
        foreach (var t in selectedTiles) t.SetSelected(false);
        selectedTiles.Clear();
    }

    private void ProcessSolve()
    {
        currentScore += PointsPerSet;
        UpdateUI();

        if (VFXManager.Instance != null)
        {
            // Play effect at the first selected tile position
            VFXManager.Instance.PlaySolveEffect(selectedTiles[0].transform.position);
        }

        // Remove and Respawn
foreach (var t in selectedTiles)
        {
            int x = t.x;
            int y = t.y;
            PuzzleBoardArtBurst.Play((RectTransform)t.transform, confirmFrames, new Color(.9f,1f,.85f), .94f);
            t.gameObject.SetActive(false);
            Destroy(t.gameObject);
            CreateTile(x, y);
        }
        selectedTiles.Clear();

        if (currentScore >= winScore) SolvePuzzle();
        else if(CompletedSets%2==0)SwitchRule(true);
        else EnsureFeasibleRule();
    }

    private void UpdateUI()
    {
        if (scoreText != null) scoreText.text = $"SCORE {currentScore}/{winScore} | +{PointsPerSet} PER SET";
    }

    public override void HandlePlayerInput(Vector2 input) { }
}
