using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shared horizontal ID composition used by Profile and the arena HUD.</summary>
internal static class PlayerIdLayout
{
    private static readonly Color32 Navy = new(9, 9, 26, 255);
    private static readonly Color32 Ice = new(173, 237, 255, 255);

    public static void Build(PlayerCard c)
    {
        var root = new GameObject("Rival ID", typeof(RectTransform));
        root.layer = c.gameObject.layer;
        RectTransform art = (RectTransform)root.transform;
        art.SetParent(c.transform, false);
        art.SetAsFirstSibling(); // Existing bomb/holder/elimination FX stay above the ID.
        Place(art, 0, 0, 1, 1);

        Paint(art, "Card base", Navy, 0, 0, 1, 1);
        c.backgroundCard = Art(art, "Equipped background", c.backgroundCard, PlayerIdArt.Fit.Cover, .016f, .023f, .984f, .977f);
        Paint(art, "Contrast wash", new Color32(7, 8, 24, 75), .016f, .023f, .984f, .977f);

        Paint(art, "Header backing", Navy, .049f, .742f, .951f, .929f);
        c.banner = Art(art, "Equipped top banner", c.banner, PlayerIdArt.Fit.Fill, .053f, .753f, .947f, .921f);
        Paint(art, "Header line", new Color32(120, 211, 255, 140), .055f, .721f, .945f, .728f);

        Paint(art, "Portrait rim", new Color32(142, 212, 255, 230), .064f, .154f, .320f, .682f);
        Paint(art, "Portrait mount", Navy, .069f, .164f, .315f, .672f);
        c.avatar = Art(art, "Equipped avatar", c.avatar, PlayerIdArt.Fit.Cover, .077f, .180f, .307f, .657f);
        Paint(art, "Portrait accent", new Color32(227, 96, 255, 210), .077f, .180f, .307f, .188f);

        Paint(art, "Credentials panel", new Color32(9, 10, 29, 180), .347f, .152f, .936f, .680f);
        Paint(art, "Puzzle Tag backing", Navy, .362f, .338f, .790f, .554f);
        c.nameplate = Art(art, "Equipped nameplate", c.nameplate, PlayerIdArt.Fit.Fill, .360f, .332f, .792f, .561f);
        c.emblem = Art(art, "Rank emblem", c.emblem, PlayerIdArt.Fit.Emblem, .802f, .343f, .921f, .585f);
        Paint(art, "Credential baseline", new Color32(138, 209, 255, 118), .368f, .287f, .913f, .292f);
        for(int j=0; j<5; j++)
            Paint(art, "Registry tick", new Color32(144, 232, 255, (byte)(108 + 23*j)), .868f + j*.010f, .208f, .871f + j*.010f, .245f);

        c.frame = Art(art, "Equipped outer frame", c.frame, PlayerIdArt.Fit.Border, 0, 0, 1, 1);
        if(c.frame.sprite == null) c.frame.color = new Color32(107, 73, 165, 255);

        var label = Label(art, null, c.nameText, "Puzzle Tag label", 13, TextAlignmentOptions.MidlineLeft, Ice, .377f,.592f,.780f,.672f);
        label.text = "PUZZLE TAG";
        label.characterSpacing = 7;
        c.nameText = Label(art, c.nameText, null, "Puzzle Tag", 27, TextAlignmentOptions.Center, Color.white, .398f,.357f,.752f,.531f);
        c.rankText = Label(art, c.rankText, c.nameText, "Rank or level", 16, TextAlignmentOptions.MidlineLeft, Ice, .377f,.176f,.557f,.276f);
        c.solvedText = Label(art, c.solvedText, c.nameText, "Puzzles solved", 16, TextAlignmentOptions.MidlineLeft, Color.white, .563f,.176f,.840f,.276f);
    }

    private static PlayerIdArt Art(Transform parent, string name, Image old, PlayerIdArt.Fit fit, float x, float y, float r, float t)
    {
        var node = new GameObject(name, typeof(RectTransform), typeof(PlayerIdArt));
        node.layer = parent.gameObject.layer;
        node.transform.SetParent(parent,false);
        var image = node.GetComponent<PlayerIdArt>();
        image.fit = fit;
        image.raycastTarget = false;
        if (old != null)
        {
            image.sprite = old.sprite;
            old.enabled = false;
        }
        Place(image.rectTransform,x,y,r,t);
        return image;
    }

    private static void Paint(Transform parent, string name, Color color, float x, float y, float r, float t)
    {
        var node = new GameObject(name, typeof(RectTransform), typeof(Image));
        node.layer = parent.gameObject.layer;
        node.transform.SetParent(parent,false);
        var image = node.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = color;
        Place(image.rectTransform,x,y,r,t);
    }

    private static TMP_Text Label(Transform parent, TMP_Text existing, TMP_Text template, string name,
        float size, TextAlignmentOptions align, Color tint, float x,float y,float r,float t)
    {
        if (existing == null)
        {
            var node = new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));
            node.layer = parent.gameObject.layer;
            existing = node.GetComponent<TextMeshProUGUI>();
            if (template != null) existing.font = template.font;
        }
        existing.transform.SetParent(parent,false);
        Place(existing.rectTransform,x,y,r,t);
        existing.richText = false;
        existing.enableAutoSizing = true;
        existing.fontSize = size;
        existing.fontSizeMin = size * .56f;
        existing.fontSizeMax = size;
        existing.textWrappingMode = TextWrappingModes.NoWrap;
        existing.overflowMode = TextOverflowModes.Ellipsis;
        existing.fontStyle = FontStyles.Bold;
        existing.margin = Vector4.zero;
        existing.alignment = align;
        existing.color = tint;
        existing.raycastTarget = false;
        return existing;
    }

    private static void Place(RectTransform rt,float x,float y,float r,float t)
    {
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        rt.anchorMin = new Vector2(x,y);
        rt.anchorMax = new Vector2(r,t);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.localPosition = new Vector3(rt.localPosition.x,rt.localPosition.y,0);
    }
}
