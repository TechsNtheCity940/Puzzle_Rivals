using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Rotate the pipes to route water from IN to OUT. Weak pipes only reveal
// themselves after water arrives; a burst never destroys the unique solution.
public class PipePulsePuzzle : BasePuzzle
{
    [Header("Pipe Pulse")]
    public int columns = 5;
    public int rows = 5;
    public GameObject pipePrefab;
    public RectTransform gridContainer;
    public float tileSpacing = 110f;
    public Slider reservoirSlider;

    [Serializable]
    public struct PipeAnimationSet
    {
        public Sprite[] emptyFrames;
        public Sprite[] flowFrames;
        public Sprite fallback;
    }

    [Header("Art")]
    public Sprite basePlateSprite;
    public PipeAnimationSet[] pipeAnimations;
    public Sprite[] pipeSprites; // 0: Straight, 1: Elbow, 2: T-Junction
    public Color emptyColor = Color.white;
    public Color flowColor = new Color(0.3f, 0.6f, 1f);
    public Color winColor = Color.cyan;

    [Header("Source / Receiver Animation")]
    public Sprite[] sourceFrames;   // looping inflow animation at the StartMarker
    public Sprite[] receiverFrames; // empty(0) -> full(last) at the EndMarker
    public float sourceFps = 10f;
    public float receiverFps = 12f;
    private UISpriteSheetAnimator receiverAnim;
    private bool receiverActive;

    private GridTile[,] grid;
    private int startRow;
    private int endRow;
    private int[] tileRotations;
    private List<Vector2Int> solutionPath;
    private int[] targetRotations; // Target rotations to ensure solvability
    private bool solvingSequence;

    public Sprite[] burstFrames;

    private void SetupTileAnimation(GridTile tile, bool isFilled)
    {
        // Set background plate
        if (basePlateSprite != null) { tile.Image.sprite = basePlateSprite; tile.Image.color = new Color(.56f,.64f,.72f); }

        Image targetImg = PipeArtwork(tile.transform, "PipeOverlay");
        targetImg.raycastTarget = false;
        UISpriteSheetAnimator anim = targetImg.GetComponent<UISpriteSheetAnimator>();
        if (anim == null) anim = targetImg.gameObject.AddComponent<UISpriteSheetAnimator>();

        // Only the Cross-Junction (type 3) still needs a second overlay arm. The
        // elbow (type 1) now uses dedicated curved art (pipeAnimations[1]) whose
        // openings are pre-centred on the top/right edges, so it connects cleanly
        // with the straight pieces under any tile rotation.
        // The Cross-Junction (type 3) and the Elbow (type 1) both need a second
        // overlay arm. Every other shape uses a single overlay.
        Transform t2 = tile.transform.Find("PipeOverlay2");
        bool needsSecondArm = (tile.type == 3 || tile.type == 2 || tile.type == 1);
        if (t2 != null && !needsSecondArm)
        {
            Destroy(t2.gameObject);
            t2 = null;
        }

        if (tile.type == 3) // Cross-Junction: two FULL straight pipes crossed.
        {
            targetImg.type = UnityEngine.UI.Image.Type.Simple;
            targetImg.fillAmount = 1f;
            targetImg.rectTransform.localRotation = Quaternion.identity;
            SetupAnimatorForType(anim, targetImg, 0, isFilled);

            UnityEngine.UI.Image targetImg2 = EnsureSecondArm(tile, ref t2, 90f);
            if (targetImg2 != null)
            {
                targetImg2.type = UnityEngine.UI.Image.Type.Simple;
                targetImg2.fillAmount = 1f;
                UISpriteSheetAnimator anim2 = targetImg2.GetComponent<UISpriteSheetAnimator>();
                if (anim2 == null) anim2 = targetImg2.gameObject.AddComponent<UISpriteSheetAnimator>();
                SetupAnimatorForType(anim2, targetImg2, 0, isFilled);
            }
        }
        else if (tile.type == 1) // Elbow: two STRAIGHT half-arms forming Top + Right.
        {
            // Reuse the straight pipe art so the elbow's openings, brass flanges,
            // glass style and water animation are pixel-identical to the straight
            // pieces it connects to. Each arm is the straight sprite clipped to its
            // right half; one stays horizontal (Right opening) and the cloned arm is
            // rotated +90 degrees (Top opening). At tile rotation 0 this is Top|Right,
            // matching GetRotatedPorts(1, 0).
            ConfigureHalfArm(targetImg, anim, isFilled);

            UnityEngine.UI.Image arm2 = EnsureSecondArm(tile, ref t2, 90f);
            if (arm2 != null)
            {
                UISpriteSheetAnimator anim2 = arm2.GetComponent<UISpriteSheetAnimator>();
                if (anim2 == null) anim2 = arm2.gameObject.AddComponent<UISpriteSheetAnimator>();
                ConfigureHalfArm(arm2, anim2, isFilled);
            }
        }
        else if (tile.type == 2) // T-junction: live art follows left, right and top ports.
        {
            targetImg.type = UnityEngine.UI.Image.Type.Simple;
            targetImg.rectTransform.localRotation = Quaternion.identity;
            SetupAnimatorForType(anim, targetImg, 0, isFilled);
            var arm = EnsureSecondArm(tile, ref t2, 90f);
            if (arm != null)
            {
                var armAnim = arm.GetComponent<UISpriteSheetAnimator>();
                if (armAnim == null) armAnim = arm.gameObject.AddComponent<UISpriteSheetAnimator>();
                ConfigureHalfArm(arm, armAnim, isFilled);
            }
        }
        else
        {
            // Straight pipe (2) render as a single full-size sprite.
            // Tile rotation orients the piece; the overlay stays at identity local
            // rotation so it follows the tile.
            targetImg.type = UnityEngine.UI.Image.Type.Simple;
            targetImg.fillAmount = 1f;
            targetImg.rectTransform.localRotation = Quaternion.identity;
            SetupAnimatorForType(anim, targetImg, tile.type, isFilled);
        }
    }

