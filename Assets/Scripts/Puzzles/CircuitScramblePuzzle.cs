// Rotate authored circuits through the changing logic gate; only its valid, powered output can charge the core.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
public class CircuitScramblePuzzle : BasePuzzle
{
   [Header("Circuit Scramble")]
   public int columns = 6;
   public int rows = 6;
   public GameObject tilePrefab;
   public RectTransform gridContainer;
   public float tileSpacing = 110f;

    [Header("Art")]
    public Sprite straightSprite;
    public Sprite cornerSprite;
    public Sprite sourceSprite;
    public Sprite andGateSprite;
    public Sprite xorGateSprite;
    public Sprite coreSprite;

    [Header("Animations")]
    public Sprite[] straightFlowFrames;
    public Sprite[] cornerFlowFrames;
    public Sprite[] coreChargeFrames;
    public Sprite[] sourcePulseFrames;

    public TMP_Text requirementText;
    public TMP_Text calibrationText;
    public Slider calibrationSlider;

    private static readonly Color ColorInactive = new Color(0.25f, 0.28f, 0.35f, 1f);
    private static readonly Color ColorPowered = new Color(0f, 0.95f, 1f, 1f);
    private static readonly Color ColorTrap = new Color(1f, 0.15f, 0.15f, 1f);
    private static readonly Color ColorSolved = new Color(0.2f, 1f, 0.45f, 1f);

    private const int WIRE_STRAIGHT = 0;
    private const int WIRE_CORNER = 1;
    private const int GATE = 2;
    private const int WIRE_SPLITTER = 3;
    private const int WIRE_CROSS = 4;
    [Min(0f)] public float ruleSwitchSeconds = 8f;
    public const float ChargeSeconds = 1.55f;
    public const float ShortIgnitionSeconds = .34f;
    private const int CORE = 5;
    private const int SOURCE = 6;

    private readonly List<CircuitScrambleTile> tiles = new List<CircuitScrambleTile>();
    private CircuitScrambleTile[,] grid;
    private int[,] targetRot;
    private bool[,] rotatable;
    private bool[,] isSolutionTile;

    // Internal access for CircuitScrambleTraps
    internal List<CircuitScrambleTile> tilesInternal => tiles;

    private Vector2Int corePos = new Vector2Int(3, 4);
    private Vector2Int srcAPos = new Vector2Int(1, 0);
    private Vector2Int srcBPos = new Vector2Int(4, 0);

    private readonly List<Vector2Int> gatePositions = new List<Vector2Int>();
    private Vector2Int correctGatePos;
    private Vector2Int overchargeGatePos;
    private Vector2Int backdraftGatePos;
    private Vector2Int relayGatePos;

    private bool gateIsAnd;
    private bool xorUsesSourceA;
    private int correctOutputDirection = 1;
    private int faultOutputDirection = 2;
    private readonly List<Vector2Int> faultLane = new();
    private readonly HashSet<Vector2Int> faultWires = new();
    private readonly HashSet<Vector2Int> burntWires = new();
    private Vector2Int faultWire;
    private bool faultFlowing, shortTriggered;
    private float faultTime, shortRecoverUntil;
    public bool IsShortEnergizing => faultFlowing;
    public int BurntWireCount => burntWires.Count;
    public int CoreChargePercent => currentCharge >= 1f ? 100 : Mathf.FloorToInt(currentCharge * 100f);
    private Vector2Int xorCutA, xorCutB;
    private float elapsed, stableCharge, runtimeRefresh, qualifiedTime;
    private bool switchedRule;
    private readonly Dictionary<Vector2Int,string> terminalNames = new();
    private int lastStatus = -2;
    private CircuitScrambleTile coreTile;
    private readonly List<Vector2Int> calibrationCouplers=new();
    public int CalibrationCouplerCount=>calibrationCouplers.Count;
    public int PoweredCouplerCount {get;private set;}

    private CircuitScrambleTraps traps;
    private float currentCharge;
    private bool relayActive;

    [System.Flags]
    private enum Port { None = 0, Top = 1, Right = 2, Bottom = 4, Left = 8 }

    private static readonly Vector2Int[] DIRS = {
        new Vector2Int(0, -1),
        new Vector2Int(1, 0),
        new Vector2Int(0, 1),
        new Vector2Int(-1, 0)
    };

    public bool IsCurrentlySatisfied { get; private set; }
    public bool GateIsAnd => gateIsAnd;
    public bool IsRelayActive => relayActive;

    protected override void Update()
    {
        base.Update();
        if (!isRunning || isSolved || isTimedOut || traps == null || freezeTimer > 0f) return;
        float dt=Time.deltaTime;
        elapsed += dt;
        if (!switchedRule && ruleSwitchSeconds > 0 && elapsed >= ruleSwitchSeconds)
        {
            switchedRule = true;
            gateIsAnd = !gateIsAnd;
            stableCharge=qualifiedTime=currentCharge=faultTime=0f;
            faultFlowing=false;
            lastStatus = -2;
            RefreshGateLabels();
            // Publish the new rule and eligibility together; time spent under
            // the old objective must never advance the new charge.
            UpdatePowerFlow(runtimeRefresh+dt,0f);
            runtimeRefresh=0f;
            return;
        }
        if(CanAcceptInput())
        {
            if(IsCurrentlySatisfied) qualifiedTime+=dt;
            if(faultFlowing) faultTime+=dt;
        }
        runtimeRefresh+=dt;
        if(runtimeRefresh<.05f)return;
        UpdatePowerFlow(runtimeRefresh,qualifiedTime);
        runtimeRefresh=qualifiedTime=0f;
    }

    public override void InitializePuzzle()
    {
        // Ranked and BvB initialize pooled instances through the parameterless overload.
        isSolved=false; isTimedOut=false; isRunning=false; isInteractable=true;
        isInverted=false; freezeTimer=0;
        BuildBoard();
    }

