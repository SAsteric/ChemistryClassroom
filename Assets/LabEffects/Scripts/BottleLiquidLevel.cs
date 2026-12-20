using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways, RequireComponent(typeof(MeshFilter))]
public class BottleLiquidLevel : MonoBehaviour
{
    [SerializeField, Range(0, 1000), InspectorName("Liquid (ml)")]
    int millilitres = 500;

    [SerializeField] BottleController bottle;
    [SerializeField, Tooltip("Dung dịch của chất dùng chung dữ liệu với dạng khí, ví dụ NH₃(aq).")]
    bool aqueousSolution;

    [SerializeField] SubstanceData litmusPaper;
    [SerializeField] bool metalPowder;

    public BottleController Source => bottle;

    Mesh preview;
    Renderer contentRenderer;
    MaterialPropertyBlock properties;
    MeshFilter meshFilter;
    (int amount, SubstanceData substance, Color tint, bool solid, bool gas, bool clear) lastFill;
    const int Segments = 32;
    const int PiecesPerLayer = 19;
    const int MetalPieces = 9 * PiecesPerLayer;
    // Bottle_1000ml uses transparent URP Lit in slot 0 and opaque URP Lit in slot 1.
    const int FluidSlot = 0;
    const int SolidSlot = 1;

    static readonly Vector2[] Wall = {
        new Vector2(.04234f,.00650f), new Vector2(.04709f,.01087f),
        new Vector2(.04764f,.01487f), new Vector2(.04764f,.14311f),
        new Vector2(.04519f,.15361f), new Vector2(.03584f,.16361f),
        new Vector2(.02134f,.17561f), new Vector2(.01924f,.17961f),
        new Vector2(.01859f,.18411f)
    };

    public int Millilitres
    {
        get => millilitres;
        set
        {
            millilitres = Mathf.Clamp(value, 0, 1000);
            Refresh();
        }
    }

    void OnEnable()
    {
        lastFill.amount = -1;
        Refresh();
    }

    void OnValidate()
    {
        // Mesh and renderer changes must run on the main thread.
        lastFill.amount = -1;
    }

    int Amount => bottle && bottle.Substance
        ? Mathf.CeilToInt(millilitres * bottle.FillFraction)
        : millilitres;

    void Update()
    {
        // In play mode BottleController sends volume changes directly.
        if (lastFill.amount < 0 || (!Application.isPlaying && bottle))
            Refresh();
    }

