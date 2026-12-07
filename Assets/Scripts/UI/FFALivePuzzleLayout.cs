using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// The four circles are part of the arena artwork. Layout is mapped to that
// image, not to yesterday's canvas resolution or an individual prefab's scale.
[DisallowMultipleComponent]
public sealed class FFALivePuzzleLayout : MonoBehaviour
{
    static readonly Vector2[] SpawnUV = {
        // Shift the feet slightly outward on each existing circle, keeping
        // the inner edge clear of the widened playable panel.
        new(.242f,.767f), new(.758f,.767f),
        new(.234f,.296f), new(.766f,.296f)
    };
    static readonly Rect BoardUV = Rect.MinMaxRect(.279f,.087f,.721f,.888f);
    readonly Vector3[] corners=new Vector3[4];
    RectTransform arena, canvasRect, boardFrame, designer, stageBody;
    BasePuzzle shownPuzzle;
    TMP_Text boardTitle, boardGuide, boardReadout;
    readonly Dictionary<TMP_Text,bool> hiddenLabels = new();
    Rect measured, playFootprint;
    PuzzleBoardSurface surface;
    PuzzleBoardSurface.Style theme;
    readonly List<PuzzleBoardSurface.Socket> authoredSockets=new();
    readonly List<PuzzleBoardSurface.Socket> scaledSockets=new();
    int remeasureAfterFrame=-1;
    public RectTransform PlayArea => stageBody;
    public Rect LiveContentBounds { get; private set; }
    readonly Dictionary<Image,Color> mutedChrome = new();
    Vector2 lastCanvasSize;
    FFAArenaCharacterController actors;
    GameObject activeBoard;
    public Transform BoardParent => designer;
    public RectTransform BoardFrame => boardFrame;

