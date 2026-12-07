using System;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

// Draws existing cosmetic sprites into the card without changing their assets.
// Frames render as four edge strips, so even solid-center stock/Elite art
// cannot hide the selected background, portrait or puzzle tag.
public sealed class PlayerIdArt : Image
{
    public enum Fit { Fill, Cover, Emblem, Border }
    public Fit fit;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        if (fit == Fit.Fill || (sprite == null && fit != Fit.Border))
        {
            base.OnPopulateMesh(mesh);
            return;
        }

        mesh.Clear();
        Rect dest = GetPixelAdjustedRect();
        if (dest.width <= 0 || dest.height <= 0) return;
        Rect crop = new Rect(0, 0, 1, 1);
        Vector4 uv = sprite != null ? DataUtility.GetOuterUV(sprite) : new Vector4(0, 0, 1, 1);
        if (fit == Fit.Border)
        {
            // Sample the edges of the source, not its painted center.
            if (sprite != null && sprite.name.EndsWith("EliteFrameS1", StringComparison.OrdinalIgnoreCase))
            {
                // The Elite store thumbnails have a printed title below the border.
                // Sample the border art only, leaving the unlocked item itself intact.
                uv = CropUV(uv, new Rect(.033f, .151f, .937f, .826f));
            }
            Strips(mesh, dest, uv);
            return;
        }

        // Emblem art includes a printed tier below the glyph on a portrait tile.
        // Crop to the insignia so only the badge sits next to the nameplate.
        if (fit == Fit.Emblem) crop = new Rect(.06f, .222f, .88f, .728f);
        var sr = sprite.rect;
        float sourceAspect = sr.width * crop.width / (sr.height * crop.height);
        float targetAspect = dest.width / dest.height;
        if (fit == Fit.Emblem)
        {
            Vector2 mid = dest.center;
            if (sourceAspect > targetAspect) dest.height = dest.width / sourceAspect;
            else dest.width = dest.height * sourceAspect;
            dest.center = mid;
            Quad(mesh, dest, uv, crop);
            return;
        }
        Vector2 center = crop.center;
        if (sourceAspect > targetAspect) crop.width *= targetAspect / sourceAspect;
        else crop.height *= sourceAspect / targetAspect;
        crop.center = center;
        Quad(mesh, dest, uv, crop);
    }

    private static Vector4 CropUV(Vector4 uv, Rect r) => new(
        Mathf.Lerp(uv.x, uv.z, r.xMin), Mathf.Lerp(uv.y, uv.w, r.yMin),
        Mathf.Lerp(uv.x, uv.z, r.xMax), Mathf.Lerp(uv.y, uv.w, r.yMax));

    private void Strips(VertexHelper mesh, Rect r, Vector4 uv)
    {
        const float dx = .053f, dy = .065f;
        const float sx = .147f, sy = .098f;
        var xs = new[] { 0f, dx, 1f - dx, 1f };
        var ys = new[] { 0f, dy, 1f - dy, 1f };
        var u = new[] { 0f, sx, 1f - sx, 1f };
        var v = new[] { 0f, sy, 1f - sy, 1f };
        for (int y = 0; y < 3; y++)
        for (int x = 0; x < 3; x++)
        {
            if (x == 1 && y == 1) continue;
            var g = Rect.MinMaxRect(r.xMin + r.width * xs[x], r.yMin + r.height * ys[y],
                                    r.xMin + r.width * xs[x + 1], r.yMin + r.height * ys[y + 1]);
            Quad(mesh, g, uv, Rect.MinMaxRect(u[x], v[y], u[x + 1], v[y + 1]));
        }
    }

    private void Quad(VertexHelper mesh, Rect r, Vector4 uv, Rect sample)
    {
        float a = Mathf.Lerp(uv.x, uv.z, sample.xMin), b = Mathf.Lerp(uv.x, uv.z, sample.xMax);
        float c = Mathf.Lerp(uv.y, uv.w, sample.yMin), d = Mathf.Lerp(uv.y, uv.w, sample.yMax);
        int i = mesh.currentVertCount;
        Color32 tint = color;
        mesh.AddVert(new Vector3(r.xMin, r.yMin), tint, new Vector2(a, c));
        mesh.AddVert(new Vector3(r.xMin, r.yMax), tint, new Vector2(a, d));
        mesh.AddVert(new Vector3(r.xMax, r.yMax), tint, new Vector2(b, d));
        mesh.AddVert(new Vector3(r.xMax, r.yMin), tint, new Vector2(b, c));
        mesh.AddTriangle(i, i + 1, i + 2);
        mesh.AddTriangle(i + 2, i + 3, i);
    }
}
