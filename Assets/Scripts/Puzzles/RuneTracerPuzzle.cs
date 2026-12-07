using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Keep the script/prefab identity so the former Rune Trace slot in both game
// modes and the rotation bag now opens Cargo Lock without a serialized migration.
public class RuneTracerPuzzle : BasePuzzle, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    [Header("Legacy prefab bindings")]
    public Image runeImage;
    public Sprite runePathSprite;
    public Sprite[] traceAnimFrames;
    public RectTransform container;
    public float tolerance = 50f;
    // Older private fixtures compile against these fields but no trace mechanic runs.
    public int StrokeNumber => 0;
    public int StrokeCount => 0;
    public bool NeedsRelease => false;
    public IReadOnlyList<int> StrokeEndIndices => System.Array.Empty<int>();

    const float Tile = 110f;
    const float SlideTime = .115f;
    static readonly Color[] Labels = {
        new Color32(107,244,240,255), new Color32(255,192,108,255), new Color32(243,153,233,255)
    };
    static readonly string[] Ids = {"A","B","C"};
    static readonly Dictionary<string,Sprite> Art = new();
    readonly Stack<(int state,int pushes)> history = new();
    RectTransform view;
    Image[] crates, docks;
    Image pusher;
    TMP_Text undoText;
    int moves, pushes, solutionState, solutionIndex;
    int[] solution;
    bool animating;
    Coroutine slide;
    string notice;
    float noticeUntil;

    public CargoLockBoard CargoBoard { get; private set; }
    public int CargoState { get; private set; }
    public int CargoDocked => CargoBoard?.Docked(CargoState) ?? 0;
    public int CargoCrates => CargoBoard?.Docks.Length ?? 0;
    public int CargoMoves => moves;
    public int CargoPushes => pushes;
    public RectTransform BoardSurface { get; private set; }
    public Button UndoControl { get; private set; }
    public string CargoGuide => "Push crates to their matching docks. Use Undo if stuck.";
    public string CargoStatus => isSolved ? "CARGO SECURED" :
        Time.time<noticeUntil && !string.IsNullOrEmpty(notice) ? notice :
        $"{CargoDocked}/{CargoCrates} DOCKED   |   {moves} MOVES";
    public int RecommendedDestination
    {
        get
        {
            if (CargoBoard == null || CargoDocked == CargoCrates) return -1;
            if (solutionState != CargoState || solution == null || solutionIndex >= solution.Length)
            {
                solution = CargoBoard.FindSolution(CargoState);
                solutionState = CargoState; solutionIndex = 0;
            }
            return solution == null || solutionIndex >= solution.Length ? -1 :
                CargoLockBoard.Neighbor(CargoLockBoard.Player(CargoState),solution[solutionIndex]);
        }
    }

    protected override bool HandlesDirectionalInversion => true;

    protected override void BuildBoard()
    {
        ClearBoard();
        puzzleName = "Cargo Lock";
        if (runeImage != null) { runeImage.enabled = false; runeImage.raycastTarget = false; }
        if (TryGetComponent<Image>(out var shell)) shell.raycastTarget = false;
        CargoBoard = CargoLockBoard.Generate(difficulty, rng);
        CargoState = CargoBoard.InitialState;
        solution = CargoBoard.OpeningSolution;
        solutionState = CargoState; solutionIndex = moves = pushes = 0;
        notice = null; noticeUntil = 0;
        history.Clear();
        if (container == null) container = transform as RectTransform;
        view = Rect(container, "Cargo Lock Playfield", new Vector2(0,36), Vector2.zero);

        var boardBack = Picture(view,"Warehouse Frame",Vector2.zero,new Vector2(Tile * 7 + 30, Tile * 7 + 30),
            "board",new Color32(35,54,67,255));
        for (var cell = 0; cell < CargoLockBoard.Cells; cell++)
        {
            bool wall = CargoBoard.Walls[cell];
            string sprite = wall ?
                ((CargoLockBoard.X(cell)+CargoLockBoard.Y(cell))%3==0?"wall_stripe":"wall") :
                ((CargoLockBoard.X(cell)+CargoLockBoard.Y(cell))%2==0?"floor":"floor_alt");
            Picture(boardBack.rectTransform, "Cell "+cell, CellLocal(cell), new Vector2(Tile-4,Tile-4), sprite,
                wall ? new Color32(76,93,109,255) : new Color32(23,35,53,255));
        }

        docks = new Image[CargoCrates]; crates = new Image[CargoCrates];
        for (int i = 0; i < CargoCrates; i++)
        {
            docks[i] = Picture(view,"Dock "+Ids[i],CellLocal(CargoBoard.Docks[i]),Vector2.one*(Tile-10),
                "dock"+i,Labels[i]);
            var dockLabel = Text(docks[i].rectTransform, Ids[i], Vector2.zero, Vector2.one*70, 43, Labels[i]);
            dockLabel.fontStyle=FontStyles.Bold;
        }
        for (int i = 0; i < CargoCrates; i++)
        {
            crates[i] = Picture(view,"Crate "+Ids[i],CellLocal(CargoLockBoard.Crate(CargoState,i)),Vector2.one*(Tile-18),
                "crate"+i,Labels[i]);
            var crateLabel = Text(crates[i].rectTransform, Ids[i], Vector2.zero, Vector2.one*74, 47,
                new Color32(238,249,255,255));
            crateLabel.fontStyle=FontStyles.Bold;
        }
        pusher = Picture(view,"Cargo Tug",CellLocal(CargoLockBoard.Player(CargoState)),Vector2.one*(Tile-20),
            "tug", new Color32(218,238,255,255));

        // One continuous hit plane keeps sprite/alpha and viewport changes from
        // punching holes in the playable board. Cell indices drive every input.
        BoardSurface = Picture(view,"Cargo Grid Input",Vector2.zero,Vector2.one*(Tile*7),null,Color.clear).rectTransform;
        var hit = BoardSurface.GetComponent<Image>();
        hit.raycastTarget = true; hit.canvasRenderer.cullTransparentMesh = false;
        var events = BoardSurface.gameObject.AddComponent<EventTrigger>();
        Bind(events,EventTriggerType.PointerClick, OnClickBoard);
        Bind(events,EventTriggerType.EndDrag, OnSwipeBoard);

        var buttonImage = Picture(view,"Undo Cargo Move",new Vector2(0,-442),new Vector2(300,68),"button",
            new Color32(47,67,88,255));
        buttonImage.raycastTarget = true;
        UndoControl = buttonImage.gameObject.AddComponent<Button>();
        UndoControl.targetGraphic = buttonImage;
        var palette = UndoControl.colors; palette.disabledColor = new Color32(120,133,155,255);
        UndoControl.colors = palette;
        var nav = UndoControl.navigation; nav.mode = Navigation.Mode.None; UndoControl.navigation = nav;
        UndoControl.onClick.AddListener(()=> { if (inputEnabled) UndoLastMove(); });
        undoText = Text(buttonImage.rectTransform,"UNDO",Vector2.zero,new Vector2(280,64),37, Color.white);
        UpdateStatusArt();
    }

    static void Bind(EventTrigger events, EventTriggerType type, System.Action<PointerEventData> action)
    {
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(data => { if(data is PointerEventData evt) action(evt); });
        events.triggers.Add(entry);
    }

    protected override void ClearBoard()
    {
        if (slide != null) StopCoroutine(slide);
        slide = null; animating = false;
        if (view != null) { view.gameObject.SetActive(false); Destroy(view.gameObject); }
        view = null; BoardSurface = null; UndoControl = null;
    }

    public override void StopPuzzle()
    {
        base.StopPuzzle();
        if (slide != null) StopCoroutine(slide);
        slide = null; animating = false;
    }

    // The original prefab implements legacy handlers; dynamically created cargo
    // hit art receives this mode's end-of-drag/click events instead.
    public void OnPointerDown(PointerEventData eventData) { }
    public void OnPointerUp(PointerEventData eventData) { }
    public void OnDrag(PointerEventData eventData) { }

    protected override void Update()
    {
        base.Update();
        if (!inputEnabled || !CanAcceptInput() || animating) return;
#if ENABLE_INPUT_SYSTEM
        var key = Keyboard.current;
        if (key == null) return;
        if (key.zKey.wasPressedThisFrame || key.backspaceKey.wasPressedThisFrame) UndoLastMove();
        else if (key.upArrowKey.wasPressedThisFrame || key.wKey.wasPressedThisFrame) Move(0,true);
        else if (key.rightArrowKey.wasPressedThisFrame || key.dKey.wasPressedThisFrame) Move(1,true);
        else if (key.downArrowKey.wasPressedThisFrame || key.sKey.wasPressedThisFrame) Move(2,true);
        else if (key.leftArrowKey.wasPressedThisFrame || key.aKey.wasPressedThisFrame) Move(3,true);
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Backspace)) UndoLastMove();
        else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) Move(0,true);
        else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Move(1,true);
        else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) Move(2,true);
        else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Move(3,true);