    // Configures an Image as a half-length straight-pipe arm: the straight sprite
    // clipped to its right half (slightly past centre so the bend corner fills).
    // The second arm is rotated +90 degrees by EnsureSecondArm to make the bend.
    private void ConfigureHalfArm(UnityEngine.UI.Image img, UISpriteSheetAnimator anim, bool isFilled)
    {
        img.type = UnityEngine.UI.Image.Type.Filled;
        img.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
        img.fillOrigin = (int)UnityEngine.UI.Image.OriginHorizontal.Right;
        img.fillAmount = 0.55f;
        // NOTE: do not touch localRotation here. The main arm keeps the tile's
        // identity rotation; the cloned second arm is rotated +90 by EnsureSecondArm.
        SetupAnimatorForType(anim, img, 0, isFilled); // always straight art (type 0)
    }

    // Ensures a "PipeOverlay2" arm exists (cloned from the main overlay) and gives
    // it the supplied local Z rotation. Returns its Image (or null if unavailable).
    private UnityEngine.UI.Image EnsureSecondArm(GridTile tile, ref Transform t2, float localZ)
    {
        if (t2 == null) t2 = PipeArtwork(tile.transform, "PipeOverlay2").transform;
        if (t2 == null) return null;
        t2.localPosition = Vector3.zero;
        t2.localRotation = Quaternion.Euler(0f, 0f, localZ);
        return t2.GetComponent<UnityEngine.UI.Image>();
    }

    private Image PipeArtwork(Transform parent, string element)
    {
        Transform existing = parent.Find(element);
        if (existing != null) return existing.GetComponent<Image>();
        GameObject go = new GameObject(element, typeof(RectTransform), typeof(Image));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = go.GetComponent<Image>();
        img.raycastTarget = false;
        return img;
    }

