using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System;
using Random = UnityEngine.Random;
using System.Collections.Generic;

public class FFAArenaCharacterController : MonoBehaviour
{
    public static FFAArenaCharacterController Instance;

    [Header("Character Images (0=Magenta, 1=Cyan, 2=Lime, 3=Orange)")]
    public Image[] characterImages;

    [Header("Walk Cycle Frames (per character)")]
    public Sprite[] walkMagenta;
    public Sprite[] walkCyan;
    public Sprite[] walkLime;
    public Sprite[] walkOrange;
    public float walkFps = 14f;          // cadence while strolling
    public float celebrateWalkFps = 18f; // lively stride while celebrating

    // Built at runtime: walk frame set + body animator per character.
    private Sprite[][] walkSets = new Sprite[4][];
    private UISpriteSheetAnimator[] bodyAnimators = new UISpriteSheetAnimator[4];
    private bool _isMoving; // set by TickWaiting for the character currently updating

    [Header("Hand Held Items")]
    public Image[] handItemImages;
    public Sprite puzzlePieceSprite; // This will be puzzle_icon_neon
    public Sprite bombLitSprite;    // This will be live_bomb_neon
    public Sprite[] bombHeldFrames; // held-bomb loop, independent of walk
    public Vector2[] handOffsets = new Vector2[] {
        new Vector2(100f, 240f),  // Magenta (Right)
        new Vector2(-100f, 240f), // Cyan (Left)
        new Vector2(100f, 220f),  // Lime (Right)
        new Vector2(-100f, 220f)  // Orange (Left)
    };

    [Header("FX Images")]
    public Image feetBombIcon; // Keep for compatibility but we will hide it
    public Image exitPortalImage;
    public Image explosionImage;

    [Header("FX Animation Frames")]
    public Sprite[] explosionFrames;
    public float explosionFps = 48f;
    private UISpriteSheetAnimator explosionAnimator;

    [Header("Idle / Pacing (waiting players)")]
    public float paceRange = 115f;      // max horizontal wander from base (px)
    public float paceSpeed = 78f;       // walking speed (px/sec)
    public float stepHeight = 16f;      // walk-bob height
    public float stepFrequency = 8f;    // step cadence
    public float minPacePause = 0.4f;   // rest between walks
    public float maxPacePause = 2.0f;
    public bool useFacingFlip = true;   // mirror sprite to face walking direction
    public float breathSpeed = 1.6f;
    public float breathAmount = 0.05f;
    public float itemFloatSpeed = 3f;
    public float itemFloatAmount = 10f;

    [Header("Celebrate (just solved / passed bomb)")]
    public float celebrateDuration = 1.6f;
    public float celebrateHop = 55f;
    public float celebrateHopSpeed = 10f;
    public float celebrateTilt = 15f;

    private enum CharState { Waiting, Celebrating }

    private Vector2[] basePositions;
    private Vector3[] baseScale;
    private bool[] isEliminated = new bool[4];
    private float[] individualOffset;
    private int currentBombPlayerId = -1;
    private int bombInTransitTo = -1;
    private Coroutine flightRoutine;
    private Image flightImage;
    private Sprite[] bombIdleMotion;
    private Sprite[] bombPassMotion;
    private Sprite[] bombLandingMotion;
    private Sprite[] portalMotion;
    private UISpriteSheetAnimator portalAnimator;
    private bool bombSpritesLoaded;

    // Per-character behaviour state.
    private CharState[] states = new CharState[4];
    private float[] stateTimer = new float[4];
    private int[] facing = new int[4];
    private float[] paceCurX = new float[4];
    private float[] paceTargetX = new float[4];
    private float[] pacePause = new float[4];
    private float[] stepPhase = new float[4];
    private UISpriteSheetAnimator[] itemAnimators = new UISpriteSheetAnimator[4];

    private void Awake()
    {
        Instance = this;
        individualOffset = new float[4];
        for (int i = 0; i < 4; i++)
        {
            individualOffset[i] = Random.Range(0f, 100f);
            states[i] = CharState.Waiting;
            facing[i] = 1;
            paceCurX[i] = 0f;
            paceTargetX[i] = Random.Range(-paceRange, paceRange);
            pacePause[i] = Random.Range(0f, maxPacePause);
        }
    }

