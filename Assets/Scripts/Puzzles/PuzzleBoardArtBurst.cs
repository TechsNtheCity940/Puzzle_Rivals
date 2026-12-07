using UnityEngine;
using UnityEngine.UI;

// Cosmetic feedback only. Render as a sibling so replaced puzzle tiles do not
// tear down the burst, and never intercept puzzle clicks.
public static class PuzzleBoardArtBurst
{
    public static void Play(RectTransform tile, Sprite[] frames, Color tint, float size = 1.25f)
    {
        if (tile == null || tile.parent == null || frames == null || frames.Length == 0) return;
        var go = new GameObject("Board confirmation", typeof(RectTransform), typeof(Image), typeof(UISpriteSheetAnimator));
        var rect = (RectTransform)go.transform;
        rect.SetParent(tile.parent, false);
        rect.anchorMin = tile.anchorMin;
        rect.anchorMax = tile.anchorMax;
        rect.pivot = tile.pivot;
        rect.anchoredPosition = tile.anchoredPosition;
        rect.sizeDelta = tile.rect.size * size;
        var image = go.GetComponent<Image>();
        image.preserveAspect = true;
        image.raycastTarget = false;
        var anim = go.GetComponent<UISpriteSheetAnimator>();
        anim.PlaySet(frames, 25f, false, () => Object.Destroy(go));
        image.color = tint;
    }
}