    private void SetupAnimatorForType(UISpriteSheetAnimator anim, UnityEngine.UI.Image targetImg, int shapeType, bool isFilled)
    {
        if (pipeAnimations != null && shapeType < pipeAnimations.Length)
        {
            var animSet = pipeAnimations[shapeType];
            Sprite[] frames = isFilled ? animSet.flowFrames : animSet.emptyFrames;
            
            if (frames != null && frames.Length > 0)
            {
                if (anim.frames != frames)
                {
                    anim.PlaySet(frames, 12f, true);
                }
                targetImg.color = Color.white;
            }
            else
            {
                anim.Stop();
                if (animSet.fallback != null) targetImg.sprite = animSet.fallback;
                else if (pipeSprites != null && shapeType < pipeSprites.Length) 
                    targetImg.sprite = pipeSprites[shapeType];
                
                targetImg.color = isFilled ? flowColor : emptyColor;
            }
        }
        else
        {
            anim.Stop();
            if (pipeSprites != null && shapeType < pipeSprites.Length)
                targetImg.sprite = pipeSprites[shapeType];
            targetImg.color = isFilled ? flowColor : emptyColor;
        }
    }
    // Sets the always-on looping flow at the source (StartMarker) and resets the
    // receiver (EndMarker) to its empty state.
    private void SetupSourceReceiver()
    {
        if (startMarker != null && sourceFrames != null && sourceFrames.Length > 0)
        {
            var img = startMarker.GetComponent<UnityEngine.UI.Image>();
            if (img != null)
            {
                img.color = Color.white;
                var anim = img.GetComponent<UISpriteSheetAnimator>();
                if (anim == null) anim = img.gameObject.AddComponent<UISpriteSheetAnimator>();
                anim.PlaySet(sourceFrames, sourceFps, true); // always flowing
            }
        }

        receiverActive = false;
        if(endMarker!=null&&endMarker.GetComponent<Image>() is Image idleReceiver)idleReceiver.color=Color.white;
        if (endMarker != null && receiverFrames != null && receiverFrames.Length > 0)
        {
            var img = endMarker.GetComponent<UnityEngine.UI.Image>();
            if (img != null)
            {
                img.color = Color.white;
                receiverAnim = img.GetComponent<UISpriteSheetAnimator>();
                if (receiverAnim == null) receiverAnim = img.gameObject.AddComponent<UISpriteSheetAnimator>();
                receiverAnim.Stop();
                img.sprite = receiverFrames[0]; // empty drain
            }
        }
    }

    // Receiver filling begins only after the visible sweep touches OUT.
    private void UpdateReceiver(bool reachedEnd)
    {
        if(reachedEnd==receiverActive)return;
        receiverActive=reachedEnd;
        if(endMarker==null)return;
        var img=endMarker.GetComponent<Image>();
        if(img==null)return;
        if(receiverFrames==null||receiverFrames.Length==0)
        {
            img.color=reachedEnd?winColor:Color.white;
            return;
        }
        if(reachedEnd)
        {
            if(receiverAnim!=null)receiverAnim.PlaySet(receiverFrames,Mathf.Max(receiverFps,30f),false);
            else img.sprite=receiverFrames[receiverFrames.Length-1];
        }
        else
        {
            if(receiverAnim!=null)receiverAnim.Stop();
            img.sprite=receiverFrames[0];
        }
    }

    public RectTransform startMarker;
    public RectTransform endMarker;

    private PipePulseLayout plan;
    private bool[] damaged;
    private float[] ruptureAxis;
    private readonly List<int> feeding = new();
    private readonly Dictionary<int,float> pressure = new();
    private readonly List<int> readyToBurst = new();
    private int wetCount;
    private float nextWetAt, wetCadence;
    private bool routedToOutflow;
    private const float TurnTime = .115f;
    private const float FlowSweep = .26f;
    private const float BurstIgnition = .19f;
    public int BurstCount { get; private set; }
    public int WeakPipeCount => plan?.decoys.Count ?? 0;
    public bool ReceiverFilling => receiverActive;
    public bool IsPipeDamaged(int x,int y)=>grid!=null&&x>=0&&y>=0&&x<columns&&y<rows&&damaged[x+y*columns];

