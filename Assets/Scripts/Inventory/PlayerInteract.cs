using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PlayerInteract : MonoBehaviour
{
    public float interactRange = 3f;
    public InventoryManager inventoryManager;
    private PlayerController player;
    private InputSystem_Actions input;
    private Camera cam;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private void Awake()
    {
        player = FindAnyObjectByType<PlayerController>();
        input = new InputSystem_Actions();
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
    }
    private void Start()
    {
        if (inventoryManager == null) inventoryManager = FindAnyObjectByType<InventoryManager>();
    }
    private void OnEnable()
    {
        input.Enable();
        input.Player.Attack.performed += OnAttackPerformed;
    }
    private void OnDisable()
    {
        input.Player.Attack.performed -= OnAttackPerformed;
        input.Disable();
    }
    private void OnDestroy() { input?.Dispose(); }
    private void OnAttackPerformed(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (player != null && player.isOnTable) return;
        Vector2 point = new Vector2(Screen.width*.5f, Screen.height*.5f);
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        var touch = Touchscreen.current;
        // Tap actions perform on release; retain the touch position then,
        // rather than accidentally using the mouse or screen center.
        bool touching = touch != null && (touch.primaryTouch.press.isPressed || context.control.device is Touchscreen);
        if (touching) point = touch.primaryTouch.position.ReadValue();
        else if (!locked && Mouse.current != null) point = Mouse.current.position.ReadValue();
        if (PointerOverAction(point)) return;
        if (!ResolvePickupCamera()) return;
        Ray ray = locked && !touching
            ? cam.ViewportPointToRay(new Vector3(.5f,.5f,0f)) : cam.ScreenPointToRay(point);
        PickAlong(ray);
    }
    private bool PointerOverAction(Vector2 p)
    {
        if (EventSystem.current == null) return false;
        var data = new PointerEventData(EventSystem.current) { position = p };
        uiHits.Clear();
        EventSystem.current.RaycastAll(data, uiHits);
        foreach (RaycastResult hit in uiHits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            // Ignore the passive HUD, crosshair, background, labels and toasts.
            Button b = hit.gameObject.GetComponentInParent<Button>();
            if (b != null && b.gameObject.activeInHierarchy &&
                (b.IsInteractable() || b.name == "CabinetIndicator")) return true;
            InputField field = hit.gameObject.GetComponentInParent<InputField>();
            if (field != null && field.isActiveAndEnabled && field.IsInteractable()) return true;
        }
        return false;
    }
    // Existing mobile pickup UnityEvents call this directly. An explicit pickup
    // button must not block its own click by running PointerOverAction again.
    public void PickItem()
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (!ResolvePickupCamera()) return;
        PickAlong(cam.ViewportPointToRay(new Vector3(.5f,.5f,0f)));
    }
    private bool ResolvePickupCamera()
    {
        if (inventoryManager == null) inventoryManager = FindAnyObjectByType<InventoryManager>();
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (player != null && player.cam != null) cam = player.cam;
        if (cam == null) cam = Camera.main;
        return inventoryManager != null && cam != null;
    }
    private void PickAlong(Ray ray)
    {
        if (Physics.Raycast(ray, out RaycastHit hit, interactRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            PickupItem item = hit.collider.GetComponentInParent<PickupItem>();
            if (item == null && hit.rigidbody != null) item = hit.rigidbody.GetComponentInChildren<PickupItem>();
            if (item != null && item.gameObject.activeInHierarchy && inventoryManager.GetEquippedGameObject()!=item.gameObject)
                inventoryManager.AddItem(item);
        }
    }
}
