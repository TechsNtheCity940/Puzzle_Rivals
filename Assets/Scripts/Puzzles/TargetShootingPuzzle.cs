using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Collections;

public class TargetShootingPuzzle : BasePuzzle
{
    [Header("Target Shooting")]
    public GameObject targetPrefab; // GridTile based
    public RectTransform spawnArea;
    public int minTargets = 3;
    public int maxTargets = 8;
    public float targetScale = 1.0f;
    public float targetDuration = 3.5f; // Target stays for 3.5 seconds

    [Header("Art")]
    public Sprite[] blueShatterFrames;
    public Sprite[] greenShatterFrames;
    public Sprite[] purpleShatterFrames;
    public Sprite[] redShatterFrames;

    private class ActiveTarget
    {
        public GridTile tile;
        public float spawnTime;
        public float duration;
        public float scale;
        public int colorType;
        public bool isHit;
        public int slot;
    }

    private List<ActiveTarget> _activeTargets = new List<ActiveTarget>();
    private readonly GridTile[] retiringTargets = new GridTile[4];
    private int _totalRequiredHits;
    private int _successfulHits;
    public int SuccessfulHits=>_successfulHits;
    public int RequiredHits=>_totalRequiredHits;

    protected override void BuildBoard()
    {
        ClearBoard();
        
        _successfulHits = 0;
        _totalRequiredHits = ScoreGoalCurve.Hunt(minTargets, maxTargets, difficulty, rng);

        ReplenishTargets();
    }

    private bool SpawnTarget()
    {
        if (targetPrefab == null || spawnArea == null ||
            targetPrefab.transform is not RectTransform prefabRect) return false;

        // Four lanes leave room for three live targets plus one fading piece.
        // Never reuse a lane until its old artwork has actually disappeared.
        int first=rng.Next(0,retiringTargets.Length);
        int slot=-1;
        for(int i=0;i<retiringTargets.Length;i++){
            int candidate=(first+i)%retiringTargets.Length;
            if(retiringTargets[candidate]!=null)continue;
            bool inUse=false;
            foreach(var target in _activeTargets)
                if(target.slot==candidate && target.tile!=null){inUse=true;break;}
            if(!inUse){slot=candidate;break;}
        }
        if(slot<0)return false;

        float width=spawnArea.rect.width;
        float height=spawnArea.rect.height;
        if(width<=1f || height<=1f)return false;
        Vector2 spacing=new(width*.62f,height*.54f);
        Vector2 dimensions=prefabRect.rect.size;
        float scale=Mathf.Min(targetScale,
            Mathf.Min(spacing.x*.9f/Mathf.Max(1f,dimensions.x),spacing.y*.9f/Mathf.Max(1f,dimensions.y)));
        if(scale<=0f)return false;
        Vector2 jitter=Vector2.Min(new Vector2(width*.065f,height*.065f),
            (spacing-dimensions*scale)*.40f);
        Vector2 pos=new((slot%2==0?-1f:1f)*spacing.x*.5f,
            (slot<2?-1f:1f)*spacing.y*.5f);
        pos.x+=((float)rng.NextDouble()*2f-1f)*jitter.x;
        pos.y+=((float)rng.NextDouble()*2f-1f)*jitter.y;

        GameObject go=Instantiate(targetPrefab,spawnArea);
        var rt=(RectTransform)go.transform;
        rt.anchoredPosition=pos;
        rt.localScale=Vector3.one*scale;
        GridTile tile = go.GetComponent<GridTile>();
        if (tile != null)
        {
            int type = rng.Next(0, 4); // Color type
            tile.Init(0, 0, type);
            
            Sprite[] frames = GetFramesForType(type);
            if (frames != null && frames.Length > 0)
            {
                tile.SetSprite(frames[0]);
            }

            tile.OnClicked += (UITile t) => OnTargetClicked((GridTile)t);

                    ActiveTarget active = new ActiveTarget
            {
                tile = tile,
                spawnTime = Time.time,
                duration = targetDuration - (difficulty * 0.2f), // scales down with higher difficulty
                scale = scale,
                slot = slot,
                colorType = type,
                isHit = false
            };

            // Set minimum duration cap
            if (active.duration < 1.8f) active.duration = 1.8f;

            _activeTargets.Add(active);
            return true;
        }
        Destroy(go);
        return false;
    }