    protected override void BuildBoard()
    {
        ClearBoard();
        int tier=Mathf.Clamp(difficulty,1,4);
        columns=tier>=3?8:tier==2?7:6;
        rows=tier>=3?6:5;
        plan=PipePulseLayout.Generate(columns,rows,tier>=3?4:3,OpeningTurnFloor,rng);
        grid=new GridTile[columns,rows];
        damaged=new bool[columns*rows];
        ruptureAxis=new float[columns*rows];
        solutionPath=new List<Vector2Int>(plan.path.Count);
        foreach(int id in plan.path)solutionPath.Add(new Vector2Int(id%columns,id/columns));
        tileRotations=new int[columns*rows];
        targetRotations=new int[columns*rows];
        for(int i=0;i<tileRotations.Length;i++)
        {
            tileRotations[i]=plan.opening[i]*90;
            targetRotations[i]=plan.answer[i]*90;
        }
        startRow=plan.source/columns;
        endRow=plan.drain/columns;
        solvingSequence=false;
        BurstCount=0;

        if(reservoirSlider!=null)
        {
            PrepareFlowMeter();
            reservoirSlider.minValue=0;
            reservoirSlider.maxValue=solutionPath.Count;
            reservoirSlider.value=0;
        }
        float originX=(columns-1)*tileSpacing*.5f, originY=(rows-1)*tileSpacing*.5f;
        Vector2 markerSize=new(tileSpacing,tileSpacing*.55f);
        if(startMarker!=null)
        {
            startMarker.anchoredPosition=new Vector2(-originX-tileSpacing*.75f,originY-startRow*tileSpacing);
            startMarker.sizeDelta=markerSize;
        }
        if(endMarker!=null)
        {
            endMarker.anchoredPosition=new Vector2(originX+tileSpacing*.75f,originY-endRow*tileSpacing);
            endMarker.sizeDelta=markerSize;
        }
        SetupSourceReceiver();

        if(pipePrefab==null||gridContainer==null)return;
        for(int y=0;y<rows;y++)for(int x=0;x<columns;x++)
        {
            int id=x+y*columns;
            var go=Instantiate(pipePrefab,gridContainer);
            var rt=(RectTransform)go.transform;
            rt.anchoredPosition=new Vector2(x*tileSpacing-originX,originY-y*tileSpacing);
            rt.sizeDelta=new Vector2(tileSpacing,tileSpacing);
            GridTile tile=go.GetComponent<GridTile>();
            if(tile==null)continue;
            tile.Init(x,y,plan.shapes[id]);
            tile.transform.localRotation=Quaternion.Euler(0,0,tileRotations[id]);
            grid[x,y]=tile;
            tile.OnClicked+=OnPipeTileClicked;
            SetupTileAnimation(tile,false);
        }
    }

    public int OpeningTurnFloor => difficulty>=4?8:difficulty==3?6:difficulty==2?5:3;

    // The planner proves a unique surviving route across all rotations, so the
    // exact minimal turn count is the sum of the route pieces' independent costs.
    public bool CanReachReceiverWithin(int budget)
    {
        if(plan==null||grid==null||grid[0,startRow]==null||grid[columns-1,endRow]==null)return false;
        int cost=0;
        foreach(int id in plan.path)
        {
            int target=PipePulseLayout.Ports(plan.shapes[id],plan.answer[id]);
            for(int n=0;n<4;n++)
            {
                if(PipePulseLayout.Ports(plan.shapes[id],tileRotations[id]/90+n)!=target)continue;
                cost+=n;
                break;
            }
        }
        return cost<=budget;
    }
    public bool CanWinFromOpeningInOneTurn()=>CanReachReceiverWithin(1);


    private void PrepareFlowMeter()
    {
        // The authored fill is a sibling of the slider, at an unrelated
        // bottom anchor. Slider drives anchors relative to its actual parent,
        // so even one powered pipe expands the board to that stray graphic.
        var fill=reservoirSlider.fillRect;
        var area=reservoirSlider.transform.Find("Fill Area") as RectTransform;
        if(fill!=null && area!=null && fill.parent!=area)
        {
            reservoirSlider.fillRect=null;
            fill.SetParent(area,false);
            fill.anchorMin=Vector2.zero;fill.anchorMax=Vector2.up;
            fill.offsetMin=fill.offsetMax=Vector2.zero;
            reservoirSlider.fillRect=fill;
        }
        reservoirSlider.interactable=false;
        foreach(var img in reservoirSlider.GetComponentsInChildren<Image>(true))
            img.raycastTarget=false;
        if(reservoirSlider.transform.Find("Background")?.GetComponent<Image>() is Image bar)
            bar.color=new Color32(34,43,54,255);
    }

