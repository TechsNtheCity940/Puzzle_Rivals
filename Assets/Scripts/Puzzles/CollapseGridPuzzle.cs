using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Role = CollapseTowerPlan.Role;
using Result = CollapseTowerPlan.Result;

public sealed class CollapseGridPuzzle : BasePuzzle
{
    // Keep the prefab's old serialized references; the new tower uses authored Resources sprites.
    public Sprite[] normalFrames, coreFrames, criticalFrames, braceFrames, removeFrames, collapseFrames;
    public TMP_Text progressText, instructionText;
    public int columns = 12, rows = 14;
    public GameObject tilePrefab;
    public RectTransform gridContainer;
    public float tileSpacing = 71f;

    private const float ScanTime = 1.33f;
    public const float CollapsePresentationTime = 1.16f;
    private static readonly float[] ScanFrameTime = { 0, .32f, .48f, .64f, .80f, .96f, 1.12f, 1.27f };
    private static readonly float[] RevealLine = { 1355, 1225, 1027, 814, 599, 379, 253, 0 };
    private static readonly Dictionary<string, Sprite> Art = new();
    private static readonly Vector2 TowerSize = new(1161, 1355);
    private static readonly Color CutAccent = new(.71f, .98f, 1f);
    private static readonly Color BearingAccent = new(.67f, .75f, .85f);
    private static readonly Color WarningAccent = new(1f, .69f, .18f);
    private static readonly Color GoldAccent = new(1f, .92f, .61f);

    private sealed class TileVisual
    {
        public GridTile tile;
        public TMP_Text mark;
        public Image edge;
        public CanvasGroup visibility;
        public float effectTime = -2f;
        public Result effect;
    }
    private RectTransform towerRoot;
    private Image shell, debris;
    private RectTransform tileLayer;
    private TileVisual[,] views;
    private readonly List<Vector2Int> occupied = new();
    private float scan, collapse;
    private int scanFrame;
    private string lastSignature;
    private bool ending;
    private TileVisual finalEffect;
    public CollapseTowerPlan Board { get; private set; }
    public bool IsRevealed => scan >= ScanTime;
    public bool IsDemolitionFailure => ending && isTimedOut;
    public string TowerGuide { get; private set; }
    public string TowerStatus { get; private set; }

