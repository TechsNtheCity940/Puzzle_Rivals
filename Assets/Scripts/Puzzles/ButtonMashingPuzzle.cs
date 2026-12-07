using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using TMPro;

public class ButtonMashingPuzzle : BasePuzzle
{
    [Header("Button Mashing")]
    public Button mainButton;
    public TMP_Text counterText;
    public int minClicks = 5;
    public int maxClicks = 15;

    [Header("Art")]
    public Sprite[] buttonFrames; // 0: idle, 1: pressed/click animation frames

    private int _targetClicks;
    private int _currentClicks;
    public int TargetClicks => _targetClicks;
    public int CompletedClicks => _currentClicks;
    private Coroutine pulse;
    private Vector3 idleScale;
    private bool capturedScale;

    protected override void BuildBoard()
    {
        _targetClicks = ScoreGoalCurve.Mash(minClicks, maxClicks, difficulty, rng);
        _currentClicks = 0;
        UpdateUI();

        if (mainButton != null)
        {
            if (!capturedScale) { idleScale=mainButton.transform.localScale;capturedScale=true; }
            ResetFeedback();
            mainButton.onClick.RemoveListener(OnButtonClick);
            mainButton.onClick.AddListener(OnButtonClick);
            
            // Set up animator if frames exist
            if (mainButton.image == null) return;
            UISpriteSheetAnimator anim = mainButton.image.GetComponent<UISpriteSheetAnimator>();
            if (anim == null) anim = mainButton.image.gameObject.AddComponent<UISpriteSheetAnimator>();
            anim.loop = false;
            anim.playOnEnable = false;
            if (buttonFrames != null && buttonFrames.Length > 0)
                mainButton.image.sprite = buttonFrames[0];
        }
    }

    private void OnButtonClick()
    {
        if (!CanAcceptInput()) return;

        _currentClicks++;
        UpdateUI();

        // Visual feedback: Scale pulse
        if(pulse!=null)StopCoroutine(pulse);
        if(mainButton!=null)pulse=StartCoroutine(PulseButton());

        // Visual feedback: Sprite animation
        UISpriteSheetAnimator anim = mainButton!=null && mainButton.image!=null
            ? mainButton.image.GetComponent<UISpriteSheetAnimator>() : null;
        if (anim != null && buttonFrames != null && buttonFrames.Length > 1)
        {
            anim.PlaySet(buttonFrames, 20f, false, () => {
                // Reset to idle frame after animation completes
                if (buttonFrames.Length > 0)
                    mainButton.image.sprite = buttonFrames[0];
            });
        }

        if (_currentClicks >= _targetClicks)
        {
            Solve();
        }
    }

    private System.Collections.IEnumerator PulseButton()
    {
        Vector3 startScale = mainButton.transform.localScale;
        // Compress under the tap rather than expanding outside the play area.
        Vector3 peakScale = idleScale * .94f;
        float duration = 0.065f;
        float elapsed = 0;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            mainButton.transform.localScale = Vector3.Lerp(startScale, peakScale, elapsed / duration);
            yield return null;
        }

        elapsed = 0;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            mainButton.transform.localScale = Vector3.Lerp(peakScale, idleScale, elapsed / duration);
            yield return null;
        }
        mainButton.transform.localScale = idleScale;
        pulse=null;
    }

    private void ResetFeedback()
    {
        if(pulse!=null){StopCoroutine(pulse);pulse=null;}
        if(mainButton==null || !capturedScale)return;
        mainButton.transform.localScale=idleScale;
        var image=mainButton.image;
        if(image==null)return;
        var animator=image.GetComponent<UISpriteSheetAnimator>();
        if(animator!=null)animator.Stop();
        if(buttonFrames!=null && buttonFrames.Length>0)image.sprite=buttonFrames[0];
    }

    public override void StopPuzzle()
    {
        base.StopPuzzle();
        ResetFeedback();
    }

    private void UpdateUI()
    {
        if (counterText != null)
        {
            counterText.text = (_targetClicks - _currentClicks).ToString();
        }
    }

    public override void AutoSolveChunk()
    {
        OnButtonClick();
    }
}