    private void OnPipeTileClicked(UITile tile)=>OnTileClicked(tile as GridTile);

    private void OnTileClicked(GridTile tile)
    {
        if(tile==null||!CanAcceptInput()||solvingSequence||grid[tile.x,tile.y]!=tile)return;
        int id=tile.x+tile.y*columns;
        if(damaged[id]||pressure.ContainsKey(id))return;
        tileRotations[id]=(tileRotations[id]+90)%360;
        tile.SetRotation(tileRotations[id],TurnTime);
        Reroute(id);
    }

    private int PortMask(int id)=>PipePulseLayout.Ports(plan.shapes[id],tileRotations[id]/90);
    private GridTile TileAt(int id)=>grid[id%columns,id/columns];

    private void Reroute(int turned)
    {
        if(plan==null||isTimedOut)return;
        var newFeed=new List<int>(columns*rows);
        bool reachesOut=false;
        int id=plan.source, inlet=3;
        while(id>=0&&!damaged[id]&&TileAt(id)!=null&&!newFeed.Contains(id))
        {
            int mask=PortMask(id);
            if((mask&(1<<inlet))==0)break;
            newFeed.Add(id);
            if(plan.faults[id])break; // unknown weak pipe can get wet, but never sends water through
            int exit=PipePulseLayout.Other(mask,inlet);
            if(id==plan.drain&&exit==1){reachesOut=true;break;}
            id=plan.Neighbor(id,exit);
            inlet=(exit+2)%4;
        }

        int common=0;
        while(common<feeding.Count&&common<newFeed.Count &&
              feeding[common]==newFeed[common]&&feeding[common]!=turned)common++;
        if(common==feeding.Count&&common==newFeed.Count&&reachesOut==routedToOutflow)return;
        int retained=Math.Min(wetCount,common);
        for(int i=retained;i<wetCount;i++)
        {
            int dry=feeding[i];
            if(!damaged[dry]&&!pressure.ContainsKey(dry))SetupTileAnimation(TileAt(dry),false);
        }
        wetCount=retained;
        feeding.Clear();
        feeding.AddRange(newFeed);
        routedToOutflow=reachesOut;
        float delay=(turned>=0?TurnTime:0f);
        nextWetAt=Time.time+delay;
        wetCadence=FlowSweep/Mathf.Max(1,feeding.Count-wetCount);
        if(!reachesOut)UpdateReceiver(false);
        UpdateFlowMeter();

        if(reachesOut&&!solvingSequence)
        {
            solvingSequence=true;
            // Credit the legal final rotation now. The arena holds for the
            // traveling water and receiver fill, without a last-second loss.
            Solve();
        }
    }

    protected override void Update()
    {
        base.Update();
        if(plan==null||isTimedOut||(!isRunning&&!isSolved))return;
        float now=Time.time;
        while(wetCount<feeding.Count&&now>=nextWetAt)
        {
            int id=feeding[wetCount++];
            SetupTileAnimation(TileAt(id),true);
            nextWetAt+=wetCadence;
            if(plan.faults[id]&&!damaged[id]&&!pressure.ContainsKey(id))
            {
                // The atlas is vertical. Preserve the actual arrival axis
                // even if the player redirects the parent while pressure builds.
                int previous=wetCount>1?feeding[wetCount-2]:-1;
                bool horizontal=previous<0||id/columns==previous/columns;
                ruptureAxis[id]=(horizontal?90f:0f)-tileRotations[id];
                pressure.Add(id,now+BurstIgnition);
            }
        }
        if(routedToOutflow&&wetCount==feeding.Count&&feeding.Count>0)UpdateReceiver(true);
        UpdateFlowMeter();

        readyToBurst.Clear();
        foreach(var p in pressure)if(now>=p.Value)readyToBurst.Add(p.Key);
        foreach(int id in readyToBurst)
        {
            pressure.Remove(id);
            damaged[id]=true;
            BurstCount++;
            ShowRupture(TileAt(id),ruptureAxis[id]);
            Reroute(-1);
        }
    }

