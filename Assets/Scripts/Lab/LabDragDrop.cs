// Assets/Scripts/Lab/LabDragDrop.cs   (NEW)
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The drag-and-drop lab. Walk into the zone, press E: your controller parks,
/// the cursor frees. Then:
///   - drag a bottle from the items table and release it over the beaker = pour 1 unit
///   - click the beaker (or Stir) = stir -> reactions fire NOW
///   - click the hot plate (or Heat) = toggle heat (orange glow)
///   - Esc / Leave = back to walking
/// Works with ANY player controller: it parks the components on the player
/// root while engaged and restores them exactly on release.
/// </summary>
public class LabDragDrop : MonoBehaviour
{
    [Header("Wired in the Inspector")]
    [SerializeField] private Beaker beaker;
    [Tooltip("ROOT of your player controller (any controller works)")]
    [SerializeField] private Transform player;
    [Tooltip("Renderer of the hot plate - glows orange when heat is on")]
    [SerializeField] private Renderer hotPlate;
    [Tooltip("The liquid cylinder inside the beaker - wiggles while stirring")]
    [SerializeField] private Transform liquid;

    [Header("Heat colors")]
    [SerializeField] private Color offColor = new Color(0.35f, 0.35f, 0.38f);
    [SerializeField] private Color heatColor = new Color(1f, 0.45f, 0.1f);

    [Header("Feel")]
    [Tooltip("Height at which a dragged bottle floats")]
    [SerializeField] private float dragHeight = 1.45f;
    [Tooltip("How close to the beaker mouth a release counts as a pour")]
    [SerializeField] private float pourRadius = 0.55f;

    // ---- state ----
    public bool Engaged { get; private set; }
    public float DragHeight => dragHeight;

    private bool inRange;
    private bool warned;
    private bool stirring;
    private LabBottle grabbed;
    private Collider zoneCollider;
    private readonly List<string> log = new List<string>();

    // parked controller state
    private readonly List<Behaviour> parked = new List<Behaviour>();
    private CharacterController parkedCC;
    private Rigidbody parkedRB;
    private bool rbWasKinematic;

    // UI scaling (fixed 1280x720 design space)
    private const float DesignW = 1280f;
    private const float DesignH = 720f;
    private GUIStyle boldLabel;

    private GUIStyle BoldLabel
    {
        get
        {
            if (boldLabel == null)
                boldLabel = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            return boldLabel;
        }
    }

    private void Awake() { zoneCollider = GetComponent<Collider>(); }

    private void Start()
    {
        if (beaker != null && beaker.onReaction != null)
            beaker.onReaction.AddListener(OnReaction);
    }