    protected override void BuildBoard()
    {
        if (towerRoot != null)
        {
            towerRoot.gameObject.SetActive(false);
            Destroy(towerRoot.gameObject);
        }
        if (TryGetComponent<Image>(out var chrome)) chrome.raycastTarget = false;
        columns = CollapseTowerPlan.Width;
        rows = CollapseTowerPlan.Height;
        do { Board = CollapseTowerPlan.Generate(difficulty, rng); } while (Board.Signature() == lastSignature);
        lastSignature = Board.Signature();
        occupied.Clear();
        views = new TileVisual[columns, rows];
        scan = 0;
        collapse = 0;
        ending = false;
        finalEffect = null;
        scanFrame = 0;
        towerRoot = RectAt(gridContainer, "DemolitionTower", Vector2.zero, TowerSize);
        shell = Picture(towerRoot, "TowerFacade", Vector2.zero, TowerSize, SpriteFor("scan0"));
        tileLayer = RectAt(towerRoot, "LiveCore", Vector2.zero, TowerSize);
        debris = Picture(towerRoot, "JointBurst", Vector2.zero, new Vector2(248f, 248f), null);
        debris.gameObject.SetActive(false);

        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            var p = new Vector2Int(x, y);
            var node = Board.At(p);
            if (node == null) continue;
            occupied.Add(p);
            BuildTile(p, node.role);
        }
        // One stable hit surface sits above the art. Animated Image and
        // CanvasGroup changes on individual blocks never move the input grid.
        var center = (CellPosition(Vector2Int.zero) + CellPosition(new Vector2Int(columns-1, rows-1))) * .5f;
        var input = Picture(towerRoot, "DemolitionInput", center, new Vector2(72.05f * columns, 70.9f * rows), null);
        input.color = Color.clear;
        input.canvasRenderer.cullTransparentMesh = false;
        input.raycastTarget = true;
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        entry.callback.AddListener(evt =>
        {
            if (evt is not PointerEventData pointer || pointer.button != PointerEventData.InputButton.Left) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(towerRoot, pointer.position,
                pointer.pressEventCamera, out var local)) return;
            var origin = CellPosition(Vector2Int.zero);
            var p = new Vector2Int(Mathf.RoundToInt((local.x - origin.x) / 72.05f),
                Mathf.RoundToInt((origin.y - local.y) / 70.9f));
            if (p.x >= 0 && p.x < columns && p.y >= 0 && p.y < rows && views[p.x, p.y] != null)
                HandleTile(views[p.x, p.y].tile);
        });
        input.gameObject.AddComponent<EventTrigger>().triggers.Add(entry);
        RefreshReadout();
    }

    private void BuildTile(Vector2Int p, Role role)
    {
        var go = Instantiate(tilePrefab, tileLayer);
        go.name = $"{role}_{p.x}_{p.y}";
        var tile = go.GetComponent<GridTile>();
        var oldAnimator = go.GetComponent<UISpriteSheetAnimator>();
        if (oldAnimator != null) oldAnimator.enabled = false;
        tile.Init(p.x, p.y, (int)role);
        tile.OnClicked += HandleTile;
        var rt = (RectTransform)go.transform;
        Center(rt, CellPosition(p), new Vector2(58f, 57f));
        tile.Image.type = Image.Type.Simple;
        var colors = tile.GetComponent<Selectable>();
        if (colors != null) colors.transition = Selectable.Transition.None;
        tile.Image.color = role == Role.Frame ? new Color(.34f, .43f, .50f, 1f) : Color.white;
        tile.Image.raycastTarget = false;

        var visibility = go.AddComponent<CanvasGroup>();
        visibility.alpha = 0f;
        visibility.blocksRaycasts = false;
        var edge = Picture(rt, "PressureHalo", Vector2.zero, new Vector2(60, 58), null);
        edge.gameObject.SetActive(false);
        var mark = RectAt(rt, "TileMark", Vector2.zero, new Vector2(57, 51)).gameObject.AddComponent<TextMeshProUGUI>();
        if (progressText != null && progressText.font != null) mark.font = progressText.font;
        mark.fontSize = 29f;
        mark.fontStyle = FontStyles.Bold;
        mark.alignment = TextAlignmentOptions.Center;
        mark.raycastTarget = false;
        var view = new TileVisual { tile = tile, mark = mark, edge = edge, visibility = visibility };
        views[p.x, p.y] = view;
        DrawTile(p, view);
    }

    protected override void Update()
    {
        bool frozen = freezeTimer > 0f;
        base.Update();
        if (Board == null || shell == null) return;
        float dt = Time.deltaTime;
        if (ending)
        {
            PaintCollapse(dt);
            return;
        }
        if (!isRunning || isSolved || isTimedOut || frozen) return;

        if (!IsRevealed)
        {
            scan += dt;
            int next = scanFrame;
            while (next < ScanFrameTime.Length - 1 && scan >= ScanFrameTime[next + 1]) next++;
            if (next != scanFrame || IsRevealed)
            {
                scanFrame = next;
                shell.sprite = SpriteFor(IsRevealed ? "empty" : $"scan{scanFrame}");
                foreach (var p in occupied)
                {
                    var v = views[p.x, p.y];
                    v.visibility.alpha = 283f + 70.9f * p.y - 27f > RevealLine[scanFrame] ? 1 : 0;

                }
            }
        }
        else if (Board.Advance(dt) == Result.Overloaded)
        {
            Complete(false, "SUPPORT FAILED", Board.FailureSite);
            return;
        }
        foreach (var p in occupied)
        {
            var v = views[p.x, p.y];
            if (v.visibility.alpha == 0) continue;
            var cell = Board.At(p);
            if (!cell.UnderLoad && (v.effectTime < 0f || v.effectTime >= .31f)) continue;
            v.effectTime += dt;
            DrawTile(p, v);
        }
        RefreshReadout();
    }

    protected override void OnTimerTick(float normalized, float remaining)
    {
        if (remaining <= 0f) FailFromFuse();
    }

    // The arena may own a separate fuse. Both time limits use the same failure presentation.
    public void FailFromFuse()
    {
        if (!ending && IsRunning) Complete(false, "FUSE EXPIRED", null);
    }

    private void HandleTile(UITile input)
    {
        if (!CanAcceptInput() || !IsRevealed || ending || input is not GridTile tile) return;
        var view = views[tile.x, tile.y];
        if (view?.tile != tile) return;
        Apply(new Vector2Int(tile.x, tile.y));
    }

    private void Apply(Vector2Int p)
    {
        var node = Board.At(p);
        bool wasCut = node?.role == Role.Cut;
        var result = Board.Apply(p);
        if (result == Result.Cut || result == Result.Braced || result == Result.Cleared)
        {
            var view = views[p.x, p.y];
            view.effect = wasCut ? Result.Cut : Result.Braced;
            view.effectTime = 0f;
            DrawTile(p, view);
            PlayRotateSound();
            if (result == Result.Cleared)
            {
                finalEffect = view;
                Complete(true, "CONTROLLED DEMOLITION", null);
            }
        }
        else if (result == Result.HitCore || result == Result.LostBearing || result == Result.Overloaded)
            Complete(false, result == Result.HitCore ? "GOLD CORE STRUCK" :
                result == Result.LostBearing ? "LOAD PATH SEVERED" : "SUPPORT FAILED", Board.FailureSite);
        RefreshReadout();
    }

    private void Complete(bool passed, string message, Vector2Int? failedAt)
    {
        if (ending || isSolved || isTimedOut) return;
        ending = true;
        collapse = 0f;
        TowerGuide = passed ? "Gold cores held through the final brace." : "The tower came down before it was safe.";
        TowerStatus = message;
        if (failedAt.HasValue)
        {
            debris.rectTransform.anchoredPosition = CellPosition(failedAt.Value);
            debris.sprite = SpriteFor("burst0");
            debris.gameObject.SetActive(true);
        }
        SyncPrefabText();
        // Latch on the accepted input, not when the cosmetic sequence ends.
        if (passed) Solve();
        else TimeOut();
    }

    private void PaintCollapse(float dt)
    {
        collapse += dt;
        if (debris.gameObject.activeSelf)
        {
            debris.sprite = SpriteFor($"burst{Mathf.Min(5, (int)(collapse * 25f))}");
            if (collapse >= .24f) debris.gameObject.SetActive(false);
        }
        if (collapse < .16f)
        {
            if (finalEffect != null)
            {
                finalEffect.effectTime += dt;
                DrawTile(new Vector2Int(finalEffect.tile.x, finalEffect.tile.y), finalEffect);
            }
            return;
        }
        tileLayer.gameObject.SetActive(false);
        shell.sprite = SpriteFor($"fall{Mathf.Min(7, (int)((collapse - .16f) * 9.7f))}");
    }

    private void DrawTile(Vector2Int p, TileVisual v)
    {
        var cell = Board.At(p);
        if (cell.removed && v.effectTime >= .25f)
        {
            if (v.tile.gameObject.activeSelf) v.tile.gameObject.SetActive(false);
            return;
        }
        string art, mark = "";
        Color ink = Color.white;
        float phase = Time.time;
        v.edge.gameObject.SetActive(cell.UnderLoad);
        if (cell.removed)
        {
            art = $"remove{Mathf.Clamp((int)(v.effectTime * 24f), 0, 5)}";
        }
        else if (cell.UnderLoad)
        {
            float fraction = Mathf.Clamp01(cell.durability / Board.warningTime);
            art = $"crack{Mathf.Clamp((int)((1f - fraction) * 7.99f), 0, 7)}";
            mark = "!" + Mathf.CeilToInt(cell.durability);
            ink = WarningAccent;
            v.edge.sprite = SpriteFor("warning");
            v.edge.color = new Color(1f, .83f, .72f, .12f + .29f * (.5f + .5f * Mathf.Sin(phase * 12f)));
        }
        else switch (cell.role)
        {
            case Role.Cut:
                art = "cut";
                mark = cell.transferTo.Value.x > p.x ? ">" : "<";
                ink = CutAccent;
                break;
            case Role.Core: art = "core"; mark = "G"; ink = GoldAccent; break;
            case Role.Foundation: art = "support"; mark = "="; ink = BearingAccent; break;
            case Role.Frame: art = "support"; break;
            default:
                art = cell.braced ? "reinforced" : "support";
                mark = cell.braced ? "" : cell.essentialJoint ? "+" :
                    cell.bearingBelow.Value.x > p.x ? ">" : cell.bearingBelow.Value.x < p.x ? "<" : "I";
                ink = BearingAccent;
                if (cell.braced && v.effectTime >= 0f && v.effectTime < .30f && v.effect == Result.Braced)
                    art = $"brace{Mathf.Min(5, (int)(v.effectTime * 20f))}";
                break;
        }
        v.tile.Image.sprite = SpriteFor(art);
        if (v.mark.text != mark) v.mark.text = mark;
        v.mark.color = ink;
    }

    private void RefreshReadout()
    {
        if (ending) return;
        TowerGuide = !IsRevealed ? "Scanning the tower. Find the gold cores." :
            "Cut cyan arrows. Tap flashing joints to brace. Keep gold cores intact.";
        TowerStatus = !IsRevealed ? "STRUCTURAL SCAN" :
            $"Cuts left {Board.CutsLeft}   |   Gold cores {Board.cores.Count}   |   Brace alerts {Board.ActiveWarnings}";
        SyncPrefabText();
    }

    private void SyncPrefabText()
    {
        if (instructionText != null && instructionText.text != TowerGuide) instructionText.text = TowerGuide;
        if (progressText != null && progressText.text != TowerStatus) progressText.text = TowerStatus;
    }

    public override void AutoSolveChunk()
    {
        if (!CanAcceptInput() || !IsRevealed || ending || Board == null) return;
        Vector2Int? urgent = null;
        float least = float.PositiveInfinity;
        foreach (var p in Board.joints)
        {
            var joint = Board.At(p);
            if (joint.UnderLoad && joint.durability < least) { least = joint.durability; urgent = p; }
        }
        if (urgent.HasValue) { Apply(urgent.Value); return; }
        foreach (var p in Board.cuts)
            if (!Board.At(p).removed) { Apply(p); return; }
    }

    private static Vector2 CellPosition(Vector2Int p) =>
        new(184f + 72.05f * p.x - .5f * TowerSize.x, .5f * TowerSize.y - (283f + 70.9f * p.y));

    private static Sprite SpriteFor(string key)
    {
        if (!Art.TryGetValue(key, out var sprite)) Art[key] = sprite = Resources.Load<Sprite>("CollapseTower/" + key);
        return sprite;
    }

    private static Image Picture(RectTransform parent, string name, Vector2 position, Vector2 size, Sprite sprite)
    {
        var image = RectAt(parent, name, position, size).gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static RectTransform RectAt(Transform parent, string name, Vector2 position, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        Center(rt, position, size);
        return rt;
    }

    private static void Center(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = position;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        rt.sizeDelta = size;
    }
}

