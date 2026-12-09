using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - sprites: optional custom overrides loaded from
// Resources + all generated fallback art. Part of the ChemistryHUD class.

public partial class ChemistryHUD : MonoBehaviour
{
    #region Custom sprites (optional overrides)

    // Fills any empty custom-sprite field from Assets/Resources/ChemistryHUD/.
    // File names are fixed so a HUD with nothing to drag onto (auto-spawned
    // or prefab) can still get custom art; manually dragged sprites win.
    private void LoadCustomSprites()
    {
        if (!loadSpritesFromResources) return;

        if (slotSprite == null)         slotSprite = Resources.Load<Sprite>("ChemistryHUD/Slot");
        if (slotFillSprite == null)     slotFillSprite = Resources.Load<Sprite>("ChemistryHUD/SlotFill");
        if (keycapSprite == null)       keycapSprite = Resources.Load<Sprite>("ChemistryHUD/Keycap");
        if (pickupBadgeSprite == null)  pickupBadgeSprite = Resources.Load<Sprite>("ChemistryHUD/PickupBadge");
        if (dropButtonSprite == null)   dropButtonSprite = Resources.Load<Sprite>("ChemistryHUD/DropButton");
        if (cardSprite == null)         cardSprite = Resources.Load<Sprite>("ChemistryHUD/Card");
        if (glowSprite == null)         glowSprite = Resources.Load<Sprite>("ChemistryHUD/Glow");
        if (arrowSpriteLeft == null)    arrowSpriteLeft = Resources.Load<Sprite>("ChemistryHUD/ArrowLeft");
        if (arrowSpriteRight == null)   arrowSpriteRight = Resources.Load<Sprite>("ChemistryHUD/ArrowRight");
        if (heatSprite == null)          heatSprite = Resources.Load<Sprite>("ChemistryHUD/Heat");
        if (electrolysisSprite == null)  electrolysisSprite = Resources.Load<Sprite>("ChemistryHUD/Electrolysis");
        if (stirSprite == null)          stirSprite = Resources.Load<Sprite>("ChemistryHUD/Stir");
    }

    // Applies a custom sprite if set, otherwise the generated fallback.
    // Custom art is shown exactly as drawn (white tint); only the generated
    // fallbacks get the palette colors. Sliced only when the sprite actually
    // has a border (a custom sprite without 9-slicing stays Simple so it is
    // not mangled).
    private static void ApplySprite(Image img, Sprite custom, Sprite fallback, Color fallbackColor)
    {
        img.sprite = custom != null ? custom : fallback;
        bool sliced = custom == null || custom.border != Vector4.zero;
        img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        img.color = custom != null ? Color.white : fallbackColor;
        img.raycastTarget = false;
    }
    #endregion

    #region Generated sprites (fallback art)

    private static readonly Dictionary<int, Sprite> roundedCache = new Dictionary<int, Sprite>();

    // Rounded white rectangle with a sliced border, generated per radius so
    // every UI part gets its own corner size without any asset on disk.
    // Fallback icons for the condition buttons when no custom sprite is
    // set: a flame (HEAT), a bolt (ELECTROLYSIS), a swirl (STIR) - drawn
    // into a texture like every other generated fallback in this HUD.
    private static readonly Dictionary<string, Sprite> conditionIconCache = new Dictionary<string, Sprite>();

