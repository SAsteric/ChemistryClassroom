using UnityEngine;

// NOTE: if the compiler cannot find SubstanceData or Beaker, add the matching
// "using <namespace>;" lines (see Beaker.cs / SubstanceData.cs).

/// Draws the liquid inside the flask as a tapered shape that follows the
/// flask walls (wide cone body + narrow neck), so the flask looks properly
/// filled at any amount.
/// The fill level is read from the Beaker every frame, but the COLOR is not:
/// pouring only raises the level. The color blends when the player stirs
/// (NotifyStirred, called by DragDropLabStation) - that is the whole point
/// of the mixing gameplay.
public class FlaskLiquid : MonoBehaviour
{
    [Header("Flask inner shape (world units) - tweak to match your flask")]
    [Tooltip("Inner radius at the flask bottom.")]
    public float baseRadius = 0.05f;
    [Tooltip("Inner radius at the neck.")]
    public float neckRadius = 0.014f;
    [Tooltip("Height of the conical part of the flask.")]
    public float bodyHeight = 0.16f;
    [Tooltip("Height of the liquid when the flask is completely full.")]
    public float maxLiquidHeight = 0.24f;

    [Header("Fill")]
    [Tooltip("Units that fill the flask completely. Keep the same as unitsPerFull on the Beaker.")]
    public float unitsPerFull = 10f;
    [Tooltip("Slices around the liquid mesh.")]
    public int radialSegments = 28;

    private Beaker beaker;
    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private Transform flaskParent;
    private Vector3 baseScale;
    private Vector3[] ringDirs;
    private MaterialPropertyBlock mpb;

    private float lastP = -1f;
    private Color displayColor = new Color(0.75f, 0.85f, 0.95f);
    private bool takeMixtureColor;

    /// The color the liquid is currently showing.
    public Color CurrentColor { get { return displayColor; } }

    private void Awake()
    {
        CacheParts();
        EnsureMesh();
        ApplyFill(0f);
        ApplyColor(displayColor);
    }

    /// Called by the scene builder in the editor so the mesh is visible there.
    public void RebuildMesh()
    {
        CacheParts();
        EnsureMesh();
        ApplyFill(0.35f);
        ApplyColor(new Color(0.55f, 0.75f, 0.95f));
    }

    // ---------------- called by DragDropLabStation ----------------

    /// A substance was poured in. The level rises on its own; the color only
    /// changes if the flask was empty (the first liquid simply IS that color).
    /// Any later pour sits on top and waits for a stir.
    public void NotifyPoured(Color pouredColor, bool flaskWasEmpty)
    {
        if (flaskWasEmpty) ApplyColor(pouredColor);
    }

    /// The player stirred: now everything blends together.
    public void NotifyStirred()
    {
        takeMixtureColor = true;
    }

    /// The flask was rinsed: back to plain water color.
    public void NotifyRinsed()
    {
        takeMixtureColor = false;
        ApplyColor(new Color(0.75f, 0.85f, 0.95f));
    }

    // ---------------- internals ----------------

    private void CacheParts()
    {
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();
        if (flaskParent == null) flaskParent = transform.parent;
        if (flaskParent != null && baseScale == Vector3.zero)
            baseScale = transform.localScale;
        if (beaker == null) beaker = GetComponentInParent<Beaker>();
    }

    private void EnsureMesh()
    {
        if (mesh != null) return;

        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null) mf = gameObject.AddComponent<MeshFilter>();

        mesh = new Mesh();
        mesh.name = "FlaskLiquidMesh";
        mf.sharedMesh = mesh;

