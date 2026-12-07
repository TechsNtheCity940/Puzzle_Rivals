using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

public class GridShiftPuzzle : BasePuzzle
{
    [Header("Grid Shift")]
    public int gridSize = 4;
    public GameObject tilePrefab;
    public RectTransform gridContainer;
    public RectTransform targetGridContainer; // Optional: shows the target state
    public float tileSpacing = 110f;
    public float targetScale = 0.5f;

    [Header("Art")]
    public Sprite[] tileFrames; 
    public Sprite[] moveAnimation;
    public Sprite emptyTileSprite;

    private GridTile[,] _grid;
    private int[,] _board; 
    private Vector2Int _emptyPos;
    private readonly List<Vector2Int> undoMoves = new();
    private float canSlideAt;
    public int OpeningDisplacement { get; private set; }

    protected override void BuildBoard()
    {
        int n = Mathf.Clamp(gridSize, 3, 4);
        float previewScale=ArrangeBoards(n);
        undoMoves.Clear();
        canSlideAt = 0f;
        _grid = new GridTile[n, n];
        _board = new int[n, n];

        ClearContainer(gridContainer);
        ClearContainer(targetGridContainer);

        // Initialize solved state
        List<int> tiles = new List<int>();
        for (int i = 0; i < n * n - 1; i++) tiles.Add(i);
        tiles.Add(-1); // Empty slot

        // Shuffle
        Shuffle(tiles, n);

        float center = (n - 1) * tileSpacing * 0.5f;

        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int val = tiles[x + y * n];
                _board[x, y] = val;

                GameObject go = Instantiate(tilePrefab, gridContainer);
                RectTransform rt = (RectTransform)go.transform;
                rt.anchoredPosition = new Vector2(x * tileSpacing - center, -(y * tileSpacing) + center);
                // Tiles must fill their cell; without this they render at the
                // GridTile prefab's default size and the picture won't line up.
                rt.sizeDelta = new Vector2(tileSpacing, tileSpacing);

                GridTile gt = go.GetComponent<GridTile>();
                gt.Init(x, y, val);
                _grid[x, y] = gt;

                if (val == -1)
                {
                    _emptyPos = new Vector2Int(x, y);
                    if (emptyTileSprite != null) gt.SetSprite(emptyTileSprite);
                    else gt.SetColor(new Color(0, 0, 0, 0));
                }
                else
                {
                    if (tileFrames != null && val < tileFrames.Length)
                        gt.SetSprite(tileFrames[val]);
                    gt.OnClicked += (UITile t) => OnTileClicked((GridTile)t);
                }
            }
        }

        // Build target display if container exists
        if (targetGridContainer != null)
        {
            float tSpacing = tileSpacing * previewScale;
            float tCenter = (n - 1) * tSpacing * 0.5f;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int val = (x + y * n == n * n - 1) ? -1 : (x + y * n);
                    GameObject go = Instantiate(tilePrefab, targetGridContainer);
                    RectTransform rt = (RectTransform)go.transform;
                    rt.sizeDelta = new Vector2(tileSpacing, tileSpacing);
                    rt.localScale = Vector3.one * previewScale;
                    rt.anchoredPosition = new Vector2(x * tSpacing - tCenter, -(y * tSpacing) + tCenter);

                    GridTile gt = go.GetComponent<GridTile>();
                    gt.Init(x, y, val);
                    gt.Image.raycastTarget=false; // reference image is not the board
                    
                    if (val == -1)
                    {
                        if (emptyTileSprite != null) gt.SetSprite(emptyTileSprite);
                        else gt.SetColor(new Color(0, 0, 0, 0));
                    }
                    else
                    {
                        if (tileFrames != null && val < tileFrames.Length)
                            gt.SetSprite(tileFrames[val]);
                    }
                }
            }
        }
    }

    private float ArrangeBoards(int n)
    {
        if(gridContainer==null || targetGridContainer==null ||
            gridContainer.parent!=targetGridContainer.parent)return targetScale;

        // Place the enlarged reference alongside the live mosaic. Stacking a
        // tiny reference under the mosaic wasted the arena's horizontal room.
        float main=n*tileSpacing;
        float ratio=Mathf.Clamp(targetScale,.52f,.68f);
        float preview=main*ratio;
        float gap=tileSpacing*.26f;
        gridContainer.anchoredPosition=new Vector2(-(preview+gap)*.5f,0f);
        targetGridContainer.anchoredPosition=new Vector2((main+gap)*.5f,0f);
        if(gridContainer.parent.Find("GoalLabel") is RectTransform goal)
        {
            goal.anchoredPosition=new Vector2(targetGridContainer.anchoredPosition.x,preview*.5f+30f);
            goal.sizeDelta=new Vector2(preview,48f);
            if(goal.TryGetComponent<TMPro.TMP_Text>(out var text))
            {
                text.text="GOAL";
                text.fontSize=Mathf.Max(38f,text.fontSize);
                text.raycastTarget=false;
            }
        }
        return ratio;
    }

    private void ClearContainer(RectTransform container)
    {
        if (container == null) return;
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            var old=container.GetChild(i).gameObject;
            old.SetActive(false);
            Destroy(old);
        }
    }

    private void Shuffle(List<int> tiles, int n)
    {
        // Shuffle by walking from the legal goal. Prefer a higher Manhattan
        // lower bound on repeat cycles rather than merely taking more random
        // steps (which could cancel out and make the board easier).
        int tier=Mathf.Clamp(difficulty-1,0,3);
        int moves=14+tier*4;
        int minDisplacement=8+tier*4;
        var bestBoard=new int[n*n];
        int bestDisplacement=-1;
        var bestHistory=new List<Vector2Int>(moves);
        var board=new int[n*n];
        var history=new List<Vector2Int>(moves);
        var candidates=new List<Vector2Int>(4);
        var visited=new HashSet<ulong>();
        for(int trial=0;trial<48;trial++){
            for(int i=0;i<board.Length-1;i++)board[i]=i;
            board[board.Length-1]=-1;
            int ex=n-1,ey=n-1;
            history.Clear();visited.Clear();visited.Add(StateKey(board));
            for(int move=0;move<moves;move++){
                var empty=new Vector2Int(ex,ey);
                candidates.Clear();
                AddUnvisited(1,0);AddUnvisited(-1,0);AddUnvisited(0,1);AddUnvisited(0,-1);
                if(candidates.Count==0)break;
                var next=candidates[rng.Next(candidates.Count)];
                history.Add(empty);
                board[ex+ey*n]=board[next.x+next.y*n];
                board[next.x+next.y*n]=-1;
                visited.Add(StateKey(board));
                ex=next.x;ey=next.y;

                void AddUnvisited(int dx,int dy)
                {
                    int x=ex+dx,y=ey+dy;
                    if(x<0||x>=n||y<0||y>=n)return;
                    int a=ex+ey*n,b=x+y*n;
                    board[a]=board[b];board[b]=-1;
                    bool unseen=!visited.Contains(StateKey(board));
                    board[b]=board[a];board[a]=-1;
                    if(unseen)candidates.Add(new Vector2Int(x,y));
                }
            }
            int distance=0;
            for(int i=0;i<board.Length;i++){
                int value=board[i];
                if(value>=0)distance+=Mathf.Abs(i%n-value%n)+Mathf.Abs(i/n-value/n);
            }
            if(distance>bestDisplacement){
                bestDisplacement=distance;
                System.Array.Copy(board,bestBoard,board.Length);
                bestHistory.Clear();bestHistory.AddRange(history);
            }
            if(history.Count==moves && distance>=minDisplacement){
                bestDisplacement=distance;
                System.Array.Copy(board,bestBoard,board.Length);
                bestHistory.Clear();bestHistory.AddRange(history);
                break;
            }
        }
        OpeningDisplacement=bestDisplacement;
        undoMoves.AddRange(bestHistory);
        for(int i=0;i<bestBoard.Length;i++)tiles[i]=bestBoard[i];
    }

    private static ulong StateKey(int[] board)
    {
        ulong key=0;
        for(int i=0;i<board.Length;i++)key|=(ulong)(board[i]+1)<<(i*4);
        return key;
    }
    public bool CanWinFromOpeningInOneTurn()
    {
        if(_board==null)return false;
        int n=_board.GetLength(0), wrong=0;
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            int i=x+y*n;
            if(_board[x,y]!=(i==n*n-1?-1:i))wrong++;
        }
        if(wrong==0)return true;
        var goal=new Vector2Int(n-1,n-1);
        return wrong==2&&IsAdjacent(_emptyPos,goal)&&
            _board[n-1,n-1]==_emptyPos.x+_emptyPos.y*n;
    }

    private void OnTileClicked(GridTile tile)
    {
        if (tile==null || !CanAcceptInput() || Time.time < canSlideAt || _grid[tile.x,tile.y]!=tile) return;

        Vector2Int pos = new Vector2Int(tile.x, tile.y);
        if (IsAdjacent(pos, _emptyPos))
        {
            int last=undoMoves.Count-1;
            if(last>=0 && undoMoves[last]==pos)undoMoves.RemoveAt(last);
            else undoMoves.Add(_emptyPos);
            Swap(pos, _emptyPos);
            CheckSolved();
        }
    }

    private void Swap(Vector2Int p1, Vector2Int p2)
    {
        int v1 = _board[p1.x, p1.y];
        int v2 = _board[p2.x, p2.y];

        _board[p1.x, p1.y] = v2;
        _board[p2.x, p2.y] = v1;

        GridTile t1 = _grid[p1.x, p1.y];
        GridTile t2 = _grid[p2.x, p2.y];

        // Animate t1 (the clicked tile) sliding to the empty spot t2
        canSlideAt=Time.time+.15f;
        StartCoroutine(SlideTile(t1, p2));
        int n=_grid.GetLength(0);
        float center=(n-1)*tileSpacing*.5f;
        ((RectTransform)t2.transform).anchoredPosition=
            new Vector2(p1.x*tileSpacing-center,-p1.y*tileSpacing+center);
        
        // Logic swap
        _grid[p1.x, p1.y] = t2;
        _grid[p2.x, p2.y] = t1;
        
        t1.x = p2.x; t1.y = p2.y;
        t2.x = p1.x; t2.y = p1.y;

        if (v1 == -1) _emptyPos = p2;
        else if (v2 == -1) _emptyPos = p1;
    }

    private IEnumerator SlideTile(GridTile tile, Vector2Int targetCoord)
    {
        RectTransform rt = (RectTransform)tile.transform;
        Vector2 start = rt.anchoredPosition;
        int n = _grid.GetLength(0);
        float center = (n - 1) * tileSpacing * 0.5f;
        Vector2 target = new Vector2(targetCoord.x * tileSpacing - center, -(targetCoord.y * tileSpacing) + center);
        
        float duration = 0.15f;
        float elapsed = 0;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            rt.anchoredPosition = Vector2.Lerp(start, target, elapsed / duration);
            yield return null;
        }
        rt.anchoredPosition = target;
    }

    private void CheckSolved()
    {
        int n = _grid.GetLength(0);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int expected = (x + y * n == n * n - 1) ? -1 : (x + y * n);
                if (_board[x, y] != expected) return;
            }
        }
        Solve();
    }

    private bool IsAdjacent(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) == 1;
    }

    public override void AutoSolveChunk()
    {
        if(!CanAcceptInput() || undoMoves.Count==0)return;
        var next=undoMoves[undoMoves.Count-1];
        OnTileClicked(_grid[next.x,next.y]);
    }
}
