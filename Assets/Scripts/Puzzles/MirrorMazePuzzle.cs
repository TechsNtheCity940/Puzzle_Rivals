using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MirrorMazePuzzle : BasePuzzle
{
    [Header("Mirror Maze")]
    public int gridSize=7;
    public GameObject mirrorPrefab;
    public RectTransform gridContainer;
    public float tileSpacing=84f;

    [Header("Original Prefab Art (fallbacks)")]
    public Sprite[] floorFrames,mirrorFrames,emitterFrames,receiverFrames,prismFrames,activatorFrames,beamFrames;
    public Sprite beamSprite;

    private MirrorMazeGenerator.BoardPlan _plan;
    private MirrorBeamTracer _beamTracer;
    private MirrorGroupManager _groupManager;
    private GridTile[,] _cellTiles;
    private BoardData _boardData;
    private readonly Dictionary<GridTile,Coroutine> _rotateTweens=new();
    private Coroutine _animateCoroutine;
    private bool _finishing;

    public struct BoardData
    {
        public MirrorMazeGenerator.BoardPlan plan;
        public int boardSize;
        public float tileSpacing;
        public GridTile[,] cellTiles;
        public int[,] orient;
        public RectTransform gridContainer;
        public Sprite receiverIdle;
        public Dictionary<Vector2Int,TMP_Text> labels;
        public Dictionary<Vector2Int,string> labelNames;
    }

    public float FinishPresentationSeconds { get; private set; } = 1.35f;
    public string BeamStatus {get;private set;}="AIM THE PRISM";
    public string BeamGuide => _plan.shutters!=null && _plan.shutters.Count>0?
        "Match pads to relays. Beam the pink KEY to open the gate.":
        "Match pads to relays. Guide the last beam to END.";

    protected override void BuildBoard()
    {
        ClearContainer();
        _finishing=false;
        FinishPresentationSeconds=1.35f;
        if(gridContainer==null||mirrorPrefab==null)return;
        _plan=MirrorMazeGenerator.Generate(gridSize,difficulty,rng);
        int n=_plan.boardSize;
        _cellTiles=new GridTile[n,n];
        _boardData=new BoardData
        {
            plan=_plan,boardSize=n,tileSpacing=tileSpacing,cellTiles=_cellTiles,
            orient=MirrorMazeGenerator.Orientations(_plan,_plan.scrambledStates),
            gridContainer=gridContainer,labels=new(),labelNames=new(),
            receiverIdle=First(receiverFrames)
        };
        float mid=(n-1)*.5f;
        var floor=PuzzleProductionArt.Sprite("mirror_deck")??First(floorFrames);
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            var at=new Vector2Int(x,y);
            var tile=Instantiate(mirrorPrefab,gridContainer).GetComponent<GridTile>();
            if(tile==null)continue;
            var rect=(RectTransform)tile.transform;
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
            rect.anchoredPosition=new Vector2(x-mid,mid-y)*tileSpacing;
            rect.sizeDelta=Vector2.one*tileSpacing;
            int role=at==_plan.emitterPos?MirrorMazeGenerator.EMITTER:
                _plan.plan.TryGetValue(at,out var found)?found:MirrorMazeGenerator.FLOOR;
            tile.Init(x,y,role);
            _cellTiles[y,x]=tile;

            bool control=role is MirrorMazeGenerator.MIRROR or MirrorMazeGenerator.PRISM;
            tile.Image.type=Image.Type.Simple;
            tile.Image.preserveAspect=true;
            tile.Image.raycastTarget=control;
            tile.SetColor(Color.white);
            switch(role)
            {
                case MirrorMazeGenerator.MIRROR:
                    tile.SetSprite(PuzzleProductionArt.Sprite("mirror_face")??First(mirrorFrames));
                    break;
                case MirrorMazeGenerator.PRISM:
                    string key=_plan.spectra[at] switch {
                        MirrorMazeGenerator.Band.Gold=>"relay_prism_gold",
                        MirrorMazeGenerator.Band.Violet=>"relay_prism_violet",
                        _=>"mirror_prism"
                    };
                    tile.SetSprite(PuzzleProductionArt.Sprite(key)??First(prismFrames));
                    break;
                case MirrorMazeGenerator.EMITTER:
                case MirrorMazeGenerator.RELAY:
                    var direction=_plan.emitters[at].heading;
                    rect.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(-direction.y,direction.x)*Mathf.Rad2Deg);
                    break;
                case MirrorMazeGenerator.SHUTTER:
                    // Shutter art has horizontal ports in its source image.
                    var flow=-( _plan.emitDir);
                    rect.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(-flow.y,flow.x)*Mathf.Rad2Deg);
                    tile.SetSprite(PuzzleProductionArt.Sprite("relay_shutter_closed"));
                    break;
                case MirrorMazeGenerator.RECEIVER:
                case MirrorMazeGenerator.CHARGE:
                case MirrorMazeGenerator.SWITCH:
                    tile.SetSprite(PuzzleProductionArt.Sprite("mirror_receiver_0")??_boardData.receiverIdle);
                    break;
                default:
                    tile.SetSprite(floor);
                    tile.SetColor(((x+y)&1)==0?Color.white:new Color32(223,231,243,255));
                    break;
            }
            if(control)
            {
                // Move only the optic, not its slot or its hit neighborhood.
                rect.localRotation=Quaternion.Euler(0,0,Angle(tile,_boardData.orient[y,x]));
                tile.OnClicked+=t=>HandleClick((GridTile)t);
            }
        }
        AddBoardLabels();
        _beamTracer=gameObject.AddComponent<MirrorBeamTracer>();
        _beamTracer.beamStepDelay=.027f;
        _beamTracer.beamThickness=tileSpacing*.09f;
        _beamTracer.beamSprite=PuzzleProductionArt.Sprite("mirror_beam")??beamSprite;
        _beamTracer.Initialize(_boardData);
        _groupManager=new MirrorGroupManager(_plan,_boardData,rng);
        Retrace();
    }

    private void AddBoardLabels()
    {
        var root=new GameObject("Readable optic labels",typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(gridContainer,false);
        root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=Vector2.zero;
        root.anchoredPosition=Vector2.zero;
        var relays=new List<Vector2Int>();
        foreach(var e in _plan.emitters)if(e.Value.needs.Length>0)relays.Add(e.Key);
        // Insertion order is not used to assign relay names. Dependency depth is.
        relays.Sort((a,b)=>_plan.emitters[b].needs.Length.CompareTo(_plan.emitters[a].needs.Length));
        if(relays.Count==2 && System.Array.IndexOf(_plan.emitters[relays[0]].needs, _plan.receiverPos)<0)
        {
            var a=relays[0];var b=relays[1];
            var ar=_plan.emitters[a].needs;var br=_plan.emitters[b].needs;
            if(ar.Length==1 && _plan.spectra[ar[0]]==MirrorMazeGenerator.Band.Mint){relays[0]=b;relays[1]=a;}
        }
        for(int i=0;i<relays.Count;i++)
        {
            var at=relays[i];string id="R"+(i+1);
            Badge(root,at,id,MirrorBeamTracer.BandColor(MirrorMazeGenerator.Band.Mint));
            foreach(var needs in _plan.emitters[at].needs)
                Badge(root,needs,id+" PAD",MirrorBeamTracer.BandColor(_plan.spectra[needs]));
        }
        foreach(var e in _plan.emitters)
            if(e.Value.needs.Length==0)
                Badge(root,e.Key,e.Value.band==MirrorMazeGenerator.Band.Cyan?"START":"KEY BEAM",MirrorBeamTracer.BandColor(e.Value.band));
        foreach(var node in _plan.plan)
            if(node.Value==MirrorMazeGenerator.CHARGE&&!_boardData.labels.ContainsKey(node.Key))
                Badge(root,node.Key,"SPARE",new Color32(162,179,195,255));
        foreach(var gate in _plan.shutters)
        {
            var rose=MirrorBeamTracer.BandColor(MirrorMazeGenerator.Band.Rose);
            Badge(root,gate.Key,"S1 GATE",rose);Badge(root,gate.Value,"S1 KEY",rose);
        }
        Badge(root,_plan.receiverPos,"END",MirrorBeamTracer.BandColor(MirrorMazeGenerator.Band.Mint));
        int pair=0;
        foreach(var group in _plan.groups)
            if(group.Count>1)
            {
                string link="LINK "+(char)('A'+pair++);
                foreach(var at in group)Badge(root,at,link,new Color32(151,214,255,255));
            }
    }

    private void Badge(RectTransform root,Vector2Int at,string name,Color color)
    {
        var t=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        var r=t.rectTransform;
        r.SetParent(root,false);r.anchorMin=r.anchorMax=Vector2.one*.5f;
        var pos=((RectTransform)_cellTiles[at.y,at.x].transform).anchoredPosition;
        r.anchoredPosition=pos+Vector2.down*tileSpacing*.40f;
        r.sizeDelta=new Vector2(tileSpacing*1.57f,tileSpacing*.37f);
        t.text=name;t.fontSize=tileSpacing*.34f;
        t.alignment=TextAlignmentOptions.Center;t.fontStyle=FontStyles.Bold;
        t.color=Color.Lerp(color,Color.white,.25f);t.raycastTarget=false;t.textWrappingMode=TextWrappingModes.NoWrap;
        _boardData.labels.Add(at,t);_boardData.labelNames.Add(at,name);
    }

    private static float Angle(GridTile tile,int state)=>tile.type==MirrorMazeGenerator.MIRROR?
        (state==MirrorMazeGenerator.SLASH?0f:90f):state*90f;
    private static Sprite First(Sprite[] frames)=>frames!=null&&frames.Length>0?frames[0]:null;

    private void ClearContainer()
    {
        if(_animateCoroutine!=null)StopCoroutine(_animateCoroutine);
        _animateCoroutine=null;
        foreach(var tween in _rotateTweens.Values)if(tween!=null)StopCoroutine(tween);
        _rotateTweens.Clear();
        if(gridContainer!=null)
        {
            for(int i=gridContainer.childCount-1;i>=0;i--)
            {
                var child=gridContainer.GetChild(i).gameObject;
                child.SetActive(false);Destroy(child);
            }
        }
        if(_beamTracer!=null)Destroy(_beamTracer);
        _beamTracer=null;
    }

    private void HandleClick(GridTile tile)
    {
        if(!CanAcceptInput()||_finishing)return;
        int group=_groupManager.GetGroupIndex(tile);
        if(group<0)return;
        StepGroup(group);
        PlayRotateSound();
    }

    private void StepGroup(int group)
    {
        int state=(_groupManager.GetGroupState(group)+1)%_groupManager.GetMaxStates(group);
        _groupManager.SetGroupState(group,state,false);
        foreach(var tile in _groupManager.GetGroupTiles(group))
        {
            if(_rotateTweens.TryGetValue(tile,out var current)&&current!=null)StopCoroutine(current);
            _rotateTweens[tile]=StartCoroutine(Turn(tile,Angle(tile,_boardData.orient[tile.y,tile.x])));
        }
        Retrace(.135f);
    }

    private IEnumerator Turn(GridTile tile,float target)
    {
        const float duration=.13f;
        float elapsed=0,start=tile.transform.localEulerAngles.z;
        while(elapsed<duration)
        {
            elapsed+=Time.deltaTime;
            float u=Mathf.Clamp01(elapsed/duration);
            float easing=1f-(1f-u)*(1f-u);
            tile.transform.localRotation=Quaternion.Euler(0,0,Mathf.LerpAngle(start,target,easing));
            yield return null;
        }
        tile.transform.localRotation=Quaternion.Euler(0,0,target);
        _rotateTweens[tile]=null;
    }

    private void Retrace(float settle=0f)
    {
        if(_animateCoroutine!=null)StopCoroutine(_animateCoroutine);
        // Resolve from the same immutable orientation snapshot used by the
        // beam, so a valid last click does not lose while its light travels.
        var trace=MirrorMazeGenerator.Trace(_plan,_boardData.orient);
        float travel=_beamTracer.PrepareTrace(trace,settle);
        bool won=MirrorMazeGenerator.BothLocked(_plan,trace)&&IsRunning&&!isSolved&&!isTimedOut;
        if(won)
        {
            _finishing=true;
            FinishPresentationSeconds=travel+.24f;
        }
        BeamStatus=settle>0?"ALIGNING OPTICS":"TRACING BEAM";
        _animateCoroutine=StartCoroutine(AnimateRetrace(trace));
        if(won)Solve();
    }

    private IEnumerator AnimateRetrace(MirrorMazeGenerator.TraceResult result)
    {
        yield return _beamTracer.AnimatePreparedTrace();
        bool locked=MirrorMazeGenerator.BothLocked(_plan,result);
        BeamStatus=locked?"END RECEIVER LOCKED":_beamTracer.RejectedReceiverColor?
            "MATCH A BEAM TO ITS PAD":_beamTracer.HasClosedShutter?
            "BEAM BLOCKED: LIGHT THE S1 KEY":
            _beamTracer.PoweredRelays>0?"RELAY POWERED: ROUTE TO END":
            _beamTracer.PadTotal>0?$"RELAY PADS {_beamTracer.ChargedPads}/{_beamTracer.PadTotal}":"AIM THE PRISM INLET";
        _animateCoroutine=null;
    }

    protected override float DuelFreezeSeconds => PuzzleConfig.Instance?.freezeDuration ?? 2.5f;

    public override void ScramblePuzzle()
    {
        if(isSolved||_finishing||_groupManager==null)return;
        for(int i=0;i<_plan.groups.Count;i++)
        {
            int count=_groupManager.GetMaxStates(i);
            int state=(_plan.solutionStates[i]+rng.Next(1,count))%count;
            _groupManager.SetGroupState(i,state,false);
            foreach(var tile in _groupManager.GetGroupTiles(i))
            {
                if(_rotateTweens.TryGetValue(tile,out var current)&&current!=null)StopCoroutine(current);
                _rotateTweens[tile]=null;
                tile.transform.localRotation=Quaternion.Euler(0,0,Angle(tile,_boardData.orient[tile.y,tile.x]));
            }
        }
        Retrace();
    }

    public override void AutoSolveChunk()
    {
        if(!CanAcceptInput()||_finishing||_groupManager==null)return;
        for(int i=0;i<_plan.groups.Count;i++)
        {
            if(_groupManager.GetGroupState(i)==_plan.solutionStates[i])continue;
            StepGroup(i);
            return;
        }
    }
}