    private static Sprite ConditionIconSprite(string name)
    {
        Sprite cached;
        if (conditionIconCache.TryGetValue(name, out cached) && cached != null)
            return cached;

        int s = 64;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color clear = new Color(0, 0, 0, 0);
        Color hot = new Color(1f, 0.55f, 0.15f);
        Color bolt = new Color(0.55f, 0.8f, 1f);
        Color swirl = new Color(0.6f, 0.9f, 0.7f);

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                Color col = clear;
                if (name == "BtnHeat")
                {
                    // yy = 0 ở đỉnh, yy = 1 ở đáy để ngọn lửa nhọn lên trên
                    float cx = s * 0.5f;
                    float w = Mathf.Abs(x - cx) / (float)s;
                    float yy = 1f - y / (float)s;
                    if (yy > 0.12f && yy < 0.90f && w < (yy - 0.1f) * 0.42f) col = hot;
                    if (yy > 0.35f && yy < 0.88f && w < (yy - 0.35f) * 0.18f) col = new Color(1f, 0.85f, 0.4f);
                }
                else if (name == "BtnElectrolysis")
                {
                    float cx = s * 0.5f;
                    bool inBolt = (x > cx - 6 && x < cx + 6 && y > s * 0.75f)
                               || (x > cx + 4 && x < cx + 16 && y > s * 0.45f && y < s * 0.75f)
                               || (x > cx - 8 && x < cx + 4 && y > s * 0.25f && y < s * 0.45f)
                               || (x > cx - 6 && x < cx + 6 && y < s * 0.25f);
                    if (inBolt) col = bolt;
                }
                else
                {
                    float dx = x - s * 0.5f, dy = y - s * 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float spiral = Mathf.Sin((r / s * 12f + a * 2f) * Mathf.PI);
                    if (r < s * 0.42f && spiral > 0.55f) col = swirl;
                }
                tex.SetPixel(x, y, col);
            }
        }
        tex.Apply();
        tex.name = "ChemistryHUD_" + name + "_icon";

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 64f);
        conditionIconCache[name] = sp;
        return sp;
    }

    private static Sprite RoundedSprite(int radius)
    {
        radius = Mathf.Clamp(radius, 1, 30);
        Sprite sp;
        if (roundedCache.TryGetValue(radius, out sp) && sp != null) return sp;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color fill = Color.white;
        Color empty = new Color(1f, 1f, 1f, 0f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int nx = Mathf.Min(x, size - 1 - x);
                int ny = Mathf.Min(y, size - 1 - y);
                bool inside;
                if (nx >= radius || ny >= radius) inside = true;
                else
                {
                    int dx = radius - nx;
                    int dy = radius - ny;
                    inside = dx * dx + dy * dy <= radius * radius;
                }
                tex.SetPixel(x, y, inside ? fill : empty);
            }
        }
        tex.Apply();

        sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
            100f, 0u, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        roundedCache[radius] = sp;
        return sp;
    }

    private static Sprite circleSprite;

    // Hard circle with a soft edge, for the substance color swatch.
    private static Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - (size - 1) * 0.5f;
                float dy = y - (size - 1) * 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f);
                float a = d <= 0.90f ? 1f : Mathf.Clamp01((1f - d) / 0.10f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circleSprite;
    }

    private static Sprite generatedGlowSprite;

    // Radial falloff, for the soft glow behind the selected slot.
    private static Sprite GlowSprite()
    {
        if (generatedGlowSprite != null) return generatedGlowSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - (size - 1) * 0.5f;
                float dy = y - (size - 1) * 0.5f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f));
                float a = 1f - d;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        tex.Apply();

        generatedGlowSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return generatedGlowSprite;
    }

    private static Sprite leftArrowSprite;
    private static Sprite rightArrowSprite;

    // A solid triangle for the side arrows (points left or right). White,
    // tinted by the Image; edges are 2x2 supersampled so they stay smooth.
    private static Sprite ArrowSprite(bool left)
    {
        Sprite cached = left ? leftArrowSprite : rightArrowSprite;
        if (cached != null) return cached;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        float apexX = left ? 12f : 52f;
        float baseX = left ? 52f : 12f;
        Vector2 a = new Vector2(apexX, 32f);
        Vector2 b = new Vector2(baseX, 11f);
        Vector2 c = new Vector2(baseX, 53f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float coverage = 0f;
                for (int sx = 0; sx < 2; sx++)
                    for (int sy = 0; sy < 2; sy++)
                        if (PointInTriangle(new Vector2(x + 0.25f + 0.5f * sx, y + 0.25f + 0.5f * sy), a, b, c))
                            coverage += 0.25f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, coverage));
            }
        }
        tex.Apply();

        Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        if (left) leftArrowSprite = sp; else rightArrowSprite = sp;
        return sp;
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
        float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
        bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNeg && hasPos);
    }

    private static Font GetUiFont()
    {
        Font f = null;
        try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (f == null)
        {
            try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        return f;
    }
    #endregion
}
