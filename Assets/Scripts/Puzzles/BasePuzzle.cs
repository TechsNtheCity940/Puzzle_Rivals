using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;

/// <summary>
/// Enhanced base class for all puzzles with common functionality to reduce duplication.
/// Provides standardized audio, visual effects, input handling, and lifecycle management.
/// </summary>
public abstract class BasePuzzle : MonoBehaviour
{
    [Header("Base Puzzle")]
    public string puzzleName;
    public float puzzleTime = 30f;
    public bool isSolved = false;
    public bool isTimedOut = false;

    [Header("Brain VS Brain State")]
    public bool isPlayerControlled = true;
    public bool isInteractable = true;
    public bool isInverted = false;
    public float freezeTimer;

    [HideInInspector] public bool inputEnabled = true;
    [HideInInspector] public bool allowAutomatedInput = false;
    [HideInInspector] public int difficulty = 1;

    public event Action<BasePuzzle> OnSolved;
    public event Action<BasePuzzle> OnTimedOut;

    protected System.Random rng = new System.Random();
    protected float timeRemaining;
    protected bool isRunning;
    private Func<float> arenaClock;
    private float arenaClockLimit;
    private float duelBlurUntil, duelInvertUntil, duelScrambleUntil;
    private RectTransform duelFxRoot;
    private Image duelFog, duelOutline;
    private TMP_Text duelFxLabel;
    private Quaternion duelUnflippedRotation;
    private int duelVisualFlags = -1;

    // BvB readouts and debug assertions; these never affect FFA unless an attack is applied.
    public bool IsDuelBlurred => duelBlurUntil > Time.time;
    public bool IsDuelBoardFlipped { get; private set; }
    public int DuelAttackRevision { get; private set; }
    public AttackType LastDuelAttack { get; private set; }
    protected virtual bool HandlesDirectionalInversion => false;
    protected virtual float DuelFreezeSeconds => 3f;


    // ---- Read-only state for HUD binding ----
    public float TimeRemaining => Mathf.Max(0f, arenaClock != null ? arenaClock() : timeRemaining);
    public float NormalizedTimeRemaining
    {
        get
        {
            float limit = arenaClock != null ? arenaClockLimit : puzzleTime;
            return limit > 0f ? Mathf.Clamp01(TimeRemaining / limit) : 0f;
        }
    }
    internal void BindArenaClock(Func<float> remaining, float limit)
    {
        arenaClock = remaining;
        arenaClockLimit = limit;
    }

    internal void ExpireArenaClock()
    {
        if (!isRunning || isSolved || isTimedOut) return;
        OnTimerTick(0f, 0f); // A puzzle may start its own failure presentation.
        if (!isTimedOut) TimeOut();
    }
    public bool IsRunning => isRunning;

    // Common audio references (can be overridden by subclasses)
    protected virtual AudioManager AudioManager => AudioManager.Instance;
    protected virtual GameState GameState => GameState.Instance;

    // Common visual effect settings
    [Header("Visual Effects (override in subclass if needed)")]
    public float shakeDuration = 0.2f;
    public float shakeMagnitude = 5f;
    public Color flashColor = Color.red;
    public float flashDuration = 0.1f;

    // ---- Lifecycle ----
    public virtual void Setup(int difficulty)
    {
        Setup(difficulty, Environment.TickCount);
    }

    public virtual void Setup(int difficulty, int seed) => InitializePuzzle(difficulty, seed);

    public virtual void InitializePuzzle(int difficulty, int seed)
    {
        ClearDuelEffects();
        DuelAttackRevision = 0;
        this.difficulty = Mathf.Max(1, difficulty);
        rng = new System.Random(seed);
        isSolved = false;
        isTimedOut = false;
        isRunning = false;
        isInteractable = true;
        isInverted = false;
        freezeTimer = 0f;
        timeRemaining = puzzleTime;
        InitializePuzzle();
    }

    // Existing puzzles supply either the parameterless initializer or the board builder.
    public virtual void InitializePuzzle() => BuildBoard();

    public virtual void HandlePlayerInput(Vector2 input) { }

    public virtual void StartPuzzle()
    {
        timeRemaining = puzzleTime;
        isRunning = true;
        OnTimerTick(1f, TimeRemaining);
    }

