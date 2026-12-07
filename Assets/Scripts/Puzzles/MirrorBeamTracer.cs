using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws the same optical result used for validation. A pulse moves across
/// each whole span; the two prism outputs start together at the point of contact.</summary>
public class MirrorBeamTracer : MonoBehaviour
{
    public float beamStepDelay=.035f;
    public float beamThickness=9f;
    public Sprite beamSprite;
    public RectTransform beamContainer;
    private MirrorMazePuzzle.BoardData _board;
    public MirrorMazeGenerator.TraceResult LastTrace { get; private set; }
    public bool RejectedReceiverColor { get; private set; }
    public bool HasClosedShutter {get;private set;}
    public int PoweredRelays {get;private set;}
    public int ChargedPads {get;private set;}
    public int PadTotal {get;private set;}
    private const float FadeSeconds=.14f;
    private const float ReceiverSettleSeconds=.095f;
    private readonly Dictionary<(Vector2Int,Vector2Int,MirrorMazeGenerator.Band),VisualSpan> active=new();
    private readonly Dictionary<(Vector2Int,Vector2Int,MirrorMazeGenerator.Band),VisualSpan> fading=new();
    private readonly List<VisualSpan> visual=new();
    private readonly List<(Vector2Int,Vector2Int,MirrorMazeGenerator.Band)> expired=new();
    private float[] arrive=System.Array.Empty<float>();
    private float travelTime;
    private float fadeRemaining;

    private sealed class VisualSpan
    {
        public MirrorMazeGenerator.Span span;
        public RectTransform root;
        public Image glow,core,pulse;
        public Color tint;
        public float length, progress, initial, begin, fade;
    }

    private static (Vector2Int,Vector2Int,MirrorMazeGenerator.Band) Key(MirrorMazeGenerator.Span span)
        => (span.from,span.to,span.band);

    public void Initialize(MirrorMazePuzzle.BoardData board)
    {
        _board=board;
        var go=new GameObject("Optical Beams",typeof(RectTransform));
        beamContainer=(RectTransform)go.transform;
        beamContainer.SetParent(board.gridContainer,false);
        beamContainer.anchorMin=beamContainer.anchorMax=new Vector2(.5f,.5f);
        beamContainer.sizeDelta=Vector2.zero;
        beamContainer.anchoredPosition=Vector2.zero;
        beamContainer.SetAsLastSibling();
    }

    public static Color BandColor(MirrorMazeGenerator.Band band)=>band switch {
        MirrorMazeGenerator.Band.Gold=>new Color32(255,202,82,255),
        MirrorMazeGenerator.Band.Violet=>new Color32(202,143,255,255),
        MirrorMazeGenerator.Band.Mint=>new Color32(121,255,173,255),
        MirrorMazeGenerator.Band.Rose=>new Color32(255,127,175,255),
        _=>new Color32(66,231,255,255)
    };

    public HashSet<GridTile> TraceStatic()
    {
        var result=MirrorMazeGenerator.Trace(_board.plan,_board.orient);
        var tiles=new HashSet<GridTile>();
        foreach(var hit in result.hits)tiles.Add(_board.cellTiles[hit.Key.y,hit.Key.x]);
        return tiles;
    }

    private Color GoalColor(Vector2Int where)=>BandColor(_board.plan.spectra[where]);

