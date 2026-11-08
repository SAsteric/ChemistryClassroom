// Assets/Scripts/Chemistry/Runtime/Beaker.cs   (MODIFIED - 3 lines: autoReactOnPour)
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// One beaker. Thin layer: state lives in BeakerContents (plain C#),
/// reactions live in ReactionEngine - this component only handles the game side.
/// Works in 2D and 3D: the display is just a Renderer + Transform.
/// NEW: autoReactOnPour toggle - untick it and pouring only ADDS substances;
/// reactions then wait until something calls TryReact (e.g. the player stirs).
/// </summary>
public class Beaker : MonoBehaviour
{
    [Header("Database (leave empty = auto-load from Resources)")]
    [SerializeField] private ReactionDatabase database;

    [Header("Conditions currently provided")]
    [Tooltip("Is the burner / fire on?")]
    public bool heatOn;
    [Tooltip("Is electrolysis on?")]
    public bool electricityOn;

    [Tooltip("Untick = pouring only adds; reactions wait for TryReact (e.g. when the player stirs)")]
    public bool autoReactOnPour = true;

    [Header("Display (optional - 2D sprite or 3D mesh both work)")]
    [SerializeField] private Renderer liquidRenderer;
    [Tooltip("Transform of the liquid block; the code only drives its Y axis")]
    [SerializeField] private Transform liquidSurface;
    [Tooltip("How many poured units fill the beaker")]
    [SerializeField] private float unitsPerFull = 6f;

    [Header("Events (hook UI, sound, effects here)")]
    public UnityEvent<ReactionData> onReaction;
    public UnityEvent onContentsChanged;

    public BeakerContents Contents { get; } = new BeakerContents();

    public ReactionDatabase Database
    {
        get
        {
            if (database == null) database = ReactionDatabase.Load();
            return database;
        }
    }

    public ReactionCondition ProvidedConditions =>
        (heatOn ? ReactionCondition.Heat : ReactionCondition.None) |
        (electricityOn ? ReactionCondition.Electricity : ReactionCondition.None);

    private void Start() => RefreshVisuals();

    /// <summary>Pour a substance into the beaker. Reacts immediately only if autoReactOnPour is ticked.</summary>
    public void Pour(SubstanceData substance, int amount = 1)
    {
        if (substance == null || amount <= 0) return;
        Contents.Add(substance, amount);
        Debug.Log("[Beaker] +" + amount + " " + substance.DisplayName
                  + " -> inside: " + Contents.Describe());
        onContentsChanged?.Invoke();
        if (autoReactOnPour) TryReact();
        else RefreshVisuals();
    }

    /// <summary>Find + run reactions. Call after changing conditions (stirring, toggling the burner...).</summary>
    public void TryReact()
    {
        if (Database == null)
        {
            Debug.LogError("[Beaker] ReactionDatabase not found in Assets/Resources.");
            return;
        }

        var fired = ReactionEngine.ReactAll(Database, Contents, ProvidedConditions);
        foreach (ReactionData r in fired)
        {
            Debug.Log("[Reaction] " + r.Equation);
            onReaction?.Invoke(r);
        }

        if (fired.Count == 0)
        {
            // A reaction matches by substance list but not by amounts?
            var presence = Database.GetMatches(Contents.PresentSubstances(), ProvidedConditions);
            if (presence.Count > 0)
                Debug.Log("[Beaker] Right substances but not enough AMOUNTS - pour more!");
        }
        else
        {
            onContentsChanged?.Invoke();
        }
        RefreshVisuals();
    }

    public void SetHeat(bool on)        { heatOn = on; TryReact(); }
    public void SetElectricity(bool on) { electricityOn = on; TryReact(); }

    private void RefreshVisuals()
    {
        if (liquidRenderer != null)
            liquidRenderer.material.color = Contents.MixedColor();

        if (liquidSurface != null)
        {
            float fill = Mathf.Clamp01(Contents.TotalUnits / Mathf.Max(1f, unitsPerFull));
            float h = 0.05f + 0.95f * fill;          // height 0..1 in local units
            var s = liquidSurface.localScale;
            s.y = h * 0.5f;                          // cylinder height = 2 x scale.y
            liquidSurface.localScale = s;
            var p = liquidSurface.localPosition;
            p.y = h * 0.5f;                          // liquid bottom always sits on the beaker floor
            liquidSurface.localPosition = p;
        }
    }
}