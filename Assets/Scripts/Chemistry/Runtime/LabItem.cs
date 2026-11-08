using UnityEngine;

// NOTE: if the compiler cannot find SubstanceData, your data layer scripts use
// a namespace. Open SubstanceData.cs, find the "namespace ..." line near the
// top, and add:  using <that namespace>;   below this comment.

/// One physical substance container on the lab table.
/// DragDropLabStation picks it up with the mouse and pours it into the flask.
public class LabItem : MonoBehaviour
{
    [Tooltip("Substance poured from this item. The builder fills this in.")]
    public SubstanceData substance;

    [Tooltip("Units poured into the flask per drop.")]
    public int unitsPerPour = 2;

    [Tooltip("Optional label above the item. Shown only while hovered or held, so the screen stays clean.")]
    public TextMesh label;

    [Tooltip("Optional glowing ring shown while the cursor is over the item.")]
    public GameObject hoverRing;

    [HideInInspector] public Vector3 homePosition;
    [HideInInspector] public Quaternion homeRotation;

    private Renderer[] renderers;
    private bool highlighted;
    private bool held;

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        homePosition = transform.position;
        homeRotation = transform.rotation;
        RefreshFeedback();
    }

    /// The cursor is over the item.
    public void SetHighlight(bool on)
    {
        if (highlighted == on) return;
        highlighted = on;

        if (renderers != null)
        {
            foreach (Renderer r in renderers)
            {
                if (r == null || IsFeedbackRenderer(r)) continue;
                foreach (Material m in r.materials)
                {
                    if (m == null) continue;
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", on ? new Color(0.25f, 0.5f, 0.25f) : Color.black);
                }
            }
        }
        RefreshFeedback();
    }

    /// The station is currently dragging this item around.
    public void SetHeld(bool on)
    {
        if (held == on) return;
        held = on;
        RefreshFeedback();
    }

    // The name and the ring only appear while the item is interesting:
    // hovered with the cursor, or currently being dragged.
    private void RefreshFeedback()
    {
        bool show = highlighted || held;
        if (hoverRing != null) hoverRing.SetActive(show);
        if (label != null) label.gameObject.SetActive(show);
    }

    private bool IsFeedbackRenderer(Renderer r)
    {
        if (label != null && r.gameObject == label.gameObject) return true;
        if (hoverRing != null && r.gameObject == hoverRing) return true;
        return false;
    }
}