    private void Start()
    {
        // Cache initial positions
        if (characterImages != null && characterImages.Length >= 4)
        {
            basePositions = new Vector2[4];
            baseScale = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                if (characterImages[i] != null)
                {
                    var rt = characterImages[i].rectTransform;
                    basePositions[i] = rt.anchoredPosition;
                    Vector3 s = rt.localScale;
                    // Guard against a zero/negative authored scale.
                    baseScale[i] = (s.sqrMagnitude < 0.0001f) ? Vector3.one
                                   : new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), 1f);
                    characterImages[i].gameObject.SetActive(true);
                }
                else baseScale[i] = Vector3.one;
            }
        }

        // Build per-character walk frame sets and attach a body sprite-sheet
        // animator to each character Image so they play a real walk cycle.
        walkSets[0] = walkMagenta;
        walkSets[1] = walkCyan;
        walkSets[2] = walkLime;
        walkSets[3] = walkOrange;
        for (int i = 0; i < 4; i++)
        {
            if (characterImages == null || i >= characterImages.Length || characterImages[i] == null) continue;
            var anim = characterImages[i].GetComponent<UISpriteSheetAnimator>();
            if (anim == null) anim = characterImages[i].gameObject.AddComponent<UISpriteSheetAnimator>();
            anim.playOnEnable = false;
            anim.Stop();
            bodyAnimators[i] = anim;
            // Seed with the first walk frame so the resting pose matches the cycle.
            if (walkSets[i] != null && walkSets[i].Length > 0 && walkSets[i][0] != null)
                characterImages[i].sprite = walkSets[i][0];
        }

        LoadExistingBombArt();
        // Setup hand items
        RefreshHandItems();

        // Initialize FX states
        if (feetBombIcon != null) feetBombIcon.gameObject.SetActive(false);
        if (exitPortalImage != null)
        {
            exitPortalImage.raycastTarget = false;
            exitPortalImage.preserveAspect = true;
            portalAnimator = exitPortalImage.GetComponent<UISpriteSheetAnimator>();
            if (portalAnimator == null) portalAnimator = exitPortalImage.gameObject.AddComponent<UISpriteSheetAnimator>();
            portalAnimator.playOnEnable = false;
            exitPortalImage.gameObject.SetActive(false);
        }
        if (explosionImage != null)
        {
            explosionImage.raycastTarget = false;
            explosionImage.preserveAspect = true;
            explosionAnimator = explosionImage.GetComponent<UISpriteSheetAnimator>();
            if (explosionAnimator == null)
                explosionAnimator = explosionImage.gameObject.AddComponent<UISpriteSheetAnimator>();
            explosionAnimator.playOnEnable = false;
            explosionAnimator.Stop();
            explosionImage.gameObject.SetActive(false);
        }
    }

    private Color PlayerTint(int i)
    {
        switch (i)
        {
            case 0: return new Color(1f, 0f, 1f, 0.9f);    // Magenta
            case 1: return new Color(0f, 1f, 1f, 0.9f);    // Cyan
            case 2: return new Color(0.5f, 1f, 0f, 0.9f);  // Lime
            default: return new Color(1f, 0.5f, 0f, 0.9f); // Orange
        }
    }

    private void RefreshHandItems()
    {
        if (handItemImages == null) return;

        for (int i = 0; i < handItemImages.Length && i < 4; i++)
        {
            Image item = handItemImages[i];
            if (item == null) continue;

            // Lazily grab/attach a sheet animator for the held bomb animation.
            UISpriteSheetAnimator anim = itemAnimators[i];
            if (anim == null)
            {
                anim = item.GetComponent<UISpriteSheetAnimator>();
                if (anim == null) anim = item.gameObject.AddComponent<UISpriteSheetAnimator>();
                anim.playOnEnable = false;
                itemAnimators[i] = anim;
            }

            item.raycastTarget = false;
            item.preserveAspect = true;
            bool hasBomb = i == currentBombPlayerId && i != bombInTransitTo;
            if (hasBomb)
            {
                // Animated, sizzling lit bomb clutched by the panicking solver.
                if (bombHeldFrames != null && bombHeldFrames.Length > 0)
                    anim.PlaySet(bombHeldFrames, 14f, true);
                else
                {
                    anim.Stop();
                    if (bombLitSprite != null) item.sprite = bombLitSprite;
                }
                item.color = Color.white;
                item.rectTransform.sizeDelta = new Vector2(115f, 115f);
            }
            else
            {
                anim.Stop();
                if (puzzlePieceSprite != null) item.sprite = puzzlePieceSprite;
                item.color = PlayerTint(i);
                item.rectTransform.sizeDelta = new Vector2(60f, 60f);
            }

            item.gameObject.SetActive(!isEliminated[i] && i != bombInTransitTo);
        }
    }

    private void Update()
    {
        if (characterImages == null || basePositions == null || baseScale == null) return;

        float dt = Time.deltaTime;
        for (int i = 0; i < characterImages.Length && i < 4; i++)
        {
            Image img = characterImages[i];
            if (img == null || isEliminated[i]) continue;

            Vector2 offset = Vector2.zero;
            float rotZ = 0f, sx = 1f, sy = 1f;

            switch (states[i])
            {
                case CharState.Celebrating:
                    TickCelebrate(i, dt, ref offset, ref rotZ, ref sx, ref sy);
                    SetBodyWalking(i, true, celebrateWalkFps);
                    break;
                default:
                    TickWaiting(i, dt, ref offset, ref rotZ, ref sx, ref sy);
                    SetBodyWalking(i, _isMoving, walkFps); // animate only while strolling
                    break;
            }

            RectTransform rt = img.rectTransform;
            rt.anchoredPosition = basePositions[i] + offset;
            rt.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            float fx = (useFacingFlip ? facing[i] : 1) * baseScale[i].x * sx;
            rt.localScale = new Vector3(fx, baseScale[i].y * sy, 1f);

            TickHandItem(i, dt);
        }
    }

    // Plays / pauses a character's walk-cycle frames. When walking, ensures the
    // loop is running at the requested fps (without restarting an already-running
    // loop). When not walking, freezes on the current frame so the resting pose
    // stays consistent with the cycle.
    private void SetBodyWalking(int i, bool walking, float fps)
    {
        var anim = bodyAnimators[i];
        if (anim == null) return;
        Sprite[] set = walkSets[i];
        if (set == null || set.Length == 0) return; // no walk art assigned: leave static

        if (walking)
        {
            if (!anim.IsPlaying || Mathf.Abs(anim.fps - fps) > 0.01f)
                anim.PlaySet(set, fps, true);
        }
        else
        {
            anim.Stop();
        }
    }

    // Waiting: stroll back and forth across the platform with a walk-bob, pausing
    // to breathe at the ends. This replaces the old "float up and down".
    private void TickWaiting(int i, float dt, ref Vector2 offset, ref float rotZ, ref float sx, ref float sy)
    {
        bool moving = false;
        _isMoving = false;

        if (pacePause[i] > 0f)
        {
            pacePause[i] -= dt;
        }
        else
        {
            float diff = paceTargetX[i] - paceCurX[i];
            if (Mathf.Abs(diff) <= 1.5f)
            {
                // Arrived: rest, then choose a fresh target a decent distance away.
                pacePause[i] = Random.Range(minPacePause, maxPacePause);
                float next;
                int guard = 0;
                do { next = Random.Range(-paceRange, paceRange); }
                while (Mathf.Abs(next - paceCurX[i]) < paceRange * 0.4f && guard++ < 8);
                paceTargetX[i] = next;
                facing[i] = next >= paceCurX[i] ? 1 : -1;
            }
            else
            {
                float step = Mathf.Sign(diff) * paceSpeed * dt;
                if (Mathf.Abs(step) > Mathf.Abs(diff)) step = diff;
                paceCurX[i] += step;
                stepPhase[i] += dt * stepFrequency;
                moving = true;
                _isMoving = true;
            }
        }

        if (moving)
        {
            float bob = Mathf.Abs(Mathf.Sin(stepPhase[i]));
            offset = new Vector2(paceCurX[i], bob * stepHeight);
            // Squash on footfall (bob near 0), stretch mid-stride; subtle stride sway.
            float contact = 1f - bob;
            sx = 1f + contact * 0.05f;
            sy = 1f - contact * 0.05f;
            rotZ = 0f;
        }
        else
        {
            float b = 1f + Mathf.Sin(Time.time * breathSpeed + individualOffset[i]) * breathAmount;
            offset = new Vector2(paceCurX[i], 0f);
            sy = b;
        }
    }

    // Celebrating: brief joyful hopping after solving and passing the bomb on.
    private void TickCelebrate(int i, float dt, ref Vector2 offset, ref float rotZ, ref float sx, ref float sy)
    {
        stateTimer[i] -= dt;
        float t = Time.time;
        paceCurX[i] = Mathf.MoveTowards(paceCurX[i], 0f, paceSpeed * dt);

        float hop = Mathf.Abs(Mathf.Sin(t * celebrateHopSpeed + individualOffset[i])) * celebrateHop;
        offset = new Vector2(paceCurX[i], hop);
        rotZ = Mathf.Sin(t * celebrateHopSpeed * 1.3f) * celebrateTilt;

        float stretch = 1f + Mathf.Abs(Mathf.Sin(t * celebrateHopSpeed)) * 0.10f;
        sy = stretch;
        sx = 2f - stretch;

        if (stateTimer[i] <= 0f) EnterWaiting(i);
    }

    // Hand item: fixed carry pose; only the bomb fuse itself animates.
    private void TickHandItem(int i, float dt)
    {
        if (handItemImages == null || i >= handItemImages.Length) return;
        Image item = handItemImages[i];
        if (item == null) return;

        Vector2 baseOff = (handOffsets != null && i < handOffsets.Length) ? handOffsets[i] : new Vector2(100f, 220f);
        RectTransform irt = item.rectTransform;

        if (i == currentBombPlayerId)
        {
            irt.anchoredPosition = new Vector2(Mathf.Sign(baseOff.x)*56f, 96f);
            irt.localRotation = Quaternion.identity;
        }
        else
        {
            float itemTime = Time.time * itemFloatSpeed + individualOffset[i];
            float itemY = baseOff.y + Mathf.Sin(itemTime) * itemFloatAmount;
            irt.anchoredPosition = new Vector2(baseOff.x, itemY);
            irt.Rotate(0f, 0f, 30f * dt);
        }
    }

    private void EnterWaiting(int i)
    {
        states[i] = CharState.Waiting;
        pacePause[i] = Random.Range(0f, minPacePause);
        paceTargetX[i] = Random.Range(-paceRange, paceRange);
        facing[i] = paceTargetX[i] >= paceCurX[i] ? 1 : -1;
    }

    private void EnterCelebrate(int i)
    {
        states[i] = CharState.Celebrating;
        stateTimer[i] = celebrateDuration;
        facing[i] = 1;
    }

    /// Set the authored spawn for a viewport resize without restarting motion.
    public void SetArenaSpawn(int index, Vector2 anchoredPosition)
    {
        if (index < 0 || index >= 4 || characterImages == null ||
            index >= characterImages.Length || characterImages[index] == null) return;
        if (basePositions != null) basePositions[index] = anchoredPosition;
        characterImages[index].rectTransform.anchoredPosition = anchoredPosition;
    }

    private void LoadExistingBombArt()
    {
        if (bombSpritesLoaded) return;
        bombSpritesLoaded = true;
        Sprite[] all = Resources.LoadAll<Sprite>("FFABombVfx");
        Sprite[] held = ReadSequence(all, "held");
        Sprite[] blast = ReadSequence(all, "explosion");
        bombIdleMotion = ReadSequence(all, "idle");
        bombPassMotion = ReadSequence(all, "pass");
        bombLandingMotion = ReadSequence(all, "landing");
        portalMotion = ReadSequence(all, "portal");
        if (held.Length > 0) bombHeldFrames = held;
        if (blast.Length > 0) explosionFrames = blast;
    }

    private static Sprite[] ReadSequence(Sprite[] all, string key)
    {
        Sprite[] result = Array.FindAll(all, s => s != null && s.name.StartsWith(key + "_", StringComparison.Ordinal));
        Array.Sort(result, (a, b) => string.CompareOrdinal(a.name, b.name));
        return result;
    }

    private RectTransform HandAt(int index)
    {
        if (index < 0 || index >= 4) return null;
        if (handItemImages != null && index < handItemImages.Length && handItemImages[index] != null)
            return handItemImages[index].rectTransform;
        return characterImages != null && index < characterImages.Length && characterImages[index] != null
            ? characterImages[index].rectTransform : null;
    }

    private static Vector3 CenterWorld(RectTransform rect) => rect.TransformPoint(rect.rect.center);

    private void CancelBombPresentation()
    {
        if (flightRoutine != null) StopCoroutine(flightRoutine);
        flightRoutine = null;
        bombInTransitTo = -1;
        if (flightImage != null) flightImage.gameObject.SetActive(false);
    }

    private void QueueBombPresentation(int previous, int next)
    {
        CancelBombPresentation();
        if (next < 0 || next >= 4 || isEliminated[next] || HandAt(next) == null || !isActiveAndEnabled) return;
        LoadExistingBombArt();
        Sprite[] initial = previous >= 0 ? bombPassMotion : bombIdleMotion;
        if (initial == null || initial.Length == 0 || bombLandingMotion == null || bombLandingMotion.Length == 0) return;
        if (flightImage == null)
        {
            var go = new GameObject("BombTransitVFX", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.pivot = new Vector2(.5f, .5f);
            // A short toss can cross the live board. Draw it above the board
            // without a raycaster, so it never intercepts a move.
            var sourceCanvas = GetComponentInParent<Canvas>();
            var layer = go.AddComponent<Canvas>();
            layer.overrideSorting = true;
            if (sourceCanvas != null)
            {
                layer.sortingLayerID = sourceCanvas.sortingLayerID;
                layer.sortingOrder = sourceCanvas.sortingOrder + 12;
            }
            flightImage = go.GetComponent<Image>();
            flightImage.raycastTarget = false;
            flightImage.preserveAspect = true;
        }
        bombInTransitTo = next;
        flightRoutine = StartCoroutine(PlayBombPresentation(previous, next, initial));
    }

    private IEnumerator PlayBombPresentation(int previous, int next, Sprite[] initial)
    {
        RectTransform target = HandAt(next);
        RectTransform origin = HandAt(previous);
        var parent = (RectTransform)transform;
        var rt = flightImage.rectTransform;
        rt.SetAsLastSibling();
        rt.localRotation = Quaternion.identity;
        rt.sizeDelta = new Vector2(145f, 145f);
        flightImage.color = Color.white;
        flightImage.gameObject.SetActive(true);
        Vector3 from = origin != null ? parent.InverseTransformPoint(CenterWorld(origin)) :
            parent.InverseTransformPoint(CenterWorld(target)) + new Vector3(0f, 64f);
        float duration = previous >= 0 ? .36f : .24f;
        float elapsed = 0f;
        while (elapsed < duration && target != null)
        {
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 to = parent.InverseTransformPoint(CenterWorld(target));
            float height = previous >= 0 ? Mathf.Clamp(Vector3.Distance(from, to) * .13f, 45f, 145f) : 0f;
            rt.localPosition = Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * height);
            // Selected authored toss cells face right, with the trail behind them.
            rt.localScale = new Vector3(previous >= 0 && to.x < from.x ? -1f : 1f, 1f, 1f);
            flightImage.sprite = initial[Mathf.Min(initial.Length - 1, (int)(t * initial.Length))];
            yield return null;
            elapsed += Time.deltaTime;
        }
        float settle = .21f;
        elapsed = 0f;
        rt.localScale = Vector3.one;
        while (target != null && elapsed < settle)
        {
            float t = Mathf.Clamp01(elapsed / settle);
            rt.localPosition = parent.InverseTransformPoint(CenterWorld(target));
            rt.sizeDelta = Vector2.one * Mathf.Lerp(145f, 115f, t);
            flightImage.sprite = bombLandingMotion[Mathf.Min(bombLandingMotion.Length - 1, (int)(t * bombLandingMotion.Length))];
            yield return null;
            elapsed += Time.deltaTime;
        }
        flightImage.gameObject.SetActive(false);
        bombInTransitTo = -1;
        flightRoutine = null;
        RefreshHandItems();
    }

    private void OnDisable() => CancelBombPresentation();

    public void UpdateBombHolder(Player currentHolder)
    {
        int newId = (currentHolder == null || currentHolder.isEliminated || (RankedMatchManager.Instance != null && RankedMatchManager.Instance.isMatchComplete)) 
            ? -1 : currentHolder.playerId;

        if (newId == currentBombPlayerId) return;

        int prevId = currentBombPlayerId;
        currentBombPlayerId = newId;

        // The previous holder just got rid of the bomb (they solved it) -> celebrate.
        if (prevId >= 0 && prevId < 4 && !isEliminated[prevId])
            EnterCelebrate(prevId);

        // Holding a live bomb changes the carried item, not walking speed or pose.
        if (newId >= 0 && newId < 4 && !isEliminated[newId])
            states[newId] = CharState.Waiting;

        QueueBombPresentation(prevId, newId);
        RefreshHandItems();
    }

    public void PlayEliminationSequence(int playerIndex, System.Action onComplete)
    {
        if (playerIndex < 0 || playerIndex >= 4)
        {
            onComplete?.Invoke();
            return;
        }

        StartCoroutine(EliminationRoutine(playerIndex, onComplete));
    }

    private IEnumerator EliminationRoutine(int id, System.Action onComplete)
    {
        isEliminated[id] = true;
        if (bombInTransitTo == id)
        {
            CancelBombPresentation();
            RefreshHandItems();
        }
        if (handItemImages != null && id < handItemImages.Length && handItemImages[id] != null)
            handItemImages[id].gameObject.SetActive(false);

        var character = characterImages != null && id < characterImages.Length
            ? characterImages[id] : null;
        Vector3 bodyCenter = character != null ? CenterWorld(character.rectTransform) : transform.position;
        Vector3 feetCenter = character != null ? character.rectTransform.position : bodyCenter;

        // --- Step 1: Play Explosion on the Platform ---
        if (explosionImage != null)
        {
            explosionImage.gameObject.SetActive(true);
            explosionImage.rectTransform.position = bodyCenter;
            explosionImage.rectTransform.sizeDelta = Vector2.one * 290f;
            explosionImage.rectTransform.localScale = Vector3.one * .30f;
            explosionImage.color = Color.white;
            if (explosionAnimator != null && explosionFrames != null && explosionFrames.Length > 0)
                explosionAnimator.PlaySet(explosionFrames, Mathf.Max(1f, explosionFrames.Length / .5f), false);

            // Fast scale up and fade out while the sprite-sheet frames play.
            float elapsed = 0f;
            float duration = 0.5f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                explosionImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(.30f, 1.55f, 1f - (1f - t) * (1f - t));
                explosionImage.color = new Color(1f, 1f, 1f, 1f - t * t);
                yield return null;
            }
            explosionImage.gameObject.SetActive(false);
        }

        // --- Step 2: Open Green Exit Portal ---
        if (exitPortalImage != null && character != null)
        {
            exitPortalImage.gameObject.SetActive(true);
            exitPortalImage.rectTransform.position = feetCenter;
            exitPortalImage.rectTransform.localRotation = Quaternion.identity;
            if (portalAnimator != null && portalMotion != null && portalMotion.Length > 0)
                portalAnimator.PlaySet(portalMotion, 20f, true);
            exitPortalImage.rectTransform.localScale = Vector3.zero;

            // Spin and scale up portal
            float elapsed = 0f;
            float portalInDuration = 0.4f;
            while (elapsed < portalInDuration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / portalInDuration;
                exitPortalImage.rectTransform.localScale = Vector3.one * t;
                exitPortalImage.rectTransform.Rotate(0f, 0f, 360f * Time.deltaTime);
                yield return null;
            }

            // Shrink character into the portal
            elapsed = 0f;
            float charShrinkDuration = 0.5f;
            Vector3 startScale = characterImages[id].rectTransform.localScale;
            while (elapsed < charShrinkDuration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / charShrinkDuration;
                characterImages[id].rectTransform.localScale = Vector3.Lerp(startScale, Vector3.zero, t);
                characterImages[id].rectTransform.Rotate(0f, 0f, 180f * Time.deltaTime);
                exitPortalImage.rectTransform.Rotate(0f, 0f, 360f * Time.deltaTime);
                yield return null;
            }
            characterImages[id].gameObject.SetActive(false);

            // Close portal
            elapsed = 0f;
            float portalOutDuration = 0.3f;
            while (elapsed < portalOutDuration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / portalOutDuration;
                exitPortalImage.rectTransform.localScale = Vector3.one * (1f - t);
                exitPortalImage.rectTransform.Rotate(0f, 0f, 360f * Time.deltaTime);
                yield return null;
            }
            if (portalAnimator != null) portalAnimator.Stop();
            exitPortalImage.gameObject.SetActive(false);
        }
        else
        {
            // Fallback
            if (character != null) character.gameObject.SetActive(false);
        }

        onComplete?.Invoke();
    }
}