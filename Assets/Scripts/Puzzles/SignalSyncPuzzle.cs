using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SignalSyncPuzzle : BasePuzzle
{
    [Header("Wave Rendering")]
    public UILineRenderer targetWave;
    public UILineRenderer userWave;
    public int points = 100;

    [Header("Sliders")]
    public Slider freqSlider;
    public Slider ampSlider;
    public Slider phaseSlider;

    private int RepeatTier => Mathf.Clamp(difficulty-1,0,3);
    private float FrequencyTolerance => .10f-RepeatTier*.014f;
    private float AmplitudeTolerance => .10f-RepeatTier*.014f;
    private float PhaseTolerance => 10f-RepeatTier*1.4f; // degrees, including the 0/360 seam
    private float LockHoldSeconds => .30f+RepeatTier*.10f;
    private float targetFreq, targetAmp, targetPhase;
    private float userFreq, userAmp, userPhase;
    private Vector2[] targetPoints, userPoints;
    private TMP_Text freqLabel, ampLabel, phaseLabel;
    private float lockSeconds;

    public int LockedControls { get; private set; }
    public bool IsTuned => LockedControls == 3;
    public bool IsHoldingLock => IsTuned && !isSolved && lockSeconds > 0f;

    protected override void BuildBoard()
    {
        // Each goal is inside the actual continuous slider's representable range.
        // Construct each independent opening error, rather than reject a random
        // board and risk an easy fallback when a generation retry cap is reached.
        targetFreq = Sample(1.25f, 3.65f);
        targetAmp = Sample(.50f, 1.04f);
        targetPhase = Sample(.12f, .88f) * Mathf.PI * 2f;

        lockSeconds = 0f;
        LockedControls = 0;
        SetSlider(freqSlider, OffsetStart((targetFreq-.5f)/4f,.13f,.24f));
        SetSlider(ampSlider, OffsetStart(targetAmp/1.5f,.13f,.22f));
        SetSlider(phaseSlider, OffsetStart(targetPhase/(Mathf.PI*2f),.13f,.23f));
        var skin = targetWave != null && targetWave.transform.parent != null ?
            targetWave.transform.parent.GetComponent<Image>() : null;
        var scope=PuzzleProductionArt.Sprite("wave_scope");
        if(skin!=null && skin.name=="Frame" && scope!=null)
        {
            skin.sprite=scope;skin.type=Image.Type.Simple;skin.color=Color.white;skin.raycastTarget=false;
        }
        StyleSlider(freqSlider);StyleSlider(ampSlider);StyleSlider(phaseSlider);
        freqLabel=FindLabel(freqSlider);
        ampLabel=FindLabel(ampSlider);
        phaseLabel=FindLabel(phaseSlider);

        if (!ReadSliders()) return;
        // Render and label the real slider values on the very first frame.
        UpdateTuningReadout();
        DrawWaves();
    }

    private float Sample(float min,float max) => Mathf.Lerp(min,max,(float)rng.NextDouble());

    private float OffsetStart(float target,float min,float max)
    {
        float delta=Sample(min,max);
        float after=target+(rng.Next(2)==0 ? -delta : delta);
        return after<0f || after>1f ? 2f*target-after : after;
    }

    private static void SetSlider(Slider slider,float normalized)
    {
        if(slider==null)return;
        slider.wholeNumbers=false;
        slider.SetValueWithoutNotify(Mathf.Lerp(slider.minValue,slider.maxValue,normalized));
    }

    private static void StyleSlider(Slider slider)
    {
        if(slider==null||slider.handleRect==null)return;
        var knob=PuzzleProductionArt.Sprite("wave_knob");
        if(knob==null)return;
        var artwork=slider.handleRect.Find("Authored dial")?.GetComponent<Image>();
        if(artwork==null)
        {
            artwork=new GameObject("Authored dial",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            artwork.rectTransform.SetParent(slider.handleRect,false);
            artwork.rectTransform.anchorMin=artwork.rectTransform.anchorMax=Vector2.one*.5f;
            artwork.rectTransform.anchoredPosition=Vector2.zero;
            artwork.rectTransform.sizeDelta=new Vector2(62,62);
            artwork.sprite=knob;artwork.preserveAspect=true;artwork.raycastTarget=false;
        }
        if(slider.handleRect.TryGetComponent<Image>(out var root))root.color=Color.clear;
    }

    private static TMP_Text FindLabel(Slider slider)
    {
        if(slider!=null)
            foreach(var label in slider.GetComponentsInChildren<TMP_Text>(true))
                if(label.name=="SliderLabel")return label;
        return null;
    }

    public override void StopPuzzle()
    {
        base.StopPuzzle();
        lockSeconds=0f;
    }

    protected override void Update()
    {
        base.Update();
        if (!CanAcceptInput() || !ReadSliders())
        {
            lockSeconds=0f;
            return;
        }
        DrawWaves();
        UpdateTuningReadout();
        lockSeconds=IsTuned ? lockSeconds+Time.deltaTime : 0f;
        if(lockSeconds>=LockHoldSeconds)Solve();
    }

    private bool ReadSliders()
    {
        if (freqSlider==null || ampSlider==null || phaseSlider==null) return false;
        userFreq = freqSlider.normalizedValue * 4f + .5f;
        userAmp = ampSlider.normalizedValue * 1.5f;
        userPhase = phaseSlider.normalizedValue * Mathf.PI * 2f;
        return true;
    }

    private void DrawWaves()
    {
        int count=Mathf.Max(2,points);
        if(targetPoints==null || targetPoints.Length!=count){
            targetPoints=new Vector2[count];userPoints=new Vector2[count];
        }

        const float width = 800f;
        const float height = 400f;
        float animation=Time.time*2f;

        for (int i = 0; i < count; i++)
        {
            float x = (float)i / (count-1);
            float tx = x * Mathf.PI * 2f * targetFreq + targetPhase + animation;
            float ux = x * Mathf.PI * 2f * userFreq + userPhase + animation;

            targetPoints[i]=new Vector2(x * width - width/2, Mathf.Sin(tx) * targetAmp * height/2);
            userPoints[i]=new Vector2(x * width - width/2, Mathf.Sin(ux) * userAmp * height/2);
        }

        if (targetWave != null) { targetWave.points = targetPoints; targetWave.SetVerticesDirty(); }
        if (userWave != null) { userWave.points = userPoints; userWave.SetVerticesDirty(); }
    }

    private void UpdateTuningReadout()
    {
        bool f=Mathf.Abs(userFreq-targetFreq)<FrequencyTolerance;
        bool a=Mathf.Abs(userAmp-targetAmp)<AmplitudeTolerance;
        bool p=PhaseError()<PhaseTolerance;
        LockedControls=(f?1:0)+(a?1:0)+(p?1:0);
        SetLabel(freqLabel,"Frequency",f,userFreq<targetFreq);
        SetLabel(ampLabel,"Amplitude",a,userAmp<targetAmp);
        // The control is a linear track, even though matching treats the wave
        // cyclically. Keep the direction cue valid at the track's endpoints.
        SetLabel(phaseLabel,"Phase",p,userPhase<targetPhase);
    }

    private float PhaseError() =>
        Mathf.Abs(Mathf.DeltaAngle(userPhase * Mathf.Rad2Deg, targetPhase * Mathf.Rad2Deg));

    private static void SetLabel(TMP_Text label,string name,bool matched,bool low)
    {
        if(label==null)return;
        var next=name+"  /  "+(matched?"LOCKED":low?"LOW":"HIGH");
        if(label.text==next)return;
        label.text=next;
        label.color=matched ? new Color32(141,244,192,255) : new Color32(211,229,248,255);
    }

    public override void AutoSolveChunk()
    {
        if (!CanAcceptInput() || !ReadSliders()) return;
        // A bot command uses the same one-control move as the human slider path.
        if(Mathf.Abs(userFreq-targetFreq)>=FrequencyTolerance)
            freqSlider.normalizedValue=(targetFreq-.5f)/4f;
        else if(Mathf.Abs(userAmp-targetAmp)>=AmplitudeTolerance)
            ampSlider.normalizedValue=targetAmp/1.5f;
        else if(PhaseError()>=PhaseTolerance)
            phaseSlider.normalizedValue=targetPhase/(Mathf.PI*2f);
    }
}
