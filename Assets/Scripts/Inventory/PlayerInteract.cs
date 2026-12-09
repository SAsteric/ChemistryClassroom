using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class PlayerInteract : MonoBehaviour
{
    public float interactRange = 3f; // Khoảng cách với tới
    public InventoryManager inventoryManager; // Kéo object InventorySystem vào đây

    private PlayerController player;
    private InputSystem_Actions input;
    private Camera cam;

    void Awake()
    {
        player = FindAnyObjectByType<PlayerController>();
        input = new InputSystem_Actions();
        cam = GetComponent<Camera>();
        if (cam == null)
        {
            cam = Camera.main;
        }
    }
    private void Start()
    {
        if (inventoryManager == null)
        {
            inventoryManager = FindAnyObjectByType<InventoryManager>();
        }
    }
    void OnEnable()
    {
        input.Enable();
        if(!player.isOnTable)
            input.Player.Attack.performed += OnAttackPerformed;
    }

    void OnDisable()
    {
        input.Player.Attack.performed -= OnAttackPerformed;
        input.Disable();
    }
    private void OnAttackPerformed(InputAction.CallbackContext context)
    {
        if(!player.isOnTable)
            PickItem();
    }
    public void PickItem()
    {
        if (inventoryManager == null)
        {
            inventoryManager = FindAnyObjectByType<InventoryManager>();
        }
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        RaycastHit hit;

        // Nếu tia ngắm trúng một vật gì đó
        if (Physics.Raycast(ray, out hit, interactRange))
        {
            // Kiểm tra xem vật đó có gắn script PickupItem không
            PickupItem itemToPick = hit.collider.GetComponent<PickupItem>();

            if (itemToPick != null)
            {
                inventoryManager.AddItem(itemToPick);
            }
        }
    }
}