    protected override void ClearBoard()
    {
        foreach(var tile in tiles)
        {
            if(tile==null) continue;
            tile.OnClicked -= OnTileClicked;
            tile.gameObject.SetActive(false);
            Destroy(tile.gameObject);
        }
        tiles.Clear();
        terminalNames.Clear();
        calibrationCouplers.Clear();
        faultLane.Clear();
        faultWires.Clear();
        burntWires.Clear();
        faultFlowing=shortTriggered=false;
        faultTime=shortRecoverUntil=0f;
        PoweredCouplerCount=0;
        grid=null;
        coreTile=null;
    }

    protected override void BuildBoard()
    {
        ClearBoard();

        columns = 6;
        rows = 6;

        gateIsAnd = rng.Next(0, 2) == 0;
        xorUsesSourceA = rng.Next(0, 2) == 0;

        grid = new CircuitScrambleTile[columns, rows];
        targetRot = new int[columns, rows];
        rotatable = new bool[columns, rows];
        isSolutionTile = new bool[columns, rows];
        currentCharge = 0f;
        elapsed=stableCharge=runtimeRefresh=qualifiedTime=0f; switchedRule=false; lastStatus=-2;
        relayActive = false;
        IsCurrentlySatisfied = false;

        corePos = new Vector2Int(3, 4);
        srcAPos = new Vector2Int(1, 0);
        srcBPos = new Vector2Int(4, 0);

        if (calibrationSlider != null)
        {
            calibrationSlider.minValue = 0f;
            calibrationSlider.maxValue = 1f;
            calibrationSlider.value = 0f;
        }
        if (requirementText != null)
            requirementText.text = gateIsAnd ? "AND GATE: BOTH INPUTS REQUIRED" : "XOR GATE: ONE INPUT ONLY";
        if (calibrationText != null)
            calibrationText.text = "POWER 0%";

        gatePositions.Clear();
        gatePositions.Add(new Vector2Int(2, 2));
        gatePositions.Add(new Vector2Int(1, 3));
        gatePositions.Add(new Vector2Int(4, 2));

        List<Vector2Int> pool = new List<Vector2Int>(gatePositions);
        correctGatePos = pool[rng.Next(pool.Count)];
        pool.Remove(correctGatePos);

        overchargeGatePos = pool[rng.Next(pool.Count)];
        pool.Remove(overchargeGatePos);

        backdraftGatePos = overchargeGatePos;
        relayGatePos = pool[0];

        traps = new CircuitScrambleTraps();

        int[,] type = new int[columns, rows];
        int[,] solRot = new int[columns, rows];

        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                type[x, y] = WIRE_STRAIGHT;
                solRot[x, y] = 0;
            }

        type[corePos.x, corePos.y] = CORE;
        type[srcAPos.x, srcAPos.y] = SOURCE;
        type[srcBPos.x, srcBPos.y] = SOURCE;

        foreach (var gp in gatePositions)
        {
            type[gp.x, gp.y] = GATE;
        }

        var baseBlocked = new HashSet<Vector2Int> { corePos, srcAPos, srcBPos };
        foreach (var gp in gatePositions) baseBlocked.Add(gp);

        // Route the two inputs on separate cells. Try both routing orders because
        // some gate placements need the second source to take the shorter corridor.
        var correctInputBlocked = new HashSet<Vector2Int>(baseBlocked);
        List<Vector2Int> cA;
        List<Vector2Int> cB;
        FindDisjointPaths(
            srcAPos, correctGatePos + new Vector2Int(-1, 0),
            srcBPos, correctGatePos + new Vector2Int(0, -1),
            correctInputBlocked, out cA, out cB);

        // Reserve two separate physical paths to the core; they never share
        // a rotatable part (or any source wires). The fault cannot burn the
        // usable recovery route, even if neither route has been tried yet.
        var correctOutputBlocked = new HashSet<Vector2Int>(baseBlocked);
        correctOutputBlocked.Remove(corePos);
        ReservePath(cA, correctOutputBlocked);
        ReservePath(cB, correctOutputBlocked);
        int requestedCouplers=Mathf.Clamp(difficulty-1,0,3);
        var correctOutputPath = ReserveOutputs(correctOutputBlocked, requestedCouplers);
        foreach(var cell in faultLane)
            if(cell!=corePos && cell!=correctGatePos)faultWires.Add(cell);
        // Seeded and not part of a tile's visible state before the short.
        faultWire=faultLane[rng.Next(1,faultLane.Count-1)];

        var ocInputBlocked = new HashSet<Vector2Int>(baseBlocked);
        List<Vector2Int> ocA;
        List<Vector2Int> ocB;
        FindDisjointPaths(
            srcAPos, overchargeGatePos + new Vector2Int(-1, 0),
            srcBPos, overchargeGatePos + new Vector2Int(0, -1),
            ocInputBlocked, out ocA, out ocB);
        var ocOutputBlocked = new HashSet<Vector2Int>(baseBlocked);
        ocOutputBlocked.Remove(corePos);
        ReservePath(ocA, ocOutputBlocked);
        ReservePath(ocB, ocOutputBlocked);
        var ocOut1 = FindPath(overchargeGatePos + new Vector2Int(1, 0), corePos, ocOutputBlocked);
        var ocOut2 = FindPath(overchargeGatePos + new Vector2Int(0, 1), corePos, ocOutputBlocked);
        List<Vector2Int> ocOutputPath = ocOut1 ?? ocOut2;

        var relayInputBlocked = new HashSet<Vector2Int>(baseBlocked);
        List<Vector2Int> rA;
        List<Vector2Int> rB;
        FindDisjointPaths(
            srcAPos, relayGatePos + new Vector2Int(-1, 0),
            srcBPos, relayGatePos + new Vector2Int(0, -1),
            relayInputBlocked, out rA, out rB);
        var relayOutputBlocked = new HashSet<Vector2Int>(baseBlocked);
        relayOutputBlocked.Remove(corePos);
        ReservePath(rA, relayOutputBlocked);
        ReservePath(rB, relayOutputBlocked);
        var rOut = FindPath(relayGatePos + new Vector2Int(1, 0), corePos, relayOutputBlocked) ??
                   FindPath(relayGatePos + new Vector2Int(0, 1), corePos, relayOutputBlocked);