    // Reconcile by optical segment, not by previous global clock time. A ray
    // which still takes the same path keeps the same object and lit distance.
    // Only fresh rays wait for the optic to settle; they then depart in causal
    // order from the redirect, splitter, unlocked gate or re-powered relay.
    public float PrepareTrace(MirrorMazeGenerator.TraceResult trace,float settle)
    {
        var next=new Dictionary<(Vector2Int,Vector2Int,MirrorMazeGenerator.Band),VisualSpan>();
        visual.Clear();
        arrive=new float[trace.spans.Count];
        travelTime=0f;
        float speed=Mathf.Max(.015f,beamStepDelay);
        for(int i=0;i<trace.spans.Count;i++)
        {
            var span=trace.spans[i];
            var key=Key(span);
            bool retained=active.TryGetValue(key,out var v);
            if(!retained)
            {
                if(!fading.TryGetValue(key,out v))v=CreateSpan(span);
                else fading.Remove(key);
            }
            v.span=span;
            v.initial=v.progress;
            v.begin=0f;
            v.fade=FadeSeconds;
            Tint(v,1f);
            v.root.SetAsLastSibling();

            if(v.initial<1f)
            {
                if(!retained)v.begin=settle;
                foreach(int parent in span.parents)v.begin=Mathf.Max(v.begin,arrive[parent]);
                arrive[i]=v.begin+(span.end-span.start)*(1f-v.initial)*speed;
                travelTime=Mathf.Max(travelTime,arrive[i]);
            }
            next.Add(key,v);
            visual.Add(v);
        }
        foreach(var pair in active)
        {
            if(next.ContainsKey(pair.Key))continue;
            var v=pair.Value;
            if(v.progress<=0f){Hide(v);continue;}
            v.pulse.enabled=false;
            v.root.SetAsFirstSibling();
            fading.Add(pair.Key,v);
        }
        active.Clear();
        foreach(var pair in next)active.Add(pair.Key,pair.Value);

        fadeRemaining=0f;
        foreach(var v in fading.Values)fadeRemaining=Mathf.Max(fadeRemaining,v.fade);
        LastTrace=trace;
        Draw(0f);
        // Give the final pad enough time to show its authored charge frames.
        float receiverEnd=0f;
        foreach(int cause in trace.hitCause.Values)
            if(arrive[cause]>0f)receiverEnd=Mathf.Max(receiverEnd,arrive[cause]+ReceiverSettleSeconds);
        return travelTime=Mathf.Max(travelTime,fadeRemaining,receiverEnd);
    }

    public IEnumerator AnimatePreparedTrace()
    {
        float t=0f;
        do
        {
            yield return null;
            t+=Time.deltaTime;
            Fade(Time.deltaTime);
            Draw(t);
        }
        while(t<travelTime);
    }

    private void Fade(float dt)
    {
        if(fading.Count==0)return;
        expired.Clear();
        foreach(var pair in fading)
        {
            var v=pair.Value;
            v.fade-=dt;
            if(v.fade<=0f){Hide(v);expired.Add(pair.Key);}
            else Tint(v,v.fade/FadeSeconds);
        }
        foreach(var key in expired)fading.Remove(key);
    }

    private void Hide(VisualSpan v)
    {
        v.root.gameObject.SetActive(false);
        Destroy(v.root.gameObject);
    }

    private static void Tint(VisualSpan v,float alpha)
    {
        var tint=v.tint;
        v.glow.color=new Color(tint.r,tint.g,tint.b,.92f*alpha);
        var core=Color.Lerp(tint,Color.white,.31f);
        core.a=alpha;
        v.core.color=core;
    }

