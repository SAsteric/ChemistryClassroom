using System.Collections;
using UnityEngine;

// =============================================================================
//  BeakerTableTransporter.cs  (flag-driven version)
//  Moves PF_Beaker_Liquid_Demo onto the Spirit_Lamp_Stand table when the
//  player enters the table view, using PlayerController's onCam1/onCam2 flags.
//
//  SETUP (Inspector):
//   1. Component on any always-active object in the scene.
//   2. Player Controller -> drag the Player (the object with PlayerController).
//   3. Beaker Demo       -> drag PF_Beaker_Liquid_Demo from the HIERARCHY.
//   4. Table Drop Anchor -> empty child on the table where the beaker lands.
// =============================================================================
public class BeakerTableTransporter : MonoBehaviour
{
    [Header("Wiring")]
    [Tooltip("Player object carrying PlayerController (with onCam1/onCam2 flags).")]
    public PlayerController playerController;

    [Tooltip("The beaker instance from the scene (PF_Beaker_Liquid_Demo).")]
    public GameObject beakerDemo;

    [Tooltip("Where the beaker should land (empty child on the table near the stand).")]
    public Transform tableDropAnchor;

    [Header("Optional References")]
    public Transform spiritLampStand;
    public Transform heatLamp;
    public BeakerController beakerController;
    public InventoryManager inventory;

    [Header("Behavior")]
    [Tooltip("Smoothly animate the beaker over instead of teleporting it.")]
    public bool animateMove = true;
    public float moveDuration = 0.75f;
    [Tooltip("Parent the beaker under the table so it moves with it.")]
    public bool parentToTable = true;
    [Tooltip("Send the beaker back when the player leaves the table view.")]
    public bool restoreWhenLeaving = false;
    [Tooltip("Transport only the first time the table view is ever entered.")]
    public bool transportOnlyOnce = false;

    private Vector3    originalPosition;
    private Quaternion originalRotation;
    private Transform  originalParent;
    private bool       hasTransported;
    private bool       isMoving;
    private bool       wasTableCamOn;

    // ---------------------------------------------------------------- lifecycle
    private void Start()
    {
        if (playerController == null)
            playerController = FindFirstObjectByType<PlayerController>();
        if (playerController == null)
        {
            Debug.LogWarning("[BeakerTableTransporter] PlayerController not assigned/found — disabled.", this);
            enabled = false;
            return;
        }

        // ---- Resolve the beaker (Inspector > BeakerController > by name) ----
        if (beakerDemo == null)
        {
            BeakerController bc = FindFirstObjectByType<BeakerController>(FindObjectsInactive.Include);
            if (bc != null) beakerDemo = bc.gameObject;
        }
        if (beakerDemo == null)
            beakerDemo = GameObject.Find("PF_Beaker_Liquid_Demo");

        if (beakerDemo == null)
        {
            Debug.LogWarning("[BeakerTableTransporter] No beaker assigned or found — disabled.", this);
            enabled = false;
            return;
        }

        originalPosition = beakerDemo.transform.position;
        originalRotation = beakerDemo.transform.rotation;
        originalParent   = beakerDemo.transform.parent;

        // ---- Drop anchor fallback: the spirit lamp stand itself ----
        if (tableDropAnchor == null && spiritLampStand != null)
            tableDropAnchor = spiritLampStand;

        if (inventory == null) inventory = FindFirstObjectByType<InventoryManager>();
    }

    // ------------------------------------------------------------ cam flag poll
    private bool IsTableCamOn()
    {
        // *** If the table view is a DIFFERENT cam, change this one line:      ***
        // ***   return playerController.onCam1;                               ***
        return playerController.onCam2;
    }

    private void Update()
    {
        bool on = IsTableCamOn();

        if (on && !wasTableCamOn)          // rising edge: just entered table view
            OnTableCamActivated();
        else if (!on && wasTableCamOn)     // falling edge: just left table view
            OnTableCamDeactivated();

        wasTableCamOn = on;
    }

    // ------------------------------------------------------------------- events
    private void OnTableCamActivated()
    {
        if (transportOnlyOnce && hasTransported) return;
        if (isMoving) return;

        if (beakerController == null)
            beakerController = beakerDemo.GetComponent<BeakerController>();

        TransportBeakerToTable();
    }

    private void OnTableCamDeactivated()
    {
        if (!restoreWhenLeaving || !hasTransported || isMoving) return;
        ReturnBeakerToStart();
    }

    // ------------------------------------------------------------------ actions
    private void TransportBeakerToTable()
    {
        if (beakerDemo == null || tableDropAnchor == null)
        {
            Debug.LogWarning("[BeakerTableTransporter] Missing beaker or drop anchor.", this);
            return;
        }

        hasTransported = true;

        if (parentToTable)
        {
            Transform newParent = tableDropAnchor.parent != null
                ? tableDropAnchor.parent
                : tableDropAnchor;
            beakerDemo.transform.SetParent(newParent, true);
        }

        if (animateMove)
        {
            StopAllCoroutines();
            StartCoroutine(MoveRoutine(beakerDemo.transform,
                                       tableDropAnchor.position,
                                       tableDropAnchor.rotation));
        }
        else
        {
            beakerDemo.transform.SetPositionAndRotation(tableDropAnchor.position,
                                                        tableDropAnchor.rotation);
        }

        Debug.Log("[BeakerTableTransporter] Beaker moved to the spirit lamp table.", this);
    }

    private void ReturnBeakerToStart()
    {
        if (beakerDemo == null) return;

        beakerDemo.transform.SetParent(originalParent, true);

        if (animateMove)
        {
            StopAllCoroutines();
            StartCoroutine(MoveRoutine(beakerDemo.transform,
                                       originalPosition, originalRotation));
        }
        else
        {
            beakerDemo.transform.SetPositionAndRotation(originalPosition, originalRotation);
        }

        Debug.Log("[BeakerTableTransporter] Beaker returned to its original spot.", this);
    }

    private IEnumerator MoveRoutine(Transform t, Vector3 targetPos, Quaternion targetRot)
    {
        isMoving = true;
        Vector3    startPos = t.position;
        Quaternion startRot = t.rotation;
        float elapsed = 0f;

        while (elapsed < moveDuration)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / moveDuration));
            t.SetPositionAndRotation(Vector3.Lerp(startPos, targetPos, k),
                                     Quaternion.Slerp(startRot, targetRot, k));
            yield return null;
        }

        t.SetPositionAndRotation(targetPos, targetRot);
        isMoving = false;
    }
}