    public static FFALivePuzzleLayout Bind(Canvas canvas)
    {
        if(canvas==null)return null;
        var actors=canvas.GetComponentInChildren<FFAArenaCharacterController>(true);
        if(actors==null || actors.transform.parent is not RectTransform bg)return null;
        var backdrop=bg.GetComponent<Image>();
        if(backdrop==null || backdrop.sprite==null || backdrop.sprite.name!="arena_ffa_bg")return null;
        var existing=bg.GetComponent<FFALivePuzzleLayout>();
        if(existing!=null)return existing;
        var layout=bg.gameObject.AddComponent<FFALivePuzzleLayout>();
        layout.arena=bg;layout.canvasRect=(RectTransform)canvas.transform;layout.actors=actors;
        layout.Initialize();
        return layout;
    }
    void Initialize()
    {
        boardFrame=CreateRect(arena,"Live Puzzle Frame");
        boardFrame.SetAsFirstSibling(); // players, hands, and their effects render above it
        boardFrame.gameObject.AddComponent<RectMask2D>();
        Box(boardFrame,"FrameFill",new Color32(9,15,24,255),Vector2.zero,Vector2.one,Vector2.zero);
        Color line=new(0.24f,0.64f,0.81f,0.64f);
        Box(boardFrame,"Top rail",line,new Vector2(0,1),Vector2.one,new Vector2(0,3));
        Box(boardFrame,"Bottom rail",line,Vector2.zero,new Vector2(1,0),new Vector2(0,3));
        Box(boardFrame,"Left rail",line,Vector2.zero,new Vector2(0,1),new Vector2(3,0));
        Box(boardFrame,"Right rail",line,new Vector2(1,0),Vector2.one,new Vector2(3,0));
        stageBody=CreateRect(boardFrame,"Playable board area");
        stageBody.anchorMin=Vector2.zero;stageBody.anchorMax=Vector2.one;
        stageBody.offsetMin=new Vector2(9,9);stageBody.offsetMax=new Vector2(-9,-224);
        stageBody.gameObject.AddComponent<RectMask2D>();
        var skin=CreateRect(stageBody,"Solid puzzle surface");
        skin.anchorMin=Vector2.zero;skin.anchorMax=Vector2.one;
        skin.offsetMin=skin.offsetMax=Vector2.zero;
        surface=skin.gameObject.AddComponent<PuzzleBoardSurface>();
        surface.raycastTarget=false;
        var header=CreateRect(boardFrame,"Readable puzzle header");
        header.anchorMin=new Vector2(0,1);header.anchorMax=Vector2.one;
        header.pivot=new Vector2(.5f,1f);header.anchoredPosition=Vector2.zero;
        header.sizeDelta=new Vector2(0,222);
        var plate=header.gameObject.AddComponent<Image>();
        plate.color=new Color32(9,17,28,255);plate.raycastTarget=false;
        boardTitle=MakeText(header,"Puzzle name",72,60,59,8,new Color32(245,250,255,255));
        boardGuide=MakeText(header,"Puzzle instructions",63,46,96,67,new Color32(232,246,255,255));
        boardReadout=MakeText(header,"Puzzle status",55,46,49,169,new Color32(134,227,255,255));
        designer=CreateRect(stageBody,"Authored Puzzle Coordinates");
        Center(designer);
        designer.sizeDelta=new Vector2(1080,1920);
        boardFrame.gameObject.SetActive(false);
        Arrange();
    }
    public void PrepareBoard(){
        if(boardFrame==null)return;
        boardFrame.gameObject.SetActive(true);
        designer.localScale=Vector3.one;
        designer.anchoredPosition=Vector2.zero;
    }
    public void ConfigureBoard(BasePuzzle puzzle)
    {
        if(puzzle is PipePulsePuzzle pipe)
        {
            foreach(var label in pipe.GetComponentsInChildren<TMP_Text>(true)){
                if(label.name=="Title"){
                    label.rectTransform.anchoredPosition=new Vector2(0,365f);
                    label.fontSize=Mathf.Max(46f,label.fontSize);
                }
            }
            if(pipe.reservoirSlider!=null){
                var visual=(RectTransform)pipe.reservoirSlider.transform;
                visual.anchoredPosition=new Vector2(0,-350f);
            }
        }
    }
    public void ShowBoard(GameObject board)
    {
        if(board==null || designer==null)return;
        activeBoard=board;
        shownPuzzle=board.GetComponentInChildren<BasePuzzle>(true);
        BindHeader(board);
        Canvas.ForceUpdateCanvases();
        MuteChrome(board);
        MeasureBoard();
        remeasureAfterFrame=Time.frameCount+1;
    }
    public void ClearBoard()
    {
        foreach(var pair in mutedChrome) if(pair.Key!=null) pair.Key.color=pair.Value;
        mutedChrome.Clear();
        foreach(var pair in hiddenLabels) if(pair.Key!=null) pair.Key.enabled=pair.Value;
        hiddenLabels.Clear();shownPuzzle=null;
        activeBoard=null;remeasureAfterFrame=-1;
        if(boardFrame!=null) boardFrame.gameObject.SetActive(false);
    }
    void LateUpdate(){
        if(canvasRect!=null && (lastCanvasSize-canvasRect.rect.size).sqrMagnitude>1f)
            Arrange();
        // Unity applies deferred destruction and nested layout after the board is
        // built. Remeasure once, not while pieces are sliding or targets respawn.
        if(activeBoard!=null && remeasureAfterFrame>=0 && Time.frameCount>=remeasureAfterFrame){
            remeasureAfterFrame=-1;MeasureBoard();
        }
        if(shownPuzzle!=null) RefreshHeader();
    }
    void Arrange()
    {
        lastCanvasSize=canvasRect.rect.size;
        if(lastCanvasSize.x<25||lastCanvasSize.y<25)return;
        const float aspect=16f/9f;
        float w=Mathf.Min(lastCanvasSize.x*.968f,lastCanvasSize.y*.91f*aspect);
        float h=w/aspect;
        Center(arena);
        arena.sizeDelta=new Vector2(w,h);
        arena.anchoredPosition=new Vector2(0,-lastCanvasSize.y*.025f);
        boardFrame.anchorMin=BoardUV.min; boardFrame.anchorMax=BoardUV.max;
        boardFrame.offsetMin=boardFrame.offsetMax=Vector2.zero;
        Canvas.ForceUpdateCanvases();
        var characters=actors.characterImages;
        actors.paceRange=Mathf.Min(actors.paceRange,w*.009f);
        if(characters!=null){
            for(int i=0;i<Mathf.Min(4,characters.Length);i++){
                var img=characters[i];if(img==null || img.rectTransform.parent is not RectTransform parent)continue;
                var r=img.rectTransform;
                r.anchorMin=r.anchorMax=Vector2.one*.5f;
                r.pivot=new Vector2(.5f,.08f);
                r.sizeDelta=Vector2.one*(w*.108f);
                img.preserveAspect=true;
                img.raycastTarget=false;
                Vector3 world=arena.TransformPoint(new Vector3(
                    arena.rect.xMin + arena.rect.width*SpawnUV[i].x,
                    arena.rect.yMin + arena.rect.height*SpawnUV[i].y,0));
                var at=parent.InverseTransformPoint(world);
                actors.SetArenaSpawn(i,(Vector2)at-parent.rect.center);
            }
        }
        if(activeBoard!=null)FitBoard();
    }
    // The arena frame already supplies the backdrop. Prefab dialog furniture
    // must not determine scale, or a small grid inherits its huge empty margins.
    static bool IsChrome(Image img)
    {
        // The live header replaces these prefab signboards; counting empty signs
        // would shrink the actual board and drag it away from the center.
        if(img.name=="PuzzleGuide" || img.name=="RuleBanner")return true;
        if(img.sprite!=null && img.sprite.name=="panel_dialog")return true;
        Rect r=img.rectTransform.rect;
        if(img.sprite!=null)return false;
        return (r.width>=370f && r.height>=410f && img.color.maxColorComponent<.30f)
            || (r.width>=370f && (img.name=="Panel" || img.name=="BackgroundPanel" || img.name=="BoardBackground"));
    }
    void MuteChrome(GameObject board)
    {
        foreach(var img in board.GetComponentsInChildren<Image>(true)){
            if(!IsChrome(img) || mutedChrome.ContainsKey(img))continue;
            mutedChrome.Add(img,img.color);
            var invisible=img.color;invisible.a=0f;
            img.color=invisible; // keep any owning RectTransform and input intact
        }
    }
    void MeasureBoard()
    {
        if(activeBoard==null)return;
        if(shownPuzzle is BinaryBurstPuzzle binary && binary.nodeContainer!=null &&
           binary.nodeContainer.TryGetComponent<GridLayoutGroup>(out var nodeLayout)){
            int count=binary.nodeContainer.GetComponentsInChildren<BinaryNode>(false).Length;
            int columns=count<=4?2:count<=6?3:4;
            if(nodeLayout.constraint!=GridLayoutGroup.Constraint.FixedColumnCount ||
               nodeLayout.constraintCount!=columns || nodeLayout.childAlignment!=TextAnchor.MiddleCenter){
                nodeLayout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
                nodeLayout.constraintCount=columns;
                nodeLayout.childAlignment=TextAnchor.MiddleCenter;
                LayoutRebuilder.ForceRebuildLayoutImmediate(binary.nodeContainer);
            }
        }
        CollectSurface();
        measured=Measure(activeBoard);
        if(playFootprint.width>1)measured=Union(measured,playFootprint);
        FitBoard();
    }
    static Rect Union(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin),Mathf.Min(a.yMin,b.yMin),
        Mathf.Max(a.xMax,b.xMax),Mathf.Max(a.yMax,b.yMax));
    void CollectSurface()
    {
        authoredSockets.Clear();
        playFootprint=default;
        Transform grid=null;Transform extra=null;
        theme=PuzzleBoardSurface.Style.Console;
        switch(shownPuzzle){
            case ButtonMashingPuzzle p: theme=PuzzleBoardSurface.Style.Rocker;break;
            case CardMatchingPuzzle p: theme=PuzzleBoardSurface.Style.Cards;grid=p.gridContainer;break;
            case CircuitScramblePuzzle p: theme=PuzzleBoardSurface.Style.Circuit;grid=p.gridContainer;break;
            case ComboRushPuzzle p: theme=PuzzleBoardSurface.Style.Gems;grid=p.gridContainer;break;
            case CollapseGridPuzzle: theme=PuzzleBoardSurface.Style.Tower;break; // Authored tower has its own wells.
            case GridShiftPuzzle p: theme=PuzzleBoardSurface.Style.Mosaic;grid=p.gridContainer;extra=p.targetGridContainer;break;
            case HexPulsePuzzle p: theme=PuzzleBoardSurface.Style.Hex;grid=p.container;break;
            case LinkLockPuzzle p: theme=PuzzleBoardSurface.Style.Cables;grid=p.gridContainer;break;
            case MazeRushPuzzle p: theme=PuzzleBoardSurface.Style.Maze;grid=p.gridContainer;break;
            case MirrorMazePuzzle p: theme=PuzzleBoardSurface.Style.Optics;grid=p.gridContainer;break;
            case PipePulsePuzzle p: theme=PuzzleBoardSurface.Style.Pipes;grid=p.gridContainer;break;
            case RuleBreakerPuzzle p: theme=PuzzleBoardSurface.Style.Rules;grid=p.gridContainer;break;
            case BinaryBurstPuzzle p: grid=p.nodeContainer;break;
            case RuneTracerPuzzle: theme=PuzzleBoardSurface.Style.Tower;break; // Cargo Lock owns its wells.
            case SignalSyncPuzzle: theme=PuzzleBoardSurface.Style.Wave;break;
            case TargetShootingPuzzle or ScoreAttack: theme=PuzzleBoardSurface.Style.Range;break;
            case NeonNudgePuzzle: theme=PuzzleBoardSurface.Style.Console;break; // Balance Array owns its trays.
        }
        CollectSockets(grid,true);CollectSockets(extra,false);
    }
    void CollectSockets(Transform grid,bool primary)
    {
        if(grid==null)return;
        foreach(Transform child in grid){
            if(child is not RectTransform tile || !tile.gameObject.activeInHierarchy)continue;
            if(!tile.TryGetComponent<Image>(out _) || tile.name=="PlayerIcon" ||
                tile.GetComponent<MonoBehaviour>()==null)continue;
            var lo=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var hi=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            // Cell wells represent the stationary slots, not the rotating,
            // dragged or flipped art. Measure the unrotated local footprint.
            Vector2 center=tile.rect.center;
            var min=tile.localPosition+Vector3.Scale(center-tile.rect.size*.5f,tile.localScale);
            var max=tile.localPosition+Vector3.Scale(center+tile.rect.size*.5f,tile.localScale);
            Include((RectTransform)grid,Rect.MinMaxRect(min.x,min.y,max.x,max.y),ref lo,ref hi);
            Rect cell=Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
            if(cell.width<4 || cell.height<4)continue;
            int order=child.GetSiblingIndex();
            bool alternate=(order&1)==0;
            if(tile.TryGetComponent<GridTile>(out var numbered)) alternate=((numbered.x+numbered.y)&1)==0;
            bool wall=tile.TryGetComponent<MazeRushTile>(out var maze) && maze.isWall;
            authoredSockets.Add(new PuzzleBoardSurface.Socket(cell,alternate,wall));
            if(primary)playFootprint=playFootprint.width>1?Union(playFootprint,cell):cell;
        }
    }
    Rect Measure(GameObject board)
    {
        var target=board.GetComponentInChildren<TargetShootingPuzzle>();
        Vector2 lo=new(float.PositiveInfinity,float.PositiveInfinity);
        Vector2 hi=new(float.NegativeInfinity,float.NegativeInfinity);
        foreach(var graphic in board.GetComponentsInChildren<Graphic>(false)){
            if(!graphic.enabled || graphic.color.a<.055f || !graphic.gameObject.activeInHierarchy)continue;
            var rect=graphic.rectTransform;
            // Moving targets must not pull the board away from its playfield.
            if(target!=null && target.spawnArea!=null && (rect==target.spawnArea || rect.IsChildOf(target.spawnArea)))continue;
            if(rect.rect.width<1 || rect.rect.height<1)continue;
            if(graphic is Image img && (IsChrome(img) || (img.sprite==null && rect.rect.height>1450f)))continue;
            if(graphic is TMP_Text tmp){
                if(string.IsNullOrWhiteSpace(tmp.text))continue;
                tmp.ForceMeshUpdate();
                Bounds glyphs=tmp.textBounds;
                if(glyphs.size.x>1f && glyphs.size.y>1f){
                    Include(rect,Rect.MinMaxRect(glyphs.min.x,glyphs.min.y,glyphs.max.x,glyphs.max.y),ref lo,ref hi);
                    continue;
                }
            }
            Include(rect,rect.rect,ref lo,ref hi);
        }
        var shooter=target;
        if(shooter!=null && shooter.spawnArea!=null){
            var spawn=shooter.spawnArea;
            Vector2 extent=Vector2.Scale(spawn.rect.size,new Vector2(.425f,.375f));
            var hitTile=shooter.targetPrefab!=null ? shooter.targetPrefab.GetComponent<RectTransform>() : null;
            if(hitTile!=null)extent+=hitTile.rect.size*shooter.targetScale*.52f;
            Include(spawn,new Rect(spawn.rect.center-extent,extent*2f),ref lo,ref hi);
        }
        return (float.IsInfinity(lo.x)||hi.x-lo.x<20||hi.y-lo.y<20)
            ? new Rect(-440,-420,880,840) : Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
    }
    void Include(RectTransform visual, Rect local,ref Vector2 lo,ref Vector2 hi)
    {
        corners[0]=new(local.xMin,local.yMin);
        corners[1]=new(local.xMin,local.yMax);
        corners[2]=new(local.xMax,local.yMax);
        corners[3]=new(local.xMax,local.yMin);
        for(int i=0;i<corners.Length;i++){
            Vector2 p=designer.InverseTransformPoint(visual.TransformPoint(corners[i]));
            lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);
        }
    }
    void FitBoard()
    {
        if(measured.width<1 || measured.height<1 || boardFrame.rect.width<1 || boardFrame.rect.height<1)return;
        Vector2 size=stageBody.rect.size;
        float scale=Mathf.Min(size.x*.978f/measured.width,size.y*.974f/measured.height);
        scale=Mathf.Clamp(scale,.02f,4f);
        designer.localScale=new Vector3(scale,scale,1);
        // Center the live grid rather than its prefab pivot or off-center HUD.
        // Clamp only when a real control/preview needs room beside it.
        Vector2 center=playFootprint.width>1?playFootprint.center:measured.center;
        Vector2 half=Vector2.Scale(size,new Vector2(.979f,.975f))*.5f/scale;
        center.x=Mathf.Clamp(center.x,measured.xMax-half.x,measured.xMin+half.x);
        center.y=Mathf.Clamp(center.y,measured.yMax-half.y,measured.yMin+half.y);
        designer.anchoredPosition=-center*scale;
        Rect Move(Rect bounds)=>new((bounds.min-center)*scale,bounds.size*scale);
        LiveContentBounds=Move(measured);
        scaledSockets.Clear();
        foreach(var s in authoredSockets)
            scaledSockets.Add(new PuzzleBoardSurface.Socket(Move(s.rect),s.alternate,s.wall));
        surface.UpdateGeometry(theme,Move(playFootprint.width>1 && theme!=PuzzleBoardSurface.Style.Mosaic
            ? playFootprint : measured),scaledSockets);
    }
    static TextMeshProUGUI MakeText(RectTransform parent,string name,float size,float min,float height,float top,Color color)
    {
        var r=CreateRect(parent,name);
        r.anchorMin=new Vector2(0,1);r.anchorMax=Vector2.one;
        r.pivot=new Vector2(.5f,1f);r.anchoredPosition=new Vector2(0,-top);
        r.sizeDelta=new Vector2(-42,height);
        var label=r.gameObject.AddComponent<TextMeshProUGUI>();
        label.enableAutoSizing=true;label.fontSizeMin=min;label.fontSizeMax=size;label.fontSize=size;
        label.alignment=TextAlignmentOptions.Center;label.color=color;
        label.raycastTarget=false;label.richText=false;
        return label;
    }
    void BindHeader(GameObject board)
    {
        var texts=board.GetComponentsInChildren<TMP_Text>(true);
        TMP_FontAsset font=TMP_Settings.defaultFontAsset;
        foreach(var source in texts){
            if(source.font!=null){font=source.font;break;}
        }
        if(font!=null){
            boardTitle.font=font;boardGuide.font=font;boardReadout.font=font;
        }
        foreach(var t in texts){
            switch(t.name){
                case "Title":
                case "PuzzleTitle":
                case "PuzzleHelp":
                case "Guide":
                case "ComboSwapGuide":
                case "CardMatchProgress":
                    HideLabel(t);break;
                case "ValueText" when shownPuzzle is BinaryBurstPuzzle:
                    t.fontSize=Mathf.Max(54f,t.fontSize);
                    t.color=Color.white;
                    break;
                case "SliderLabel":
                    t.fontSize=Mathf.Max(33,t.fontSize);
                    t.rectTransform.sizeDelta=new Vector2(t.rectTransform.sizeDelta.x,37);
                    break;
            }
        }
        switch(shownPuzzle){
            case CardMatchingPuzzle: foreach(var t in texts)if(t.name=="ScoreText")HideLabel(t);break;
            case ComboRushPuzzle p: HideLabel(p.comboText);HideLabel(p.multiplierText);HideLabel(p.scoreText);break;
            case CircuitScramblePuzzle p: HideLabel(p.requirementText);HideLabel(p.calibrationText);break;
            case CollapseGridPuzzle p: HideLabel(p.instructionText);HideLabel(p.progressText);break;
            case RuleBreakerPuzzle p: HideLabel(p.ruleDescriptionText);HideLabel(p.ruleTimerText);HideLabel(p.scoreText);break;
            case BinaryBurstPuzzle p: HideLabel(p.targetText);HideLabel(p.currentText);break;
            case MazeRushPuzzle p: HideLabel(p.checkpointText);break;
            case LinkLockPuzzle p: HideLabel(p.statusText);break;
            case ButtonMashingPuzzle p: HideLabel(p.counterText);break;
            case TargetShootingPuzzle: foreach(var t in texts)if(t.name=="ScoreText")HideLabel(t);break;
        }
        RefreshHeader();
    }
    void HideLabel(TMP_Text t){
        if(t==null || hiddenLabels.ContainsKey(t))return;
        hiddenLabels.Add(t,t.enabled);t.enabled=false;
    }
    static string Words(TMP_Text t,string fallback="") => t!=null && !string.IsNullOrWhiteSpace(t.text) ? t.text : fallback;
    static string JoinReadout(params string[] parts){
        string result="";
        foreach(var p in parts) if(!string.IsNullOrWhiteSpace(p))result+=result.Length==0 ? p : "   |   "+p;
        return result;
    }
    void RefreshHeader()
    {
        string title, guide, readout="";
        switch(shownPuzzle){
            case CollapseGridPuzzle p:
                title="COLLAPSE GRID";guide=p.TowerGuide;
                readout=p.TowerStatus;break;
            case CircuitScramblePuzzle p:
                title="CIRCUIT SCRAMBLE";guide=Words(p.requirementText,"Turn wires to power the gate.");
                readout=Words(p.calibrationText);break;
            case ComboRushPuzzle p:
                title="COMBO RUSH";guide=string.IsNullOrEmpty(p.MoveNotice)
                    ?"Swap up or down to line up 3+ gems.":p.MoveNotice;
                readout=JoinReadout(Words(p.comboText),Words(p.scoreText),Words(p.multiplierText));break;
            case RuleBreakerPuzzle p:
                title="RULE BREAKER";guide=Words(p.ruleDescriptionText,"Match tiles using the rule shown.");
                readout=JoinReadout(Words(p.scoreText),Words(p.ruleTimerText));break;
            case BinaryBurstPuzzle p:
                title="BINARY BURST";guide="Turn numbers on and off to match the target.";
                readout=JoinReadout(Words(p.targetText),Words(p.currentText));break;
            case LinkLockPuzzle p:
                title="LINK LOCK";guide="Connect matching nodes without crossing paths.";
                readout=Words(p.statusText);break;
            case MazeRushPuzzle p:
                title="MAZE RUSH";guide=Words(p.checkpointText,"Find the key, then reach the exit.");
                readout="TAP A MARKED NEIGHBOR";break;
            case MirrorMazePuzzle p:
                title="MIRROR MAZE";guide=p.BeamGuide;
                readout=p.BeamStatus;break;
            case CardMatchingPuzzle p:
                title="CARD MATCH";guide=p.IsPreviewing?"Memorize the cards before they flip."
                    :"Find 3 pairs. A third miss ends the turn.";
                readout=p.FailedByMismatches?"THIRD MISS":p.isSolved?"3 PAIRS MATCHED"
                    :$"Pairs {p.MatchedPairs}/3   |   Misses {p.Mismatches}/2";break;
            case PipePulsePuzzle:
                title="PIPE PULSE";guide="Reach OUT. Weak pipes burst when wet. Reroute around broken tiles.";break;
            case GridShiftPuzzle:
                title="GRID SHIFT";guide="Slide tiles into the gap to match the preview.";break;
            case ButtonMashingPuzzle p:
                title="BUTTON MASH";guide="Tap until the counter reaches zero.";readout=Words(p.counterText);break;
            case TargetShootingPuzzle p:
                title="TARGET SHOOT";guide="Tap targets before they disappear.";
                readout=$"HITS {p.SuccessfulHits}/{p.RequiredHits}";break;
            case ScoreAttack p:
                title="SCORE ATTACK";guide=p.ScoreGuide;
                readout=p.ScoreReadout;break;
            case SignalSyncPuzzle p:
                title="SIGNAL SYNC";guide="Tune all three sliders to the gold wave.";
                readout=p.isSolved?"SIGNAL LOCKED":p.IsHoldingLock?"HOLD STEADY":$"TUNED {p.LockedControls}/3";break;
            case HexPulsePuzzle p:
                title="HEX PULSE";guide="Turn the source and conduits. Match the battery's charge exactly.";
                readout=p.ChargeStatus;break;
            case NeonNudgePuzzle p:
                title="BALANCE ARRAY";guide=p.BalanceGuide;readout=p.BalanceStatus;break;
            case RuneTracerPuzzle p:
                title="CARGO LOCK";guide=p.CargoGuide;readout=p.CargoStatus;break;
            default:
                title=shownPuzzle?.puzzleName??"PUZZLE";guide="";break;
        }
        if(boardTitle.text!=title)boardTitle.text=title;
        if(boardGuide.text!=guide)boardGuide.text=guide;
        if(boardReadout.text!=readout)boardReadout.text=readout;
    }
    static void Center(RectTransform r){
        r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;
        r.anchoredPosition=Vector2.zero;
    }
    static RectTransform CreateRect(Transform parent,string name)
    {
        var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
        rect.SetParent(parent,false);return rect;
    }
    static void Box(Transform parent,string name,Color color,Vector2 a,Vector2 b,Vector2 size)
    {
        var rect=CreateRect(parent,name);
        rect.anchorMin=a;rect.anchorMax=b;
        rect.anchoredPosition=Vector2.zero;rect.sizeDelta=size;
        var image=rect.gameObject.AddComponent<Image>();image.color=color;image.raycastTarget=false;
    }
}