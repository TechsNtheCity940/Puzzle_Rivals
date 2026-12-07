using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Binary burst puzzle: players toggle nodes (powers of two) to match a target sum.
/// Refactored to use BinarySolver for core logic.
/// </summary>
public class BinaryBurstPuzzle : BasePuzzle
{
    [Header("Assets")]
    public Sprite nodeOffSprite;
    public Sprite nodeOnSprite;
    public Sprite[] nodeSolveFrames;
    public GameObject nodePrefab;

    [Header("UI")]
    public TMP_Text targetText;
    public TMP_Text currentText;
    public RectTransform nodeContainer;

    private List<BinaryNode> _nodes = new List<BinaryNode>();
    private BinarySolver _solver;
    private int _nodeCount = 6;
    public int TargetValue { get; private set; }
    public int StartingValue { get; private set; }
    public int CurrentValue => _solver?.CurrentSum() ?? StartingValue;

    protected override void BuildBoard()
    {
        _nodeCount = Mathf.Clamp(5 + difficulty, 6, 8);
        int[] shuffled = new int[_nodeCount];
        for(int i=0;i<_nodeCount;i++)shuffled[i]=1<<i;
        for(int i=_nodeCount-1;i>0;i--){
            int j=rng.Next(i+1);
            (shuffled[i],shuffled[j])=(shuffled[j],shuffled[i]);
        }
        // Disjoint extra lights and missing lights force both subtraction and
        // addition. Each power of two is unique; no alternate one-tap sum exists.
        int offCount=difficulty>=3?2:1;
        int onCount= difficulty<=2 ? Mathf.Clamp(difficulty+1,2,3) : Mathf.Clamp(difficulty,3,5);
        StartingValue=TargetValue=0;
        for(int i=0;i<offCount;i++)StartingValue|=shuffled[i];
        for(int i=offCount;i<offCount+onCount;i++)TargetValue|=shuffled[i];
        for(int i=offCount+onCount;i<_nodeCount;i++)
            if(rng.Next(2)==0){StartingValue|=shuffled[i];TargetValue|=shuffled[i];}

        // UI
        if (targetText != null) targetText.text = "TARGET: " + TargetValue;

        // Clear existing nodes
        ClearContainer();
        _nodes.Clear();

        // Create nodes for each power of two up to _nodeCount
        for (int i = 0; i < _nodeCount; i++)
        {
            int val = (int)Mathf.Pow(2, i);
            GameObject go = Instantiate(nodePrefab, nodeContainer);
            BinaryNode node = go.GetComponent<BinaryNode>();
            node.Init(val, nodeOffSprite, nodeOnSprite, canToggle: CanAcceptInput);
            node.SetVisual((StartingValue&val)!=0,nodeOffSprite,nodeOnSprite);
            node.OnToggled += HandleNodeToggled;
            _nodes.Add(node);
        }

        // Initialize the solver before reading its current sum.
        _solver = new BinarySolver(_nodes, TargetValue);
        UpdateCurrentText();
    }

    private void ClearContainer()
    {
        foreach (Transform child in nodeContainer)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private void HandleNodeToggled(BinaryNode node)
    {
        if (!CanAcceptInput()) return;
        // No need to manually track currentValue; solver knows the state.
        PlayRotateSound();
        UpdateCurrentText();
        CheckWin();
    }

    private void UpdateCurrentText()
    {
        if (currentText != null && _solver != null)
            currentText.text = "SUM: " + _solver.CurrentSum();
    }

    private void CheckWin()
    {
        if (_solver == null || !_solver.IsSolved || !CanAcceptInput()) return;
        // Commit on the exact sum. The arena owns the post-solve presentation,
        // so neither an extra click nor the clock can change the result.
        if (nodeSolveFrames != null && nodeSolveFrames.Length > 0)
        {
            foreach (var node in _nodes)
            {
                if (!node.IsOn) continue;
                var anim = node.GetComponent<UISpriteSheetAnimator>();
                if (anim == null) anim = node.gameObject.AddComponent<UISpriteSheetAnimator>();
                anim.playOnEnable = false;
                anim.PlaySet(nodeSolveFrames,12f,false);
            }
        }
        Solve();
    }
    public override void AutoSolveChunk()
    {
        if (_solver == null || !CanAcceptInput()) return;
        _solver.GetNextNodeToToggle()?.Toggle();
    }
}