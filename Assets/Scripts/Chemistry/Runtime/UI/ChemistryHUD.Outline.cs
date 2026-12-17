using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Replacement for the existing ChemistryHUD.Outline.cs partial.
// Draw the original silhouette into stencil, then draw pixel-offset copies
// only outside that silhouette. Original renderer materials are never changed.
public partial class ChemistryHUD : MonoBehaviour
{
    [Tooltip("Legacy outline width: 0.04 = approximately 2 render pixels.")]
    [Range(0.02f, 0.10f)]
    public float outlineWidth = 0.04f;

    [Tooltip("Flat outline color (not emission).")]
    public Color outlineColor = new Color(0.35f, 0.95f, 0.55f, 1f);

    private Material glassOutlineMask;
    private Material glassOutlineRim;
    private MaterialPropertyBlock[] glassOutlineOffsets;
    private bool glassOutlineWarning;
    private readonly List<MeshRenderer> glassOutlineRenderers = new List<MeshRenderer>();
    private readonly HashSet<MeshRenderer> glassOutlineSeen = new HashSet<MeshRenderer>();
    private static readonly int GlassOffsetId = Shader.PropertyToID("_OffsetPixels");
    private static readonly int GlassColorId = Shader.PropertyToID("_Color");
    private static readonly Vector2[] GlassDirections =
    {
        Vector2.right, Vector2.left, Vector2.up, Vector2.down,
        new Vector2(1, 1).normalized, new Vector2(-1, 1).normalized,
        new Vector2(1, -1).normalized, new Vector2(-1, -1).normalized
    };

    // These methods retain the existing HUD selection API. The HUD owns
    // hoverOutlined, outlinedBottle and outlinedBeaker in ChemistryHUD.cs.
    private void OutlineBottle(BottleController bottle, bool on)
    {
        if (on) outlinedBottle = bottle;
        else if (outlinedBottle == bottle) outlinedBottle = null;
    }

    private void OutlineBeaker(Component beaker, bool on)
    {
        if (on) outlinedBeaker = beaker;
        else if (outlinedBeaker == beaker) outlinedBeaker = null;
    }

    private void UpdateHoverOutline(Component target)
    {
        hoverOutlined = target;
    }

    private void SyncOutlineToSelection()
    {
        outlinedBottle = SelectedBottle();
    }

    // Called by the existing HUD builder. There are no UI bracket objects
    // in the new implementation; keep this hook for source compatibility.
    private void BuildBracketOutline(Transform parent) { }

    private bool EnsureGlassOutlineMaterials()
    {
        if (glassOutlineMask != null && glassOutlineRim != null) return true;
        // Shader assets live in Resources so they are available in builds.
        Shader mask = Resources.Load<Shader>("ChemistryHUD/GlassOutlineMask");
        Shader rim = Resources.Load<Shader>("ChemistryHUD/GlassOutlineRim");
        if (mask == null || rim == null || !mask.isSupported || !rim.isSupported)
        {
            if (!glassOutlineWarning)
            {
                Debug.LogWarning("ChemistryHUD: Glass outline shaders missing or unsupported. Outline disabled; no fill fallback.", this);
                glassOutlineWarning = true;
            }
            return false;
        }
        glassOutlineMask = new Material(mask) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
        glassOutlineRim = new Material(rim) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3101 };
        glassOutlineOffsets = new MaterialPropertyBlock[GlassDirections.Length];
        for (int i = 0; i < glassOutlineOffsets.Length; i++)
            glassOutlineOffsets[i] = new MaterialPropertyBlock();
        return true;
    }

    // Retain the old method name so the main HUD needs only to move its call
    // after UpdateIndicator(). Draw submissions last for one frame only.
    private void UpdateBracketOutline()
    {
        if (dormant || viewCam == null || !viewCam.isActiveAndEnabled) return;
        if (hoverOutlined == null && outlinedBottle == null && outlinedBeaker == null) return;
        if (!EnsureGlassOutlineMaterials()) return;

        float pixels = Mathf.Clamp(outlineWidth * 50f, 1f, 5f);
        for (int i = 0; i < GlassDirections.Length; i++)
        {
            Vector2 offset = GlassDirections[i] * pixels;
            glassOutlineOffsets[i].SetVector(GlassOffsetId, new Vector4(offset.x, offset.y, 0, 0));
            glassOutlineOffsets[i].SetColor(GlassColorId, outlineColor);
        }

        glassOutlineSeen.Clear();
        DrawGlassOutlineTarget(hoverOutlined);
        DrawGlassOutlineTarget(outlinedBottle);
        DrawGlassOutlineTarget(outlinedBeaker);
    }

    private void DrawGlassOutlineTarget(Component target)
    {
        if (target == null || !target.gameObject.activeInHierarchy) return;
        // Deduplicate overlapping targets. No particle renderers, labels using
        // UI graphics, disabled geometry, or spawned shell GameObjects.
        target.GetComponentsInChildren<MeshRenderer>(false, glassOutlineRenderers);
        foreach (MeshRenderer renderer in glassOutlineRenderers)
        {
            if (renderer == null || !renderer.enabled || renderer.forceRenderingOff) continue;
            if ((viewCam.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
            if (!glassOutlineSeen.Add(renderer)) continue;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null) continue;

            Matrix4x4 matrix = renderer.localToWorldMatrix;
            var maskParams = new RenderParams(glassOutlineMask)
            {
                camera = viewCam, layer = renderer.gameObject.layer,
                worldBounds = renderer.bounds, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            var rimParams = maskParams;
            rimParams.material = glassOutlineRim;
            // Queue 3100 masks ALL selected submeshes before queue 3101 rims.
            // No mesh duplication, material swapping, or transform scaling.
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                Graphics.RenderMesh(maskParams, mesh, sub, matrix);
                for (int i = 0; i < glassOutlineOffsets.Length; i++)
                {
                    rimParams.matProps = glassOutlineOffsets[i];
                    Graphics.RenderMesh(rimParams, mesh, sub, matrix);
                }
            }
        }
    }

    // Call from the existing ChemistryHUD.OnDisable().
    private void ReleaseGlassOutlineMaterials()
    {
        if (glassOutlineMask != null) Destroy(glassOutlineMask);
        if (glassOutlineRim != null) Destroy(glassOutlineRim);
        glassOutlineMask = null;
        glassOutlineRim = null;
        glassOutlineOffsets = null;
        glassOutlineSeen.Clear();
        glassOutlineRenderers.Clear();
        hoverOutlined = null;
    }
}