    private void Draw(float t)
    {
        for(int i=0;i<visual.Count;i++)
        {
            var v=visual[i];
            float p=arrive[i]<=0f?1f:Mathf.Lerp(v.initial,1f,Mathf.InverseLerp(v.begin,arrive[i],t));
            v.progress=p;
            SetWidth(v.glow,v.length*p,beamThickness*3.15f);
            SetWidth(v.core,v.length*p,beamThickness*.5f);
            var tip=v.pulse.rectTransform;
            var at=tip.anchoredPosition;at.x=v.length*p;tip.anchoredPosition=at;
            v.pulse.enabled=p>0f && p<1f && t>=v.begin;
        }

        // Device states follow actual beam arrival, not a restarted full-board
        // timer. Pads that still receive their beam don't return to idle art.
        var trace=LastTrace;
        bool Lit(Dictionary<Vector2Int,int> map,Vector2Int xy)
            => map.TryGetValue(xy,out int i)&&t>=arrive[i];
        RejectedReceiverColor=false;
        HasClosedShutter=false;
        PoweredRelays=ChargedPads=PadTotal=0;
        foreach(var node in _board.plan.plan)
        {
            var at=node.Key;
            var tile=_board.cellTiles[at.y,at.x];
            switch(node.Value)
            {
                case MirrorMazeGenerator.RECEIVER:
                case MirrorMazeGenerator.CHARGE:
                case MirrorMazeGenerator.SWITCH:
                    int frame=0;
                    if(trace.hitCause.TryGetValue(at,out int hit)&&t>=arrive[hit])
                    {
                        frame=arrive[hit]<=0f?3:Mathf.Clamp(Mathf.FloorToInt((t-arrive[hit])*22f)+1,1,3);
                        tile.SetColor(Color.Lerp(GoalColor(at),Color.white,.17f));
                    }
                    else if(Lit(trace.rejectedCause,at))
                    {
                        RejectedReceiverColor=true;
                        tile.SetColor(new Color32(255,125,111,255));
                    }
                    else tile.SetColor(Color.Lerp(GoalColor(at),Color.gray,.36f));
                    tile.SetSprite(PuzzleProductionArt.Sprite("mirror_receiver_"+frame)??_board.receiverIdle);
                    break;
                case MirrorMazeGenerator.MIRROR:
                case MirrorMazeGenerator.PRISM:
                    Color glass=Color.white;
                    if(Lit(trace.opticCause,at))glass=node.Value==MirrorMazeGenerator.PRISM?
                        new Color32(218,255,255,255):new Color32(149,232,255,255);
                    else if(Lit(trace.blockedPrismCause,at))glass=new Color32(255,173,147,255);
                    tile.SetColor(glass);
                    break;
                case MirrorMazeGenerator.EMITTER:
                case MirrorMazeGenerator.RELAY:
                    var pads=_board.plan.emitters[at].needs;
                    int poweredPads=0;
                    foreach(var pad in pads)if(Lit(trace.hitCause,pad))poweredPads++;
                    bool on=poweredPads==pads.Length;
                    tile.SetSprite(PuzzleProductionArt.Sprite(on?"relay_emitter_3":"relay_emitter_0"));
                    tile.SetColor(on?GoalColor(at):new Color32(111,123,132,255));
                    if(pads.Length>0)
                    {
                        if(on)PoweredRelays++;
                        PadTotal+=pads.Length;
                        ChargedPads+=poweredPads;
                        Label(at,_board.labelNames[at]+(on?" ON":$" {poweredPads}/{pads.Length}"));
                    }
                    break;
                case MirrorMazeGenerator.SHUTTER:
                    bool open=Lit(trace.hitCause,_board.plan.shutters[at]);
                    tile.SetSprite(PuzzleProductionArt.Sprite(open?"relay_shutter_open":"relay_shutter_closed"));
                    if(!open&&Lit(trace.blockedShutterCause,at))HasClosedShutter=true;
                    Label(at,open?"S1 OPEN":"S1 GATE");
                    break;
            }
        }
    }

    private void Label(Vector2Int at,string next)
    {
        var text=_board.labels[at];
        if(text.text!=next)text.text=next;
    }

    private VisualSpan CreateSpan(MirrorMazeGenerator.Span span)
    {
        Vector2 start=Local(span.from), finish=Local(span.to), d=finish-start;
        var go=new GameObject(span.band+" beam "+span.from+" to "+span.to,typeof(RectTransform));
        var r=(RectTransform)go.transform;
        r.SetParent(beamContainer,false);r.anchorMin=r.anchorMax=Vector2.one*.5f;
        r.sizeDelta=Vector2.zero;r.anchoredPosition=start;
        r.localEulerAngles=new Vector3(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg);
        var tint=BandColor(span.band);
        var glow=Make(r,"Authored traveling light",beamSprite,new Color(tint.r,tint.g,tint.b,.92f));
        var core=Make(r,"Continuous beam core",null,Color.Lerp(tint,Color.white,.31f));
        var pulse=Make(r,"Leading pulse",PuzzleProductionArt.Sprite("mirror_pulse"),tint);
        pulse.rectTransform.pivot=Vector2.one*.5f;
        pulse.rectTransform.sizeDelta=Vector2.one*beamThickness*2.35f;
        return new VisualSpan{span=span,root=r,glow=glow,core=core,pulse=pulse,tint=tint,length=d.magnitude};
    }

    private Vector2 Local(Vector2Int cell)
    {
        float center=(_board.boardSize-1)*.5f;
        return new Vector2(cell.x-center,center-cell.y)*_board.tileSpacing;
    }

    private static Image Make(RectTransform parent,string name,Sprite sprite,Color color)
    {
        var image=new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        var rect=image.rectTransform;
        rect.SetParent(parent,false);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
        rect.anchoredPosition=Vector2.zero;rect.pivot=new Vector2(0,.5f);
        image.sprite=sprite;image.color=color;image.raycastTarget=false;
        return image;
    }
    private static void SetWidth(Image im,float width,float height)
    {
        im.enabled=width>.02f;
        if(im.enabled)im.rectTransform.sizeDelta=new Vector2(width,height);
    }
}