        // Include the gate cells as path endpoints so the adjacent wire tiles
        // receive the correct corner/straight orientation.
        AppendEnd(cA, correctGatePos);
        AppendEnd(cB, correctGatePos);
        PrependStart(correctOutputPath, correctGatePos);
        AppendEnd(ocA, overchargeGatePos);
        AppendEnd(ocB, overchargeGatePos);
        PrependStart(ocOutputPath, overchargeGatePos);
        AppendEnd(rA, relayGatePos);
        AppendEnd(rB, relayGatePos);
        PrependStart(rOut, relayGatePos);

        if (cA == null || cB == null || correctOutputPath == null)
            throw new InvalidOperationException("Circuit Scramble could not reserve a valid gate route.");
        // A simple receiving path is enough on the first tour. Repeat
        // boards need a gate-fed route through marked calibration links.
        for(int i=0,count=Mathf.Min(requestedCouplers,correctOutputPath.Count-2);i<count;i++)
        {
            int j=1+i*(correctOutputPath.Count-2)/count;
            calibrationCouplers.Add(correctOutputPath[j]);
        }
        xorCutA=cA[1]; xorCutB=cB[1];
        BuildPathWires(cA, type, solRot, true);
        BuildPathWires(cB, type, solRot, true);
        BuildPathWires(correctOutputPath, type, solRot, true);
        BuildPathWires(faultLane, type, solRot, false, true);

        BuildPathWires(ocA, type, solRot, false);
        BuildPathWires(ocB, type, solRot, false);
        BuildPathWires(ocOutputPath, type, solRot, false);

        BuildPathWires(rA, type, solRot, false);
        BuildPathWires(rB, type, solRot, false);
        BuildPathWires(rOut, type, solRot, false);

        // A splitter really exposes three edges; the cross exposes all four.
        // Keep them off the guaranteed input lanes, so every generated board
        // can still be routed for both AND and XOR irrespective of decoys.
        var filler=new List<Vector2Int>();
        for(int y=0;y<rows;y++)
            for(int x=0;x<columns;x++)
                if(!isSolutionTile[x,y] && !faultWires.Contains(new Vector2Int(x,y)) && type[x,y]==WIRE_STRAIGHT &&
                   Mathf.Abs(x-srcAPos.x)+Mathf.Abs(y-srcAPos.y)>1 &&
                   Mathf.Abs(x-srcBPos.x)+Mathf.Abs(y-srcBPos.y)>1)
                    filler.Add(new Vector2Int(x,y));
        for(int i=0;i<3 && filler.Count>0;i++)
        {
            int index=rng.Next(filler.Count);
            var pos=filler[index]; filler.RemoveAt(index);
            type[pos.x,pos.y]=i==0?WIRE_CROSS:WIRE_SPLITTER;
        }
        ComputeTargetRotations(solRot);

        if (gridContainer == null || tilePrefab == null) return;
        PrepareLayout();
        terminalNames[srcAPos]="A";
        terminalNames[srcBPos]="B";
        terminalNames[corePos]="CORE";
        terminalNames[correctGatePos]=gateIsAnd?"AND":"XOR";
        terminalNames[overchargeGatePos]="SURGE";
        terminalNames[relayGatePos]="RELAY";

        float originX = (columns - 1) * tileSpacing / 2f;
        float originY = (rows - 1) * tileSpacing / 2f;

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                GameObject go = Instantiate(tilePrefab, gridContainer);
                RectTransform rt = (RectTransform)go.transform;
                rt.anchoredPosition = new Vector2(x * tileSpacing - originX, originY - y * tileSpacing);
                rt.sizeDelta = new Vector2(tileSpacing, tileSpacing);

                CircuitScrambleTile tile = go.GetComponent<CircuitScrambleTile>();
                if (tile == null) continue;

                int t = type[x, y];
                bool isWire = t == WIRE_STRAIGHT || t == WIRE_CORNER || t == WIRE_SPLITTER || t == WIRE_CROSS;
                rotatable[x, y] = isWire;

                tile.Init(t, x, y, 0);
                ApplyTileSprite(tile, t, x, y);
                if(t==WIRE_CORNER||t==WIRE_STRAIGHT)tile.UseAuthoredConduit(t==WIRE_CORNER);
                if(t==WIRE_SPLITTER)tile.ConfigureArms(11,straightSprite);
                else if(t==WIRE_CROSS)tile.ConfigureArms(15,straightSprite);
                else if(t==GATE || t==SOURCE || t==CORE)
                {
                    var pos=new Vector2Int(x,y);
                    tile.ConfigurePorts(StaticPorts(pos,t));
                    tile.SetLabel(terminalNames[pos], requirementText != null ? requirementText.font:null);
                }

                int calibration=calibrationCouplers.IndexOf(new Vector2Int(x,y));
                if(calibration>=0)tile.SetCalibrationLabel($"C{calibration+1}",requirementText!=null?requirementText.font:null);
                grid[x, y] = tile;
                tiles.Add(tile);

