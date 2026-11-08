using UnityEngine;

/// Glue between the team's player setup and the DragDropLabStation.
/// Attach to the PLAYER ROOT (the GameObject that has PlayerController and
/// the Rigidbody). Does not modify any of the team's scripts - it only finds
/// them and pauses them while the lab table view is open.
public class PlayerLabBridge : MonoBehaviour
{
    [Header("Auto-filled (fill manually only if auto-detect fails)")]
    [Tooltip("The player's camera. Auto: first camera under the player, else Camera.main.")]
    public Camera playerCamera;

    [Header("Optional")]
    [Tooltip("Your crosshair. Hidden while the lab table view is open.")]
    public GameObject crosshair;
    [Tooltip("Extra UI to hide while the lab view is open (HUD, joystick, ...).")]
    public GameObject[] extraUiToHide;

    // Parked state for team systems that live OUTSIDE the player hierarchy.
    private InventoryManager parkedInventory;
    private bool inventoryWasEnabled;
    private PlayerInteract parkedInteract;
    private bool interactWasEnabled;

    private GameObject[] hiddenUi;
    private bool[] hiddenUiWasActive;

    private void Awake()
    {
        if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>(true);
        if (playerCamera == null) playerCamera = Camera.main;
    }

    /// Called by DragDropLabStation when the lab view opens.
    public void ParkForLab()
    {
        // Their inventory keys (1/2/3/Q) must not fire while mixing.
        // Only parked when the manager sits outside the player hierarchy -
        // everything under the player root is parked by the station itself.
        parkedInventory = FindFirstObjectByType<InventoryManager>(FindObjectsInactive.Include);
        if (parkedInventory != null && parkedInventory.enabled && !parkedInventory.transform.IsChildOf(transform))
        {
            inventoryWasEnabled = true;
            parkedInventory.enabled = false;
        }
        else
        {
            parkedInventory = null;
        }

        // Their click-to-pickup, in case it sits outside the player hierarchy.
        parkedInteract = FindFirstObjectByType<PlayerInteract>(FindObjectsInactive.Include);
        if (parkedInteract != null && parkedInteract.enabled && !parkedInteract.transform.IsChildOf(transform))
        {
            interactWasEnabled = true;
            parkedInteract.enabled = false;
        }
        else
        {
            parkedInteract = null;
        }

        // Extra UI hiding (crosshair itself is handled by the station).
        if (extraUiToHide != null && extraUiToHide.Length > 0)
        {
            hiddenUi = new GameObject[extraUiToHide.Length];
            hiddenUiWasActive = new bool[extraUiToHide.Length];
            for (int i = 0; i < extraUiToHide.Length; i++)
            {
                GameObject go = extraUiToHide[i];
                hiddenUi[i] = go;
                hiddenUiWasActive[i] = go != null && go.activeSelf;
                if (go != null) go.SetActive(false);
            }
        }
    }

    /// Called by DragDropLabStation when the lab view closes.
    public void RestoreFromLab()
    {
        if (parkedInventory != null)
        {
            parkedInventory.enabled = inventoryWasEnabled;
            parkedInventory = null;
        }
        if (parkedInteract != null)
        {
            parkedInteract.enabled = interactWasEnabled;
            parkedInteract = null;
        }

        if (hiddenUi != null)
        {
            for (int i = 0; i < hiddenUi.Length; i++)
                if (hiddenUi[i] != null) hiddenUi[i].SetActive(hiddenUiWasActive[i]);
            hiddenUi = null;
            hiddenUiWasActive = null;
        }
    }
}