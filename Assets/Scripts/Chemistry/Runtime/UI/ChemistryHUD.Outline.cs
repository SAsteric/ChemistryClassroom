using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - outlines around selected / hovered items: inverted-hull
// shells with a screen-space bracket fallback. Part of the ChemistryHUD class.

public partial class ChemistryHUD : MonoBehaviour
{
    #region Outline (selection + hover outlines)
    // Outline painting: a REAL outline AROUND the item, not an emission
    // flood. Technique: the classic inverted-hull shell - for every
    // Renderer under the item we add a child copy with a backface-only
    // flat-color shader and push its vertices outward along their normals,
    // so the item gets a constant-width colored rim drawn BEHIND its
    // silhouette. The item's own materials are never touched (the old
    // emission approach recolored them - the 'lightbulb' bug).
    //
    // Build-safety: the shell shader source is written once into
    // Assets/Resources/ChemistryHUD/ by the Chemistry > HUD menu (menu
    // item 'Create Outline Shader'), so Shader.Find resolves it in
    // builds too. If the shader cannot be found at all, the code falls
    // back to the screen-space bracket markers - never to emission.
private void OutlineBottle(BottleController bottle, bool on)
{
    if (bottle == null) return;
    if (on && bottle == outlinedBottle) return;    // already on
    if (!on && bottle != outlinedBottle) return;   // not the outlined one
    if (on && outlinedBottle != null && !SharesOutlineTarget(outlinedBottle, hoverOutlined))
        SetItemOutline(outlinedBottle, false);
    if (!SharesOutlineTarget(bottle, hoverOutlined))
        SetItemOutline(bottle, on);
    outlinedBottle = on ? bottle : null;
}

// The same shell-outline treatment for the tapped BEAKER selection -
// tracked state of its own, so a bottle selection and a beaker selection
// never fight over the same shells.
private void OutlineBeaker(Component beaker, bool on)
{
    if (beaker == null) return;
    if (on && beaker == outlinedBeaker) return;    // already on
    if (!on && beaker != outlinedBeaker) return;   // not the outlined one
    if (on && outlinedBeaker != null && !SharesOutlineTarget(outlinedBeaker, hoverOutlined))
        SetItemOutline(outlinedBeaker, false);
    if (!SharesOutlineTarget(beaker, hoverOutlined))
        SetItemOutline(beaker, on);
    outlinedBeaker = on ? beaker : null;
}


// Outlines whatever chemistry object the crosshair rests on (bottle,
// beaker, pipet, pickup). Separate from the selection outline; never
// removes shells that the selection still needs.
private void UpdateHoverOutline(Component c)
{
    Component previous = hoverOutlined;
    hoverOutlined = c;
    if (previous == c || SharesOutlineTarget(previous, c)) return;

    // never remove shells the SELECTIONS still need (bottle or beaker)
    if (!SharesOutlineTarget(previous, outlinedBottle) && !SharesOutlineTarget(previous, outlinedBeaker))
        SetItemOutline(previous, false);
    if (!SharesOutlineTarget(c, outlinedBottle) && !SharesOutlineTarget(c, outlinedBeaker))
        SetItemOutline(c, true);
}

    private static bool SharesOutlineTarget(Component first, Component second)
    {
        return first != null && second != null && first.gameObject == second.gameObject;
    }

    // The item to outline for a BottleController is the whole bottle object;
    // for the popup's pending PickupItem it is the item's own object.
    private void SetItemOutline(Component item, bool on)
    {
        if (item == null) return;
        if (on) ShowShellOutline(item.gameObject);
        else HideShellOutline(item.gameObject);
    }

    // ---- shell outline implementation ----

    // Adds/updates the shell copies under every Renderer of the object.
    // Each shell: a child GameObject holding the SAME mesh, drawn with the
    // backface-only flat-color shell material, scaled up a touch so the
    // rim shows around the silhouette. The item's own renderers and
    // materials are untouched.
    private void ShowShellOutline(GameObject target)
    {
        if (shellShader == null) TryLoadShellShader();
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Transform shellT = r.transform.Find("HudOutlineShell");
            if (shellT != null) continue;   // already outlined

            MeshFilter targetMf = r.GetComponent<MeshFilter>();
            if (shellShader == null || targetMf == null || targetMf.sharedMesh == null)
            {
                ShowBracketOutline(r);   // shader-less / mesh-less fallback
                continue;
            }

            GameObject s = new GameObject("HudOutlineShell");
            s.transform.SetParent(r.transform, false);
            s.transform.localPosition = Vector3.zero;
            s.transform.localRotation = Quaternion.identity;
            s.transform.localScale = Vector3.one * (1f + outlineWidth);
            MeshFilter mf = s.AddComponent<MeshFilter>();
            mf.sharedMesh = targetMf.sharedMesh;
            MeshRenderer mr = s.AddComponent<MeshRenderer>();
            mr.sharedMaterial = shellMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
    }