                if (isWire) tile.OnClicked += OnTileClicked;
            }
        }

        coreTile = grid[corePos.x, corePos.y];

        ScrambleWires();
        // Opening topology, not a move count: block every contact on both
        // sources and the correct gate's only output. A single wire cannot
        // both power an input and open the output, under either gate rule.
        CloseOpeningSource(srcAPos);
        CloseOpeningSource(srcBPos);
        foreach(var p in calibrationCouplers)
            grid[p.x,p.y].SetRotation(targetRot[p.x,p.y]+270);
        var outlet=correctGatePos+DIRS[correctOutputDirection];
        CloseOpeningContact(outlet,(correctOutputDirection+2)%4);
        outlet=correctGatePos+DIRS[faultOutputDirection];
        CloseOpeningContact(outlet,(faultOutputDirection+2)%4);
        UpdatePowerFlow();
    }

    private void FindDisjointPaths(
        Vector2Int startA, Vector2Int endA,
        Vector2Int startB, Vector2Int endB,
        HashSet<Vector2Int> blocked,
        out List<Vector2Int> pathA, out List<Vector2Int> pathB)
    {
        pathA = null;
        pathB = null;
        int bestLength = int.MaxValue;

        List<Vector2Int> firstA = FindPath(startA, endA, blocked);
        if (firstA != null)
        {
            var reserved = new HashSet<Vector2Int>(blocked);
            ReservePath(firstA, reserved);
            List<Vector2Int> secondB = FindPath(startB, endB, reserved);
            if (secondB != null && firstA.Count + secondB.Count < bestLength)
            {
                pathA = firstA;
                pathB = secondB;
                bestLength = firstA.Count + secondB.Count;
            }
        }

        List<Vector2Int> firstB = FindPath(startB, endB, blocked);
        if (firstB != null)
        {
            var reserved = new HashSet<Vector2Int>(blocked);
            ReservePath(firstB, reserved);
            List<Vector2Int> secondA = FindPath(startA, endA, reserved);
            if (secondA != null && firstB.Count + secondA.Count < bestLength)
            {
                pathA = secondA;
                pathB = firstB;
            }
        }
    }

    private static void ReservePath(List<Vector2Int> path, HashSet<Vector2Int> blocked)
    {
        if (path == null) return;
        for (int i = 1; i < path.Count; i++)
            blocked.Add(path[i]);
    }

    private static void AppendEnd(List<Vector2Int> path, Vector2Int endpoint)
    {
        if (path != null && (path.Count == 0 || path[path.Count - 1] != endpoint))
            path.Add(endpoint);
    }

    private static void PrependStart(List<Vector2Int> path, Vector2Int endpoint)
    {
        if (path != null && (path.Count == 0 || path[0] != endpoint))
            path.Insert(0, endpoint);
    }

    private List<Vector2Int> ReserveOutputs(HashSet<Vector2Int> blocked,int couplers)
    {
        var pairs=new List<(List<Vector2Int> safe,List<Vector2Int> fault,int safeDirection)>();
        for(int safeDirection=1;safeDirection<=2;safeDirection++)
        {
            int faultDirection=3-safeDirection;
            var safeStart=correctGatePos+DIRS[safeDirection];
            var faultStart=correctGatePos+DIRS[faultDirection];
            var faultBlocked=new HashSet<Vector2Int>(blocked){safeStart};
            foreach(var fault in OutputLanes(faultStart,faultBlocked,5,10))
            {
                var safeBlocked=new HashSet<Vector2Int>(blocked);
                for(int i=0;i<fault.Count-1;i++)safeBlocked.Add(fault[i]);
                foreach(var safe in OutputLanes(safeStart,safeBlocked,Mathf.Max(5,couplers+1),10))
                    pairs.Add((safe,fault,safeDirection));
            }
        }
        if(pairs.Count==0)
            throw new InvalidOperationException("Circuit Scramble could not fit independent output lanes.");

        // The basic board needs two believable routes. Later variants place
        // up to three mandatory CAL links on a longer winning output.
        int preferred=5+couplers;
        var appropriate=pairs.FindAll(pair=>pair.safe.Count>=preferred&&pair.safe.Count<=preferred+2);
        var candidates=appropriate.Count>0?appropriate:pairs;
        var choice=candidates[rng.Next(candidates.Count)];
        correctOutputDirection=choice.safeDirection;
        faultOutputDirection=3-correctOutputDirection;
        faultLane.Add(correctGatePos);
        faultLane.AddRange(choice.fault);
        return choice.safe;
    }

    private List<List<Vector2Int>> OutputLanes(Vector2Int start,HashSet<Vector2Int> blocked,int minimum,int limit)
    {
        var paths=new List<List<Vector2Int>>();
        if(!InBounds(start)||blocked.Contains(start))return paths;
        var path=new List<Vector2Int>{start};
        void Explore(Vector2Int at)
        {
            if(at==corePos)
            {
                if(path.Count>=minimum)paths.Add(new List<Vector2Int>(path));
                return;
            }
            if(path.Count+Mathf.Abs(at.x-corePos.x)+Mathf.Abs(at.y-corePos.y)>limit)return;
            foreach(var direction in DIRS)
            {
                var next=at+direction;
                if(!InBounds(next)||blocked.Contains(next)||path.Contains(next))continue;
                path.Add(next);
                Explore(next);
                path.RemoveAt(path.Count-1);
            }
        }
        Explore(start);
        return paths;
    }

    private bool InBounds(Vector2Int pos)=>pos.x>=0&&pos.x<columns&&pos.y>=0&&pos.y<rows;

    private bool HasFaultConnection()
    {
        if(shortTriggered)return false;
        for(int i=0;i<faultLane.Count-1;i++)
        {
            int d=Array.IndexOf(DIRS,faultLane[i+1]-faultLane[i]);
            if(d<0||!CanConnect(faultLane[i],d))return false;
        }
        return faultLane.Count>=6;
    }

    private void TriggerShortCircuit()
    {
        shortTriggered=true;
        faultFlowing=false;
        shortRecoverUntil=elapsed+.48f;
        currentCharge=stableCharge=qualifiedTime=faultTime=0f;

        // Choose the failing wire plus its closest active neighbors along
        // this route. Endpoint terminals and the separate clean lane are safe.
        int center=faultLane.IndexOf(faultWire);
        int damage=Mathf.Min(faultLane.Count-2,3+((center+corePos.x+faultWire.y)%2));
        for(int radius=0;radius<faultLane.Count&&burntWires.Count<damage;radius++)
        {
            BurnAt(center-radius);
            if(burntWires.Count<damage)BurnAt(center+radius);
        }

        void BurnAt(int at)
        {
            if(at<=0||at>=faultLane.Count-1)return;
            var pos=faultLane[at];
            if(!burntWires.Add(pos))return;
            var tile=grid[pos.x,pos.y];
            tile.MarkBurnt(requirementText!=null?requirementText.font:null);
            tile.Pulse(1.10f,.24f);
        }
        if(coreTile!=null)coreTile.Pulse(1.11f,.28f);
    }

    private List<Vector2Int> FindPath(Vector2Int start, Vector2Int end, HashSet<Vector2Int> blocked)
    {
        Queue<List<Vector2Int>> queue = new Queue<List<Vector2Int>>();
        HashSet<Vector2Int> visited = new HashSet<Vector2Int>();

        if (start.x<0 || start.x>=columns || start.y<0 || start.y>=rows ||
            end.x<0 || end.x>=columns || end.y<0 || end.y>=rows) return null;
        queue.Enqueue(new List<Vector2Int> { start });
        visited.Add(start);

        while (queue.Count > 0)
        {
            var path = queue.Dequeue();
            Vector2Int curr = path[path.Count - 1];
            if (curr == end) return path;

            foreach (var d in DIRS)
            {
                Vector2Int next = curr + d;
                if (next.x < 0 || next.x >= columns || next.y < 0 || next.y >= rows) continue;
                if (blocked.Contains(next) && next != end) continue;
                if (visited.Contains(next)) continue;

                visited.Add(next);
                var newPath = new List<Vector2Int>(path) { next };
                queue.Enqueue(newPath);
            }
        }
        return null;
    }

    private void BuildPathWires(List<Vector2Int> path, int[,] type, int[,] solRot, bool isSolution,bool isFault=false)
    {
        if (path == null || path.Count < 3) return;

        for (int i = 1; i < path.Count - 1; i++)
        {
            Vector2Int curr = path[i];
            if (!isSolution && (isSolutionTile[curr.x, curr.y] || (!isFault && faultWires.Contains(curr)))) continue;

            Vector2Int prev = path[i - 1];
            Vector2Int next = path[i + 1];

            Vector2Int dirPrev = prev - curr;
            Vector2Int dirNext = next - curr;

            if (dirPrev.x == 0 && dirNext.x == 0)
            {
                // The straight sprite is authored horizontally; 90 degrees is vertical.
                type[curr.x, curr.y] = WIRE_STRAIGHT;
                solRot[curr.x, curr.y] = 90;
            }
            else if (dirPrev.y == 0 && dirNext.y == 0)
            {
                type[curr.x, curr.y] = WIRE_STRAIGHT;
                solRot[curr.x, curr.y] = 0;
            }
            else
            {
                type[curr.x, curr.y] = WIRE_CORNER;
                // The corner sprite is authored with left + bottom ports at 0 degrees.
                if (dirPrev.x == -1 && dirNext.y == -1) solRot[curr.x, curr.y] = 270; // Top-left
                else if (dirPrev.x == 1 && dirNext.y == -1) solRot[curr.x, curr.y] = 180; // Top-right
                else if (dirPrev.x == 1 && dirNext.y == 1) solRot[curr.x, curr.y] = 90; // Bottom-right
                else if (dirPrev.x == -1 && dirNext.y == 1) solRot[curr.x, curr.y] = 0; // Bottom-left
                else if (dirPrev.y == -1 && dirNext.x == 1) solRot[curr.x, curr.y] = 180; // Top-right (alt)
                else if (dirPrev.y == 1 && dirNext.x == 1) solRot[curr.x, curr.y] = 90; // Bottom-right (alt)
                else if (dirPrev.y == 1 && dirNext.x == -1) solRot[curr.x, curr.y] = 0; // Bottom-left (alt)
                else if (dirPrev.y == -1 && dirNext.x == -1) solRot[curr.x, curr.y] = 270; // Top-left (alt)
            }
            if (isSolution) isSolutionTile[curr.x, curr.y] = true;
        }
    }

    private void ComputeTargetRotations(int[,] solRot)
    {
        targetRot = new int[columns, rows];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
                targetRot[x, y] = solRot[x, y];
    }

    private void ApplyTileSprite(CircuitScrambleTile tile, int type, int x, int y)
    {
        switch (type)
        {
            case WIRE_STRAIGHT:
                tile.SetSprite(straightSprite);
                break;
            case WIRE_CORNER:
                tile.SetSprite(cornerSprite);
                break;
            case SOURCE:
                tile.SetSprite(sourceSprite);
                break;
            case GATE:
                var gp=new Vector2Int(x,y);
                tile.SetSprite(gp==correctGatePos ? (gateIsAnd?andGateSprite:xorGateSprite) :
                    gp==relayGatePos ? xorGateSprite : andGateSprite);
                break;
            case WIRE_SPLITTER:
            case WIRE_CROSS:
                tile.SetSprite(null);
                break;
            case CORE:
                tile.SetSprite(coreSprite);
                break;
            default:
                tile.SetSprite(straightSprite);
                break;
        }
    }

    private int GetPortMask(CircuitScrambleTile tile)
    {
        if (tile == null || burntWires.Contains(new Vector2Int(tile.x,tile.y))) return 0;

        if(tile.type==SOURCE || tile.type==GATE || tile.type==CORE)
            return StaticPorts(new Vector2Int(tile.x,tile.y),tile.type);

        int rotation = ((tile.rotation / 90) % 4 + 4) % 4;
        if (tile.type == WIRE_STRAIGHT)
            return rotation % 2 == 0
                ? (int)(Port.Left | Port.Right)
                : (int)(Port.Top | Port.Bottom);

        if(tile.type==WIRE_CROSS)return 15;
        if(tile.type==WIRE_SPLITTER)
        {
            // Match the positive UI-Z rotation: right turns toward top.
            int bits=11;
            for(int n=0;n<rotation;n++)bits=(bits>>1)|((bits&1)<<3);
            return bits;
        }
        if (tile.type == WIRE_CORNER)
        {
            // The authored corner sprite starts with left + bottom ports.
            // Positive Unity Z rotation advances clockwise on the UI grid.
            switch (rotation)
            {
                case 0: return (int)(Port.Bottom | Port.Left);
                case 1: return (int)(Port.Right | Port.Bottom);
                case 2: return (int)(Port.Top | Port.Right);
                default: return (int)(Port.Top | Port.Left);
            }
        }

        return 0;
    }

    private int StaticPorts(Vector2Int pos,int type)
    {
        if(type==SOURCE)return 14; // fixed emitters are on the top edge
        if(type==CORE)return 15;
        if(type==GATE)
            return pos==correctGatePos
                ? (1<<0)|(1<<3)|(1<<correctOutputDirection)|(1<<faultOutputDirection) : 15;
        return 0;
    }

    private bool HasPort(Vector2Int position, int direction)
    {
        if (position.x < 0 || position.x >= columns || position.y < 0 || position.y >= rows)
            return false;
        CircuitScrambleTile tile = grid[position.x, position.y];
        return tile != null && (GetPortMask(tile) & (1 << direction)) != 0;
    }

    private bool CanConnect(Vector2Int position, int direction)
    {
        Vector2Int next = position + DIRS[direction];
        return HasPort(position, direction) && HasPort(next, (direction + 2) % 4);
    }

    private HashSet<Vector2Int> FloodConnected(Vector2Int start, bool stopAtGates = true)
    {
        HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
        if (start.x < 0 || start.x >= columns || start.y < 0 || start.y >= rows ||
            grid[start.x, start.y] == null)
            return visited;

        Queue<Vector2Int> queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        visited.Add(start);

        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();
            CircuitScrambleTile currentTile = grid[current.x, current.y];
            if (currentTile == null || currentTile.type == CORE ||
                (current != start && currentTile.type==SOURCE) ||
                (stopAtGates && currentTile.type == GATE))
                continue;

            for (int direction = 0; direction < DIRS.Length; direction++)
            {
                if (!CanConnect(current, direction)) continue;

                Vector2Int next = current + DIRS[direction];
                if (!visited.Add(next)) continue;

                CircuitScrambleTile nextTile = grid[next.x, next.y];
                if (nextTile != null && nextTile.type != CORE &&
                    (!stopAtGates || nextTile.type != GATE))
                    queue.Enqueue(next);
            }
        }

        return visited;
    }

    private bool IsInputConnected(HashSet<Vector2Int> powered, Vector2Int gate, int gateToInputDirection)
    {
        Vector2Int input = gate + DIRS[gateToInputDirection];
        return powered.Contains(input) && CanConnect(gate, gateToInputDirection);
    }

    private bool GateOutputReachesCore(Vector2Int gate, int outputDirection)
    {
        if (!CanConnect(gate, outputDirection)) return false;
        Vector2Int firstWire = gate + DIRS[outputDirection];
        return FloodConnected(firstWire).Contains(corePos);
    }

    private void PrepareLayout()
    {
        // Keep explanatory chrome close to the puzzle so the live arena can
        // scale the actual conductors rather than black prefab margins.
        tileSpacing=Mathf.Max(tileSpacing,98f);
        var title=transform.Find("Title") as RectTransform;
        if(title!=null) title.anchoredPosition=new Vector2(0,365);
        if(requirementText!=null)
        {
            requirementText.rectTransform.anchoredPosition=new Vector2(0,318);
            requirementText.rectTransform.sizeDelta=new Vector2(800,56);
            requirementText.enableAutoSizing=true;
            requirementText.fontSizeMin=22;requirementText.fontSizeMax=40;
        }
        if(calibrationText!=null)
        {
            calibrationText.rectTransform.anchoredPosition=new Vector2(0,-350);
            calibrationText.rectTransform.sizeDelta=new Vector2(750,46);
            calibrationText.enableAutoSizing=true;
            calibrationText.fontSizeMin=22;calibrationText.fontSizeMax=36;
        }
    }

    private void RefreshGateLabels()
    {
        var tile=grid[correctGatePos.x,correctGatePos.y];
        if(tile==null)return;
        tile.SetSprite(gateIsAnd?andGateSprite:xorGateSprite);
        tile.SetLabel(gateIsAnd?"AND":"XOR",requirementText!=null?requirementText.font:null);
        tile.Pulse(1.1f,.25f);
    }

    private bool GateInputs(Vector2Int gate,HashSet<Vector2Int> fromA,HashSet<Vector2Int> fromB,
        out bool a,out bool b)
    {
        a=IsInputConnected(fromA,gate,3);
        b=IsInputConnected(fromB,gate,0);
        return a||b;
    }

    private static string Status(bool on)=>on?"ON":"OFF";

    private bool GateAccepts(HashSet<Vector2Int> a,HashSet<Vector2Int> b,
        out bool feedA,out bool feedB,out bool xor)
    {
        bool leftA=IsInputConnected(a,correctGatePos,3);
        bool topA=IsInputConnected(a,correctGatePos,0);
        bool leftB=IsInputConnected(b,correctGatePos,3);
        bool topB=IsInputConnected(b,correctGatePos,0);
        feedA=leftA||topA;feedB=leftB||topB;
        xor=(leftA&&!feedB)||(topB&&!feedA);
        return leftA&&topB;
    }

    private void UpdatePowerFlow(){UpdatePowerFlow(0f,0f);}

    private void UpdatePowerFlow(float delta,float chargeDelta)
    {
        if(grid==null || traps==null)return;
        // Independent source labels prevent a shared branch from counting the
        // wrong side of the logic gate. Unpowered outputs never glow cyan.
        var fromA=FloodConnected(srcAPos);
        var fromB=FloodConnected(srcBPos);
        var powered=new HashSet<Vector2Int>(fromA);powered.UnionWith(fromB);
        // Named terminals still have to be fed correctly. For XOR also
        // count each distinct source reaching either input: a splitter can
        // put A and B on one input even when the other socket is open.
        bool and=GateAccepts(fromA,fromB,out bool feedA,out bool feedB,out bool xor);
        bool accepts=gateIsAnd?and:xor;
        bool faultConnected=HasFaultConnection();
        faultFlowing=accepts&&faultConnected;
        if(!faultFlowing)faultTime=0f;
        if(faultFlowing && faultTime>=ShortIgnitionSeconds && CanAcceptInput())
        {
            TriggerShortCircuit();
            UpdatePowerFlow(0f,0f);
            return;
        }

        var outputCircuit=OutputReaches(correctOutputDirection);
        // A complete alternate route is physically linked and gets current
        // before it fails; a disconnected alternate still shows its live prefix.
        var alternateCircuit=OutputReaches(faultOutputDirection);
        bool output=outputCircuit.Contains(corePos);
        bool anyLink=output || alternateCircuit.Contains(corePos);
        PoweredCouplerCount=0;
        if(accepts)
        {
            powered.UnionWith(outputCircuit);
            powered.UnionWith(alternateCircuit);
            foreach(var coupler in calibrationCouplers)
                if(outputCircuit.Contains(coupler))PoweredCouplerCount++;
        }

        GateInputs(overchargeGatePos,fromA,fromB,out bool oa,out bool ob);
        GateInputs(relayGatePos,fromA,fromB,out bool ra,out bool rb);
        bool wrongToCore=GateOutputReachesCore(overchargeGatePos,1)||GateOutputReachesCore(overchargeGatePos,2);
        bool relayToCore=GateOutputReachesCore(relayGatePos,1)||GateOutputReachesCore(relayGatePos,2);

        // A surge cooks only that branch; a backdraft interrupts charge.
        // Relay visibly caps progress, but none of the decoys can win a board.
        traps.Evaluate(oa,ob,wrongToCore,ra&&rb&&relayToCore,delta);
        relayActive=traps.RelayActive;
        var coreInput=accepts&&output&&PoweredCouplerCount==calibrationCouplers.Count;
        IsCurrentlySatisfied=coreInput&&!faultFlowing&&elapsed>=shortRecoverUntil&&!relayActive&&!traps.IsExploding;
        if(IsCurrentlySatisfied&&CanAcceptInput()) stableCharge+=chargeDelta;
        else stableCharge=qualifiedTime=0f;
        currentCharge=IsCurrentlySatisfied?Mathf.Clamp01(stableCharge/ChargeSeconds):0f;

        var progressFrames=coreChargeFrames;
        foreach(var tile in tiles)
        {
            if(tile==null)continue;
            var pos=new Vector2Int(tile.x,tile.y);
            bool live=powered.Contains(pos);
            Color color=live?ColorPowered:ColorInactive;
            Sprite[] flow=null;
            if(tile.type==WIRE_STRAIGHT||tile.type==WIRE_CROSS||tile.type==WIRE_SPLITTER)
                flow=straightFlowFrames;
            else if(tile.type==WIRE_CORNER)flow=cornerFlowFrames;
            else if(tile.type==SOURCE)
            {
                live=true; color=pos==srcAPos?ColorPowered:new Color(.91f,.64f,1f);flow=sourcePulseFrames;
            }
            else if(tile.type==GATE)
            {
                live=pos==correctGatePos?accepts:pos==relayGatePos?relayActive:traps.IsTrapActive("surge");
                color=pos==correctGatePos?(live?ColorSolved:new Color(1f,.85f,.4f)):
                      live?ColorTrap:new Color(.65f,.45f,.43f);
            }
            else if(tile.type==CORE)
            {
                live=false; color=IsCurrentlySatisfied?ColorSolved:Color.white;
                if(progressFrames!=null&&progressFrames.Length>0)
                    tile.SetSprite(progressFrames[Mathf.FloorToInt(currentCharge*(progressFrames.Length-1))]);
                tile.SetLabel($"{CoreChargePercent}%",requirementText!=null?requirementText.font:null);
            }
            tile.ShowPower(live,color,flow);
            if(calibrationCouplers.Contains(pos))
                tile.SetCalibrationPowered(accepts&&outputCircuit.Contains(pos));
        }
        if(calibrationSlider!=null)calibrationSlider.value=currentCharge;
        if(calibrationText!=null)
        {
            string warn=traps.IsExploding?"SURGE LOCK":relayActive?"RELAY DRAIN":"";
            if(warn.Length==0 && !gateIsAnd && feedA && feedB)warn="BOTH LIVE";
            else if(warn.Length==0 && !gateIsAnd && (feedA||feedB) && !accepts)warn="WRONG PORT";
            if(shortTriggered&&!IsCurrentlySatisfied&&warn.Length==0)warn=$"SHORT: {BurntWireCount} BURNT. REROUTE";
            else if(warn.Length==0&&!IsCurrentlySatisfied&&anyLink)warn="LINKED";
            string calibrate=calibrationCouplers.Count>0?$" | CAL {PoweredCouplerCount}/{calibrationCouplers.Count}":"";
            calibrationText.text=$"A {Status(feedA)}  B {Status(feedB)} | CORE {CoreChargePercent}%{calibrate}"+
                (warn.Length>0?$" | {warn}":"");
            calibrationText.color=traps.IsExploding||relayActive||(shortTriggered&&!IsCurrentlySatisfied)?
                new Color(1f,.47f,.32f):IsCurrentlySatisfied?ColorSolved:Color.white;
        }
        int second=ruleSwitchSeconds>0f&&!switchedRule?Mathf.CeilToInt(ruleSwitchSeconds-elapsed):-1;
        if(requirementText!=null && second!=lastStatus)
        {
            lastStatus=second;
            string rule=gateIsAnd?"AND: CONNECT BOTH SOURCES":"XOR: CONNECT EXACTLY ONE SOURCE";
            if(calibrationCouplers.Count>0)rule+=" + CAL";
            requirementText.text=second>=0?$"{rule}  |  SWITCH IN {second}s":rule;
        }
        if(IsCurrentlySatisfied && CoreChargePercent==100 && CanAcceptInput())Solve();
    }

    private HashSet<Vector2Int> OutputReaches(int direction)=>CanConnect(correctGatePos,direction)
        ? FloodConnected(correctGatePos+DIRS[direction]) : new HashSet<Vector2Int>();

    private int BreakSourceRotation(Vector2Int cut,Vector2Int source)
    {
        int direction=Array.IndexOf(DIRS,source-cut);
        int target=targetRot[cut.x,cut.y];
        var tile=grid[cut.x,cut.y];
        int before=tile.rotation;
        for(int step=1;step<4;step++)
        {
            int test=(target+step*90)%360;
            tile.SetRotation(test);
            if((GetPortMask(tile)&(1<<direction))==0){tile.SetRotation(before);return test;}
        }
        tile.SetRotation(before);
        return (target+90)%360;
    }

    private void CloseOpeningSource(Vector2Int source)
    {
        for(int d=0;d<DIRS.Length;d++)
        {
            if(!HasPort(source,d))continue;
            var wire=source+DIRS[d];
            if(wire.x<0 || wire.x>=columns || wire.y<0 || wire.y>=rows)continue;
            CloseOpeningContact(wire,(d+2)%4);
        }
    }

    private void CloseOpeningContact(Vector2Int at,int towardTerminal)
    {
        var tile=grid[at.x,at.y];
        if(tile==null || !rotatable[at.x,at.y])return;
        int rotation=tile.rotation;
        for(int turn=0;turn<4;turn++)
        {
            tile.rotation=(rotation+turn*90)%360;
            if((GetPortMask(tile)&(1<<towardTerminal))!=0)continue;
            tile.SetRotation(tile.rotation);
            return;
        }
        tile.rotation=rotation;
    }

    // Conservative opening audit: deliberately ignores decoy lockouts. If
    // even bare connectivity fails, a trap cannot create an early solution.
    public bool CanWinFromOpeningInOneTurn()
    {
        if(grid==null)return false;
        if(OpeningRouteCanWin())return true;
        foreach(var tile in tiles)
        {
            if(tile==null || !rotatable[tile.x,tile.y])continue;
            int rotation=tile.rotation;
            tile.rotation=(rotation+90)%360;
            bool wins=OpeningRouteCanWin();
            tile.rotation=rotation;
            if(wins)return true;
        }
        return false;
    }

    private bool OpeningRouteCanWin()
    {
        if(!GateOutputReachesCore(correctGatePos,correctOutputDirection))return false;
        if(calibrationCouplers.Count>0)
        {
            var route=FloodConnected(correctGatePos+DIRS[correctOutputDirection]);
            foreach(var c in calibrationCouplers)if(!route.Contains(c))return false;
        }
        var a=FloodConnected(srcAPos);
        var b=FloodConnected(srcBPos);
        bool and=GateAccepts(a,b,out _,out _,out bool xor);
        return and || xor;
    }

    private void ScrambleWires()
    {
        // Randomly rotate all rotatable wires
        foreach (var tile in tiles)
        {
            if (rotatable[tile.x, tile.y])
            {
                int randomRotation = rng.Next(0, 4) * 90; // 0, 90, 180, or 270 degrees
                tile.SetRotation(randomRotation);
            }
        }
    }

    public override void AutoSolveChunk()
    {
        if (isSolved || isTimedOut || !CanAcceptInput()) return;

        if(grid==null||traps.IsExploding||elapsed<shortRecoverUntil)return;
        // Leave a fully live short to trip normally; otherwise isolate the
        // optional outlet before manipulating the guaranteed recovery lane.
        if(faultFlowing)return;
        var faultOutlet=correctGatePos+DIRS[faultOutputDirection];
        if(CanConnect(correctGatePos,faultOutputDirection))
        {
            var wire=grid[faultOutlet.x,faultOutlet.y];
            wire.SetRotation(BreakSourceRotation(faultOutlet,correctGatePos));
            UpdatePowerFlow();
            return;
        }
        // Isolate the inactive source first under XOR so the transition
        // from a completed AND layout cannot leak a false charge.
        if(!gateIsAnd)
        {
            Vector2Int cut=xorUsesSourceA?xorCutB:xorCutA;
            int target=BreakSourceRotation(cut,xorUsesSourceA?srcBPos:srcAPos);
            var cutTile=grid[cut.x,cut.y];
            if(cutTile.rotation!=target){cutTile.SetRotation(target);UpdatePowerFlow();return;}
        }
        if(!gateIsAnd)
        {
            Vector2Int off=xorUsesSourceA?srcBPos:srcAPos;
            Vector2Int cut=xorUsesSourceA?xorCutB:xorCutA;
            for(int dir=0;dir<4;dir++)
            {
                Vector2Int p=off+DIRS[dir];
                if(p.x<0||p.x>=columns||p.y<0||p.y>=rows||p==cut||
                   isSolutionTile[p.x,p.y]||!rotatable[p.x,p.y]||!CanConnect(off,dir))continue;
                var t=grid[p.x,p.y];t.SetRotation(BreakSourceRotation(p,off));UpdatePowerFlow();return;
            }
        }
        if(relayActive)
        {
            // A live decoy route is optional: break a non-solution contact.
            for(int dir=0;dir<4;dir++)
            {
                Vector2Int p=relayGatePos+DIRS[dir];
                if(p.x<0||p.x>=columns||p.y<0||p.y>=rows||
                   isSolutionTile[p.x,p.y]||!rotatable[p.x,p.y]||!CanConnect(relayGatePos,dir))continue;
                var t=grid[p.x,p.y];
                if(t.type==WIRE_CROSS)continue;
                t.SetRotation(BreakSourceRotation(p,relayGatePos));UpdatePowerFlow();return;
            }
        }
        foreach (var tile in tiles)
        {
            if (tile == null || !rotatable[tile.x, tile.y] ||
                !isSolutionTile[tile.x, tile.y])
                continue;

            Vector2Int p=new Vector2Int(tile.x,tile.y);
            if(!gateIsAnd && p==(xorUsesSourceA?xorCutB:xorCutA))continue;
            int target = targetRot[tile.x, tile.y];
            if (tile.rotation == target) continue;

            tile.SetRotation(target);
            UpdatePowerFlow();
            return;
        }

        UpdatePowerFlow();
    }

    private void OnTileClicked(UITile tile)
    {
        var circuitTile = tile as CircuitScrambleTile;
        if (circuitTile == null) return;

        if (!CanAcceptInput() || traps==null || traps.IsExploding || elapsed<shortRecoverUntil ||
            burntWires.Contains(new Vector2Int(circuitTile.x,circuitTile.y))) return;
        circuitTile.Rotate();
        if (AudioManager.Instance != null && GameState.Instance != null)
            AudioManager.Instance.PlaySfx(GameState.Instance.sfxPuzzleRotate, 0.5f);
        UpdatePowerFlow();
    }


}