#endif
    }

    void OnClickBoard(PointerEventData evt)
    {
        if (!inputEnabled || !CanAcceptInput() || evt.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(BoardSurface,evt.position,evt.pressEventCamera,out var at))
            return;
        int x=Mathf.FloorToInt(at.x/Tile+3.5f), y=Mathf.FloorToInt(3.5f-at.y/Tile);
        if (x>=0 && x<7 && y>=0 && y<7) TryCell(CargoLockBoard.Cell(x,y));
    }

    void OnSwipeBoard(PointerEventData evt)
    {
        if (!inputEnabled || !CanAcceptInput() || evt.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(BoardSurface,evt.pressPosition,evt.pressEventCamera,out var start) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(BoardSurface,evt.position,evt.pressEventCamera,out var end)) return;
        Vector2 delta = end-start;
        if (delta.sqrMagnitude < Tile*Tile*.22f) return;
        Move(Mathf.Abs(delta.x)>Mathf.Abs(delta.y)?(delta.x>0?1:3):(delta.y>0?0:2),true);
    }

    bool TryCell(int cell)
    {
        if (CargoBoard == null) return false;
        int from = CargoLockBoard.Player(CargoState);
        for(int d=0;d<4;d++)
            if(CargoLockBoard.Neighbor(from,d)==cell) return Move(d,true);
        return false;
    }

    bool Move(int requestedDirection,bool human)
    {
        if(CargoBoard==null || animating || !CanAcceptInput()) return false;
        int d = human && isInverted ? (requestedDirection+2)%4 : requestedDirection;
        int before = CargoState;
        if (!CargoBoard.TryMove(before,d,out var next,out var pushed))
        {
            if(human){SetNotice("BLOCKED");PlayErrorSound();}
            return false;
        }
        history.Push((before,pushes)); moves++;
        if (pushed>=0) pushes++;
        CargoState = next;
        if(solution!=null && solutionState==before && solutionIndex<solution.Length && solution[solutionIndex]==d)
        {solutionIndex++;solutionState=next;}
        else solution = null;
        noticeUntil = 0;
        bool docked = pushed>=0 && CargoLockBoard.Crate(next,pushed)==CargoBoard.Docks[pushed];
        if (pushed>=0 && CargoBoard.FindCorneredCrate(next)>=0) SetNotice("CRATE TRAPPED   |   UNDO");
        else if (docked) PlayRotateSound();
        if (pusher != null)
        {
            pusher.rectTransform.localRotation=Quaternion.Euler(0,0,-d*90);
            slide=StartCoroutine(Slide(before,next,pushed,docked));
        }
        UpdateStatusArt();
        // Deadline outcome lands immediately; the arena keeps the board up
        // briefly for the last slide and docking pulse.
        if(CargoDocked==CargoCrates) Solve();
        return true;
    }

    public bool UndoLastMove()
    {
        if (history.Count==0 || animating || !CanAcceptInput()) return false;
        int before=CargoState;
        var previous=history.Pop(); CargoState=previous.state; pushes=previous.pushes;
        moves=Mathf.Max(0,moves-1); solution=null; noticeUntil=0;
        int crate=-1;
        for(int i=0;i<CargoCrates;i++)
            if(CargoLockBoard.Crate(before,i)!=CargoLockBoard.Crate(CargoState,i)){crate=i;break;}
        if(pusher!=null) slide=StartCoroutine(Slide(before,CargoState,crate,false));
        UpdateStatusArt();
        return true;
    }

    IEnumerator Slide(int before,int after,int crate,bool docked)
    {
        animating = true;
        Vector2 a=CellLocal(CargoLockBoard.Player(before)),b=CellLocal(CargoLockBoard.Player(after));
        Vector2 c=crate>=0?CellLocal(CargoLockBoard.Crate(before,crate)):default;
        Vector2 e=crate>=0?CellLocal(CargoLockBoard.Crate(after,crate)):default;
        for(float elapsed=0;elapsed<SlideTime;elapsed+=Time.unscaledDeltaTime)
        {
            float t=Mathf.SmoothStep(0,1,elapsed/SlideTime);
            pusher.rectTransform.anchoredPosition=Vector2.Lerp(a,b,t);
            if(crate>=0) crates[crate].rectTransform.anchoredPosition=Vector2.Lerp(c,e,t);
            yield return null;
        }
        pusher.rectTransform.anchoredPosition=b;
        if(crate>=0) crates[crate].rectTransform.anchoredPosition=e;
        if(docked) StartCoroutine(DockPulse(crate));
        animating=false; slide=null; UpdateStatusArt();
    }

    IEnumerator DockPulse(int i)
    {
        var dock=docks[i];
        for(float elapsed=0;elapsed<.2f && dock!=null;elapsed+=Time.unscaledDeltaTime)
        {
            float t=Mathf.Sin(elapsed/.2f*Mathf.PI);
            dock.rectTransform.localScale=Vector3.one*(1f+t*.12f);
            yield return null;
        }
        if(dock!=null) dock.rectTransform.localScale=Vector3.one;
    }

    void SetNotice(string message) { notice=message;noticeUntil=Time.time+.95f; }

    void UpdateStatusArt()
    {
        if (UndoControl!=null)
        {
            UndoControl.interactable=moves>0 && !animating && !isSolved && !isTimedOut;
            undoText.color=UndoControl.interactable?Color.white:new Color32(169,183,200,255);
        }
        if(crateArtReady()) for(int i=0;i<CargoCrates;i++)
        {
            bool secured = CargoLockBoard.Crate(CargoState,i)==CargoBoard.Docks[i];
            var chip = SpriteFor(secured?"locked"+i:"crate"+i);
            if(chip!=null) crates[i].sprite=chip;
        }
    }

    bool crateArtReady()=>crates!=null && crates.Length==CargoCrates && (crates.Length==0||crates[0]!=null);

    public override void AutoSolveChunk()
    {
        if(!CanAcceptInput() || animating || CargoBoard==null)return;
        int next=RecommendedDestination;
        if(next<0){if(CargoDocked<CargoCrates)UndoLastMove();return;}
        int from=CargoLockBoard.Player(CargoState);
        for(int d=0;d<4;d++)
            if(CargoLockBoard.Neighbor(from,d)==next){Move(d,false);return;}
    }

    public Vector3 CellCenterWorld(int cell)=>view.TransformPoint(CellLocal(cell));
    static Vector2 CellLocal(int cell)=>new((CargoLockBoard.X(cell)-3)*Tile,(3-CargoLockBoard.Y(cell))*Tile);

    static Sprite SpriteFor(string name)
    {
        if(name==null)return null;
        if (!Art.TryGetValue(name,out var sprite)) Art[name]=sprite=Resources.Load<Sprite>("CargoLock/"+name);
        return sprite;
    }

    static RectTransform Rect(Transform parent,string name,Vector2 position,Vector2 size)
    {
        var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent,false);r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
        r.anchoredPosition=position;r.sizeDelta=size;return r;
    }

    static Image Picture(Transform parent,string name,Vector2 position,Vector2 size,string asset,Color fallback)
    {
        var image=Rect(parent,name,position,size).gameObject.AddComponent<Image>();
        image.sprite=SpriteFor(asset);image.color=image.sprite!=null?Color.white:fallback;
        image.raycastTarget=false;return image;
    }

    static TMP_Text Text(Transform parent,string value,Vector2 position,Vector2 size,float fontSize,Color color)
    {
        var label=Rect(parent,"Cargo Label",position,size).gameObject.AddComponent<TextMeshProUGUI>();
        label.text=value;label.fontSize=fontSize;label.alignment=TextAlignmentOptions.Center;label.color=color;
        label.raycastTarget=false;return label;
    }
}