    private void OnTargetClicked(GridTile tile)
    {
        if (!CanAcceptInput()) return;

        // Find the active target info
        ActiveTarget target = _activeTargets.Find(t => t.tile == tile);
        if (target == null || target.isHit || Time.time-target.spawnTime>=target.duration) return;

        target.isHit = true;
        _activeTargets.Remove(target);
        retiringTargets[target.slot]=tile;
        _successfulHits++;

        // Play shoot audio
        if (AudioManager.Instance != null && GameState.Instance != null)
        {
            AudioManager.Instance.PlaySfx(GameState.Instance.sfxPuzzleRotate, 0.6f);
        }

        // Play shatter animation
        UISpriteSheetAnimator anim = tile.GetComponent<UISpriteSheetAnimator>();
        if (anim == null) anim = tile.gameObject.AddComponent<UISpriteSheetAnimator>();
        
        Sprite[] frames = GetFramesForType(target.colorType);
        if (frames != null && frames.Length > 0)
        {
            tile.Image.raycastTarget = false; // Prevent multi-clicks
            tile.transform.localScale = Vector3.one * target.scale; // Reset to full scale for slam shatter
            tile.Image.color = Color.white; // Reset color to full white
            
            anim.PlaySet(frames, 24f, false, () => {
                Destroy(tile.gameObject);
            });
        }
        else
        {
            Destroy(tile.gameObject);
        }

        if (_successfulHits >= _totalRequiredHits)
        {
            Solve();
        }
        else
        {
            // Replenish target immediately
            ReplenishTargets();
        }
    }

    private void ReplenishTargets()
    {
        // Maintain up to 3 active, non-hit targets on the board
        int targetActiveCount = Mathf.Min(3, _totalRequiredHits - _successfulHits);
        while (_activeTargets.Count < targetActiveCount)
        {
            if(!SpawnTarget())break;
        }
    }

    protected override void Update()
    {
        base.Update();
        if (!isRunning || isSolved || isTimedOut) return;

        // Tick down timers for active targets
        for (int i = _activeTargets.Count - 1; i >= 0; i--)
        {
            ActiveTarget target = _activeTargets[i];
            if (target == null || target.tile == null || target.isHit){_activeTargets.RemoveAt(i);continue;}

            float age = Time.time - target.spawnTime;
            float ratio = 1f - (age / target.duration);

            if (ratio <= 0f)
            {
                // A departing target still owns its lane until the fade ends.
                _activeTargets.RemoveAt(i);
                retiringTargets[target.slot]=target.tile;
                StartCoroutine(DespawnTargetRoutine(target.tile));
            }
            else
            {
                // Visual scale shrink feedback
                target.tile.transform.localScale = Vector3.one * (target.scale * Mathf.Lerp(0.3f, 1f, ratio));
                // Color flashing feedback (more red/warning as it decays)
                target.tile.Image.color = Color.Lerp(new Color(1f, 0.4f, 0.4f, 0.8f), Color.white, ratio);
            }
        }
        ReplenishTargets();
    }

    private IEnumerator DespawnTargetRoutine(GridTile tile)
    {
        if (tile == null) yield break;

        tile.Image.raycastTarget = false;
        
        // Play a rapid shrink and fade out
        float t = 0f;
        float duration = 0.25f;
        Vector3 startScale = tile.transform.localScale;
        Color startColor = tile.Image.color;

        while (t < duration && tile != null)
        {
            t += Time.deltaTime;
            float ratio = t / duration;
            tile.transform.localScale = Vector3.Lerp(startScale, Vector3.zero, ratio);
            tile.Image.color = Color.Lerp(startColor, new Color(startColor.r, startColor.g, startColor.b, 0f), ratio);
            yield return null;
        }

        if (tile != null)
        {
            Destroy(tile.gameObject);
        }
    }

    private Sprite[] GetFramesForType(int type)
    {
        switch (type)
        {
            case 0: return blueShatterFrames;
            case 1: return greenShatterFrames;
            case 2: return purpleShatterFrames;
            case 3: return redShatterFrames;
            default: return null;
        }
    }

    protected override void ClearBoard()
    {
        StopAllCoroutines();

        foreach (var t in _activeTargets)
        {
            if (t != null && t.tile != null) Destroy(t.tile.gameObject);
        }
        _activeTargets.Clear();
        System.Array.Clear(retiringTargets,0,retiringTargets.Length);
        
        if (spawnArea != null)
        {
            for (int i = spawnArea.childCount - 1; i >= 0; i--)
            {
                var child=spawnArea.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }

    public override void AutoSolveChunk()
    {
        if (isSolved || isTimedOut || _activeTargets.Count == 0) return;

        // AutoSolve click one of the currently active non-hit targets
        for (int i = 0; i < _activeTargets.Count; i++)
        {
            var target = _activeTargets[i];
            if (target != null && target.tile != null && !target.isHit)
            {
                OnTargetClicked(target.tile);
                return;
            }
        }
    }
}