    public virtual void StopPuzzle()
    {
        isRunning = false;
        ClearDuelEffects();
    }

    protected virtual void OnDisable() => ClearDuelEffects();

    // Subclasses build their grid here using their serialized references + rng.
    protected virtual void BuildBoard() { }

    // ---- Timing ----
    protected virtual void Update()
    {
        bool wasFrozen = freezeTimer > 0f;
        if (wasFrozen) freezeTimer = Mathf.Max(0f, freezeTimer - Time.deltaTime);
        if (duelInvertUntil > 0f && Time.time >= duelInvertUntil)
        {
            duelInvertUntil = 0f;
            isInverted = false;
            RestoreDuelRotation();
        }
        if (duelFxRoot != null) RefreshDuelFeedback();
        if (!isRunning || isSolved || isTimedOut) return;

        if (wasFrozen && arenaClock == null) return; // Freeze retains the existing local-clock pause.

        if (arenaClock != null)
        {
            // FFA's bomb owns countdown and the expiration event.
            if (TimeRemaining > 0f) OnTimerTick(NormalizedTimeRemaining, TimeRemaining);
            return;
        }

        if (puzzleTime > 0f)
        {
            timeRemaining -= Time.deltaTime;
            float n = Mathf.Clamp01(timeRemaining / puzzleTime);
            OnTimerTick(n, Mathf.Max(0f, timeRemaining));
            if (timeRemaining <= 0f) TimeOut();
        }
    }

    // Override to drive a timer bar / countdown label.
    protected virtual void OnTimerTick(float normalized, float remaining) { }

    // ---- Resolution ----
    protected void Solve()
    {
        if (isSolved || isTimedOut || (arenaClock != null && TimeRemaining <= 0f)) return;
        isSolved = true;
        isRunning = false;
        ClearDuelEffects();
        OnPuzzleSolvedInternal();
        OnSolved?.Invoke(this);
        PlaySolveEffect();
        if (VFXManager.Instance != null) VFXManager.Instance.PlaySolveEffect(transform.position);
    }

    protected virtual void OnPuzzleSolvedInternal() { }

    protected void TimeOut()
    {
        if (isSolved || isTimedOut) return;
        isTimedOut = true;
        isRunning = false;
        ClearDuelEffects();
        OnTimedOut?.Invoke(this);
        PlayTimeoutEffect();
        if (VFXManager.Instance != null) VFXManager.Instance.PlayWrongEffect(transform.position);
    }

    // Common effect methods
    protected void PlaySolveEffect()
    {
        // Play solve sound
        if (AudioManager != null && GameState != null && GameState.Instance != null)
        {
            AudioManager.PlaySfx(GameState.Instance.sfxPuzzleSolve, 0.7f);
        }
        
        // Optional: add visual celebration effect
        // Can be overridden by subclasses for specific celebrations
    }

    protected void PlayTimeoutEffect()
    {
        // Play timeout sound
        if (AudioManager != null && GameState != null && GameState.Instance != null)
        {
            AudioManager.PlaySfx(GameState.Instance.sfxPuzzleError, 0.7f);
        }
        
        // Optional: add visual failure effect
        // Can be overridden by subclasses for specific failure effects
    }

    protected void PlayErrorSound()
    {
        if (AudioManager != null && GameState != null && GameState.Instance != null)
        {
            AudioManager.PlaySfx(GameState.Instance.sfxPuzzleError, 0.5f);
        }
    }

    protected void PlayRotateSound()
    {
        if (AudioManager != null && GameState != null && GameState.Instance != null)
        {
            AudioManager.PlaySfx(GameState.Instance.sfxPuzzleRotate, 0.5f);
        }
    }

    // Standardized input handling
    protected bool CanAcceptInput()
    {
        return isRunning && isInteractable && (inputEnabled || allowAutomatedInput) &&
            !isSolved && !isTimedOut && freezeTimer <= 0f && (arenaClock == null || TimeRemaining > 0f);
    }

    // Standardized visual effects
    protected IEnumerator FlashImage(Image image, Color color, float duration, int flashes = 3)
    {
        Color originalColor = image.color;
        for (int i = 0; i < flashes; i++)
        {
            image.color = color;
            yield return new WaitForSeconds(duration / (flashes * 2));
            image.color = originalColor;
            yield return new WaitForSeconds(duration / (flashes * 2));
        }
    }