    private void Update()
    {
        if (beaker == null || player == null)
        {
            if (!warned) { Debug.LogWarning("[LabDragDrop] Beaker/Player not assigned."); warned = true; }
            return;
        }

        if (!Engaged)
        {
            if (inRange && Input.GetKeyDown(KeyCode.E)) Engage();
        }
        else
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { Release(); return; }

            // ---- mouse interactions (raycast based, works with any camera) ----
            if (grabbed == null && Input.GetMouseButtonDown(0)) TryPick();
            if (grabbed != null)
            {
                DragGrabbed();
                if (Input.GetMouseButtonUp(0)) DropGrabbed();
            }
        }
    }

    private void OnTriggerEnter(Collider other) { if (IsPlayer(other)) inRange = true; }
    private void OnTriggerExit(Collider other)  { if (IsPlayer(other)) inRange = false; }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.transform.root.CompareTag("Player");
    }

    // ------------------------------------------------------------ picking

    private void TryPick()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        var hits = Physics.RaycastAll(ray, 100f);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == zoneCollider) continue;            // ignore our own zone box

            var bottle = hit.collider.GetComponent<LabBottle>();
            if (bottle != null) { grabbed = bottle; return; }      // drag a bottle

            if (hotPlate != null && hit.collider.transform == hotPlate.transform)
            { ToggleHeat(); return; }                              // click the hot plate

            if (hit.collider.transform == beaker.transform)
            { Stir(); return; }                                    // click the beaker = stir

            return;                                                // clicked something else
        }
    }

    private void DragGrabbed()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        // Slide the bottle on a horizontal plane just above the beaker rim.
        var plane = new Plane(Vector3.up, new Vector3(0f, dragHeight, 0f));
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (plane.Raycast(ray, out float d))
            grabbed.transform.position = ray.GetPoint(d);
    }

    private void DropGrabbed()
    {
        if (IsOverBeaker(grabbed.transform.position)) PourFromBottle(grabbed);
        grabbed.ReturnHome();
        grabbed = null;
    }

    /// <summary>Horizontal distance to the beaker mouth below pourRadius = pour.</summary>
    public bool IsOverBeaker(Vector3 pos)
    {
        Vector3 mouth = beaker.transform.position + Vector3.up * 0.35f;
        Vector2 a = new Vector2(pos.x - mouth.x, pos.z - mouth.z);
        return a.sqrMagnitude <= pourRadius * pourRadius;
    }

    public void PourFromBottle(LabBottle bottle)
    {
        if (bottle == null || bottle.Substance == null) return;
        beaker.Pour(bottle.Substance, 1);        // autoReactOnPour is OFF: adds only
        AddLog("Poured 1x " + bottle.Substance.Formula);
    }

    // ------------------------------------------------------------ stir / heat / clear

    public void Stir()
    {
        if (!Engaged || stirring) return;
        StartCoroutine(StirRoutine());
    }

    private IEnumerator StirRoutine()
    {
        stirring = true;
        if (liquid != null)
        {
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                float fade = 1f - t / 0.6f;
                liquid.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 40f) * 8f * fade);
                yield return null;
            }
            liquid.localRotation = Quaternion.identity;
        }
        stirring = false;
        beaker.TryReact();                        // reactions fire on YOUR stir
    }

    public void ToggleHeat()
    {
        beaker.heatOn = !beaker.heatOn;           // direct toggle: no auto reaction
        RefreshPlate();
        AddLog(beaker.heatOn ? "Heat ON" : "Heat OFF");
    }

    public void ClearBeaker()
    {
        foreach (SubstanceData s in beaker.Contents.PresentSubstances())
            beaker.Contents.Remove(s, beaker.Contents.AmountOf(s));
        beaker.TryReact();
        AddLog("Beaker cleared.");
    }

    private void RefreshPlate()
    {
        if (hotPlate != null)
            hotPlate.material.color = beaker.heatOn ? heatColor : offColor;
    }

    private void OnReaction(ReactionData r) { AddLog("Reaction! " + r.Equation); }

    // ------------------------------------------------------------ engage / release

    private void Engage()
    {
        Engaged = true;

        parked.Clear();
        foreach (Behaviour b in player.GetComponents<Behaviour>())
        {
            if (b == null || !b.enabled) continue;
            if (b is Camera || b is AudioListener) continue;       // keep seeing + hearing
            parked.Add(b);
            b.enabled = false;
        }
        parkedCC = player.GetComponent<CharacterController>();
        if (parkedCC != null && parkedCC.enabled) parkedCC.enabled = false;
        else parkedCC = null;
        parkedRB = player.GetComponent<Rigidbody>();
        if (parkedRB != null)
        {
            rbWasKinematic = parkedRB.isKinematic;
            parkedRB.isKinematic = true;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshPlate();
        AddLog("Lab ready. Drag bottles into the beaker, then stir.");
    }

    private void Release()
    {
        if (grabbed != null) { grabbed.ReturnHome(); grabbed = null; }

        Engaged = false;
        foreach (Behaviour b in parked) b.enabled = true;
        parked.Clear();
        if (parkedCC != null) parkedCC.enabled = true;
        if (parkedRB != null) parkedRB.isKinematic = rbWasKinematic;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // ------------------------------------------------------------ HUD

    private void OnGUI()
    {
        if (beaker == null || player == null) return;

        // scale the HUD with the window (fixed 1280x720 design space)
        float scale = Mathf.Min(Screen.width / DesignW, Screen.height / DesignH);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * scale);
        float vw = Screen.width / scale;
        float vh = Screen.height / scale;

        if (!Engaged)
        {
            if (inRange)
            {
                float w = 420f;
                GUI.Box(new Rect((vw - w) * 0.5f, vh - 110f, w, 46f),
                        "Press  E  to use the lab bench");
            }
            GUI.matrix = Matrix4x4.identity;
            return;
        }

        // ---- corner panel ----
        GUILayout.BeginArea(new Rect(12f, 12f, 460f, 320f), GUI.skin.box);
        GUILayout.Label("IN BEAKER: " + beaker.Contents.Describe());
        GUILayout.Label("Heat: " + (beaker.heatOn ? "ON" : "OFF"));
        GUILayout.Space(6f);
        DrawHints();
        GUILayout.Space(8f);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Stir", GUILayout.Height(34f))) Stir();
        if (GUILayout.Button("Heat", GUILayout.Height(34f))) ToggleHeat();
        if (GUILayout.Button("Clear", GUILayout.Height(34f))) ClearBeaker();
        if (GUILayout.Button("Leave (Esc)", GUILayout.Height(34f))) Release();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();

        // ---- log strip ----
        GUILayout.BeginArea(new Rect(12f, vh - 140f, 640f, 130f), GUI.skin.box);
        for (int i = 0; i < Mathf.Min(log.Count, 5); i++)
            GUILayout.Label(log[i]);
        GUILayout.EndArea();

        GUI.matrix = Matrix4x4.identity;
    }

    private void DrawHints()
    {
        var db = beaker.Database;
        if (db == null)
        {
            GUILayout.Label("No ReactionDatabase found - run the data generators.");
            return;
        }

        ReactionData best = ReactionEngine.FindBest(db, beaker.Contents, beaker.ProvidedConditions);
        if (best != null)
        {
            Color old = GUI.color;
            GUI.color = new Color(0.55f, 1f, 0.55f);
            GUILayout.Label("Ready - stir to react:");
            GUILayout.Label(best.Equation, BoldLabel);
            GUI.color = old;
            return;
        }

        var matches = db.GetMatches(beaker.Contents.PresentSubstances(), beaker.ProvidedConditions);
        if (matches.Count > 0)
        {
            GUILayout.Label("Right substances, not enough AMOUNTS:");
            var sb = new StringBuilder();
            foreach (var need in matches[0].reactants)
            {
                if (need == null || need.substance == null) continue;
                int have = beaker.Contents.AmountOf(need.substance);
                int want = Mathf.Max(1, need.count);
                if (have < want)
                    sb.Append("   Need ").Append(want).Append("x ").Append(need.substance.Formula)
                      .Append(" (have ").Append(have).Append(")\n");
            }
            GUILayout.Label(sb.Length > 0 ? sb.ToString().TrimEnd('\n') : "Pour a bit more.");
        }
        else if (beaker.Contents.TotalUnits > 0)
        {
            GUILayout.Label("No match yet - try Heat, or other substances.");
        }
        else
        {
            GUILayout.Label("Empty - drag bottles from the items table into the beaker.");
        }
    }

    private void AddLog(string msg)
    {
        log.Insert(0, "[" + Time.time.ToString("0.0") + "s] " + msg);
        if (log.Count > 20) log.RemoveRange(20, log.Count - 20);
    }
}