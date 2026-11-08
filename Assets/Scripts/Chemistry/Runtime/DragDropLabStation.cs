using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// NOTE: if the compiler cannot find SubstanceData or Beaker, your chemistry
// scripts use namespaces. Open Beaker.cs and SubstanceData.cs, look at their
// "namespace ..." lines, and add matching "using ...;" lines below this one.

/// Walk-up lab table with mouse/touch drag-and-drop gameplay.
/// - Walk into range: an "E" prompt button fades in at the bottom (tappable).
/// - Press E or tap the prompt: the view switches to the table, the crosshair
///   is hidden, the player controller and the team's inventory are parked.
/// - Click/tap and hold an item: it stays upright while carried; when the
///   pointer reaches the flask it glides to the mouth and bends over it.
/// - Release over the flask to pour. Pouring only ADDS the substance - the
///   color blends and reactions fire when you stir (rod / S key).
/// - Click/tap the lamp to heat: heat-conditioned reactions fire when you
///   stir while the lamp is lit.
/// - Esc or E (desktop) leaves and everything is restored exactly.
/// The player is found through a PlayerLabBridge component on the player root
/// (recommended) or, as a fallback, through the "Player" tag.
public class DragDropLabStation : MonoBehaviour
{
    [Header("Scene References")]
    public Beaker beaker;
    public List<LabItem> items = new List<LabItem>();
    public GameObject stirRod;
    public GameObject heatLamp;
    [Tooltip("Child of the lamp that is switched on while heating.")]
    public GameObject flameObject;

    [Header("Camera")]
    [Tooltip("Optional: a dedicated camera for the lab close-up. If empty, the player camera is smoothly aimed at the flask instead.")]
    public Camera labCamera;

    [Header("UI")]
    [Tooltip("The crosshair object, hidden while the lab view is open. Auto-found from PlayerLabBridge or by the name 'Crosshair' if left empty.")]
    public GameObject crosshair;
    [Tooltip("Fired when the lab view opens. Hook extra UI hiding here (joysticks, HUD, ...).")]
    public UnityEvent onLabOpened;
    [Tooltip("Fired when the lab view closes. Restore your UI here.")]
    public UnityEvent onLabClosed;

    [Header("Interaction")]
    public float interactionRange = 2.8f;
    public KeyCode enterKey = KeyCode.E;
    public KeyCode exitKey = KeyCode.Escape;
    public KeyCode stirKey = KeyCode.S;
    public KeyCode heatKey = KeyCode.H;
    public KeyCode rinseKey = KeyCode.R;

    [Header("Dragging")]
    [Tooltip("Minimum distance between the camera and a held item.")]
    public float minGrabDistance = 0.5f;
    [Tooltip("Maximum distance between the camera and a held item.")]
    public float maxGrabDistance = 2.5f;
    [Tooltip("Horizontal distance from the flask center that still counts as a drop.")]
    public float dropRadius = 0.18f;
    [Tooltip("Seconds a dropped item takes to glide back to its spot.")]
    public float returnDuration = 0.35f;

    private enum Mode { Idle, Lab }
    private Mode mode = Mode.Idle;

    private PlayerLabBridge bridge;
    private GameObject player;
    private Camera playerCam;
    private Quaternion camStartLocalRot;
    private CursorLockMode cursorStartLock;
    private bool cursorStartVisible;

    private class Parked { public Behaviour behaviour; public bool wasEnabled; }
    private readonly List<Parked> parked = new List<Parked>();
    private bool ccWasEnabled;
    private bool rbWasKinematic;

    private LabItem hovered;
    private LabItem held;
    private float grabDepth;
    private bool overFlask;
    private bool hoveringRod;
    private bool hoveringLamp;
    private bool stirring;
    private bool heating;
    private bool unstirred;
    private FlaskLiquid flaskLiquid;
    private float labStartTime = -10f;

    // UI built at runtime.
    private Canvas uiCanvas;
    private CanvasGroup promptGroup;
    private Button promptButton;
    private GameObject leaveButtonGO;
    private GameObject rinseButtonGO;
    private float promptAlpha;
    private Font uiFont;

    // Restore state for crosshair and dedicated camera.
    private bool crosshairHandled;
    private bool crosshairWasActive;
    private bool playerCamWasEnabled = true;
    private AudioListener labAudioListener;
    private bool labListenerWasEnabled;
    private bool labCameraObjectWasActive = true;