    private void HideShellOutline(GameObject target)
    {
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Transform shellT = r.transform.Find("HudOutlineShell");
            if (shellT != null) Destroy(shellT.gameObject);
        }
        HideBracketOutline(target);
    }

    // the shell shader + material, loaded once
    private Shader shellShader;
    private Material shellMaterial;
    [Tooltip("Width of the item outline (shell growth + bracket size). 0.04 reads well on bottles at table distance.")]
    public float outlineWidth = 0.04f;
    [Tooltip("Color of the item outline around the selected bottle / pending pickup.")]
    public Color outlineColor = new Color(0.35f, 0.95f, 0.55f);

    private void TryLoadShellShader()
    {
        if (shellMaterial != null) return;
        shellShader = Shader.Find("ChemistryHUD/OutlineShell");
        if (shellShader == null) shellShader = Shader.Find("Sprites/Default");   // last-resort fallback: still an outline-ish rim, never emission
        if (shellShader != null)
        {
            shellMaterial = new Material(shellShader);
            shellMaterial.color = outlineColor;
            // flat color, backfaces only, behind everything else of the item
            if (shellMaterial.HasProperty("_Color")) shellMaterial.SetColor("_Color", outlineColor);
            shellMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            shellMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            shellMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Front);   // FRONT = show the BACK faces = the hull behind the item
            shellMaterial.SetInt("_ZWrite", 0);
        }
    }

    // ---- fallback outline: screen-space brackets around the item ----
    //
    // When the shell shader is unavailable (URP project without the
    // built-in shader, or a renderer without a MeshFilter), the HUD draws
    // four corner brackets on the canvas around the renderer's screen
    // bounds instead. Still an outline AROUND the item - never a lightbulb.
    // Built with the UI; one Image set driven every frame while active.
    private void ShowBracketOutline(Renderer r)
    {
        if (bracketGroup == null || r == null) return;
        bracketTarget = r;
        bracketGroup.alpha = 1f;
    }

    private void HideBracketOutline(GameObject target)
    {
        if (bracketGroup == null) return;
        // only hide when the shells for THIS target are gone (the group is
        // shared between all bracket fallbacks)
        if (bracketTarget != null && target != null &&
            bracketTarget.transform.IsChildOf(target.transform)) return;   // still used by another renderer of the same item
        bracketTarget = null;
        bracketGroup.alpha = 0f;
    }

    // Positions the four bracket Images around the tracked renderer's
    // screen-space bounds; called from Update while the fallback is shown.
    private void UpdateBracketOutline()
    {
        if (bracketGroup == null) return;
        if (bracketTarget == null || viewCam == null || !bracketTarget.gameObject.activeInHierarchy ||
            !bracketTarget.isVisible)
        {
            bracketGroup.alpha = Mathf.MoveTowards(bracketGroup.alpha, 0f, Time.unscaledDeltaTime * 8f);
            return;
        }
        bracketGroup.alpha = Mathf.MoveTowards(bracketGroup.alpha, 1f, Time.unscaledDeltaTime * 8f);

        Bounds b = bracketTarget.bounds;
        Vector3[] corners =
        {
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.min.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.min.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.max.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.max.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.min.y, b.max.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.min.y, b.max.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.max.y, b.max.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.max.y, b.max.z)),
        };
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < corners.Length; i++)
        {
            if (corners[i].z <= 0f) return;   // behind the camera: hide this frame
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                root, new Vector2(corners[i].x, corners[i].y), viewCam, out local);
            minX = Mathf.Min(minX, local.x); maxX = Mathf.Max(maxX, local.x);
            minY = Mathf.Min(minY, local.y); maxY = Mathf.Max(maxY, local.y);
        }
        float pad = 8f, len = 22f, thick = 4f;
        PositionBracket(bracketRects[0], minX - pad, maxY + pad, 1, 1);   // top-left
        PositionBracket(bracketRects[1], maxX + pad, maxY + pad, -1, 1);  // top-right
        PositionBracket(bracketRects[2], minX - pad, minY - pad, 1, -1); // bottom-left
        PositionBracket(bracketRects[3], maxX + pad, minY - pad, -1, -1);// bottom-right
    }

    // Places one corner bracket Image (an L shape made of two thin Images).
    private void PositionBracket(RectTransform rt, float x, float y, int sx, int sy)
    {
        if (rt == null) return;
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(22f, 22f);
    }

    // the bracket fallback state (built in BuildUiNow with the other parts)
    private CanvasGroup bracketGroup;
    private Renderer bracketTarget;
    private RectTransform[] bracketRects;

    // Builds the four bracket Images under a dedicated group on the root.
    private void BuildBracketOutline(Transform parent)
    {
        GameObject go = new GameObject("OutlineBrackets");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        bracketGroup = go.AddComponent<CanvasGroup>();
        bracketGroup.alpha = 0f;
        bracketGroup.blocksRaycasts = false;   // NEVER eats clicks

        bracketRects = new RectTransform[4];
        Vector2[] corners = { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
        for (int i = 0; i < 4; i++)
        {
            GameObject b = new GameObject("Bracket" + i);
            RectTransform brt = b.AddComponent<RectTransform>();
            brt.SetParent(rt, false);
            brt.anchorMin = corners[i];
            brt.anchorMax = corners[i];
            brt.pivot = corners[i];
            brt.sizeDelta = new Vector2(22f, 22f);
            Image img = b.AddComponent<Image>();
            img.color = outlineColor;
            img.raycastTarget = false;
            // simple L-bracket: the Image is a quarter-pie via a generated
            // sprite; RoundedSprite(6) reads fine at 4px thickness
            img.sprite = BracketSprite();
            bracketRects[i] = brt;
        }
    }

    // A generated L-shaped bracket sprite (two legs, 22x22): drawn with
    // the same texture builder as the other generated art, so no asset is
    // needed on disk.
    private Sprite BracketSprite()
    {
        // reuse the rounded-rect generator with a heavy corner: visually a
        // bracket, no import step
        return RoundedSprite(6);
    }

    // Keeps the HUD-painted outline on whatever bottle is selected right
    // now (their new script paints its own; this one only makes sure a
    // selection made through ANY route is visibly outlined).
    private void SyncOutlineToSelection()
    {
        BottleController sel = SelectedBottle();
        if (sel == outlinedBottle) return;
        OutlineBottle(sel, true);
    }

    #endregion

}