    void EnsurePreviewMesh()
    {
        if (preview == null)
        {
            preview = new Mesh
            {
                name = "Bottle contents",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        if (meshFilter != null && meshFilter.sharedMesh != preview)
        {
            meshFilter.sharedMesh = preview;
        }
    }

    public void Refresh()
    {
        int amount = Amount;
        var substance = bottle ? bottle.Substance : null;
        var fillState = (amount, substance, substance ? substance.color : Color.clear,
            substance && substance.isSolid, substance && substance.isGas, substance && substance.isColorless);
        if (preview != null && lastFill.Equals(fillState)) return;

        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        EnsurePreviewMesh();
        lastFill = fillState;
        preview.Clear();
        preview.subMeshCount = bottle ? 2 : 1;
        if (amount <= 0) return;

        if (substance == null)
        {
            if (contentRenderer) contentRenderer.SetPropertyBlock(null);
            BuildFill(LiquidHeight(amount), false);
            return;
        }

        bool gas = substance.isGas && !aqueousSolution;
        bool solid = substance.isSolid && !aqueousSolution;
        bool metal = solid && substance is ElementData;
        bool looseMetal = metal && !metalPowder &&
            !(bottle.transform.parent && bottle.transform.parent.name.StartsWith("Stock_", System.StringComparison.Ordinal));
        if (gas && substance.isColorless) return;

        if (contentRenderer == null) contentRenderer = GetComponent<Renderer>();
        properties ??= new MaterialPropertyBlock();
        Color tint = substance.color;
        float fill = amount / 1000f;
        float smoothness = 0.68f;

        if (solid)
        {
            // Powder appearance differs from the bulk metal or dissolved reagent.
            if (substance.Formula == "Fe") tint = new Color(.32f, .33f, .35f);
            else if (substance.Formula == "KMnO4") tint = new Color(.22f, .08f, .25f);
            tint.a = 1f;
            smoothness = looseMetal ? 0.47f : 0.15f;
            if (substance == litmusPaper) BuildPaperStrips(fill);
            else if (looseMetal) BuildMetal((ElementData)substance, fill);
            else BuildFill(Mathf.Lerp(Wall[0].y, .105f, fill), true);
        }
        else if (gas)
        {
            // A gas fills the container. Depletion reduces tint, not height.
            tint.a = .30f * fill;
            smoothness = 0f;
            BuildFill(Wall[Wall.Length - 1].y, false);
        }
        else
        {
            if (substance.isColorless) tint = new Color(.92f, .97f, 1f, .23f);
            else tint.a = .78f;
            BuildFill(LiquidHeight(amount), false);
        }

        properties.SetColor("_BaseColor", tint);
        properties.SetFloat("_Metallic", metal ? (looseMetal ? .62f : .24f) : 0f);
        properties.SetFloat("_Smoothness", smoothness);
        contentRenderer.SetPropertyBlock(properties);
    }

    static float LiquidHeight(int amount)
    {
        return amount < 100
            ? Mathf.Lerp(Wall[0].y, .03075f, amount / 100f)
            : .03075f + (amount - 100) * (.1085f / 800f);
    }

    void BuildFill(float height, bool powder)
    {
        var vertices = new List<Vector3>(12 * Segments + 2);
        var indices = new List<int>(60 * Segments);

        void Triangle(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        void Ring(float radius, float y, float variation = 0f, float grit = 0f)
        {
            int start = vertices.Count;
            for (int i = 0; i < Segments; i++)
            {
                float angle = 2 * Mathf.PI * i / Segments;
                float offset = variation * (Mathf.Sin(3 * angle) + .45f * Mathf.Sin(7 * angle + start));
                if (grit > 0f)
                    offset += grit * (2f * Mathf.Repeat(Mathf.Sin(i * 71f + start) * 4375f, 1f) - 1f);
                vertices.Add(new Vector3(radius * Mathf.Cos(angle), y + offset, radius * Mathf.Sin(angle)));
                if (start == 0) continue;
                int a = start + i, b = start + (i + 1) % Segments;
                Triangle(a - Segments, a, b);
                Triangle(b, b - Segments, a - Segments);
            }
        }

        float bottomCentre = Mathf.Min(.00737f, height);
        Ring(.00584f, bottomCentre);
        Ring(Wall[0].x, Wall[0].y);

        float radius = Wall[0].x;
        float rise = powder ? Mathf.Min(.023f, (height - Wall[0].y) * .6f) : 0f;
        for (int i = 1; i < Wall.Length; i++)
        {
            Vector2 lo = Wall[i - 1], hi = Wall[i];
            float y = Mathf.Min(height, hi.y);
            radius = Mathf.Lerp(lo.x, hi.x, Mathf.InverseLerp(lo.y, hi.y, y));
            Ring(radius, y, y >= height ? rise * .14f : 0f);
            if (y >= height) break;
        }

        void Cap(int ring, float y, bool top)
        {
            int edge = vertices.Count;
            for (int i = 0; i < Segments; i++) vertices.Add(vertices[ring + i]);
            int centre = vertices.Count;
            vertices.Add(new Vector3(0, y, 0));
            for (int i = 0; i < Segments; i++)
            {
                int a = edge + i, b = edge + (i + 1) % Segments;
                Triangle(centre, top ? b : a, top ? a : b);
            }
        }

        if (powder)
        {
            // Fixed surface noise keeps the powder grains stable as the bottle empties.
            for (int i = 1; i <= 14; i++)
            {
                float t = i / 15f;
                Ring(radius * (1f - t), height + rise * t * (1.8f - .8f * t),
                    rise * .14f * (1f - t), rise * .065f);
            }
            height += rise;
        }
        int lastRing = vertices.Count - Segments;
        Cap(lastRing, height, true);
        Cap(0, bottomCentre, false);

        preview.SetVertices(vertices);
        preview.SetTriangles(indices, powder ? SolidSlot : FluidSlot);
        preview.RecalculateNormals();
        preview.RecalculateBounds();
    }

    void BuildPaperStrips(float fill)
    {
        // Narrow, double-sided sheets fanned out from the bottom of the bottle.
        const int capacity = 12;
        int count = Mathf.CeilToInt(capacity * fill);
        var vertices = new List<Vector3>(count * 8);
        var indices = new List<int>(count * 12);
        var random = new System.Random(42);
        for (int i = 0; i < count; i++)
        {
            int column = (i * 5 + 1) % 4;
            float spread = column - 1.5f;
            float depth = (i % 3 - 1) * .015f;
            float yaw = (float)random.NextDouble() * 1.4f - .7f;
            var halfWidth = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * .007f;
            var foot = new Vector3(spread * .010f, .0075f, depth);
            var tip = new Vector3(spread * .019f, .117f + .031f * (float)random.NextDouble(), depth * 1.25f);

            for (int side = -1; side <= 1; side += 2)
            {
                int start = vertices.Count;
                var edge = halfWidth * side;
                vertices.Add(foot - edge);
                vertices.Add(foot + edge);
                vertices.Add(tip + edge);
                vertices.Add(tip - edge);
                indices.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
        }
        preview.SetVertices(vertices);
        preview.SetTriangles(indices, SolidSlot);
        preview.RecalculateNormals();
        preview.RecalculateBounds();
    }

    // Staggered layers of faceted metal chips. A stable layout keeps pieces
    // still when the bottle is equipped again or a sample is taken.
    void BuildMetal(ElementData element, float fill)
    {
        int pieces = Mathf.CeilToInt(fill * MetalPieces);
        var vertices = new List<Vector3>(pieces * 36);
        var indices = new List<int>(pieces * 36);
        var random = new System.Random(element.atomicNumber);
        var rim = new Vector3[6];

        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            indices.Add(first);
            indices.Add(first + 1);
            indices.Add(first + 2);
        }

        float Jitter(float range) => ((float)random.NextDouble() * 2 - 1) * range;

        for (int j = 0; j < pieces; j++)
        {
            // One central chip and two rings of six and twelve.
            int layer = j / PiecesPerLayer;
            int slot = j % PiecesPerLayer;
            int ring = slot == 0 ? 0 : slot <= 6 ? 1 : 2;
            float angle = layer * .73f + slot * Mathf.PI / (ring == 1 ? 3f : 6f) + Jitter(.07f);
            float distance = .0173f * ring + Jitter(.001f);
            float y = .016f + layer * .0115f + Jitter(layer == 0 ? .0005f : .003f);
            var centre = new Vector3(Mathf.Cos(angle) * distance, y, Mathf.Sin(angle) * distance);
            float slope = Jitter(.0055f);
            float rotation = Jitter(Mathf.PI);
            for (int i = 0; i < rim.Length; i++)
            {
                float a = rotation + i * Mathf.PI / 3f;
                float radius = .0102f + Jitter(.0012f);
                float dy = slope * Mathf.Sin(a - angle) + Jitter(.0018f);
                rim[i] = centre + new Vector3(radius * Mathf.Cos(a), dy, radius * Mathf.Sin(a));
            }
            var top = centre + new Vector3(Jitter(.004f), .008f + Jitter(.002f), Jitter(.004f));
            var bottom = centre + new Vector3(Jitter(.003f), -.008f, Jitter(.003f));
            for (int i = 0; i < rim.Length; i++)
            {
                var next = rim[(i + 1) % rim.Length];
                Face(top, next, rim[i]);
                Face(bottom, rim[i], next);
            }
        }
        preview.SetVertices(vertices);
        preview.SetTriangles(indices, SolidSlot);
        preview.RecalculateNormals();
        preview.RecalculateBounds();
    }

    void OnDestroy()
    {
        if (preview != null)
        {
            if (Application.isPlaying) Destroy(preview);
            else DestroyImmediate(preview);
            preview = null;
        }
    }
}