    private string toast = "";
    private float toastTimer;
    private GUIStyle hintStyle;
    private GUIStyle toastStyle;
    private GUIStyle panelStyle;
    private GUIStyle wrapStyle;
    private GUIStyle chipStyle;

    private static bool IsTouchDevice
    {
        get { return Application.isMobilePlatform || Input.touchSupported; }
    }

    private Camera ActiveCam
    {
        get { return (labCamera != null && labCamera.enabled) ? labCamera : playerCam; }
    }

    // Finds the player: PlayerLabBridge first (no tag needed), then the tag.
    private bool AcquirePlayer()
    {
        if (player != null) return true;

        if (bridge == null) bridge = FindFirstObjectByType<PlayerLabBridge>();
        if (bridge != null)
        {
            player = bridge.gameObject;
            return true;
        }

        player = GameObject.FindGameObjectWithTag("Player");
        return player != null;
    }

    private Camera FindPlayerCam()
    {
        if (bridge != null && bridge.playerCamera != null) return bridge.playerCamera;
        if (player != null)
        {
            Camera c = player.GetComponentInChildren<Camera>(true);
            if (c != null) return c;
        }
        return Camera.main;
    }

    private void Start()
    {
        if (!AcquirePlayer())
            Debug.LogWarning("[DragDropLabStation] Player not found. Attach PlayerLabBridge to " +
                "your player root (recommended, needs no tag) or tag the player root 'Player'.");
    }

    private void Update()
    {
        if (mode == Mode.Idle) UpdateIdle();
        else UpdateLab();
    }

    private void UpdateIdle()
    {
        if (!AcquirePlayer()) return;
        if (playerCam == null) playerCam = FindPlayerCam();

        BillboardLabels();
        EnsureUI();

        bool inRange = Vector3.Distance(player.transform.position, transform.position) <= interactionRange;
        SetPromptVisible(inRange);

        if (inRange && Input.GetKeyDown(enterKey)) EnterLab();
    }

    private void UpdateLab()
    {
        if (Input.GetKeyDown(exitKey) || Input.GetKeyDown(enterKey)) { ExitLab(); return; }

        Camera cam = ActiveCam;
        if (cam == null) { ExitLab(); return; }

        BillboardLabels();

        if (stirring) return;

        if (Input.GetKeyDown(heatKey)) ToggleHeat();
        if (Input.GetKeyDown(stirKey) && held == null) { StartCoroutine(StirRoutine()); return; }
        if (Input.GetKeyDown(rinseKey) && held == null) RinseFlask();

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);

        if (held != null)
        {
            // While the pointer is over the flask, the item is gently pulled
            // to the flask mouth and bends over it, ready to pour. Everywhere
            // else it stays upright and simply follows the pointer ray - but
            // never through the table, the floor or other geometry.
            overFlask = CursorOverFlask(ray);

            Vector3 target = overFlask ? MouthHoverPoint() : ray.GetPoint(grabDepth);
            target = ClampHoldPosition(target, ray);
            float k = overFlask ? Mathf.Clamp01(Time.deltaTime * 10f) : 1f;
            held.transform.position = Vector3.Lerp(held.transform.position, target, k);

            if (overFlask)
            {
                Quaternion pourTilt = PourTilt(held);
                held.transform.rotation = Quaternion.Slerp(held.transform.rotation, pourTilt, Time.deltaTime * 9f);
            }
            else
            {
                held.transform.rotation = Quaternion.Slerp(held.transform.rotation, held.homeRotation, Time.deltaTime * 9f);
            }

            if (Input.GetMouseButtonUp(0)) DropHeldItem();
            return;
        }

        // Not holding anything: hover and click/tap.
        GameObject obj = RaycastFirst(ray);
        bool objIsRod = IsOrUnder(obj, stirRod);
        bool objIsLamp = IsOrUnder(obj, heatLamp);
        hoveringRod = objIsRod;
        hoveringLamp = objIsLamp && !objIsRod;

        LabItem item = null;
        if (obj != null && !objIsRod && !objIsLamp)
            item = obj.GetComponentInParent<LabItem>();

        if (hovered != item)
        {
            if (hovered != null) hovered.SetHighlight(false);
            hovered = item;
            if (hovered != null) hovered.SetHighlight(true);
        }

