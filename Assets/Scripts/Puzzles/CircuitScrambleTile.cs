using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Circuit tile topology and animation are independent. Inactive wires never
// loop a powered sheet, and branch arms reuse the matching authored trace.
public class CircuitScrambleTile : UITile
{
    public int type;
    public int rotation;
    private Sprite idleSprite, componentIdle, componentLive, armLive;
    private Sprite[] authoredFlow;
    private Sprite[] liveFrames;
    private Color idleTint=Color.white;
    private bool live;
    private readonly Image[] arms=new Image[4];
    private TMP_Text label;
    private RectTransform calibrationBadge;
    private TMP_Text calibrationLabel;
    private bool isBranch, burnt;
    private Image shortFlash;
    private float flashEnd;
    private float phaseOffset;
    private int frame=-1;

    public Image OverlayImage
    {
        get
        {
            var t=transform.Find("FlowOverlay");
            return t!=null?t.GetComponent<Image>():null;
        }
    }

    public override void Init(int gx,int gy)=>base.Init(gx,gy);

    public void Init(int t,int gx,int gy,int rot)
    {
        base.Init(gx,gy);
        type=t;
        phaseOffset=(gx+gy*2)*.055f;
        var overlay=OverlayImage;
        if(overlay!=null)overlay.gameObject.SetActive(false);
        SetRotation(rot);
    }

    public override void SetSprite(Sprite sprite)
    {
        idleSprite=sprite;
        if(!live || liveFrames==null || liveFrames.Length==0)Image.sprite=sprite;
    }

    public void UseAuthoredConduit(bool corner)
    {
        var key=corner?"wire_corner":"wire_straight";
        componentIdle=PuzzleProductionArt.Sprite(key);
        componentLive=PuzzleProductionArt.Sprite(key+"_live");
        authoredFlow=PuzzleProductionArt.CircuitFrames(corner);
        if(componentIdle!=null)
        {
            Image.sprite=componentIdle;
            Image.type=Image.Type.Simple;
            Image.preserveAspect=false;
        }
    }

    public void SetRotation(int deg)
    {
        rotation=((deg%360)+360)%360;
        transform.localRotation=Quaternion.Euler(0f,0f,rotation);
        PositionCalibration();
    }
    public void Rotate()=>SetRotation(rotation+90);

    public void ConfigureArms(int ports,Sprite trace)
    {
        isBranch=true;
        branchBase=PuzzleProductionArt.Sprite("wire_straight") ?? trace;
        armLive=PuzzleProductionArt.Sprite("wire_straight_live");
        trace=branchBase;
        for(int d=0;d<4;d++)
        {
            if((ports&(1<<d))==0)continue;
            Image arm=CreateArm(d,"Circuit trace");
            arm.sprite=trace;
            if(trace!=null)
            {
                arm.type=Image.Type.Filled;
                arm.fillMethod=Image.FillMethod.Horizontal;
                arm.fillOrigin=(int)Image.OriginHorizontal.Right;
                arm.fillAmount=.53f;
            }
            else ConfigurePortSize(arm,d);
            arms[d]=arm;
        }
    }

    public void ConfigurePorts(int ports)
    {
        for(int d=0;d<4;d++)
        {
            if((ports&(1<<d))==0)continue;
            Image arm=CreateArm(d,"Terminal contact");
            ConfigurePortSize(arm,d);
            arms[d]=arm;
        }
    }

    private Image CreateArm(int d,string description)
    {
        var obj=new GameObject(description+" "+d,typeof(RectTransform),typeof(Image));
        var rt=(RectTransform)obj.transform;rt.SetParent(transform,false);
        rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;
        rt.offsetMin=rt.offsetMax=Vector2.zero;
        rt.localEulerAngles=new Vector3(0,0,90f-d*90f);
        var img=obj.GetComponent<Image>();img.raycastTarget=false;
        return img;
    }

    private void ConfigurePortSize(Image img,int d)
    {
        RectTransform rt=img.rectTransform;
        rt.anchorMin=rt.anchorMax=Vector2.one*.5f;
        rt.pivot=Vector2.one*.5f;
        float side=((RectTransform)transform).rect.width;
        rt.sizeDelta=new Vector2(side*.22f,side*.07f);
        float edge=side*.39f;
        rt.anchoredPosition=d==0?new Vector2(0,edge):d==1?new Vector2(edge,0):
                            d==2?new Vector2(0,-edge):new Vector2(-edge,0);
    }

    public void SetLabel(string labelText,TMP_FontAsset font)
    {
        if(label!=null&&label.text==labelText)return;
        if(label==null)
        {
            var obj=new GameObject("Circuit role",typeof(RectTransform),typeof(TextMeshProUGUI));
            var rt=(RectTransform)obj.transform;rt.SetParent(transform,false);
            rt.anchorMin=new Vector2(.035f,.36f);rt.anchorMax=new Vector2(.965f,.64f);
            rt.offsetMin=rt.offsetMax=Vector2.zero;
            label=obj.GetComponent<TextMeshProUGUI>();
            if(font!=null)label.font=font;
            label.alignment=TextAlignmentOptions.Center;
            label.fontStyle=FontStyles.Bold;
            label.enableAutoSizing=true;label.fontSizeMin=8; label.fontSizeMax=21;
            label.raycastTarget=false;
            label.color=Color.white;
        }
        label.text=labelText;
    }

