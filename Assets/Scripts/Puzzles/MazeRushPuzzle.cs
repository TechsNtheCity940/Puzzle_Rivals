using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Maze Rush (UI overlay). A fresh perfect maze is generated every load via a
// recursive-backtracker, giving a different layout each time. Navigate from the
// Start to the Exit by clicking orthogonally-adjacent floor tiles. The route to
// the Exit is sealed by a locked GATE; reaching the CHECKPOINT (key) opens the
// gate, clearing the way to the Exit.
public class MazeRushPuzzle : BasePuzzle
{
    [Header("Maze Rush")]
    public int gridSize = 9;
    public GameObject tilePrefab;
    public RectTransform gridContainer;
    public float tileSpacing = 60f;
    public RectTransform beaconArrow;
    public TMPro.TMP_Text checkpointText;

    [Header("Art (optional, null = flat colour)")]
    public Sprite[] wallFrames;
    public Sprite[] floorFrames;
    public Sprite[] startFrames;
    public Sprite[] exitFrames;
    public Sprite[] portalFrames;
    public Sprite[] checkpointFrames;
    public Sprite[] playerFrames;

    private const int WALL = 1;
    private const int FLOOR = 0;

    private static readonly Vector2Int[] Dirs =
    {
        new Vector2Int(1, 0), new Vector2Int(-1, 0),
        new Vector2Int(0, 1), new Vector2Int(0, -1)
    };

    private int boardSize;
    private float spacing;
    private int[,] maze;            // [y, x]
    private MazeRushTile[,] tiles;  // [y, x]
    private Vector2Int playerPos;
    private Vector2Int startPos;
    private Vector2Int exitPos;
    private Vector2Int checkpointPos;  // the key
    private Vector2Int gatePos;        // locked door sealing the exit route
    private Vector2Int portalAPos = new Vector2Int(-1, -1);
    private Vector2Int portalBPos = new Vector2Int(-1, -1);
    private bool justTeleported = false;
    private bool checkpointCollected;
    private bool gateOpen;
    private RectTransform playerIcon;
    private Coroutine moveRoutine;
    private string previousWallLayout;
    private readonly List<MazeRushTile> moveHints=new(4);