        // Ignore the pointer while it is over UI (buttons) and ignore the
        // same click/tap that opened the lab view.
        if (Input.GetMouseButtonDown(0) && Time.time - labStartTime > 0.25f && !PointerOverUI())
        {
            if (item != null)
            {
                held = item;
                if (hovered != null) hovered.SetHighlight(false);
                hovered = null;
                held.SetHeld(true);
                grabDepth = Mathf.Clamp(
                    Vector3.Distance(cam.transform.position, held.transform.position),
                    minGrabDistance, maxGrabDistance);
            }
            else if (objIsRod)
            {
                StartCoroutine(StirRoutine());
            }
            else if (objIsLamp)
            {
                ToggleHeat();
            }
        }
    }

    // ------------------------------------------------------------------ raycasts

    private GameObject RaycastFirst(Ray ray)
    {
        RaycastHit best = default(RaycastHit);
        float bestDist = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (held != null && h.transform != null && h.transform.IsChildOf(held.transform)) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h; }
        }
        return bestDist < float.MaxValue && best.collider != null ? best.collider.gameObject : null;
    }

    // True while the pointer ray hits the flask itself. While an item is
    // held, this is what pulls the item to the flask mouth.
    private bool CursorOverFlask(Ray ray)
    {
        if (beaker == null) return false;

        GameObject obj = RaycastFirst(ray);
        if (obj == null) return false;
        Transform t = obj.transform;
        return t == beaker.transform || t.IsChildOf(beaker.transform);
    }

    // World height of the flask mouth (top of the glass).
    private float FlaskMouthY()
    {
        if (beaker == null) return transform.position.y + 0.15f;

        Bounds b = new Bounds();
        bool any = false;
        foreach (Renderer r in beaker.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || r.GetComponent<FlaskLiquid>() != null ||
                r.GetComponent<TextMesh>() != null || r.name == "BeakerVisualDummy") continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? b.max.y - 0.015f : beaker.transform.position.y + 0.15f;
    }

    // Spot where a held item hovers while the pointer is over the flask:
    // a little above the mouth, slightly on the camera side.
    private Vector3 MouthHoverPoint()
    {
        Vector3 c = beaker != null ? beaker.transform.position : transform.position;
        Camera cam = ActiveCam;
        Vector3 off = Vector3.back * 0.055f;
        if (cam != null)
        {
            Vector3 toCam = cam.transform.position - c;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.0001f) off = toCam.normalized * 0.055f;
        }
        return new Vector3(c.x + off.x, FlaskMouthY() + 0.035f, c.z + off.z);
    }

    // The held item bends over toward the flask, like a tube being emptied
    // into the mouth. Everywhere else it keeps its home orientation.
    private Quaternion PourTilt(LabItem item)
    {
        Vector3 dir = item.transform.position - beaker.transform.position;
        dir.y = 0f;
        Vector3 axis;
        if (dir.sqrMagnitude > 0.00001f)
        {
            axis = Vector3.Cross(dir.normalized, Vector3.up);
        }
        else
        {
            Camera cam = ActiveCam;
            axis = cam != null ? cam.transform.right : Vector3.right;
            axis.y = 0f;
            if (axis.sqrMagnitude < 0.0001f) axis = Vector3.right;
            axis.Normalize();
        }
        return Quaternion.AngleAxis(72f, axis) * item.homeRotation;
    }

    private bool IsOrUnder(GameObject obj, GameObject target)
    {
        if (obj == null || target == null) return false;
        return obj.transform == target.transform || obj.transform.IsChildOf(target.transform);
    }

    // Keeps a dragged item from phasing through the bench, the floor or other
    // objects: it stops at the first collider between the camera and the
    // desired spot (the flask is excluded so items can still reach over its
    // mouth), and never sinks below the surface the item came from.
    private Vector3 ClampHoldPosition(Vector3 target, Ray ray)
    {
        if (held == null) return target;

        RaycastHit block;
        if (Physics.Linecast(ray.origin, target, out block, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform bt = block.transform;
            bool isHeld = bt != null && bt.IsChildOf(held.transform);
            bool isFlask = beaker != null && bt != null &&
                (bt == beaker.transform || bt.IsChildOf(beaker.transform));
            if (!isHeld && !isFlask && !block.collider.isTrigger)
                target = block.point - ray.direction * 0.02f;
        }

        if (target.y < held.homePosition.y - 0.002f)
            target.y = held.homePosition.y - 0.002f;

        return target;
    }

    // ------------------------------------------------------------------ actions

    private void DropHeldItem()
    {
        LabItem item = held;
        held = null;

        if (item == null) return;
        item.SetHighlight(false);
        item.SetHeld(false);

        if (overFlask && item.substance != null && beaker != null)
        {
            // Pouring only ADDS the substance - no reaction and no color
            // blending. The player has to stir for that.
            bool wasEmpty = TotalUnits() <= 0f;
            Color poured = item.substance.isColorless
                ? new Color(0.80f, 0.88f, 0.96f)
                : item.substance.DisplayColor;

            beaker.Pour(item.substance, item.unitsPerPour);

            if (Liquid() != null) Liquid().NotifyPoured(poured, wasEmpty);
            if (!wasEmpty) unstirred = true;

            ShowToast("Poured " + item.unitsPerPour + " x " + item.substance.DisplayName +
                (wasEmpty ? "" : " - stir to mix"));
        }
        StartCoroutine(ReturnItem(item));
    }

    private IEnumerator ReturnItem(LabItem item)
    {
        if (item == null) yield break;
        Vector3 start = item.transform.position;
        Quaternion startRot = item.transform.rotation;
        float t = 0f;
        while (t < 1f && item != null)
        {
            t += Time.deltaTime / Mathf.Max(0.05f, returnDuration);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            item.transform.position = Vector3.Lerp(start, item.homePosition, k);
            item.transform.rotation = Quaternion.Slerp(startRot, item.homeRotation, k);
            yield return null;
        }
    }

    // Total units currently in the flask.
    private float TotalUnits()
    {
        if (beaker == null || beaker.Contents == null) return 0f;
        float total = 0f;
        foreach (SubstanceData s in beaker.Contents.PresentSubstances())
            total += beaker.Contents.AmountOf(s);
        return total;
    }

    // How many different substances are in the flask right now.
    private int PresentKinds()
    {
        if (beaker == null || beaker.Contents == null) return 0;
        return new List<SubstanceData>(beaker.Contents.PresentSubstances()).Count;
    }

    // The tapered liquid visual inside the flask, if there is one.
    private FlaskLiquid Liquid()
    {
        if (flaskLiquid == null && beaker != null)
            flaskLiquid = beaker.GetComponentInChildren<FlaskLiquid>(true);
        return flaskLiquid;
    }

    private IEnumerator StirRoutine()
    {
        if (beaker == null) yield break;
        stirring = true;
        ShowToast("Stirring...");

        Transform rod = stirRod != null ? stirRod.transform : null;
        Vector3 rodHome = rod != null ? rod.position : Vector3.zero;

        Vector3 c = beaker.transform.position;
        float mouthY = c.y + 0.10f;
        float r = 0.045f;

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / 1.3f;
            float a = t * Mathf.PI * 4f;
            if (rod != null)
                rod.position = new Vector3(c.x + Mathf.Cos(a) * r, mouthY, c.z + Mathf.Sin(a) * r);
            yield return null;
        }

        if (rod != null) rod.position = rodHome;

        string before = beaker.Contents != null ? beaker.Contents.Describe() : "";
        beaker.TryReact();
        string after = beaker.Contents != null ? beaker.Contents.Describe() : "";

        // Stirring is the moment everything blends together.
        if (Liquid() != null) Liquid().NotifyStirred();
        unstirred = false;

        ShowToast(before != after ? "Something changed in the flask!" : "Nothing new happened.");

        stirring = false;
    }

    private void ToggleHeat()
    {
        heating = !heating;
        if (beaker != null) beaker.SetHeat(heating);
        if (flameObject != null) flameObject.SetActive(heating);
        ShowToast(heating ? "Lamp lit - the flask is being heated" : "Lamp off");
    }

    private void RinseFlask()
    {
        if (beaker == null || beaker.Contents == null) return;
        List<SubstanceData> present = new List<SubstanceData>(beaker.Contents.PresentSubstances());
        foreach (SubstanceData s in present)
            beaker.Contents.Remove(s, beaker.Contents.AmountOf(s));
        if (Liquid() != null) Liquid().NotifyRinsed();
        unstirred = false;
        ShowToast("Flask rinsed");
    }

    // ------------------------------------------------------------------ enter / exit

    private void EnterLab()
    {
        if (mode == Mode.Lab) return;
        if (beaker == null)
        {
            Debug.LogWarning("[DragDropLabStation] No Beaker assigned.");
            return;
        }
        if (playerCam == null) playerCam = FindPlayerCam();
        if (playerCam == null && labCamera == null)
        {
            Debug.LogWarning("[DragDropLabStation] No camera found for the lab view.");
            return;
        }

        // Commit to Lab mode BEFORE starting coroutines: AimCamera checks
        // this flag, and a coroutine runs its first lines immediately.
        mode = Mode.Lab;

        EnsureUI();
        ParkPlayer();

        if (playerCam != null) camStartLocalRot = playerCam.transform.localRotation;

        cursorStartLock = Cursor.lockState;
        cursorStartVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        playerCamWasEnabled = playerCam == null || playerCam.enabled;

        if (labCamera != null)
        {
            // Switch to the dedicated lab camera. SetActive handles the case
            // where the whole LabCamera object was disabled in the scene.
            labCameraObjectWasActive = labCamera.gameObject.activeSelf;
            labCamera.gameObject.SetActive(true);
            labCamera.enabled = true;
            if (playerCam != null) playerCam.enabled = false;

            // Avoid the "two audio listeners" warning.
            AudioListener playerListener = playerCam != null ? playerCam.GetComponent<AudioListener>() : null;
            labAudioListener = labCamera.GetComponent<AudioListener>();
            if (labAudioListener != null && playerListener != null && playerListener.enabled)
            {
                labListenerWasEnabled = labAudioListener.enabled;
                labAudioListener.enabled = false;
            }
            else
            {
                labAudioListener = null;
            }
        }
        else if (playerCam != null)
        {
            StartCoroutine(AimCamera());
        }

        // Hide the crosshair.
        if (crosshair == null && bridge != null) crosshair = bridge.crosshair;
        if (crosshair == null) crosshair = GameObject.Find("Crosshair");
        crosshairHandled = crosshair != null;
        if (crosshairHandled)
        {
            crosshairWasActive = crosshair.activeSelf;
            crosshair.SetActive(false);
        }

        // Prompt off, action buttons on.
        promptAlpha = 0f;
        if (promptGroup != null)
        {
            promptGroup.alpha = 0f;
            promptGroup.interactable = false;
            promptGroup.blocksRaycasts = false;
        }
        if (leaveButtonGO != null) leaveButtonGO.SetActive(true);
        if (rinseButtonGO != null) rinseButtonGO.SetActive(true);

        labStartTime = Time.time;
        ShowToast(IsTouchDevice ? "Tap an item, then drag it over the flask" : "Click an item, then drop it over the flask");
        if (onLabOpened != null) onLabOpened.Invoke();
    }

    private IEnumerator AimCamera()
    {
        Transform ct = playerCam.transform;
        Quaternion startLocal = ct.localRotation;
        Vector3 lookAt = beaker.transform.position + Vector3.up * 0.10f;
        Quaternion targetWorld = Quaternion.LookRotation(lookAt - ct.position);
        Transform parent = ct.parent;
        Quaternion targetLocal = parent != null ? Quaternion.Inverse(parent.rotation) * targetWorld : targetWorld;

        float t = 0f;
        while (t < 1f && mode == Mode.Lab)
        {
            t += Time.deltaTime / 0.3f;
            ct.localRotation = Quaternion.Slerp(startLocal, targetLocal, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
            yield return null;
        }

        // Snap to the exact aim while still in the lab view.
        if (mode == Mode.Lab) ct.localRotation = targetLocal;
    }

    private void ExitLab()
    {
        if (mode != Mode.Lab) return;

        if (held != null)
        {
            LabItem item = held;
            held = null;
            item.SetHighlight(false);
            item.SetHeld(false);
            StartCoroutine(ReturnItem(item));
        }
        if (hovered != null) { hovered.SetHighlight(false); hovered = null; }

        // Dedicated lab camera back to the player camera.
        if (labCamera != null && labCamera.enabled)
        {
            labCamera.enabled = false;
            labCamera.gameObject.SetActive(labCameraObjectWasActive);
            if (playerCam != null) playerCam.enabled = playerCamWasEnabled;
            if (labAudioListener != null)
            {
                labAudioListener.enabled = labListenerWasEnabled;
                labAudioListener = null;
            }
        }

        RestorePlayer();

        // Crosshair back.
        if (crosshairHandled && crosshair != null) crosshair.SetActive(crosshairWasActive);
        crosshairHandled = false;

        if (leaveButtonGO != null) leaveButtonGO.SetActive(false);
        if (rinseButtonGO != null) rinseButtonGO.SetActive(false);

        if (onLabClosed != null) onLabClosed.Invoke();
        mode = Mode.Idle;
    }

    // Parks ANY player controller: every Behaviour under the player root is
    // disabled (except Camera, AudioListener and the UI EventSystem),
    // CharacterController and Rigidbody are frozen, and team systems outside
    // the player hierarchy are paused via the bridge.
    // Everything is restored exactly on exit.
    private void ParkPlayer()
    {
        parked.Clear();
        if (player == null) return;

        foreach (Behaviour b in player.GetComponentsInChildren<Behaviour>(true))
        {
            if (b == null || b is Camera || b is AudioListener) continue;
            // Keep the UI alive: asset-pack rigs often parent the
            // UI_EventSystem to the player. Disabling it would kill every
            // button (including this station's) while the lab view is open.
            if (b is EventSystem || b is BaseInputModule) continue;

            parked.Add(new Parked { behaviour = b, wasEnabled = b.enabled });
            b.enabled = false;
        }

        CharacterController cc = player.GetComponentInChildren<CharacterController>();
        ccWasEnabled = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;

        Rigidbody rb = player.GetComponentInChildren<Rigidbody>();
        rbWasKinematic = rb == null || rb.isKinematic;
        if (rb != null) rb.isKinematic = true;

        if (bridge != null) bridge.ParkForLab();
    }

    private void RestorePlayer()
    {
        if (bridge != null) bridge.RestoreFromLab();

        foreach (Parked p in parked)
            if (p.behaviour != null) p.behaviour.enabled = p.wasEnabled;
        parked.Clear();

        if (player != null)
        {
            CharacterController cc = player.GetComponentInChildren<CharacterController>();
            if (cc != null) cc.enabled = ccWasEnabled;

            Rigidbody rb = player.GetComponentInChildren<Rigidbody>();
            if (rb != null) rb.isKinematic = rbWasKinematic;
        }

        if (playerCam != null) playerCam.transform.localRotation = camStartLocalRot;

        Cursor.lockState = cursorStartLock;
        Cursor.visible = cursorStartVisible;
    }

    // ------------------------------------------------------------------ ui build

    // Builds the whole UI at runtime: an "E" prompt button, and LEAVE / RINSE
    // buttons for touch screens. No prefab or scene setup needed.
    private void EnsureUI()
    {
        if (uiCanvas == null) BuildUI();
    }

    private void BuildUI()
    {
        if (uiCanvas != null) return;

        uiFont = GetUiFont();
        if (uiFont == null)
            Debug.LogWarning("[DragDropLabStation] No builtin font found, prompt text will be missing.");

        GameObject canvasGO = new GameObject("DragDropLabUI");
        uiCanvas = canvasGO.AddComponent<Canvas>();
        uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        uiCanvas.sortingOrder = 400;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        // Buttons need an EventSystem. Only create one if the scene has none
        // (your own UI system is reused automatically).
        if (EventSystem.current == null)
        {
            GameObject esGO = new GameObject("EventSystem");
            esGO.AddComponent<EventSystem>();
            esGO.AddComponent<StandaloneInputModule>();
        }

        BuildPrompt(canvasGO.transform);
        leaveButtonGO = CreateTopButton("LeaveButton", "LEAVE", 0, ExitLab).gameObject;
        rinseButtonGO = CreateTopButton("RinseButton", "RINSE", 1, RinseFlask).gameObject;
    }

    private void BuildPrompt(Transform parent)
    {
        GameObject promptGO = new GameObject("InteractPrompt");
        promptGO.transform.SetParent(parent, false);

        RectTransform rect = promptGO.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 96f);
        rect.sizeDelta = new Vector2(330f, 64f);

        promptGroup = promptGO.AddComponent<CanvasGroup>();
        promptGroup.alpha = 0f;
        promptGroup.interactable = false;
        promptGroup.blocksRaycasts = false;

        Image strip = CreateStretchImage(promptGO.transform, "StripBg", new Color(0f, 0f, 0f, 0.45f), true);

        // The "E" keycap.
        GameObject cap = new GameObject("KeyCap");
        cap.transform.SetParent(promptGO.transform, false);
        RectTransform capRect = cap.AddComponent<RectTransform>();
        capRect.anchorMin = capRect.anchorMax = new Vector2(0f, 0.5f);
        capRect.pivot = new Vector2(0f, 0.5f);
        capRect.anchoredPosition = new Vector2(4f, 0f);
        capRect.sizeDelta = new Vector2(56f, 56f);
        Image capImg = cap.AddComponent<Image>();
        capImg.sprite = RoundedSprite();
        capImg.type = Image.Type.Sliced;
        capImg.color = new Color(0.97f, 0.97f, 0.97f, 0.96f);
        capImg.raycastTarget = true;
        MakeText(cap.transform, "E", 30, new Color(0.10f, 0.10f, 0.12f), TextAnchor.MiddleCenter, false);

        // The label next to the keycap.
        if (uiFont != null)
        {
            GameObject labelGO = new GameObject("Label");
            labelGO.transform.SetParent(promptGO.transform, false);
            RectTransform labelRect = labelGO.AddComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(72f, 0f);
            labelRect.offsetMax = new Vector2(-8f, 0f);

            Text label = labelGO.AddComponent<Text>();
            label.font = uiFont;
            label.text = IsTouchDevice ? "TAP TO USE TABLE" : "USE TABLE";
            label.fontSize = 22;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Color.white;
            label.raycastTarget = false;

            Outline o = labelGO.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);
        }

        promptButton = promptGO.AddComponent<Button>();
        promptButton.targetGraphic = strip;
        promptButton.transition = Selectable.Transition.ColorTint;
        promptButton.onClick.AddListener(EnterLab);
    }

    private Button CreateTopButton(string name, string label, int row, UnityAction handler)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(uiCanvas.transform, false);

        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-24f, -24f - row * 54f);
        rt.sizeDelta = new Vector2(160f, 46f);

        Image img = go.AddComponent<Image>();
        img.sprite = RoundedSprite();
        img.type = Image.Type.Sliced;
        img.color = new Color(0.07f, 0.07f, 0.09f, 0.78f);
        img.raycastTarget = true;

        MakeText(go.transform, label, 20, Color.white, TextAnchor.MiddleCenter, false);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.AddListener(handler);

        go.SetActive(false);
        return btn;
    }

    private static Image CreateStretchImage(Transform parent, string name, Color color, bool raycastTarget)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = go.AddComponent<Image>();
        img.sprite = RoundedSprite();
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = raycastTarget;
        return img;
    }

    private void MakeText(Transform parent, string text, int size, Color color, TextAnchor anchor, bool outline)
    {
        if (uiFont == null) return;
        GameObject go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Text t = go.AddComponent<Text>();
        t.font = uiFont;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = anchor;
        t.color = color;
        t.raycastTarget = false;
        if (outline)
        {
            Outline ol = go.AddComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.85f);
            ol.effectDistance = new Vector2(1.2f, -1.2f);
        }
    }

    // Generates a small rounded-rectangle sprite once, reused by all UI parts.
    private static Sprite roundedSprite;
    private static Sprite RoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;

        const int size = 64;
        const int r = 14;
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
                if (nx >= r || ny >= r) inside = true;
                else
                {
                    int dx = r - nx;
                    int dy = r - ny;
                    inside = dx * dx + dy * dy <= r * r;
                }
                tex.SetPixel(x, y, inside ? fill : empty);
            }
        }
        tex.Apply();

        roundedSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
            100f, 0u, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
        return roundedSprite;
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

    // True while the pointer / any finger is over UI. Prevents dragging lab
    // items when the player is actually pressing a button.
    private static bool PointerOverUI()
    {
        if (EventSystem.current == null) return false;
        if (EventSystem.current.IsPointerOverGameObject()) return true;
        for (int i = 0; i < Input.touchCount; i++)
        {
            if (EventSystem.current.IsPointerOverGameObject(Input.GetTouch(i).fingerId)) return true;
        }
        return false;
    }

    private void SetPromptVisible(bool show)
    {
        if (promptGroup == null) return;
        float target = show ? 1f : 0f;
        promptAlpha = Mathf.MoveTowards(promptAlpha, target, Time.deltaTime * 6f);
        bool on = promptAlpha > 0.5f;
        promptGroup.alpha = promptAlpha;
        promptGroup.interactable = on;
        promptGroup.blocksRaycasts = on;
    }

    // ------------------------------------------------------------------ ui helpers

    private void BillboardLabels()
    {
        Camera cam = ActiveCam != null ? ActiveCam : Camera.main;
        if (cam == null) return;
        for (int i = 0; i < items.Count; i++)
        {
            LabItem it = items[i];
            if (it == null || it.label == null) continue;
            Vector3 dir = it.label.transform.position - cam.transform.position;
            if (dir.sqrMagnitude > 0.0001f) it.label.transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    private void ShowToast(string message)
    {
        toast = message;
        toastTimer = 2.4f;
    }

    private void OnGUI()
    {
        EnsureStyles();

        if (mode == Mode.Idle)
        {
            // Fallback text only when the UI canvas could not be built.
            if (promptGroup == null && player != null &&
                Vector3.Distance(player.transform.position, transform.position) <= interactionRange)
            {
                Rect r = new Rect(Screen.width * 0.5f - 180f, Screen.height - 96f, 360f, 30f);
                ShadowLabel(r, "Press " + enterKey + " to use the mixing table", hintStyle);
            }
            return;
        }

        // Flask contents panel.
        Rect panel = new Rect(14f, 14f, 330f, 160f);
        GUI.Box(panel, "FLASK CONTENTS", panelStyle);

        string contents = "(empty)";
        Color mix = new Color(0.75f, 0.75f, 0.75f);
        if (beaker != null && beaker.Contents != null)
        {
            string d = beaker.Contents.Describe();
            if (!string.IsNullOrEmpty(d)) contents = d;
            mix = Liquid() != null ? Liquid().CurrentColor : beaker.Contents.MixedColor();
        }

        Rect textRect = new Rect(panel.x + 10f, panel.y + 26f, panel.width - 20f, panel.height - 76f);
        ShadowLabel(textRect, contents, wrapStyle);

        Rect swatch = new Rect(panel.x + 10f, panel.yMax - 40f, 46f, 28f);
        Color old = GUI.color;
        GUI.color = mix;
        GUI.Box(swatch, GUIContent.none);
        GUI.color = old;

        if (heating)
        {
            Rect heatRect = new Rect(panel.xMax - 84f, panel.yMax - 38f, 74f, 24f);
            ShadowLabel(heatRect, "HEATING", hintStyle);
        }

        if (unstirred && PresentKinds() >= 2)
        {
            Rect mixRect = new Rect(panel.xMax - 178f, panel.yMax - 38f, 88f, 24f);
            ShadowLabel(mixRect, "UNSTIRRED", chipStyle);
        }

        // Bottom hint line.
        string pickSuffix = IsTouchDevice ? " - tap and hold to pick up" : " - click and hold to pick up";
        string hint;
        if (stirring) hint = "Stirring...";
        else if (held != null) hint = overFlask ? "Release to pour into the flask" : "Move over the flask and release to pour";
        else if (hoveringRod) hint = IsTouchDevice ? "Tap the rod to stir" : "Click to stir the flask";
        else if (hoveringLamp) hint = heating ? "Click to put the lamp out" : "Click to light the lamp";
        else if (hovered != null && hovered.substance != null) hint = hovered.substance.DisplayName + pickSuffix;
        else hint = IsTouchDevice
            ? "Drag items into the flask  |  Tap the rod: stir  |  Tap the lamp: heat"
            : "Drag items into the flask  |  Rod or " + stirKey + ": stir  |  Lamp or " + heatKey +
              ": heat  |  " + rinseKey + ": rinse  |  " + exitKey + ": leave";

        Rect hintRect = new Rect(Screen.width * 0.5f - 340f, Screen.height - 80f, 680f, 30f);
        ShadowLabel(hintRect, hint, hintStyle);

        // Toast message.
        if (toastTimer > 0f)
        {
            toastTimer -= Time.deltaTime;
            Rect tr = new Rect(Screen.width * 0.5f - 220f, Screen.height * 0.30f, 440f, 30f);
            ShadowLabel(tr, toast, toastStyle);
        }
    }

    private void EnsureStyles()
    {
        if (hintStyle != null) return;

        hintStyle = new GUIStyle();
        hintStyle.fontSize = 16;
        hintStyle.fontStyle = FontStyle.Bold;
        hintStyle.normal.textColor = Color.white;
        hintStyle.alignment = TextAnchor.MiddleCenter;
        hintStyle.wordWrap = false;

        toastStyle = new GUIStyle(hintStyle);
        toastStyle.fontSize = 18;

        panelStyle = new GUIStyle(GUI.skin.box);
        panelStyle.fontSize = 13;
        panelStyle.fontStyle = FontStyle.Bold;
        panelStyle.alignment = TextAnchor.UpperLeft;

        wrapStyle = new GUIStyle(GUI.skin.label);
        wrapStyle.wordWrap = true;
        wrapStyle.fontSize = 13;

        chipStyle = new GUIStyle(hintStyle);
        chipStyle.normal.textColor = new Color(1f, 0.72f, 0.25f);
    }

    private void ShadowLabel(Rect r, string text, GUIStyle style)
    {
        GUIStyle shadow = new GUIStyle(style);
        shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        Rect r2 = new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height);
        GUI.Label(r2, text, shadow);
        GUI.Label(r, text, style);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 0.9f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, interactionRange);
    }
}