    public void SetCalibrationLabel(string value,TMP_FontAsset font)
    {
        var shell=new GameObject("Calibration badge",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        calibrationBadge=shell.rectTransform;
        calibrationBadge.SetParent(transform,false);
        calibrationBadge.anchorMin=calibrationBadge.anchorMax=Vector2.one*.5f;
        float side=((RectTransform)transform).rect.width;
        calibrationBadge.sizeDelta=new Vector2(side*.52f,side*.30f);
        shell.color=new Color32(14,21,32,245);
        shell.raycastTarget=false;
        calibrationLabel=new GameObject("Calibration link",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        var labelRect=calibrationLabel.rectTransform;
        labelRect.SetParent(calibrationBadge,false);
        labelRect.anchorMin=Vector2.zero;labelRect.anchorMax=Vector2.one;
        labelRect.offsetMin=labelRect.offsetMax=Vector2.zero;
        if(font!=null)calibrationLabel.font=font;
        calibrationLabel.text=value;
        calibrationLabel.fontSize=side*.27f;
        calibrationLabel.alignment=TextAlignmentOptions.Center;
        calibrationLabel.raycastTarget=false;
        calibrationLabel.fontStyle=FontStyles.Bold;
        SetCalibrationPowered(false);
        PositionCalibration();
    }

    public void SetCalibrationPowered(bool ok)
    {
        if(calibrationLabel!=null)calibrationLabel.color=ok?new Color32(164,255,210,255):new Color32(255,219,135,255);
    }

    private void PositionCalibration()
    {
        if(calibrationBadge==null)return;
        var inverse=Quaternion.Euler(0f,0f,-rotation);
        calibrationBadge.localRotation=inverse;
        calibrationBadge.anchoredPosition=inverse*new Vector3(0f,-((RectTransform)transform).rect.height*.28f,0f);
    }

    public void MarkBurnt(TMP_FontAsset font)
    {
        if(burnt)return;
        burnt=true;
        live=false;
        Paint();
        var panel=new GameObject("Burnt circuit trace",typeof(RectTransform),typeof(Image));
        var rt=(RectTransform)panel.transform;
        rt.SetParent(transform,false);
        rt.anchorMin=new Vector2(.08f,.08f);
        rt.anchorMax=new Vector2(.92f,.92f);
        rt.offsetMin=rt.offsetMax=Vector2.zero;
        rt.localRotation=Quaternion.Euler(0,0,-rotation);
        var plate=panel.GetComponent<Image>();
        plate.raycastTarget=false;
        plate.color=new Color32(80,20,23,215);
        var glyph=new GameObject("Open circuit symbol",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        var gt=glyph.rectTransform;
        gt.SetParent(rt,false);
        gt.anchorMin=Vector2.zero;gt.anchorMax=Vector2.one;
        gt.offsetMin=gt.offsetMax=Vector2.zero;
        if(font!=null)glyph.font=font;
        glyph.raycastTarget=false;
        glyph.alignment=TextAlignmentOptions.Center;
        glyph.fontStyle=FontStyles.Bold;
        glyph.fontSize=((RectTransform)transform).rect.width*.55f;
        glyph.text="X";
        glyph.color=new Color32(255,183,119,255);
        var flash=new GameObject("Arc flash",typeof(RectTransform),typeof(Image));
        var ft=(RectTransform)flash.transform;
        ft.SetParent(rt,false);
        ft.anchorMin=Vector2.zero;ft.anchorMax=Vector2.one;
        ft.offsetMin=ft.offsetMax=Vector2.zero;
        shortFlash=flash.GetComponent<Image>();
        shortFlash.raycastTarget=false;
        shortFlash.color=new Color(1f,.77f,.32f,.96f);
        flashEnd=Time.time+.28f;
    }

    public void ShowPower(bool powered,Color tint,Sprite[] frames)
    {
        if(burnt)return;
        if(authoredFlow!=null)frames=authoredFlow;
        if(live==powered && idleTint==tint && liveFrames==frames)return;
        live=powered;idleTint=tint;liveFrames=frames;frame=int.MinValue;
        Paint();
    }

    private void Update()
    {
        if (live) Paint();
        if(shortFlash!=null)
        {
            float life=Mathf.Clamp01((flashEnd-Time.time)/.28f);
            shortFlash.color=new Color(1f,.77f,.32f,life*life*.96f);
            if(life<=0f){Destroy(shortFlash.gameObject);shortFlash=null;}
        }
    }

    private void Paint()
    {
        bool hasFrames=live&&liveFrames!=null&&liveFrames.Length>0;
        int next=hasFrames?Mathf.FloorToInt((Time.time+phaseOffset)*13f)%liveFrames.Length:-1;
        if (!isBranch)
        {
            if(componentIdle!=null)
            {
                Image.sprite=live?(next>=0?liveFrames[next]:componentLive??componentIdle):componentIdle;
                float level=live?.84f+Mathf.PingPong((Time.time+phaseOffset)*1.15f,.16f):1f;
                Image.color=new Color(level,level,level,1f);
            }
            else
            {
                if(next!=frame)Image.sprite=next<0?idleSprite:liveFrames[next];
                Image.color=idleTint*(live ? 0.86f+Mathf.PingPong((Time.time+phaseOffset)*1.25f,.14f):1f);
            }
        }
        else Image.color=new Color(0,0,0,0);

        foreach(var arm in arms)
        {
            if(arm==null)continue;
            arm.color=idleTint;
            if(!isBranch)continue;
            if(armLive!=null)
            {
                arm.sprite=live?armLive:branchBase;
                arm.color=Color.white;
            }
            else if(next>=0)arm.sprite=liveFrames[next];
            else arm.sprite=branchBase;
        }
        if(burnt)
        {
            Image.color=new Color32(99,59,59,255);
            foreach(var arm in arms)if(arm!=null)arm.color=new Color32(99,59,59,255);
        }
        frame=next;
    }

    private Sprite branchBase;

}