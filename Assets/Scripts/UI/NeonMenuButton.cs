using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shared, asset-backed skin for fixed-label front-end navigation.</summary>
public static class NeonMenuButton
{
    private const string ArtPath = "UI/NeonMenu/";
    private static readonly Dictionary<Texture2D, Sprite> Sprites = new();

    public static void Apply(Button button, string art, bool preserveAspect = false)
    {
        if (button == null || button.GetComponent<Image>() is not Image graphic) return;
        var tex = Resources.Load<Texture2D>(ArtPath + art);
        if (tex == null)
        {
            Debug.LogWarning("Missing neon menu button art: " + art, button);
            return; // Preserve the original readable label.
        }

        if (!Sprites.TryGetValue(tex, out var sprite))
        {
            sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            Sprites[tex] = sprite;
        }

        graphic.sprite = sprite;
        graphic.overrideSprite = null;
        graphic.type = Image.Type.Simple;
        graphic.preserveAspect = preserveAspect;
        graphic.color = Color.white;
        foreach (var label in button.GetComponentsInChildren<TMP_Text>(true)) label.enabled = false;
        foreach (var label in button.GetComponentsInChildren<Text>(true)) label.enabled = false;
        button.targetGraphic = graphic;
        button.transition = Selectable.Transition.ColorTint;
        var palette = ColorBlock.defaultColorBlock;
        palette.highlightedColor = palette.selectedColor = new Color32(216, 245, 255, 255);
        palette.pressedColor = new Color32(167, 170, 239, 255);
        palette.disabledColor = new Color32(124, 124, 143, 170);
        palette.colorMultiplier = 1.12f;
        palette.fadeDuration = .10f;
        button.colors = palette;
    }

    public static void SetTabActive(Button button, bool active)
    {
        if (button == null) return;
        var palette = button.colors;
        palette.normalColor = active ? Color.white : new Color32(165, 157, 190, 255);
        button.colors = palette;
    }

    public static Texture2D PracticeBackdrop() => Resources.Load<Texture2D>(ArtPath + "practice-arena");
}