    protected IEnumerator ShakeTransform(Transform transform, float duration, float magnitude)
    {
        if (transform == null) yield break;
        Vector3 originalPos = transform.localPosition;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float percent = elapsed / duration;
            float shake = Mathf.Lerp(magnitude, 0f, percent);
            
            float offsetX = UnityEngine.Random.Range(-1f, 1f) * shake;
            float offsetY = UnityEngine.Random.Range(-1f, 1f) * shake;
            
            transform.localPosition = originalPos + new Vector3(offsetX, offsetY, 0f);
            yield return null;
        }
        
        transform.localPosition = originalPos;
    }

    // Helper for creating UI elements with consistent setup
    protected GameObject CreateUIElement(GameObject prefab, Transform parent, string name = null)
    {
        GameObject go = Instantiate(prefab, parent);
        if (!string.IsNullOrEmpty(name))
            go.name = name;
        return go;
    }

    // Standardized cleanup
    protected virtual void OnDestroy()
    {
        if (duelFxRoot != null) Destroy(duelFxRoot.gameObject);
    }

    // ---- Brain VS Brain hooks ----
    public virtual void ApplyAttack(AttackType attack)
    {
        if (isSolved || isTimedOut || !isActiveAndEnabled) return;
        LastDuelAttack = attack;
        DuelAttackRevision++;
        switch (attack)
        {
            case AttackType.Freeze:
                freezeTimer = Mathf.Max(freezeTimer, DuelFreezeSeconds);
                break;
            case AttackType.Scramble:
                ScramblePuzzle();
                if (!isSolved && !isTimedOut) duelScrambleUntil = Time.time + .42f;
                break;
            case AttackType.Blur:
                ApplyBlurEffect(4f);
                break;
            case AttackType.InvertControls:
                BeginDuelInversion(5f);
                break;
        }
        RefreshDuelFeedback();
    }

    /// <summary>
    /// Rebuilds the board (used for scramble attacks).
    /// Default implementation calls BuildBoard() after clearing.
    /// Subclasses can override for more efficient partial rebuilds.
    /// </summary>
    protected virtual void RebuildBoard()
    {
        ClearBoard();
        BuildBoard();
    }

    /// <summary>
    /// Clears the board (removes all UI elements).
    /// Subclasses should override to implement their specific clearing logic.
    /// </summary>
    protected virtual void ClearBoard()
    {
        // Default implementation does nothing - subclasses should override
    }

    public virtual void SolvePuzzle() => Solve();
    public virtual void FailPuzzle() => TimeOut();

    public virtual void ReportPoints(int points)
    {
        if (BrainVSBrainManager.Instance != null)
            BrainVSBrainManager.Instance.AddPoints(points, isPlayerControlled);
    }

    public virtual void ScramblePuzzle() => RebuildBoard();
    public virtual void ApplyBlurEffect(float duration)
    {
        if (duration <= 0f) return;
        duelBlurUntil = Mathf.Max(duelBlurUntil, Time.time + duration);
        RefreshDuelFeedback();
    }

    private void BeginDuelInversion(float duration)
    {
        duelInvertUntil = Mathf.Max(duelInvertUntil, Time.time + duration);
        isInverted = true;
        // Tap-only boards have no directional command to reverse. Turn their
        // actual board and clickable positions together without breaking hit tests.
        if (!HandlesDirectionalInversion && !IsDuelBoardFlipped)
        {
            duelUnflippedRotation = transform.localRotation;
            transform.localRotation = duelUnflippedRotation * Quaternion.Euler(0f,0f,180f);
            IsDuelBoardFlipped = true;
        }
    }

    private void RestoreDuelRotation()
    {
        if (!IsDuelBoardFlipped) return;
        transform.localRotation = duelUnflippedRotation;
        IsDuelBoardFlipped = false;
    }

    private void ClearDuelEffects()
    {
        freezeTimer = duelBlurUntil = duelInvertUntil = duelScrambleUntil = 0f;
        isInverted = false;
        RestoreDuelRotation();
        if (duelFxRoot != null) duelFxRoot.gameObject.SetActive(false);
        duelVisualFlags = -1;
    }

    private void RefreshDuelFeedback()
    {
        bool freeze = freezeTimer > 0f, blur = IsDuelBlurred;
        int flags = (freeze?1:0) | (blur?2:0) | (isInverted?4:0) | (duelScrambleUntil>Time.time?8:0);
        if (flags == duelVisualFlags) return;
        duelVisualFlags = flags;
        if (flags == 0)
        {
            if (duelFxRoot != null) duelFxRoot.gameObject.SetActive(false);
            return;
        }

        if (duelFxRoot == null)
        {
            // Some overlays have a plain Transform root. Their viewport still
            // supplies valid RectTransform bounds for a non-intercepting FX layer.
            var surface = GetComponentInParent<RectTransform>();
            if (surface == null) return;
            var f = new GameObject("DuelAttackFx", typeof(RectTransform));
            duelFxRoot = (RectTransform)f.transform;
            duelFxRoot.SetParent(surface,false);
            duelFxRoot.anchorMin = Vector2.zero;
            duelFxRoot.anchorMax = Vector2.one;
            duelFxRoot.offsetMin = duelFxRoot.offsetMax = Vector2.zero;
            duelOutline = DuelImage("Impact edge",Vector2.zero,Vector2.one);
            duelFog = DuelImage("Readability fog",new Vector2(.04f,.07f),new Vector2(.96f,.91f));
            for (int i=0;i<7;i++)
            {
                var band = DuelImage("Fog band",new Vector2(.04f,.09f+i*.12f),new Vector2(.96f,.11f+i*.12f));
                band.rectTransform.SetParent(duelFog.rectTransform,false);
                band.color = new Color32(193,203,240,33);
            }
            duelFxLabel = new GameObject("Effect label",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            duelFxLabel.rectTransform.SetParent(duelFxRoot,false);
            duelFxLabel.rectTransform.anchorMin = new Vector2(.03f,.91f);
            duelFxLabel.rectTransform.anchorMax = new Vector2(.97f,.99f);
            duelFxLabel.rectTransform.offsetMin = duelFxLabel.rectTransform.offsetMax = Vector2.zero;
            duelFxLabel.alignment = TextAlignmentOptions.Center;
            duelFxLabel.enableAutoSizing = true;
            duelFxLabel.fontSizeMin = 12f;
            duelFxLabel.fontSizeMax = 46f;
            duelFxLabel.fontStyle = FontStyles.Bold;
            duelFxLabel.raycastTarget = false;
            duelFxLabel.color = Color.white;
            var existingFont = GetComponentInChildren<TMP_Text>(true)?.font;
            if (existingFont != null) duelFxLabel.font = existingFont;
        }
        duelFxRoot.SetAsLastSibling();
        duelFxRoot.localRotation = IsDuelBoardFlipped && duelFxRoot.IsChildOf(transform) ? Quaternion.Euler(0f,0f,180f) : Quaternion.identity;
        duelFxRoot.gameObject.SetActive(true);
        duelFog.gameObject.SetActive(blur);
        duelFog.color = new Color32(22,24,53,182);
        duelOutline.color = freeze ? new Color32(131,224,255,76)
            : isInverted ? new Color32(220,106,248,34) : (flags & 8) != 0
                ? new Color32(255,159,79,53) : Color.clear;
        duelFxLabel.text = (freeze?"FROZEN  ":"") + (blur?"BLURRED  ":"") +
            (isInverted?(HandlesDirectionalInversion?"CONTROLS REVERSED  ":"BOARD FLIPPED  "):"") +
            ((flags & 8) != 0?"SCRAMBLED":"");
    }

    private Image DuelImage(string name,Vector2 min,Vector2 max)
    {
        var img = new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        img.rectTransform.SetParent(duelFxRoot,false);
        img.rectTransform.anchorMin = min;
        img.rectTransform.anchorMax = max;
        img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
        img.raycastTarget = false;
        return img;
    }

    // Advance the puzzle toward a solution by one step (bots & AutoSolve defense).
    public virtual void AutoSolveChunk() { }

    // Helper method for consistent randomization
    protected T RandomFromArray<T>(T[] array)
    {
        if (array == null || array.Length == 0) return default;
        return array[rng.Next(array.Length)];
    }

    protected int RandomRange(int min, int maxExclusive)
    {
        return rng.Next(min, maxExclusive);
    }

    protected float RandomRange(float min, float max)
    {
        return (float)rng.NextDouble() * (max - min) + min;
    }
}