    // ----------------------------------------------------------------- build
    protected override void BuildBoard()
    {
        if (moveRoutine != null) StopCoroutine(moveRoutine);
        moveRoutine = null;
        if (gridContainer != null)
        {
            for (int i = gridContainer.childCount - 1; i >= 0; i--)
            {
                var child = gridContainer.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
        playerIcon = null;
        moveHints.Clear();

        // Odd board size so cells (odd indices) are separated by wall columns.
        int cells = difficulty >= 2 ? 5 : 4; // Ignore the legacy prefab gridSize override for this profile.
        boardSize = cells * 2 + 1;
        
        float containerSize = 1000f;
        if (gridContainer != null)
        {
            float authoredExtent = Mathf.Min(gridContainer.rect.width, gridContainer.rect.height);
            if (authoredExtent > 100f) containerSize = authoredExtent * .96f;
        }
        spacing = containerSize / boardSize;

        maze = new int[boardSize, boardSize];
        tiles = new MazeRushTile[boardSize, boardSize];
        checkpointCollected = false;
        gateOpen = false;

        justTeleported = false;
        GenerateLayout();
        previousWallLayout = WallLayoutKey(maze);
        float center = (boardSize - 1) * spacing / 2f;
        for (int y = 0; y < boardSize; y++)
        {
            for (int x = 0; x < boardSize; x++)
            {
                GameObject go = Instantiate(tilePrefab, gridContainer);
                RectTransform rt = (RectTransform)go.transform;
                rt.anchoredPosition = new Vector2(x * spacing - center, -(y * spacing) + center);
                rt.sizeDelta = new Vector2(spacing, spacing);

                MazeRushTile tile = go.GetComponent<MazeRushTile>();
                Vector2Int gp = new Vector2Int(x, y);
                tile.SetFrames(wallFrames, floorFrames, startFrames, exitFrames, checkpointFrames, playerFrames, portalFrames);
                tile.Init(x, y);
                tile.SetWall(maze[y, x] == WALL);
                tile.SetStart(gp == startPos);
                tile.SetExit(gp == exitPos);
                tile.SetCheckpoint(gp == checkpointPos);
                if (gp == gatePos) tile.SetGate(true, true);
                if (gp == portalAPos) tile.SetPortal(true, 0);
                else if (gp == portalBPos) tile.SetPortal(true, 1);
                tile.OnClicked += HandleTileClicked;
                tiles[y, x] = tile;
            }
        }

        playerPos = startPos;
        CreatePlayerIcon();
        RefreshMoveHints();
        UpdateBeacon();
        UpdateCheckpointText();
    }

    private void GenerateLayout()
    {
        var absent = new Vector2Int(-1, -1);
        int[,] bestMaze = null;
        Vector2Int bestStart = absent, bestExit = absent, bestGate = absent, bestKey = absent, bestA = absent, bestB = absent;
        int bestPenalty = int.MaxValue;
        int minRoute = boardSize == 9 ? 18 : difficulty == 2 ? 24 : difficulty == 3 ? 26 : 28;
        int maxRoute = boardSize == 9 ? 28 : difficulty == 2 ? 33 : difficulty == 3 ? 35 : 37;
        int target = (minRoute + maxRoute) / 2;

        // Retain the closest valid maze if the preferred length isn't sampled.
        for (int attempt = 0; attempt < 24; attempt++)
        {
            maze = new int[boardSize, boardSize];
            for (int y = 0; y < boardSize; y++)
                for (int x = 0; x < boardSize; x++)
                    maze[y, x] = WALL;

            int opposite = boardSize - 2;
            startPos = new Vector2Int(rng.Next(2) == 0 ? 1 : opposite, rng.Next(2) == 0 ? 1 : opposite);
            exitPos = new Vector2Int(opposite + 1 - startPos.x, opposite + 1 - startPos.y);
            CarveMaze(startPos);
            if (WallLayoutKey(maze) == previousWallLayout && attempt < 23) continue;
            List<Vector2Int> exitRoute = SolvePath(startPos, exitPos);
            gatePos = exitRoute[exitRoute.Count - 2];

            var route = new HashSet<Vector2Int>(exitRoute);
            var branchKeys = new List<Vector2Int>();
            for (int y = 1; y < boardSize - 1; y += 2)
                for (int x = 1; x < boardSize - 1; x += 2)
                {
                    var p = new Vector2Int(x, y);
                    if (route.Contains(p)) continue;
                    int passages = 0;
                    foreach (var d in Dirs)
                        if (maze[y + d.y, x + d.x] == FLOOR) passages++;
                    if (passages == 1) branchKeys.Add(p);
                }
            if (branchKeys.Count == 0) continue;
            checkpointPos = branchKeys[rng.Next(branchKeys.Count)];

            var leftFloors = new List<Vector2Int>();
            var rightFloors = new List<Vector2Int>();
            var eligible = new List<Vector2Int>();
            for (int y = 1; y < boardSize - 1; y++)
                for (int x = 1; x < boardSize - 1; x++)
                {
                    var p = new Vector2Int(x, y);
                    if (maze[y, x] != FLOOR || p == startPos || p == exitPos || p == gatePos || p == checkpointPos) continue;
                    eligible.Add(p);
                    if (x < boardSize / 2) leftFloors.Add(p);
                    if (x > boardSize / 2) rightFloors.Add(p);
                }

            for (int pick = 0; pick < 20; pick++)
            {
                if (pick == 19 || eligible.Count < 2) portalAPos = portalBPos = absent;
                else
                {
                    bool cross = pick < 14 && leftFloors.Count > 0 && rightFloors.Count > 0;
                    var aPool = cross ? leftFloors : eligible;
                    var bPool = cross ? rightFloors : eligible;
                    portalAPos = aPool[rng.Next(aPool.Count)];
                    portalBPos = bPool[rng.Next(bPool.Count)];
                    if (portalAPos == portalBPos ||
                        Mathf.Abs(portalAPos.x - portalBPos.x) + Mathf.Abs(portalAPos.y - portalBPos.y) < 4)
                        continue;
                }
                int moves = ShortestKeyRoute();
                if (moves < 0) continue;
                if (moves >= minRoute && moves <= maxRoute && portalAPos != absent) return;
                int penalty = Mathf.Abs(moves - target) + (portalAPos == absent ? 5 : 0);
                if (penalty >= bestPenalty) continue;
                bestPenalty = penalty;
                bestMaze = maze;
                bestStart = startPos; bestExit = exitPos; bestGate = gatePos; bestKey = checkpointPos;
                bestA = portalAPos; bestB = portalBPos;
            }
        }
        if (bestMaze != null)
        {
            maze = bestMaze;
            startPos = bestStart; exitPos = bestExit; gatePos = bestGate; checkpointPos = bestKey;
            portalAPos = bestA; portalBPos = bestB;
            return;
        }

        // Extremely rare backtracker output with no side branches: the last
        // carved route is still connected, so keep its guaranteed on-route key.
        var path = SolvePath(startPos, exitPos);
        if (path == null || path.Count < 4)
            throw new System.InvalidOperationException("Maze generator produced a disconnected exit.");
        gatePos = path[path.Count - 2];
        checkpointPos = path[Mathf.Clamp(path.Count / 2, 1, path.Count - 3)];
        portalAPos = portalBPos = absent;
    }

    private static string WallLayoutKey(int[,] layout)
    {
        var key = new char[layout.Length];
        int i = 0;
        foreach (int cell in layout) key[i++] = cell == WALL ? '#' : '.';
        return new string(key);
    }

    private void CreatePlayerIcon()
    {
        if (playerIcon != null) Destroy(playerIcon.gameObject);
        
        GameObject go = new GameObject("PlayerIcon", typeof(RectTransform), typeof(Image));
        playerIcon = go.GetComponent<RectTransform>();
        playerIcon.SetParent(gridContainer, false);
        playerIcon.sizeDelta = new Vector2(spacing * 0.8f, spacing * 0.8f);
        
        Image img = go.GetComponent<Image>();
        img.raycastTarget = false;
        img.preserveAspect = true;
        img.color = new Color(0.3f, 0.95f, 1f, 1f);
        if (playerFrames != null && playerFrames.Length > 0)
        {
            img.sprite = playerFrames[0];
            var anim = go.AddComponent<UISpriteSheetAnimator>();
            anim.PlaySet(playerFrames, 12f, true);
        }
        
        float center = (boardSize - 1) * spacing / 2f;
        playerIcon.anchoredPosition = new Vector2(playerPos.x * spacing - center, -(playerPos.y * spacing) + center);
    }

    private void CarveMaze(Vector2Int start)
    {
        var stack = new Stack<Vector2Int>();
        maze[start.y, start.x] = FLOOR;
        stack.Push(start);

        var step = new Vector2Int[] {
            new Vector2Int(2, 0), new Vector2Int(-2, 0),
            new Vector2Int(0, 2), new Vector2Int(0, -2)
        };

        while (stack.Count > 0)
        {
            Vector2Int cur = stack.Peek();
            var nbrs = new List<Vector2Int>();
            foreach (var s in step)
            {
                Vector2Int n = cur + s;
                if (n.x <= 0 || n.y <= 0 || n.x >= boardSize - 1 || n.y >= boardSize - 1) continue;
                if (maze[n.y, n.x] == WALL) nbrs.Add(n);
            }
            if (nbrs.Count == 0) { stack.Pop(); continue; }

            Vector2Int chosen = nbrs[rng.Next(nbrs.Count)];
            Vector2Int mid = cur + new Vector2Int((chosen.x - cur.x) / 2, (chosen.y - cur.y) / 2);
            maze[mid.y, mid.x] = FLOOR;
            maze[chosen.y, chosen.x] = FLOOR;
            stack.Push(chosen);
        }
    }

    private List<Vector2Int> SolvePath(Vector2Int from, Vector2Int to)
    {
        var came = new Dictionary<Vector2Int, Vector2Int>();
        var q = new Queue<Vector2Int>();
        q.Enqueue(from); came[from] = from;
        bool found = false;
        while (q.Count > 0)
        {
            Vector2Int p = q.Dequeue();
            if (p == to) { found = true; break; }
            foreach (var d in Dirs)
            {
                Vector2Int np = p + d;
                if (np.x < 0 || np.y < 0 || np.x >= boardSize || np.y >= boardSize) continue;
                if (maze[np.y, np.x] == WALL) continue;
                if (came.ContainsKey(np)) continue;
                came[np] = p;
                q.Enqueue(np);
            }
        }
        if (!found) return null;
        var path = new List<Vector2Int>();
        Vector2Int c = to;
        while (c != from) { path.Add(c); c = came[c]; }
        path.Add(from);
        path.Reverse();
        return path;
    }

    private void HandleTileClicked(MazeRushTile tile)
    {
        if (!CanAcceptInput() || moveRoutine != null) return;
        if (tile == null) return;

        Vector2Int gp = new Vector2Int(tile.x, tile.y);
        if (!IsAdjacent(gp, playerPos)) return;
        if (!Passable(gp)) return;

        MoveTo(gp);
    }

    private bool Passable(Vector2Int gp)
    {
        if (gp.x < 0 || gp.y < 0 || gp.x >= boardSize || gp.y >= boardSize) return false;
        if (maze[gp.y, gp.x] == WALL) return false;
        if (gp == gatePos && !gateOpen) return false;
        return true;
    }

    private void MoveTo(Vector2Int gp)
    {
        if (moveRoutine != null) return;
        ClearMoveHints();
        playerPos = ResolvePortal(gp, ref justTeleported);
        bool warped = playerPos != gp;

        if (playerPos == checkpointPos && !checkpointCollected)
        {
            checkpointCollected = true;
            gateOpen = true;
            if (tiles[playerPos.y, playerPos.x] != null) tiles[playerPos.y, playerPos.x].SetCheckpoint(false);
            if (tiles[gatePos.y, gatePos.x] != null) tiles[gatePos.y, gatePos.x].SetGate(true, false);
        }

        UpdateBeacon();
        UpdateCheckpointText();

        // Do not accept a new input (including a bot step) while the token
        // is still moving. On the final tile, finish the visual arrival first.
        if (playerIcon != null)
            moveRoutine = StartCoroutine(AnimateMove(gp, playerPos, warped));
        else if (playerPos == exitPos && checkpointCollected)
            Solve();
        else RefreshMoveHints();
    }

    private Vector2 GridPoint(Vector2Int p)
    {
        float center = (boardSize - 1) * spacing / 2f;
        return new Vector2(p.x * spacing - center, center - p.y * spacing);
    }

    private IEnumerator AnimateMove(Vector2Int entered, Vector2Int destination, bool warped)
    {
        if (warped) yield return WarpMoveSequence(playerIcon, GridPoint(entered), GridPoint(destination));
        else yield return SmoothMove(playerIcon, GridPoint(destination), .13f);
        moveRoutine = null;
        if (destination == exitPos && checkpointCollected) Solve();
        else if (CanAcceptInput()) RefreshMoveHints();
    }

    private Vector2Int ResolvePortal(Vector2Int entered, ref bool teleported)
    {
        if (!teleported && entered == portalAPos)
        {
            teleported = true;
            return portalBPos;
        }
        if (!teleported && entered == portalBPos)
        {
            teleported = true;
            return portalAPos;
        }
        if (entered != portalAPos && entered != portalBPos) teleported = false;
        return entered;
    }

    private bool CanReachExitWithKey() => ShortestKeyRoute() >= 0;

    private int ShortestKeyRoute()
    {
        var queue = new Queue<((Vector2Int pos, bool warp, bool key) state, int moves)>();
        var visited = new HashSet<(Vector2Int pos, bool warp, bool key)>();
        var initial = (startPos, false, false);
        queue.Enqueue((initial, 0));
        visited.Add(initial);
        while (queue.Count > 0)
        {
            var (step, moves) = queue.Dequeue();
            if (step.pos == exitPos && step.key) return moves;
            foreach (var direction in Dirs)
            {
                var entered = step.pos + direction;
                if (entered.x < 0 || entered.y < 0 || entered.x >= boardSize || entered.y >= boardSize ||
                    maze[entered.y, entered.x] == WALL || (entered == gatePos && !step.key)) continue;
                bool warp = step.warp;
                var destination = ResolvePortal(entered, ref warp);
                var next = (destination, warp, step.key || destination == checkpointPos);
                if (visited.Add(next)) queue.Enqueue((next, moves + 1));
            }
        }
        return -1;
    }

    private IEnumerator SmoothMove(RectTransform rt, Vector2 target, float duration)
    {
        Vector2 start = rt.anchoredPosition;
        float elapsed = 0;
        while (elapsed < duration)
        {
            if (rt == null) yield break;
            elapsed += Time.deltaTime;
            rt.anchoredPosition = Vector2.Lerp(start, target, elapsed / duration);
            yield return null;
        }
        if (rt != null) rt.anchoredPosition = target;
    }

    private IEnumerator WarpMoveSequence(RectTransform rt, Vector2 midPos, Vector2 finalPos)
    {
        if (rt == null) yield break;

        // 1. Smoothly slide onto the first portal
        yield return SmoothMove(rt, midPos, 0.08f);
        if (rt == null) yield break;

        // 2. Shrink down to simulate warp hole entrance
        Vector3 originalScale = rt.localScale;
        float elapsed = 0f;
        float duration = 0.08f;
        while (elapsed < duration)
        {
            if (rt == null) yield break;
            elapsed += Time.deltaTime;
            rt.localScale = Vector3.Lerp(originalScale, Vector3.zero, elapsed / duration);
            yield return null;
        }
        if (rt == null) yield break;
        rt.localScale = Vector3.zero;

        // 3. Move coordinate position instantly
        rt.anchoredPosition = finalPos;

        // 4. Grow back up at destination portal
        elapsed = 0f;
        while (elapsed < duration)
        {
            if (rt == null) yield break;
            elapsed += Time.deltaTime;
            rt.localScale = Vector3.Lerp(Vector3.zero, originalScale, elapsed / duration);
            yield return null;
        }
        if (rt != null) rt.localScale = originalScale;
    }

    private static bool IsAdjacent(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) == 1;
    }

    private void ClearMoveHints()
    {
        foreach(var hint in moveHints) if(hint!=null)hint.ShowMoveHint(false);
        moveHints.Clear();
    }

    private void RefreshMoveHints()
    {
        ClearMoveHints();
        foreach(var direction in Dirs)
        {
            Vector2Int at=playerPos+direction;
            if(!Passable(at) || tiles[at.y,at.x]==null)continue;
            var hint=tiles[at.y,at.x];
            hint.ShowMoveHint(true);moveHints.Add(hint);
        }
    }

    private void UpdateBeacon()
    {
        if (beaconArrow == null) return;
        // A sprite-less legacy Image was a spinning solid square, not an arrow.
        if(beaconArrow.TryGetComponent<Image>(out var marker) && marker.sprite==null){
            marker.enabled=false;return;
        }
        Vector2Int goal = checkpointCollected ? exitPos : checkpointPos;
        Vector2 dir = new Vector2(goal.x - playerPos.x, -(goal.y - playerPos.y));
        if (dir.sqrMagnitude < 0.0001f)
        {
            beaconArrow.localRotation = Quaternion.identity;
            return;
        }
        float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
        beaconArrow.localRotation = Quaternion.Euler(0f, 0f, ang);
    }

    private void UpdateCheckpointText()
    {
        if (checkpointText != null)
            checkpointText.text = checkpointCollected ? "EXIT UNLOCKED - REACH THE EXIT!" : "FIND THE KEY TO OPEN THE GATE";
    }

    public override void AutoSolveChunk()
    {
        if (!CanAcceptInput() || moveRoutine != null) return;
        Vector2Int target = checkpointCollected ? exitPos : checkpointPos;
        Vector2Int? step = BfsNextStep(playerPos, target);
        if (step.HasValue) MoveTo(step.Value);
    }

    private Vector2Int? BfsNextStep(Vector2Int from, Vector2Int target)
    {
        if (from == target) return null;

        // Search the same portal state transitions that MoveTo performs. The
        // returned value is always the adjacent tile the player physically enters,
        // not the remote portal destination.
        Queue<MazePathNode> queue = new Queue<MazePathNode>();
        HashSet<int> visited = new HashSet<int>();
        queue.Enqueue(new MazePathNode(from, justTeleported, new Vector2Int(-1, -1)));
        visited.Add(PathStateKey(from, justTeleported));

        while (queue.Count > 0)
        {
            MazePathNode node = queue.Dequeue();
            foreach (var direction in Dirs)
            {
                Vector2Int entered = node.position + direction;
                if (!Passable(entered)) continue;

                bool nextJustTeleported = node.justTeleported;
                Vector2Int nextPosition = ResolvePortal(entered, ref nextJustTeleported);

                int nextKey = PathStateKey(nextPosition, nextJustTeleported);
                if (!visited.Add(nextKey)) continue;

                Vector2Int firstStep = node.firstStep.x < 0 ? entered : node.firstStep;
                if (nextPosition == target) return firstStep;

                queue.Enqueue(new MazePathNode(nextPosition, nextJustTeleported, firstStep));
            }
        }

        return null;
    }

    private int PathStateKey(Vector2Int position, bool teleported)
    {
        return ((position.y * boardSize) + position.x) * 2 + (teleported ? 1 : 0);
    }

    private struct MazePathNode
    {
        public Vector2Int position;
        public bool justTeleported;
        public Vector2Int firstStep;

        public MazePathNode(Vector2Int position, bool justTeleported, Vector2Int firstStep)
        {
            this.position = position;
            this.justTeleported = justTeleported;
            this.firstStep = firstStep;
        }
    }
}
