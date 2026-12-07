using System.Collections.Generic;
using UnityEngine;

/// <summary>Route the gold source into a battery with an exact charge target.</summary>
public class HexPulsePuzzle : BasePuzzle
{
    [Header("Assets")]
    public GameObject hexPrefab;
    public Sprite straightSprite;
    public Sprite curveSprite;
    public Sprite batterySprite;
    public Sprite[] batteryAnimFrames;

    [Header("Grid")]
    [Min(5)] public int width = 5;
    [Min(5)] public int height = 5;
    public RectTransform container;
    public float hexSize = 100f;

    private HexTile[,] grid;
    private HexChargeBoard board;
    private int[,] solutionRotations;
    private Vector2Int sourcePos, batteryPos;
    private List<Vector2Int> solutionRoute = new();

    public int TargetCharge { get; private set; }
    public int CurrentCharge { get; private set; }
    public bool IsBatteryConnected { get; private set; }

    public string ChargeStatus => $"{CurrentCharge} / {TargetCharge} CHARGE   |   " +
        (!IsBatteryConnected ? "ROUTE OPEN" : CurrentCharge == TargetCharge ? "EXACT CHARGE" :
         CurrentCharge < TargetCharge ? "UNDERCHARGED" : "OVERCHARGED");

    public IReadOnlyList<Vector2Int> GetChargeRoute(int route) =>
        board != null && route >= 0 && route < board.Routes.Length ? board.Routes[route] : null;

    public int GetRouteRotation(int route, Vector2Int cell) =>
        board != null && route >= 0 && route < board.Routes.Length ? board.RouteFace(route, cell) * 60 : 0;

    protected override void BuildBoard()
    {
        if (container == null || hexPrefab == null || hexPrefab.GetComponent<HexTile>() == null)
        {
            Debug.LogError("Hex Pulse requires a grid container and a HexTile prefab.");
            return;
        }

        width = Mathf.Clamp(width, 5, 6);
        height = Mathf.Clamp(height, 5, 6);
        board = HexChargeBoard.Generate(width, height, difficulty, rng);
        TargetCharge = board.Target;
        sourcePos = board.Source;
        batteryPos = board.Battery;
        grid = new HexTile[width, height];
        solutionRotations = new int[width, height];
        solutionRoute = new List<Vector2Int>(board.Routes[1]);
        foreach (var p in solutionRoute) solutionRotations[p.x, p.y] = GetRouteRotation(1, p);

        for (int i = container.childCount - 1; i >= 0; i--)
        {
            GameObject obsolete = container.GetChild(i).gameObject;
            obsolete.SetActive(false);
            Destroy(obsolete);
        }

        for (int q = 0; q < width; q++)
        for (int r = 0; r < height; r++)
        {
            var cell = new Vector2Int(q, r);
            HexTile tile = Instantiate(hexPrefab, container).GetComponent<HexTile>();
            tile.name = $"Hex {q},{r}";
            if (tile.transform is RectTransform rect)
            {
                rect.anchoredPosition = GetHexPosition(q, r);
                rect.sizeDelta = new Vector2(hexSize * 2f, hexSize * 2f);
            }
            tile.q = q;
            tile.r = r;
            if (cell == batteryPos)
            {
                tile.Init(HexType.Battery, batterySprite, batteryAnimFrames);
                tile.SetBadge($"={TargetCharge}", hexSize);
            }
            else if (cell == sourcePos)
            {
                tile.Init(HexType.Source, straightSprite);
                tile.SetBadge("TURN", hexSize);
            }
            else
            {
                bool straight = board.Straight[q, r];
                tile.Init(straight ? HexType.Straight : HexType.Curve, straight ? straightSprite : curveSprite);
                if (board.Charge[q, r] != 0) tile.SetBadge($"+{board.Charge[q, r]}", hexSize);
            }
            tile.SetRotation(board.Opening[q, r] * 60);
            tile.OnClicked += HandleTileClicked;
            grid[q, r] = tile;
        }
        UpdateFlow();
    }

    private Vector2 GetHexPosition(int q, int r)
    {
        float x = Mathf.Sqrt(3f) * hexSize * (q - batteryPos.x + (r - batteryPos.y) * .5f);
        float y = 1.5f * hexSize * (r - batteryPos.y);
        return new Vector2(x, y);
    }

    private void HandleTileClicked(HexTile tile)
    {
        if (tile == null || !CanAcceptInput() || tile.Type == HexType.Battery) return;
        if (grid == null || grid[tile.q, tile.r] != tile) return;
        tile.Rotate();
        UpdateFlow();
    }

    internal bool CanWinWithinOneTurn()
    {
        if (board == null || grid == null) return false;
        var facing = new int[width, height];
        foreach (var tile in grid) facing[tile.q, tile.r] = tile.Rotation / 60;
        return board.CanWinWithin(facing, 1);
    }

    private void UpdateFlow()
    {
        if (board == null || grid == null) return;
        var lit = new bool[width, height];
        IsBatteryConnected = board.Trace(cell => grid[cell.x, cell.y].Rotation / 60, out int total, lit);
        CurrentCharge = total;
        foreach (var tile in grid)
            if (tile.Type != HexType.Battery) tile.SetPowered(lit[tile.q, tile.r]);

        int state = !IsBatteryConnected ? 0 : total == TargetCharge ? 2 : total < TargetCharge ? -1 : 1;
        grid[batteryPos.x, batteryPos.y].SetBatteryState(state);
        if (state == 2) Solve();
    }

    public override void AutoSolveChunk()
    {
        if (!CanAcceptInput() || grid == null) return;
        foreach (var cell in solutionRoute)
        {
            HexTile tile = grid[cell.x, cell.y];
            int required = solutionRotations[cell.x, cell.y];
            int cycle = tile.Type == HexType.Straight ? 180 : 360;
            if (tile.Type != HexType.Battery && tile.Rotation % cycle != required % cycle)
            {
                tile.SetRotation(required);
                UpdateFlow();
                return;
            }
        }
        UpdateFlow();
    }
}

public enum HexType { Straight, Curve, Source, Battery }