    private void UpdateFlowMeter()
    {
        if(reservoirSlider==null)return;
        float value=receiverActive?reservoirSlider.maxValue:Mathf.Min(wetCount,reservoirSlider.maxValue-1);
        if(!Mathf.Approximately(reservoirSlider.value,value))reservoirSlider.value=value;
    }

    private void ShowRupture(GridTile tile,float sprayRotation)
    {
        SetupTileAnimation(tile,false);
        tile.Image.color=new Color32(56,43,43,255);
        foreach(string name in new[]{"PipeOverlay","PipeOverlay2"})
        {
            var part=tile.transform.Find(name);
            if(part==null)continue;
            var anim=part.GetComponent<UISpriteSheetAnimator>();
            if(anim!=null)anim.Stop();
            part.GetComponent<Image>().color=new Color32(102,75,66,255);
        }

        // Keep a high-contrast physical X on every permanently unusable pipe.
        Image cap=PipeArtwork(tile.transform,"BrokenCoupling");
        PlaceMarker(cap.rectTransform,Vector2.one*(tileSpacing*.46f),0);
        cap.color=new Color32(36,22,21,250);
        for(int i=0;i<2;i++)
        {
            Image slash=PipeArtwork(cap.transform,"Fracture "+i);
            PlaceMarker(slash.rectTransform,new Vector2(tileSpacing*.37f,tileSpacing*.068f), i==0?45:-45);
            slash.color=new Color32(255,149,84,255);
        }

        PlayErrorSound();
        Image splash=PipeArtwork(tile.transform,"Burst Spray");
        PlaceMarker(splash.rectTransform,Vector2.one*(tileSpacing*1.08f),sprayRotation);
        splash.preserveAspect=true;
        splash.color=Color.white;
        if(burstFrames!=null&&burstFrames.Length>0)
        {
            var anim=splash.gameObject.AddComponent<UISpriteSheetAnimator>();
            anim.PlaySet(burstFrames,25f,false,()=>{if(splash!=null)Destroy(splash.gameObject);});
        }
        else StartCoroutine(RuptureFlash(splash));
    }

    private static void PlaceMarker(RectTransform rect,Vector2 dimensions,float rotation)
    {
        rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
        rect.anchoredPosition=Vector2.zero;
        rect.sizeDelta=dimensions;
        rect.localRotation=Quaternion.Euler(0,0,rotation);
    }

    private IEnumerator RuptureFlash(Image splash)
    {
        for(float t=0;t<.24f&&splash!=null;t+=Time.deltaTime)
        {
            splash.color=new Color(0.38f,.86f,1f,(1-t/.24f)*.65f);
            splash.rectTransform.localScale=Vector3.one*(.28f+t*2.8f);
            yield return null;
        }
        if(splash!=null)Destroy(splash.gameObject);
    }

    public override void AutoSolveChunk()
    {
        if(!CanAcceptInput()||solvingSequence||plan==null)return;
        foreach(int id in plan.path)
        {
            GridTile tile=TileAt(id);
            if(tile==null||PortMask(id)==PipePulseLayout.Ports(plan.shapes[id],plan.answer[id]))continue;
            OnTileClicked(tile);
            return;
        }
        Reroute(-1);
    }