        int segs = Mathf.Max(3, radialSegments);
        ringDirs = new Vector3[segs];
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            ringDirs[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }
    }

    // Rebuilds the liquid mesh for a fill fraction 0..1. The mesh is built
    // between local heights 0 and 1; the transform's Y scale stretches it to
    // the real liquid height. Rings sit at the bottom, at the cone/neck
    // corner (when the level is inside the neck) and at the surface, so the
    // liquid wall follows the flask profile exactly at every fill level.
    private void ApplyFill(float p)
    {
        lastP = p;

        float h = Mathf.Clamp01(p) * maxLiquidHeight;
        if (meshRenderer != null) meshRenderer.enabled = h > 0.0015f;

        float py = flaskParent != null && Mathf.Abs(flaskParent.lossyScale.y) > 0.0001f
            ? h / flaskParent.lossyScale.y
            : h;
        transform.localScale = new Vector3(baseScale.x, py, baseScale.z);

        if (mesh == null || ringDirs == null) return;

        int segs = ringDirs.Length;
        bool corner = h > bodyHeight + 0.0005f;
        int rings = corner ? 3 : 2;

        Vector3[] verts = new Vector3[rings * segs + 2];
        int[] tris = new int[segs * (2 * (rings - 1) + 2) * 3];

        int vi = 0;
        for (int r = 0; r < rings; r++)
        {
            float t = RingT(r, rings, h);
            float radius = RadiusAt(t * h);
            for (int i = 0; i < segs; i++)
                verts[vi++] = new Vector3(ringDirs[i].x * radius, t, ringDirs[i].z * radius);
        }
        int topCenter = vi;
        verts[vi++] = new Vector3(0f, 1f, 0f);
        int bottomCenter = vi;
        verts[vi++] = new Vector3(0f, 0f, 0f);

        int w = 0;
        for (int r = 0; r < rings - 1; r++)
        {
            for (int i = 0; i < segs; i++)
            {
                int n = (i + 1) % segs;
                int a = r * segs + i;         // lower ring, this slice
                int b = r * segs + n;         // lower ring, next slice
                int c = (r + 1) * segs + i;   // upper ring, this slice
                int d = (r + 1) * segs + n;   // upper ring, next slice
                tris[w++] = a; tris[w++] = c; tris[w++] = b;
                tris[w++] = b; tris[w++] = c; tris[w++] = d;
            }
        }

        int topRing = (rings - 1) * segs;
        for (int i = 0; i < segs; i++)
        {
            int n = (i + 1) % segs;
            tris[w++] = topCenter; tris[w++] = topRing + n; tris[w++] = topRing + i;
            tris[w++] = bottomCenter; tris[w++] = i; tris[w++] = n;
        }

        // IMPORTANT: vertices must be on the mesh BEFORE the triangles,
        // otherwise Unity rejects the indices ("out of bounds vertices").
        mesh.Clear();
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    // Normalized height (0..1 of the liquid column) of ring r.
    private float RingT(int r, int rings, float h)
    {
        if (r <= 0) return 0f;
        if (r >= rings - 1) return 1f;
        return h > 0.0001f ? Mathf.Clamp01(bodyHeight / h) : 1f;
    }

    private void ApplyColor(Color c)
    {
        displayColor = c;
        if (meshRenderer == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(mpb);
        mpb.SetColor(Shader.PropertyToID("_BaseColor"), c);
        mpb.SetColor(Shader.PropertyToID("_Color"), c);
        meshRenderer.SetPropertyBlock(mpb);
    }

    // Inner radius of the flask at the given liquid height.
    private float RadiusAt(float h)
    {
        if (bodyHeight <= 0.0001f) return baseRadius;
        float t = Mathf.Clamp01(h / bodyHeight);
        return Mathf.Lerp(baseRadius, neckRadius, t);
    }

    private void Update()
    {
        if (beaker == null)
        {
            beaker = GetComponentInParent<Beaker>();
            if (beaker == null) return;
        }

        float units = 0f;
        if (beaker.Contents != null)
        {
            foreach (SubstanceData s in beaker.Contents.PresentSubstances())
                units += beaker.Contents.AmountOf(s);
        }

        float p = unitsPerFull > 0f ? Mathf.Clamp01(units / unitsPerFull) : 0f;
        if (Mathf.Abs(p - lastP) > 0.0005f) ApplyFill(p);

        if (takeMixtureColor)
        {
            takeMixtureColor = false;
            if (beaker.Contents != null) ApplyColor(beaker.Contents.MixedColor());
        }
    }
}