    protected override void ClearBoard()
    {
        feeding.Clear();
        pressure.Clear();
        readyToBurst.Clear();
        wetCount=0;
        routedToOutflow=false;
        if(grid!=null)
            foreach(var tile in grid)
                if(tile!=null)tile.OnClicked-=OnPipeTileClicked;
        if(gridContainer!=null)
            for(int i=gridContainer.childCount-1;i>=0;i--)
            {
                var child=gridContainer.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
    }



    // Engine-free board planning and port tracing. Damage only removes cells
    // outside the planted path, so no combination of bursts can burn the answer.
    private sealed class PipePulseLayout
    {
        public readonly int w, h;
        public readonly int[] shapes, answer, opening, nextOnPath;
        public readonly bool[] faults;
        public readonly List<int> path = new();
        public readonly List<Decoy> decoys = new();
        public int source, drain;
        public struct Decoy { public int from, cell, turn, inlet; }
        private PipePulseLayout(int w, int h)
        {
            this.w=w; this.h=h;
            shapes=new int[w*h]; answer=new int[w*h]; opening=new int[w*h];
            nextOnPath=new int[w*h]; faults=new bool[w*h];
            for (int i=0;i<nextOnPath.Length;i++) nextOnPath[i]=-1;
        }
        public static int Ports(int shape, int quarter)
        {
            int bits=shape==0 ? 10 : 3;
            for(int t=0;t<(quarter&3);t++) bits=(bits>>1)|((bits&1)<<3);
            return bits;
        }
        public static int Other(int mask, int input)
        {
            int exits=mask&~(1<<input);
            for(int d=0;d<4;d++) if((exits&(1<<d))!=0)return d;
            return -1;
        }
        public static int Rotation(int shape, int inlet, int exit)
        {
            int expected=(1<<inlet)|(1<<exit);
            for(int n=0;n<4;n++)if(Ports(shape,n)==expected)return n;
            return -1;
        }
        public int Neighbor(int id, int d)
        {
            int x=id%w, y=id/w;
            switch(d)
            {
                case 0: return y>0 ? id-w : -1;
                case 1: return x<w-1 ? id+1 : -1;
                case 2: return y<h-1 ? id+w : -1;
                case 3: return x>0 ? id-1 : -1;
                default:return -1;
            }
        }
        private int Direction(int a,int b)
        {
            for(int d=0;d<4;d++) if(Neighbor(a,d)==b)return d;
            throw new InvalidOperationException("Disconnected Pipe Pulse route");
        }
        private static void Shuffle<T>(IList<T> a,System.Random r)
        {
            for(int i=a.Count-1;i>0;i--)
            {
                int j=r.Next(i+1);
                (a[i],a[j])=(a[j],a[i]);
            }
        }
        public static PipePulseLayout Generate(int w,int h,int faultsWanted,int actionFloor,System.Random rng,bool fallbackOnly=false)
        {
            var laneSets=new List<int[]>();
            for(int mask=1;mask<(1<<w);mask++)
            {
                if((mask&(mask<<1))!=0)continue; // the solution path must be an induced path
                var lanes=new List<int>();
                for(int x=0;x<w;x++)if((mask&(1<<x))!=0)lanes.Add(x);
                if(lanes.Count==faultsWanted)laneSets.Add(lanes.ToArray());
            }
            for(int attempt=0;attempt<36&&!fallbackOnly;attempt++)
            {
                var lanes=laneSets[rng.Next(laneSets.Count)];
                var heights=new int[lanes.Length+1];
                heights[0]=rng.Next(h);
                for(int j=1;j<heights.Length;j++)
                {
                    int next=rng.Next(h-1);
                    heights[j]=next>=heights[j-1]?next+1:next;
                }
                var chosen=TryBuild(w,h,lanes,heights,faultsWanted,actionFloor,rng);
                if(chosen!=null)return chosen;
            }
            // The row-monotone fallback has no straight off-route shortcut
            // between answer cells. Every jog ends at an elbow with a reachable
            // outside branch, regardless of monotone direction.
            var guaranteedLanes=new int[faultsWanted];
            for(int k=0;k<faultsWanted;k++) guaranteedLanes[k]=2*k+1;
            var ys=new List<int>();
            for(int y=0;y<h;y++)ys.Add(y);
            Shuffle(ys,rng);
            ys.RemoveRange(faultsWanted+1,ys.Count-faultsWanted-1);
            ys.Sort();
            if(rng.Next(2)==0)ys.Reverse();
            return TryBuild(w,h,guaranteedLanes,ys.ToArray(),faultsWanted,actionFloor,rng)
                ?? throw new InvalidOperationException("Pipe Pulse fallback invariant failed");
        }
        private static PipePulseLayout TryBuild(int w,int h,int[] lanes,int[] heights,int faultsWanted,int floor,System.Random r)
        {
            var b=new PipePulseLayout(w,h);
            int y=heights[0], jog=0;
            for(int x=0;x<w;x++)
            {
                b.path.Add(y*w+x);
                if(jog>=lanes.Length||x!=lanes[jog])continue;
                int goal=heights[++jog];
                while(y!=goal)
                {
                    y+=Math.Sign(goal-y);
                    b.path.Add(y*w+x);
                }
            }
            b.source=b.path[0]; b.drain=b.path[b.path.Count-1];
            var onPath=new HashSet<int>(b.path);
            var candidates=new List<Decoy>();
            var distinct=new HashSet<int>();
            for(int i=0;i<b.path.Count;i++)
            {
                int at=b.path[i];
                int inlet=i==0?3:b.Direction(at,b.path[i-1]);
                int outlet=i==b.path.Count-1?1:b.Direction(at,b.path[i+1]);
                b.nextOnPath[at]=outlet;
                b.shapes[at]=(inlet+2)%4==outlet?0:1;
                b.answer[at]=b.RotationFor(at,inlet,outlet);
                for(int turn=0;turn<4;turn++)
                {
                    int mask=Ports(b.shapes[at],turn);
                    int exit=Other(mask,inlet);
                    if((mask&(1<<inlet))==0||exit==outlet)continue;
                    int next=b.Neighbor(at,exit);
                    if(next>=0&&!onPath.Contains(next)&&distinct.Add(next))
                        candidates.Add(new Decoy { from=at, cell=next, turn=turn, inlet=(exit+2)%4 });
                }
            }
            if(candidates.Count<faultsWanted)return null;
            Shuffle(candidates,r);
            b.decoys.AddRange(candidates.GetRange(0,faultsWanted));
            foreach(var d in b.decoys) b.faults[d.cell]=true;
            if(b.CanReachAlternate())return null;

            // Add elbows to the false network when they don't open a second
            // complete route. Hidden weak cells carry the same mix of art.
            var decor=new List<int>();
            for(int i=0;i<w*h;i++)if(!onPath.Contains(i))decor.Add(i);
            Shuffle(decor,r);
            foreach(int i in decor)
            {
                if(r.Next(4)==0)continue;
                b.shapes[i]=1;
                if(!b.faults[i]&&b.CanReachAlternate())b.shapes[i]=0;
            }
            for(int i=0;i<b.opening.Length;i++) b.opening[i]=r.Next(4);
            foreach(int id in b.path)b.opening[id]=b.answer[id];

            // Unique route => each wrong angle costs at least one tap. Keep
            // clockwise steps bounded for shortened repeat timers and bots.
            var mix=b.path.GetRange(1,b.path.Count-1);
            Shuffle(mix,r);
            for(int i=0;i<Math.Min(mix.Count,floor);i++)
                b.opening[mix[i]]=(b.answer[mix[i]]+3)&3;
            for(int turns=1;turns<=3;turns++)
            {
                int angle=(b.answer[b.source]-turns)&3;
                if((Ports(b.shapes[b.source],angle)&8)==0){b.opening[b.source]=angle;break;}
            }
            return b;
        }
        public int RotationFor(int at,int input,int output)=>Rotation(shapes[at],input,output);

        // Deliberately optimistic two-port graph: independently selecting a
        // rotation on each visit can admit impossible loops, never hide a real
        // alternative. Reject any board whose optimistic search reaches OUT
        // after deviating once. A 2-port tile can't leak while on the safe route.
        public bool CanReachAlternate()
        {
            var seen=new bool[w*h*8];
            var queue=new Queue<(int id,int input,bool diverged)>();
            queue.Enqueue((source,3,false));
            while(queue.Count>0)
            {
                var (id,input,diverged)=queue.Dequeue();
                int state=id*8+2*input+(diverged?1:0);
                if(seen[state]||faults[id])continue;
                seen[state]=true;
                for(int turn=0;turn<4;turn++)
                {
                    int mask=Ports(shapes[id],turn);
                    if((mask&(1<<input))==0)continue;
                    int exit=Other(mask,input);
                    bool changed=diverged||nextOnPath[id]!=exit;
                    if(id==drain&&exit==1&&changed)return true;
                    int next=Neighbor(id,exit);
                    if(next>=0)queue.Enqueue((next,(exit+2)%4,changed));
                }
            }
            return false;
        }
    }


}
